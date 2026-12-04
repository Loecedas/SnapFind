using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using SnapFind.Plugin.Abstractions;

namespace SnapFind
{
    /// <summary>
    /// 插件目录体检：只读检查，不加载插件、不改动任何文件。
    /// 由 `SnapFind.exe --verify-plugin &lt;目录&gt;` 调用，让作者（或 AI）在安装前自查。
    /// </summary>
    public static class PluginVerifier
    {
        private static readonly HashSet<string> KnownPermissions = new(StringComparer.OrdinalIgnoreCase)
        {
            PluginPermissions.Hotkey,
            PluginPermissions.Clipboard,
            PluginPermissions.Config,
            PluginPermissions.Notifications,
            PluginPermissions.Network,
            PluginPermissions.Screenshot,
            PluginPermissions.Capture,
            PluginPermissions.Ocr,
            PluginPermissions.Ui,
            PluginPermissions.Search,
        };

        private static readonly HashSet<string> KnownCapabilities = new(StringComparer.OrdinalIgnoreCase)
        {
            "ITextTransform", "ITextTransformProvider", "IResultAction", "IResultActionProvider",
            "ISearchProvider", "ISearchProviderProvider", "IExportSink", "IExportSinkProvider",
            "IOcrEngineProvider", "IOcrEngineProviderProvider", "IPluginCommand", "IPluginCommandProvider",
            "IOcrPreProcessor", "IOcrPreProcessorProvider",
            "IPluginEventSink", "IUiContribution"
        };

        /// <summary>宿主能力方法 → 调用前必须声明的 manifest 权限。</summary>
        private static readonly Dictionary<string, string[]> HostCommandPermissions = new(StringComparer.Ordinal)
        {
            ["CaptureAsync"] = new[] { PluginPermissions.Capture, PluginPermissions.Screenshot },
            ["CaptureTableAsync"] = new[] { PluginPermissions.Capture, PluginPermissions.Screenshot },
            ["RecognizeBlocksAsync"] = new[] { PluginPermissions.Ocr },
            ["SetClipboardTableAsync"] = new[] { PluginPermissions.Clipboard },
            ["GetStagedTextsAsync"] = new[] { PluginPermissions.Capture, PluginPermissions.Screenshot },
            ["RecognizeAsync"] = new[] { PluginPermissions.Ocr },
            ["ShowResultAsync"] = new[] { PluginPermissions.Ui },
            ["OpenSettingsAsync"] = new[] { PluginPermissions.Ui },
            ["OpenSearchAsync"] = new[] { PluginPermissions.Search },
            ["GetClipboardTextAsync"] = new[] { PluginPermissions.Clipboard },
            ["SetClipboardTextAsync"] = new[] { PluginPermissions.Clipboard },
            ["ShowNotificationAsync"] = new[] { PluginPermissions.Notifications },
        };

        /// <summary>
        /// 静态扫描程序集对 <c>IHostCommands</c> 的引用，找出「代码会调用、但清单没声明」的权限。
        /// 纯元数据读取（PEReader），不加载程序集、不执行插件代码，因此可在导入前调用。
        /// </summary>
        public static List<string> FindUndeclaredPermissions(string entryAssemblyPath, PluginManifest manifest)
        {
            var missing = new List<string>();
            if (!File.Exists(entryAssemblyPath)) return missing;

            HashSet<string> declared = new(
                manifest.Permissions?.Select(p => p.Trim()) ?? Enumerable.Empty<string>(),
                StringComparer.OrdinalIgnoreCase);
            using var stream = File.OpenRead(entryAssemblyPath);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata) return missing;

            MetadataReader reader = pe.GetMetadataReader();

            foreach (MemberReferenceHandle handle in reader.MemberReferences)
            {
                MemberReference member = reader.GetMemberReference(handle);
                if (member.Parent.Kind != HandleKind.TypeReference) continue;

                TypeReference parent = reader.GetTypeReference((TypeReferenceHandle)member.Parent);
                string parentName = reader.GetString(parent.Name);
                if (!string.Equals(parentName, "IHostCommands", StringComparison.Ordinal) &&
                    !string.Equals(parentName, "IHostTableCommands", StringComparison.Ordinal))
                {
                    continue;
                }

                string methodName = reader.GetString(member.Name);
                if (!HostCommandPermissions.TryGetValue(methodName, out string[]? required)) continue;

                foreach (string permission in required)
                {
                    if (!declared.Contains(permission) && !missing.Contains(permission))
                    {
                        missing.Add(permission);
                    }
                }
            }

            return missing;
        }

        /// <summary>按插件目录读清单并扫描 entry，返回「代码在用但清单没声明」的权限。出错时返回空列表。</summary>
        public static List<string> FindUndeclaredPermissions(string pluginRoot)
        {
            try
            {
                string manifestPath = Path.Combine(pluginRoot, "plugin.json");
                if (!File.Exists(manifestPath)) return new List<string>();

                PluginManifest? manifest = JsonSerializer.Deserialize<PluginManifest>(
                    File.ReadAllText(manifestPath),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                if (manifest == null || string.IsNullOrWhiteSpace(manifest.Entry)) return new List<string>();

                string rootFull = Path.GetFullPath(pluginRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string entryFull = Path.GetFullPath(Path.Combine(pluginRoot, manifest.Entry));
                if (!entryFull.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) return new List<string>();

                return FindUndeclaredPermissions(entryFull, manifest);
            }
            catch
            {
                return new List<string>();
            }
        }

        /// <summary>体检一个插件目录。返回 0 表示可以导入，1 表示存在致命问题。</summary>
        public static int Verify(string directory, TextWriter output, string? hostVersion = null)
        {
            int errors = 0;
            int warns = 0;

            void Ok(string message) => output.WriteLine("[ OK ]  " + message);
            void Warn(string message) { warns++; output.WriteLine("[WARN]  " + message); }
            void Fail(string message) { errors++; output.WriteLine("[FAIL]  " + message); }
            void Info(string message) => output.WriteLine("        " + message);

            output.WriteLine("SnapFind 插件体检");
            output.WriteLine("目录: " + directory);

            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                Fail("目录不存在");
                return Finish();
            }

            // plugin.json 可以在目录本身，也可以在唯一的子目录里（便于整个工程目录直接体检）
            string root = directory;
            if (!File.Exists(Path.Combine(root, "plugin.json")))
            {
                string? only = null;
                foreach (string sub in Directory.GetDirectories(root))
                {
                    if (!File.Exists(Path.Combine(sub, "plugin.json"))) continue;
                    if (only != null) { only = null; break; }
                    only = sub;
                }
                if (only != null) root = only;
            }

            string manifestPath = Path.Combine(root, "plugin.json");
            if (!File.Exists(manifestPath))
            {
                Fail("找不到 plugin.json");
                return Finish();
            }
            if (!string.Equals(root, directory, StringComparison.OrdinalIgnoreCase))
            {
                Info("清单实际位于子目录: " + root);
            }
            Ok("找到 plugin.json");

            PluginManifest? manifest = null;
            try
            {
                string json = File.ReadAllText(manifestPath);
                manifest = JsonSerializer.Deserialize<PluginManifest>(json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (JsonException ex)
            {
                Fail("plugin.json 不是合法 JSON: " + ex.Message);
                return Finish();
            }

            if (manifest == null)
            {
                Fail("plugin.json 内容为空");
                return Finish();
            }

            // id
            if (string.IsNullOrWhiteSpace(manifest.Id))
            {
                Fail("缺少 id");
            }
            else if (manifest.Id is "." or ".." || manifest.Id.StartsWith("."))
            {
                Fail("id 不能是 . / .. 或以 . 开头: " + manifest.Id);
            }
            else if (manifest.Id.Length > 100 || !manifest.Id.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-'))
            {
                Fail("id 只允许字母/数字/./_/-，且不超过 100 字符: " + manifest.Id);
            }
            else
            {
                Ok("id = " + manifest.Id);
            }

            if (string.IsNullOrWhiteSpace(manifest.Name)) Fail("缺少 name（设置页展示名）");
            else Ok("name = " + manifest.Name);

            if (string.IsNullOrWhiteSpace(manifest.Version)) Warn("未写 version，宿主按 1.0.0 处理");

            // apiVersion / minAppVersion
            if (manifest.ApiVersion > PluginApi.Current)
            {
                Fail($"apiVersion={manifest.ApiVersion} 高于宿主支持的 {PluginApi.Current}，会被拒绝加载");
            }

            if (!string.IsNullOrWhiteSpace(manifest.MinAppVersion) && !string.IsNullOrWhiteSpace(hostVersion) &&
                TryParseVersion(manifest.MinAppVersion, out var min) && TryParseVersion(hostVersion, out var host) &&
                min > host)
            {
                Fail($"要求宿主 ≥ {manifest.MinAppVersion}，当前 {hostVersion}");
            }

            // entry
            string? entryPath = null;
            if (string.IsNullOrWhiteSpace(manifest.Entry))
            {
                Fail("缺少 entry（程序集相对路径）");
            }
            else
            {
                string combined = Path.GetFullPath(Path.Combine(root, manifest.Entry));
                string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!combined.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                {
                    Fail("entry 指向目录之外，已拒绝: " + manifest.Entry);
                }
                else if (!File.Exists(combined))
                {
                    Fail("entry 指向的程序集不存在: " + manifest.Entry);
                }
                else
                {
                    entryPath = combined;
                    Ok("entry = " + manifest.Entry);

                    // 清单声明了 sha256 时，宿主加载期会强制比对：这里先比一次，
                    // 否则作者会看到"体检通过、导入却被拒绝加载"。
                    if (!string.IsNullOrWhiteSpace(manifest.Sha256))
                    {
                        using var stream = File.OpenRead(combined);
                        string actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
                        if (!string.Equals(actual, manifest.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            Fail("sha256 与实际 dll 不符，宿主会拒绝加载（实际值：" + actual + "）");
                        }
                        else
                        {
                            Ok("sha256 校验通过");
                        }
                    }

                    // 静态比对：代码实际调用的宿主能力 vs 清单声明的权限
                    List<string> missingPermissions = FindUndeclaredPermissions(combined, manifest);
                    if (missingPermissions.Count > 0)
                    {
                        Fail("代码调用了宿主能力但清单没声明权限：" + string.Join(" / ", missingPermissions)
                             + "（运行时会抛 UnauthorizedAccessException）");
                        Info("把缺失项补进 plugin.json 的 permissions 数组");
                    }
                    else
                    {
                        Ok("权限声明与代码实际调用一致");
                    }
                }
            }

            // 权限
            if (manifest.Permissions.Count == 0)            {
                Info("permissions 为空；只在插件调用宿主能力（截图/OCR/剪贴板/热键等）时才需要声明");
            }
            else
            {
                foreach (string permission in manifest.Permissions)
                {
                    if (!KnownPermissions.Contains(permission))
                    {
                        Warn($"未知权限 \"{permission}\"，对应功能会静默失效（可用: {string.Join(" / ", KnownPermissions)}）");
                    }
                }
            }

            if (!manifest.HasHotkey && manifest.Hotkeys.Count == 0)
            {
                // 正常情况，不算问题
            }
            else if (!manifest.Permissions.Any(p => string.Equals(p, PluginPermissions.Hotkey, StringComparison.OrdinalIgnoreCase)))
            {
                Warn("声明了热键但没有 permissions 里的 \"hotkey\"");
            }

            // 程序集与类型
            if (entryPath != null)
            {
                try
                {
                    Assembly assembly = Assembly.LoadFrom(entryPath);
                    var pluginInterface = typeof(IPlugin);

                    if (!string.IsNullOrWhiteSpace(manifest.EntryType))
                    {
                        Type? declared = assembly.GetType(manifest.EntryType, throwOnError: false);
                        if (declared == null)
                        {
                            Fail("entryType 在程序集里找不到: " + manifest.EntryType);
                        }
                        else if (!pluginInterface.IsAssignableFrom(declared))
                        {
                            Fail("entryType 没有实现 IPlugin: " + manifest.EntryType);
                        }
                        else
                        {
                            Ok("entryType = " + manifest.EntryType);
                            ReportOtherCapabilities(declared, Info);
                        }
                    }
                    else
                    {
                        Type? found = null;
                        int count = 0;
                        foreach (Type type in assembly.GetTypes())
                        {
                            if (pluginInterface.IsAssignableFrom(type) && type.IsClass && !type.IsAbstract)
                            {
                                count++;
                                found ??= type;
                            }
                        }

                        if (count == 0) Fail("程序集里没有 IPlugin 实现");
                        else
                        {
                            if (count > 1) Warn($"程序集里有 {count} 个 IPlugin 实现，未写 entryType 时宿主只取第一个: {found!.FullName}");
                            Ok("自动识别入口类型: " + found!.FullName);
                            ReportOtherCapabilities(found!, Info);
                        }
                    }
                }
                catch (Exception ex)
                {
                    // 这里加载不了，宿主里多半也起不来：不能只给提醒就放行，
                    // 否则会出现"体检全绿、导入后加载失败"。
                    Fail("程序集无法在本机加载，导入后会加载失败: " + ex.Message);
                    Info("常见原因：缺少依赖 dll、TFM/位数不一致，或引用了未声明的宿主程序集");
                }
            }

            return Finish();

            int Finish()
            {
                output.WriteLine();
                output.WriteLine(errors == 0
                    ? $"=> 可以导入（{warns} 条提醒）"
                    : $"=> 不能导入：{errors} 个错误，{warns} 条提醒");
                return errors == 0 ? 0 : 1;
            }
        }

        private static void ReportOtherCapabilities(Type type, Action<string> info)
        {
            var names = new List<string>();
            foreach (string name in KnownCapabilities)
            {
                if (type.GetInterfaces().Any(i => i.Name == name)) names.Add(name);
            }
            info(names.Count == 0
                ? "能力接口: 无（插件会加载但没有任何功能入口）"
                : "能力接口: " + string.Join(", ", names));
        }

        private static bool TryParseVersion(string text, out Version version)
        {
            version = new Version(0, 0, 0);
            string core = text.Split('+')[0].Split('-')[0];
            return Version.TryParse(core, out version!);
        }
    }
}
