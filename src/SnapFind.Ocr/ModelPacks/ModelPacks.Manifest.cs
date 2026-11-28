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
        private sealed class Manifest
        {
            public int SchemaVersion { get; set; }
            public string Revision { get; set; } = string.Empty;
            public string Source { get; set; } = string.Empty;
            public string PrimaryBase { get; set; } = string.Empty;
            public string RepoApiFallback { get; set; } = string.Empty;
            public string HashNote { get; set; } = string.Empty;
            public ManifestBundledMain? BundledMain { get; set; }
            public List<ManifestPack> Packs { get; set; } = new List<ManifestPack>();
        }

        private sealed class ManifestPack
        {
            public string Id { get; set; } = string.Empty;
            public string NameZh { get; set; } = string.Empty;
            public string NameEn { get; set; } = string.Empty;
            public string CoverageZh { get; set; } = string.Empty;
            public string CoverageEn { get; set; } = string.Empty;
            // 分发方式：ondemand=按需下载（默认），bundled=随安装包内置。主链路模型不进 packs，见 Manifest.BundledMain。
            public string Distribution { get; set; } = "ondemand";
            public ManifestEngine? Rapid { get; set; }
            public ManifestEngine? Paddle { get; set; }
        }

        private sealed class ManifestEngine
        {
            public string? Directory { get; set; }
            public List<ManifestFile> Files { get; set; } = new List<ManifestFile>();
        }

        private sealed class ManifestFile
        {
            public string Url { get; set; } = string.Empty;
            public string Path { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string Sha256 { get; set; } = string.Empty;
            public long Bytes { get; set; }
            public string Target { get; set; } = "root";
        }

        /// <summary>随安装包内置的主链路模型清单（不经过语系包下载器），仅作分层记录与启动期校验。</summary>
        private sealed class ManifestBundledMain
        {
            public string Engine { get; set; } = string.Empty;
            public string Note { get; set; } = string.Empty;
            public List<ManifestBundledFile> Files { get; set; } = new List<ManifestBundledFile>();
        }

        private sealed class ManifestBundledFile
        {
            public string Name { get; set; } = string.Empty;
            public long Bytes { get; set; }
            public string Role { get; set; } = string.Empty;
        }

        private static Manifest GetManifest()
        {
            Manifest? cached = _manifest;
            if (cached != null) return cached;

            lock (Sync)
            {
                if (_manifest != null) return _manifest;
                Manifest manifest = LoadManifest();
                ValidateManifest(manifest);
                _manifest = manifest;
                return manifest;
            }
        }

        private static ManifestPack GetPack(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Model pack id is empty.", nameof(id));
            Manifest manifest = GetManifest();
            foreach (ManifestPack pack in manifest.Packs)
            {
                if (string.Equals(pack.Id, id, StringComparison.OrdinalIgnoreCase)) return pack;
            }
            throw new KeyNotFoundException("Unknown model pack: " + id);
        }

        private static Manifest LoadManifest()
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            };

            // 1) 首选嵌入资源（打包后只有 SnapFind.exe，清单必须嵌进程序集）。
            using (Stream? embedded = typeof(ModelPacks).Assembly.GetManifestResourceStream(ManifestResourceName))
            {
                if (embedded != null)
                {
                    using var reader = new StreamReader(embedded);
                    return JsonSerializer.Deserialize<Manifest>(reader.ReadToEnd(), options)
                        ?? throw new InvalidDataException("Model pack manifest is empty.");
                }
            }

            // 2) 兼容开发态：Resources 目录 / 程序目录 / 源码树相对路径。
            foreach (string candidate in EnumerateManifestFiles())
            {
                try
                {
                    if (!File.Exists(candidate)) continue;
                    return JsonSerializer.Deserialize<Manifest>(File.ReadAllText(candidate), options)
                        ?? throw new InvalidDataException("Model pack manifest is empty.");
                }
                catch (JsonException)
                {
                    throw;
                }
                catch
                {
                    // 继续尝试下一个候选路径。
                }
            }

            throw new FileNotFoundException(
                Localization.IsEnglish
                    ? "Model pack manifest (Resources/modelpacks.json) was not embedded in the application."
                    : "未找到语系包清单 Resources/modelpacks.json（应作为嵌入资源打包）。");
        }

        private static IEnumerable<string> EnumerateManifestFiles()
        {
            yield return Path.Combine(AppContext.BaseDirectory, "Resources", "modelpacks.json");
            yield return Path.Combine(AppContext.BaseDirectory, "modelpacks.json");

            DirectoryInfo? directory;
            try { directory = new DirectoryInfo(AppContext.BaseDirectory); }
            catch { yield break; }

            for (int depth = 0; depth < 8 && directory != null; depth++)
            {
                yield return Path.Combine(directory.FullName, "src", "Resources", "modelpacks.json");
                yield return Path.Combine(directory.FullName, "Resources", "modelpacks.json");
                directory = directory.Parent;
            }
        }

        private static void ValidateManifest(Manifest manifest)
        {
            if (manifest.Packs == null || manifest.Packs.Count == 0)
            {
                throw new InvalidDataException("Model pack manifest contains no packs.");
            }
            manifest.Packs = manifest.Packs
                .Where(pack => pack != null && !string.IsNullOrWhiteSpace(pack.Id))
                .ToList();

            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ManifestPack pack in manifest.Packs)
            {
                if (string.IsNullOrWhiteSpace(pack.Id) || !ids.Add(pack.Id))
                {
                    throw new InvalidDataException("Model pack manifest has an empty or duplicate pack id.");
                }
                if (pack.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                    || pack.Id.Contains("..", StringComparison.Ordinal))
                {
                    throw new InvalidDataException("Model pack manifest has an unsafe pack id.");
                }
                if (pack.Distribution != "ondemand" && pack.Distribution != "bundled")
                {
                    throw new InvalidDataException($"Pack '{pack.Id}' has an invalid distribution.");
                }
                ValidateEngine(pack, pack.Rapid, ModelPackEngine.Rapid);
                ValidateEngine(pack, pack.Paddle, ModelPackEngine.Paddle);
            }

            if (manifest.BundledMain != null && manifest.BundledMain.Files != null)
            {
                foreach (ManifestBundledFile file in manifest.BundledMain.Files)
                {
                    if (string.IsNullOrWhiteSpace(file.Name)
                        || Path.GetFileName(file.Name) != file.Name
                        || file.Name.Contains("..", StringComparison.Ordinal))
                    {
                        throw new InvalidDataException("Bundled main model has an unsafe file name.");
                    }
                    if (file.Bytes <= 0)
                    {
                        throw new InvalidDataException("Bundled main model has an invalid file size.");
                    }
                }
            }
        }

        private static void ValidateEngine(ManifestPack pack, ManifestEngine? engine, ModelPackEngine engineKind)
        {
            if (engine == null || engine.Files == null || engine.Files.Count == 0)
            {
                throw new InvalidDataException($"Pack '{pack.Id}' has no {engineKind} files.");
            }

            if (engineKind == ModelPackEngine.Paddle)
            {
                if (string.IsNullOrWhiteSpace(engine.Directory)
                    || Path.GetFileName(engine.Directory) != engine.Directory
                    || engine.Directory.Contains("..", StringComparison.Ordinal))
                {
                    throw new InvalidDataException($"Pack '{pack.Id}' has an unsafe Paddle directory name.");
                }
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ManifestFile file in engine.Files)
            {
                if (!Uri.TryCreate(file.Url, UriKind.Absolute, out Uri? uri)
                    || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                    || !(string.Equals(uri.Host, "modelscope.cn", StringComparison.OrdinalIgnoreCase)
                        || uri.Host.EndsWith(".modelscope.cn", StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidDataException($"Pack '{pack.Id}' has an invalid download URL.");
                }
                if (string.IsNullOrWhiteSpace(file.Name)
                    || Path.GetFileName(file.Name) != file.Name
                    || file.Name.Contains("..", StringComparison.Ordinal))
                {
                    throw new InvalidDataException($"Pack '{pack.Id}' has an unsafe file name.");
                }
                if (string.IsNullOrWhiteSpace(file.Path)
                    || file.Path.StartsWith("/", StringComparison.Ordinal)
                    || file.Path.StartsWith("\\", StringComparison.Ordinal)
                    || file.Path.Contains("..", StringComparison.Ordinal))
                {
                    throw new InvalidDataException($"Pack '{pack.Id}' has an unsafe relative path.");
                }
                if (!names.Add(file.Name))
                {
                    throw new InvalidDataException($"Pack '{pack.Id}' has duplicate file names.");
                }
                if (file.Sha256.Length != 64 || !file.Sha256.All(Uri.IsHexDigit))
                {
                    throw new InvalidDataException($"Pack '{pack.Id}' has an invalid SHA256.");
                }
                if (file.Bytes <= 0)
                {
                    throw new InvalidDataException($"Pack '{pack.Id}' has an invalid file size.");
                }
                if (engineKind == ModelPackEngine.Rapid && file.Target != "root")
                {
                    throw new InvalidDataException($"Rapid pack '{pack.Id}' must install files at the model root.");
                }
                if (engineKind == ModelPackEngine.Paddle && file.Target != "root" && file.Target != "dir")
                {
                    throw new InvalidDataException($"Paddle pack '{pack.Id}' has an invalid target.");
                }
            }
        }
    }
}
