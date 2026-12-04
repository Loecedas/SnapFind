using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using SnapFind.Plugin.Abstractions;

namespace SnapFind
{
    public sealed class PluginLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;

        public PluginLoadContext(string pluginMainPath) : base(isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(pluginMainPath);
        }

        public Assembly LoadAssemblyFromMemory(string assemblyPath)
        {
            byte[] assemblyBytes = File.ReadAllBytes(assemblyPath);
            using var assemblyStream = new MemoryStream(assemblyBytes);

            string pdbPath = Path.ChangeExtension(assemblyPath, ".pdb");
            if (File.Exists(pdbPath))
            {
                byte[] pdbBytes = File.ReadAllBytes(pdbPath);
                using var pdbStream = new MemoryStream(pdbBytes);
                return LoadFromStream(assemblyStream, pdbStream);
            }

            return LoadFromStream(assemblyStream);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            // Do not reload Abstractions, host assemblies, or shared OnnxRuntime; share them
            if (assemblyName.Name == "SnapFind.Plugin.Abstractions" ||
                assemblyName.Name == "SnapFind" ||
                assemblyName.Name == "Microsoft.ML.OnnxRuntime")
            {
                return null;
            }

            string? assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
            if (assemblyPath != null && File.Exists(assemblyPath))
            {
                return LoadAssemblyFromMemory(assemblyPath);
            }

            return null;
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            string? libraryPath = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            if (libraryPath != null)
            {
                return LoadUnmanagedDllFromPath(libraryPath);
            }

            if (unmanagedDllName.Equals("onnxruntime", StringComparison.OrdinalIgnoreCase))
            {
                string hostRapidOrt = Path.Combine(AppContext.BaseDirectory, "libs", "rapid", "onnxruntime.dll");
                if (File.Exists(hostRapidOrt))
                {
                    return LoadUnmanagedDllFromPath(hostRapidOrt);
                }
            }

            return IntPtr.Zero;
        }
    }

    public sealed class LoadedPluginInstance : IDisposable
    {
        public PluginManifest Manifest { get; }
        public IPlugin Plugin { get; }
        public PluginLoadContext Context { get; }
        public string PluginDirectory { get; }

        /// <summary>插件专用的宿主服务（卸载时先释放它，以注销插件热键）。</summary>
        public HostServices? Host { get; set; }

        public LoadedPluginInstance(PluginManifest manifest, IPlugin plugin, PluginLoadContext context, string pluginDirectory)
        {
            Manifest = manifest;
            Plugin = plugin;
            Context = context;
            PluginDirectory = pluginDirectory;
        }

        public void Dispose()
        {
            // 先释放宿主服务（注销热键），再 Dispose 插件，最后卸载 ALC。
            try { Host?.Dispose(); } catch { }

            try
            {
                Plugin.Dispose();
            }
            catch { }

            try
            {
                Context.Unload();
            }
            catch { }
        }
    }

    public static class PluginLoader
    {
        public static string LastLoadFailure { get; private set; } = "";

        private static void FailLoad(string pluginDirectory, string reason)
        {
            string name = Path.GetFileName(Path.GetFullPath(pluginDirectory));
            LastLoadFailure = $"[{name}] {reason}";
            try { DiagLog.Warn("Plugin", "Load failed " + LastLoadFailure); } catch { }
        }

        public static LoadedPluginInstance? LoadPlugin(string pluginDirectory)
        {
            try
            {
                string manifestPath = Path.Combine(pluginDirectory, "plugin.json");
                if (!File.Exists(manifestPath))
                {
                    FailLoad(pluginDirectory, "plugin.json missing");
                    return null;
                }

                string manifestJson = File.ReadAllText(manifestPath);
                var manifest = JsonSerializer.Deserialize<PluginManifest>(manifestJson, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (manifest == null || string.IsNullOrWhiteSpace(manifest.Entry))
                {
                    FailLoad(pluginDirectory, "plugin.json invalid or entry missing");
                    return null;
                }

                if (!PluginPathSafety.IsValidPluginId(manifest.Id))
                {
                    FailLoad(pluginDirectory, $"invalid plugin id '{manifest.Id}'");
                    return null;
                }

                if (manifest.ApiVersion < 1 || manifest.ApiVersion > PluginApi.Current)
                {
                    FailLoad(pluginDirectory, $"API version {manifest.ApiVersion} > current {PluginApi.Current}");
                    return null;
                }

                if (!IsHostVersionSatisfied(manifest.MinAppVersion, out string versionError))
                {
                    FailLoad(pluginDirectory, versionError);
                    return null;
                }

                if (!PluginPathSafety.TryResolveInside(pluginDirectory, manifest.Entry, out string entryDllPath, out string pathError))
                {
                    FailLoad(pluginDirectory, pathError);
                    return null;
                }

                if (!string.Equals(Path.GetExtension(entryDllPath), ".dll", StringComparison.OrdinalIgnoreCase))
                {
                    FailLoad(pluginDirectory, "entry must be a .dll");
                    return null;
                }

                if (!File.Exists(entryDllPath))
                {
                    FailLoad(pluginDirectory, $"entry dll missing: {Path.GetFileName(entryDllPath)}");
                    return null;
                }

                // 完整性：清单声明了 entry 的 SHA256 时必须匹配，否则拒绝加载（防止被替换/篡改的插件）。
                if (!string.IsNullOrWhiteSpace(manifest.Sha256))
                {
                    string actualHash = ComputeFileSha256(entryDllPath);
                    if (!string.Equals(actualHash, manifest.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        FailLoad(pluginDirectory, "entry dll SHA256 mismatch (manifest declares a different hash)");
                        return null;
                    }
                }

                var alc = new PluginLoadContext(entryDllPath);
                var assembly = alc.LoadAssemblyFromMemory(entryDllPath);

                Type? pluginType = null;
                if (!string.IsNullOrWhiteSpace(manifest.EntryType))
                {
                    pluginType = assembly.GetType(manifest.EntryType);
                }

                if (pluginType == null)
                {
                    pluginType = FindPluginType(assembly);
                }

                if (pluginType == null)
                {
                    FailLoad(pluginDirectory, "no IPlugin implementation found");
                    alc.Unload();
                    return null;
                }

                var pluginObj = Activator.CreateInstance(pluginType) as IPlugin;
                if (pluginObj == null)
                {
                    FailLoad(pluginDirectory, "IPlugin instantiation failed");
                    alc.Unload();
                    return null;
                }

                return new LoadedPluginInstance(manifest, pluginObj, alc, pluginDirectory);
            }
            catch (Exception ex)
            {
                FailLoad(pluginDirectory, $"{ex.GetType().Name}: {ex.Message}");
                return null;
            }
        }

        private static string ComputeFileSha256(string path)
        {
            using var stream = File.OpenRead(path);
            byte[] hash = System.Security.Cryptography.SHA256.HashData(stream);
            return Convert.ToHexString(hash);
        }

        private static Type? FindPluginType(Assembly assembly)
        {
            Type?[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                // 插件缺依赖时 GetTypes 会抛；可用的类型仍可能存在于 ex.Types 里。
                types = ex.Types;
            }

            foreach (Type? type in types)
            {
                if (type == null) continue;
                try
                {
                    if (typeof(IPlugin).IsAssignableFrom(type) && !type.IsInterface && !type.IsAbstract)
                    {
                        return type;
                    }
                }
                catch
                {
                    // 某个类型加载失败不影响继续找其它类型。
                }
            }

            return null;
        }

        private static bool IsHostVersionSatisfied(string? minAppVersion, out string error)
        {
            error = "";
            if (string.IsNullOrWhiteSpace(minAppVersion)) return true;

            if (!TryParseVersion(minAppVersion, out Version minimum))
            {
                error = $"invalid min app version '{minAppVersion}'";
                return false;
            }

            if (!TryParseVersion(HostServices.HostVersion, out Version host))
            {
                // 宿主版本不可解析时不要误伤插件：放行并留给诊断日志。
                return true;
            }

            if (host < minimum)
            {
                error = $"requires SnapFind {minimum} or newer (host {host})";
                return false;
            }

            return true;
        }

        internal static bool TryParseVersion(string? text, out Version version)
        {
            version = new Version(0, 0, 0);
            if (string.IsNullOrWhiteSpace(text)) return false;

            string cleaned = text!.Trim().TrimStart('v', 'V');
            int cut = cleaned.IndexOfAny(new[] { '-', '+' });
            if (cut > 0) cleaned = cleaned.Substring(0, cut);

            if (!Version.TryParse(cleaned, out Version? parsed) || parsed == null) return false;

            // 归一化为 3 段（2.9 == 2.9.0），避免 “2.9” 被当成低于 “2.9.0”。
            version = new Version(
                parsed.Major,
                Math.Max(parsed.Minor, 0),
                Math.Max(parsed.Build, 0),
                Math.Max(parsed.Revision, 0));
            return true;
        }
    }
}
