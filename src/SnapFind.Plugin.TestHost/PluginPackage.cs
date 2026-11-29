using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Threading.Tasks;
using SnapFind.Plugin.Abstractions;

namespace SnapFind.Plugin.Testing
{
    /// <summary>
    /// 把**打包后的插件目录**（`dist/`，不是源码工程）加载起来跑。
    ///
    /// 为什么必须验 dist：SKILL.md 第 7 步要求 `--verify-plugin dist`，因为
    /// "the entry DLL only exists there"。同样的道理适用于行为测试 —— 测工程目录
    /// 等于没测 `plugin.json` 的 entry/entryType 是否和产物对得上，而那正是
    /// "插件导入后不出现"最常见的原因。
    ///
    /// 用法：
    /// <code>
    /// using var pkg = PluginPackage.Load(@"D:\plugins\glossary\dist");
    /// await pkg.InitializeAndActivateAsync();
    /// Assert.Equal("glossary", pkg.Manifest.Id);
    /// </code>
    /// </summary>
    public sealed class PluginPackage : IDisposable
    {
        private readonly PluginLoadContext _context;
        private bool _disposed;

        private PluginPackage(PluginLoadContext context, PluginManifest manifest, IPlugin plugin, TestHostServices host, string directory)
        {
            _context = context;
            Manifest = manifest;
            Plugin = plugin;
            Host = host;
            Directory = directory;
        }

        public PluginManifest Manifest { get; }

        public IPlugin Plugin { get; }

        public TestHostServices Host { get; }

        public string Directory { get; }

        /// <summary>插件声明的权限（Host 里的权限集合由它初始化，未声明的调用会抛 UnauthorizedAccessException）。</summary>
        public static PluginPackage Load(string pluginDirectory, string language = "zh-CN")
        {
            string dir = ResolveDirectory(pluginDirectory);
            string manifestPath = Path.Combine(dir, "plugin.json");
            if (!File.Exists(manifestPath))
                throw new FileNotFoundException($"找不到 plugin.json：{manifestPath}（测打包产物，不是工程目录）", manifestPath);

            var manifest = JsonSerializer.Deserialize<PluginManifest>(
                File.ReadAllText(manifestPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidOperationException($"plugin.json 解析失败：{manifestPath}");

            string entryPath = Path.Combine(dir, manifest.Entry ?? "");
            if (string.IsNullOrWhiteSpace(manifest.Entry) || !File.Exists(entryPath))
                throw new FileNotFoundException(
                    $"plugin.json 的 entry \"{manifest.Entry}\" 在 {dir} 里不存在。entry 必须等于产出程序集的文件名。",
                    entryPath);

            var context = new PluginLoadContext(entryPath);
            Assembly assembly = context.LoadAssemblyFromMemory(entryPath);

            Type type = ResolveEntryType(assembly, manifest);
            var plugin = (IPlugin)Activator.CreateInstance(type)!;

            var host = new TestHostServices(
                rootDirectory: Path.Combine(Path.GetTempPath(), "snapfind-pth", manifest.Id + "-" + Guid.NewGuid().ToString("N")),
                permissions: manifest.Permissions,
                language: language);

            return new PluginPackage(context, manifest, plugin, host, dir);
        }

        /// <summary>执行宿主启动时会做的两件事：InitializeAsync（池线程）+ ActivateAsync。</summary>
        public async Task InitializeAndActivateAsync()
        {
            await Plugin.InitializeAsync(Host).ConfigureAwait(false);
            await Plugin.ActivateAsync().ConfigureAwait(false);
        }

        /// <summary>执行宿主停用/卸载时会做的三件事，然后断言"热键都放掉了"。</summary>
        public async Task DeactivateAndDisposeAsync()
        {
            await Plugin.DeactivateAsync().ConfigureAwait(false);
            Plugin.Dispose();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { Plugin.Dispose(); } catch { }
            try { _context.Unload(); } catch { }
            try
            {
                if (System.IO.Directory.Exists(Host.Root))
                    System.IO.Directory.Delete(Host.Root, recursive: true);
            }
            catch { }
        }

        private static string ResolveDirectory(string path)
        {
            if (File.Exists(Path.Combine(path, "plugin.json"))) return path;
            // 和 PluginVerifier 一致：允许把整个工程目录传进来，清单在唯一子目录里。
            string[] candidates = System.IO.Directory.GetFiles(path, "plugin.json", SearchOption.AllDirectories);
            if (candidates.Length == 1) return Path.GetDirectoryName(candidates[0])!;
            throw new DirectoryNotFoundException($"{path} 下没有唯一的 plugin.json（找到 {candidates.Length} 个）");
        }

        private static Type ResolveEntryType(Assembly assembly, PluginManifest manifest)
        {
            if (!string.IsNullOrWhiteSpace(manifest.EntryType))
            {
                Type? declared = assembly.GetType(manifest.EntryType!, throwOnError: false);
                if (declared == null)
                    throw new InvalidOperationException(
                        $"entryType \"{manifest.EntryType}\" 在 {assembly.GetName().Name} 里不存在（必须是完整类型名 Namespace.Class）。");
                return declared;
            }

            Type[] implementations = assembly.GetTypes()
                .Where(t => typeof(IPlugin).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface)
                .ToArray();

            return implementations.Length switch
            {
                1 => implementations[0],
                0 => throw new InvalidOperationException("程序集里没有 IPlugin 实现。"),
                _ => throw new InvalidOperationException(
                    $"程序集里有 {implementations.Length} 个 IPlugin 实现，但没有写 entryType，宿主无从选择。")
            };
        }
    }

    /// <summary>
    /// 与宿主 PluginLoadContext 同构的可回收加载上下文：
    /// 契约与宿主程序集共享（返回 null），程序集从内存流加载（不长期占用 dll 文件句柄）。
    /// </summary>
    internal sealed class PluginLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;

        public PluginLoadContext(string pluginMainPath) : base(isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(pluginMainPath);
        }

        public Assembly LoadAssemblyFromMemory(string assemblyPath)
        {
            byte[] bytes = File.ReadAllBytes(assemblyPath);
            using var stream = new MemoryStream(bytes);
            string pdbPath = Path.ChangeExtension(assemblyPath, ".pdb");
            if (File.Exists(pdbPath))
            {
                using var pdb = new MemoryStream(File.ReadAllBytes(pdbPath));
                return LoadFromStream(stream, pdb);
            }
            return LoadFromStream(stream);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            // 契约与宿主自身由默认上下文提供，插件上下文里绝不重复加载。
            if (assemblyName.Name == "SnapFind.Plugin.Abstractions" || assemblyName.Name == "SnapFind")
                return null;

            string? path = _resolver.ResolveAssemblyToPath(assemblyName);
            return path != null && File.Exists(path) ? LoadFromStream(new MemoryStream(File.ReadAllBytes(path))) : null;
        }
    }
}
