using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;


namespace SnapFind
{
    public static partial class ModelPacks
    {
        private static void ResolvePair(
            ModelPackEngine engine, ManifestPack pack, string root, out string recPath, out string dictPath)
        {
            recPath = string.Empty;
            dictPath = string.Empty;
            if (engine == ModelPackEngine.Rapid)
            {
                ManifestFile? rec = pack.Rapid?.Files.FirstOrDefault(file => file.Name.EndsWith(".onnx", StringComparison.OrdinalIgnoreCase));
                ManifestFile? dict = pack.Rapid?.Files.FirstOrDefault(file => file.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase));
                if (rec != null) recPath = Path.Combine(root, rec.Name);
                if (dict != null) dictPath = Path.Combine(root, dict.Name);
                return;
            }

            if (!string.IsNullOrEmpty(pack.Paddle?.Directory))
            {
                recPath = Path.Combine(root, pack.Paddle!.Directory!);
            }
            ManifestFile? dictionary = pack.Paddle?.Files.FirstOrDefault(file => file.Target == "root");
            if (dictionary != null) dictPath = Path.Combine(root, dictionary.Name);
        }


        /// <summary>
        /// 下载并安装一个语系包（已安装时相当于修复/覆盖安装）。
        /// 支持取消；失败时抛出异常并写入 Error，同时通过 Changed 通知 UI。
        /// </summary>
        public static async Task InstallAsync(
            ModelPackEngine engine,
            string id,
            IProgress<double>? progress,
            CancellationToken cancellationToken)
        {
            ManifestPack pack = GetPack(id);
            if (engine == ModelPackEngine.Paddle && !OcrHelper.IsPaddleRuntimeAvailable())
            {
                throw new InvalidOperationException(Localization.IsEnglish
                    ? "Download the PaddleOCR runtime before installing Paddle language packs."
                    : "请先下载 PaddleOCR 运行库，再安装 Paddle 格式的语系包。");
            }

            string key = Key(engine, id);
            SetRuntimeState(key, busy: true, progress: 0, error: string.Empty, activity: ModelPackActivity.Installing);
            RaiseChanged();

            bool gateHeld = false;
            bool paddleGateHeld = false;
            bool packUpdateStarted = false;
            string? stagingDirectory = null;
            var pending = new List<PendingFile>();
            try
            {
                await FileGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                gateHeld = true;

                if (engine == ModelPackEngine.Paddle)
                {
                    await PaddleRuntimeManager.FileOperationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                    paddleGateHeld = true;
                }

                // 等运行库安装完成后再复核一次，避免等待期间用户删除了运行库。
                if (engine == ModelPackEngine.Paddle && !OcrHelper.IsPaddleRuntimeAvailable())
                {
                    throw new InvalidOperationException(Localization.IsEnglish
                        ? "The PaddleOCR runtime is no longer available."
                        : "PaddleOCR 运行库已不可用，请先重新安装运行库。");
                }

                // 覆盖安装前先暂停该语系并卸载已缓存引擎，释放模型文件句柄。
                await OcrHelper.StartScriptPackUpdateAsync(EngineKind(engine), id).ConfigureAwait(false);
                packUpdateStarted = true;

                bool wasBundled = false;
                try { wasBundled = IsBundled(engine, id); } catch { }

                string root = GetStorageRoot(engine);
                Directory.CreateDirectory(root);

                if (engine == ModelPackEngine.Paddle)
                {
                    stagingDirectory = Path.Combine(root, $".staging-{id}-{Guid.NewGuid():N}");
                    Directory.CreateDirectory(stagingDirectory);
                }

                List<(ManifestFile File, string FinalPath)> targets = ResolveFilesAt(engine, pack, root);
                long totalBytes = targets.Sum(item => item.File.Bytes);
                long receivedBytes = 0;
                double lastReported = -1;

                void ReportProgress(long extra)
                {
                    if (totalBytes <= 0) return;
                    double percent = Math.Min(100.0, (receivedBytes + extra) * 100.0 / totalBytes);
                    if (percent - lastReported < 0.5 && percent < 100) return;
                    lastReported = percent;
                    SetRuntimeState(key, busy: true, progress: percent, error: string.Empty, activity: ModelPackActivity.Installing);
                    try { progress?.Report(percent); } catch { }
                    RaiseChanged();
                }

                foreach (var (file, finalPath) in targets)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string tempPath;
                    if (engine == ModelPackEngine.Paddle && file.Target == "dir")
                    {
                        tempPath = Path.Combine(stagingDirectory!, "." + file.Name + "." + Guid.NewGuid().ToString("N") + ".tmp");
                    }
                    else
                    {
                        tempPath = Path.Combine(Path.GetDirectoryName(finalPath)!, "." + file.Name + "." + Guid.NewGuid().ToString("N") + ".tmp");
                        Directory.CreateDirectory(Path.GetDirectoryName(tempPath)!);
                    }

                    pending.Add(new PendingFile
                    {
                        File = file,
                        FinalPath = finalPath,
                        TempPath = tempPath,
                        ToStaging = engine == ModelPackEngine.Paddle && file.Target == "dir"
                    });

                    long fileReceived = 0;
                    await DownloadAndVerifyAsync(file, tempPath, cancellationToken, extra =>
                    {
                        fileReceived += extra;
                        ReportProgress(fileReceived);
                    }).ConfigureAwait(false);
                    receivedBytes += file.Bytes;
                    ReportProgress(0);
                }

                Commit(engine, pack, pending, root);

                // 下载到程序目录的新包写“托管标记”，使其可被设置页删除；覆盖内置/离线包时保持 bundled 语义。
                if (PathsEqual(root, GetProgramPackDirectory(engine)) && !wasBundled)
                {
                    WriteManagedPackMarker(root, id);
                }

                SetRuntimeState(key, busy: false, progress: 100, error: string.Empty);
                RaiseChanged();
            }
            catch (OperationCanceledException)
            {
                SetRuntimeState(key, busy: false, progress: 0, error: string.Empty);
                RaiseChanged();
                throw;
            }
            catch (Exception ex)
            {
                if (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // 选中目录可能在下载过程中变为只读/磁盘满：清缓存，下次按回退规则重新选择。
                    ResetStorageRootCache();
                }
                SetRuntimeState(key, busy: false, progress: 0, error: ex.Message);
                RaiseChanged();
                throw;
            }
            finally
            {
                if (packUpdateStarted)
                {
                    try { await OcrHelper.EndScriptPackUpdateAsync(EngineKind(engine), id).ConfigureAwait(false); } catch { }
                }
                CleanupPending(pending, stagingDirectory);
                if (paddleGateHeld) PaddleRuntimeManager.FileOperationGate.Release();
                if (gateHeld) FileGate.Release();
            }
        }


        /// <summary>
        /// 删除已安装的语系包（用户存储根中的副本，或程序目录中带 SnapFind 下载标记的包）。
        /// 删除前会卸载该语系的缓存引擎并等待推理空闲，避免 Windows 文件占用。
        /// 程序目录中的内置/离线包（无托管标记）属于 bundled，调用会抛出 InvalidOperationException。
        /// </summary>
        public static async Task RemoveAsync(ModelPackEngine engine, string id)
        {
            ManifestPack pack = GetPack(id);
            string key = Key(engine, id);
            SetRuntimeState(key, busy: true, progress: 0, error: string.Empty, activity: ModelPackActivity.Removing);
            RaiseChanged();

            bool gateHeld = false;
            bool paddleGateHeld = false;
            bool packUpdateStarted = false;
            try
            {
                await FileGate.WaitAsync().ConfigureAwait(false);
                gateHeld = true;

                if (engine == ModelPackEngine.Paddle)
                {
                    await PaddleRuntimeManager.FileOperationGate.WaitAsync().ConfigureAwait(false);
                    paddleGateHeld = true;
                }

                await OcrHelper.StartScriptPackUpdateAsync(EngineKind(engine), id).ConfigureAwait(false);
                packUpdateStarted = true;

                string storageRoot = GetStorageRoot(engine);
                string programRoot = GetProgramPackDirectory(engine);
                bool storageIsProgram = PathsEqual(storageRoot, programRoot);
                bool userComplete = IsCompleteAt(engine, pack, storageRoot);
                bool programComplete = IsCompleteAt(engine, pack, programRoot);
                bool bundled = programComplete && !IsManagedPack(programRoot, id);

                // 程序目录内置/离线包不可删除；若用户存储根另有可管理的同名副本，则只删除该副本。
                if (bundled && (storageIsProgram || !userComplete))
                {
                    throw new InvalidOperationException(Localization.IsEnglish
                        ? "This language pack is bundled with the application and cannot be removed."
                        : "该语系包随程序内置，无法删除。");
                }

                string deleteRoot = userComplete
                    ? storageRoot
                    : (programComplete && !bundled ? programRoot : storageRoot);

                List<(ManifestFile File, string FinalPath)> targets = ResolveFilesAt(engine, pack, deleteRoot);

                if (engine == ModelPackEngine.Paddle)
                {
                    string? recDirectory = pack.Paddle?.Directory;
                    if (!string.IsNullOrEmpty(recDirectory))
                    {
                        string path = EnsureWithinRoot(deleteRoot, recDirectory);
                        await Task.Run(() => DeleteDirectoryWithRetry(path), CancellationToken.None).ConfigureAwait(false);
                    }
                }

                foreach (var (file, path) in targets)
                {
                    if (file.Target != "root") continue;
                    await Task.Run(() => DeleteFileWithRetry(path), CancellationToken.None).ConfigureAwait(false);
                }

                // 程序目录中由 SnapFind 下载的包（带托管标记）删除后同步移除标记；内置包没有标记，不会走到这里。
                if (!bundled && PathsEqual(deleteRoot, programRoot))
                {
                    TryDeleteFile(ManagedPackMarkerPath(programRoot, id));
                }

                SetRuntimeState(key, busy: false, progress: 0, error: string.Empty);
                RaiseChanged();
            }
            catch (Exception ex)
            {
                if (ex is IOException || ex is UnauthorizedAccessException)
                {
                    ResetStorageRootCache();
                }
                SetRuntimeState(key, busy: false, progress: 0, error: ex.Message);
                RaiseChanged();
                throw;
            }
            finally
            {
                if (packUpdateStarted)
                {
                    try { await OcrHelper.EndScriptPackUpdateAsync(EngineKind(engine), id).ConfigureAwait(false); } catch { }
                }
                if (paddleGateHeld) PaddleRuntimeManager.FileOperationGate.Release();
                if (gateHeld) FileGate.Release();
            }
        }

        /// <summary>
        /// RemoveAsync 的非抛异常版本：bundled（程序目录内置）或文件被占用/无权限时返回 false。
        /// UI 可配合 ModelPackInfo.Bundled 直接禁用删除按钮。
        /// </summary>
        public static async Task<bool> TryRemoveAsync(ModelPackEngine engine, string id)
        {
            try
            {
                await RemoveAsync(engine, id).ConfigureAwait(false);
                return true;
            }
            catch (InvalidOperationException) when (IsBundled(engine, id))
            {
                return false;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }
        }


        private sealed class PendingFile
        {
            public required ManifestFile File { get; init; }
            public required string FinalPath { get; init; }
            public required string TempPath { get; init; }
            public bool ToStaging { get; init; }
        }

        private static async Task DownloadAndVerifyAsync(
            ManifestFile file,
            string destination,
            CancellationToken cancellationToken,
            Action<long> onBytes)
        {
            Exception? lastError = null;
            foreach (string url in BuildCandidateUrls(file))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, url);
                    using HttpResponseMessage response = await Http
                        .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                        .ConfigureAwait(false);
                    if (response.StatusCode != HttpStatusCode.OK)
                    {
                        throw new InvalidDataException($"HTTP {(int)response.StatusCode}");
                    }

                    long? contentLength = response.Content.Headers.ContentLength;
                    if (contentLength is > 0 && contentLength.Value != file.Bytes)
                    {
                        throw new InvalidDataException($"size header mismatch ({contentLength.Value} != {file.Bytes})");
                    }

                    using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    await using Stream input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                    await using FileStream output = new FileStream(
                        destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                    byte[] buffer = new byte[81920];
                    long total = 0;
                    while (true)
                    {
                        int read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
                        if (read == 0) break;
                        hash.AppendData(buffer, 0, read);
                        await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                        total += read;
                        onBytes(read);
                    }

                    await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                    if (total != file.Bytes)
                    {
                        throw new InvalidDataException($"size mismatch ({total} != {file.Bytes})");
                    }

                    string actual = Convert.ToHexString(hash.GetHashAndReset());
                    if (!actual.Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException("SHA256 mismatch");
                    }
                    return;
                }
                catch (OperationCanceledException)
                {
                    TryDeleteFile(destination);
                    throw;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    TryDeleteFile(destination);
                }
            }

            throw new InvalidOperationException(
                (Localization.IsEnglish ? "Download failed: " : "下载失败：") + file.Name + " · " + lastError?.Message, lastError);
        }

        private static IEnumerable<string> BuildCandidateUrls(ManifestFile file)
        {
            Manifest manifest = GetManifest();
            string? fallback = null;
            if (!string.IsNullOrEmpty(manifest.RepoApiFallback) && !string.IsNullOrEmpty(file.Path))
            {
                string candidate = manifest.RepoApiFallback + file.Path;
                // 安全：备用端点同样只允许 HTTPS + modelscope.cn 主机，避免被篡改的清单把下载指向任意主机。
                if (Uri.TryCreate(candidate, UriKind.Absolute, out Uri? fbUri)
                    && string.Equals(fbUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                    && (string.Equals(fbUri.Host, "modelscope.cn", StringComparison.OrdinalIgnoreCase)
                        || fbUri.Host.EndsWith(".modelscope.cn", StringComparison.OrdinalIgnoreCase)))
                {
                    fallback = candidate;
                }
            }

            // 语系包固定从 ModelScope 官方获取：主地址失败后走 repo API 备用端点。
            // 注意：Config 的 PaddleDownloadSource（official/huawei）只影响 PaddleOCR 运行库的 NuGet 下载，
            // 华为云镜像不包含这些模型文件，因此这里不再读取该设置。
            var candidates = new List<string>(3) { file.Url };
            if (fallback != null) candidates.Add(fallback);

            // 额外兜底：去掉 www 的 ModelScope 域名（证书/跳转异常时仍可命中同一文件）。
            if (file.Url.StartsWith("https://www.modelscope.cn/", StringComparison.OrdinalIgnoreCase))
            {
                candidates.Add("https://modelscope.cn/" + file.Url.Substring("https://www.modelscope.cn/".Length));
            }

            return candidates.Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static void Commit(ModelPackEngine engine, ManifestPack pack, List<PendingFile> pending, string root)
        {
            if (engine == ModelPackEngine.Rapid)
            {
                foreach (PendingFile item in pending)
                {
                    File.Move(item.TempPath, item.FinalPath, overwrite: true);
                }
                return;
            }

            // Paddle：先把 rec 目录内的文件在 staging 目录落好，再替换整个目录；词典放到 inference 根。
            foreach (PendingFile item in pending.Where(item => item.ToStaging))
            {
                string destination = Path.Combine(Path.GetDirectoryName(item.TempPath)!, item.File.Name);
                File.Move(item.TempPath, destination, overwrite: true);
            }

            PendingFile? rootFile = pending.FirstOrDefault(item => !item.ToStaging);
            if (rootFile == null)
            {
                throw new InvalidDataException("Paddle pack manifest has no dictionary file.");
            }
            File.Move(rootFile.TempPath, rootFile.FinalPath, overwrite: true);

            string? directory = pack.Paddle?.Directory;
            if (string.IsNullOrEmpty(directory)) throw new InvalidDataException("Paddle pack manifest has no directory.");

            if (!pending.Any(item => item.ToStaging))
            {
                throw new InvalidDataException("Paddle pack manifest has no model directory files.");
            }
            string staging = Path.GetDirectoryName(pending.First(item => item.ToStaging).TempPath)!;
            string target = EnsureWithinRoot(root, directory);
            DeleteDirectoryWithRetry(target);
            Directory.Move(staging, target);
        }

        private static void CleanupPending(List<PendingFile> pending, string? stagingDirectory)
        {
            foreach (PendingFile item in pending)
            {
                TryDeleteFile(item.TempPath);
            }

            if (stagingDirectory != null)
            {
                try
                {
                    if (Directory.Exists(stagingDirectory)) Directory.Delete(stagingDirectory, true);
                }
                catch
                {
                    // 残留的 staging 目录不影响已安装状态，下次安装会清理失败临时文件。
                }
            }
        }


        private static List<(ManifestFile File, string FinalPath)> ResolveFilesAt(
            ModelPackEngine engine, ManifestPack pack, string root)
        {
            var result = new List<(ManifestFile, string)>();
            if (engine == ModelPackEngine.Rapid)
            {
                if (pack.Rapid == null) throw new InvalidDataException($"Pack '{pack.Id}' has no Rapid files.");
                foreach (ManifestFile file in pack.Rapid.Files)
                {
                    result.Add((file, EnsureWithinRoot(root, file.Name)));
                }
                return result;
            }

            if (pack.Paddle == null || string.IsNullOrEmpty(pack.Paddle.Directory))
            {
                throw new InvalidDataException($"Pack '{pack.Id}' has no Paddle files.");
            }

            string directory = EnsureWithinRoot(root, pack.Paddle.Directory!);
            foreach (ManifestFile file in pack.Paddle.Files)
            {
                string target = file.Target == "dir"
                    ? EnsureWithinRoot(directory, file.Name)
                    : EnsureWithinRoot(root, file.Name);
                result.Add((file, target));
            }
            return result;
        }

        private static string EnsureWithinRoot(string root, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative)) throw new InvalidDataException("Empty model pack path.");
            string full = Path.GetFullPath(Path.Combine(root, relative));
            string rootWithSeparator = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Model pack path escapes the install directory.");
            }
            return full;
        }

        // 程序目录中的“托管标记”：用于区分 SnapFind 下载到程序目录的包（可删除）与安装包自带的离线包（bundled，不可删除）。
        // 旧版本/完整离线版没有标记，因此天然被视为 bundled。
        private const string ManagedMarkerPrefix = ".snapfind-modelpack-";

        private static string ManagedPackMarkerPath(string root, string id)
        {
            return Path.Combine(root, ManagedMarkerPrefix + id + ".managed");
        }

        private static bool IsManagedPack(string root, string id)
        {
            try
            {
                return File.Exists(ManagedPackMarkerPath(root, id));
            }
            catch
            {
                return false;
            }
        }

        private static void WriteManagedPackMarker(string root, string id)
        {
            try
            {
                Directory.CreateDirectory(root);
                string path = ManagedPackMarkerPath(root, id);
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temp, "managed by SnapFind");
                File.Move(temp, path, overwrite: true);
            }
            catch
            {
                // 标记写入失败只影响“可删除性”（会按内置包处理），不影响包本身可用。
            }
        }


        private sealed class PackRuntimeState
        {
            public bool Busy;
            public double Progress;
            public string Error = string.Empty;
            public ModelPackActivity Activity = ModelPackActivity.None;
        }

        private static string Key(ModelPackEngine engine, string id)
        {
            return EngineKind(engine).ToLowerInvariant() + "|" + id;
        }

        private static string EngineKind(ModelPackEngine engine)
        {
            return engine == ModelPackEngine.Rapid ? "RapidOCR" : "PaddleOCR";
        }

        private static PackRuntimeState GetRuntimeState(string key)
        {
            lock (Sync)
            {
                if (!RuntimeStates.TryGetValue(key, out PackRuntimeState? state))
                {
                    state = new PackRuntimeState();
                    RuntimeStates[key] = state;
                }
                // 返回快照，避免 UI 读取时与后台写入竞争。
                return new PackRuntimeState { Busy = state.Busy, Progress = state.Progress, Error = state.Error, Activity = state.Activity };
            }
        }

        private static void SetRuntimeState(string key, bool busy, double progress, string error, ModelPackActivity activity = ModelPackActivity.None)
        {
            lock (Sync)
            {
                if (!RuntimeStates.TryGetValue(key, out PackRuntimeState? state))
                {
                    state = new PackRuntimeState();
                    RuntimeStates[key] = state;
                }
                state.Busy = busy;
                state.Progress = progress;
                state.Error = error;
                state.Activity = busy ? activity : ModelPackActivity.None;
            }
        }

        private static void RaiseChanged()
        {
            try { Changed?.Invoke(); } catch { }
        }


        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // 临时文件清理失败可忽略，残留不会被视为已安装。
            }
        }

        private static void DeleteFileWithRetry(string path)
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    if (!File.Exists(path)) return;
                    File.Delete(path);
                    return;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Thread.Sleep(200);
                }
            }
            if (File.Exists(path)) File.Delete(path);
        }

        private static void DeleteDirectoryWithRetry(string path)
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    if (!Directory.Exists(path)) return;
                    Directory.Delete(path, recursive: true);
                    return;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Thread.Sleep(200);
                }
            }
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }

        private static HttpClient CreateHttpClient()
        {
            var handler = new SocketsHttpHandler
            {
                AutomaticDecompression = DecompressionMethods.None,
                AllowAutoRedirect = true
            };
            var client = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(AppUserAgent.Value);
            return client;
        }


    }
}
