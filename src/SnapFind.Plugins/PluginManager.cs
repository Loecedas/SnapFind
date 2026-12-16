using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SnapFind.Plugin.Abstractions;
using MessageBox = System.Windows.MessageBox;

namespace SnapFind
{
    public class PluginInfo
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Version { get; set; } = "1.0.0";
        public string Description { get; set; } = "";
        public string? Icon { get; set; }
        public string Author { get; set; } = "SnapFind";
        public bool IsActive { get; set; } = true;
        public string TypeName { get; set; } = "Built-in Extension";
        public string Location { get; set; } = "";
        public bool HasHotkey { get; set; } = false;
        public string HotkeyModifiers { get; set; } = "";
        public string HotkeyKey { get; set; } = "";
        public string DefaultHotkey { get; set; } = "";
        public List<PluginHotkeyInfo> Hotkeys { get; set; } = new List<PluginHotkeyInfo>();
        public int ApiVersion { get; set; } = 1;
        public List<string> Permissions { get; set; } = new List<string>();
        public List<string> Capabilities { get; set; } = new List<string>();
        public List<string> Features { get; set; } = new List<string>();

        /// <summary>插件声明热键由自己的设置弹窗管理：卡片只显示摘要，不平铺热键行。</summary>
        public bool HotkeysInSettings { get; set; }
    }

    public class PluginHotkeyInfo
    {
        public string Id { get; set; } = "";
        public string Gesture { get; set; } = "";
        public string Description { get; set; } = "";
        public bool IsRegistered { get; set; }
        public bool CanRebind { get; set; } = true;
    }

    public static partial class PluginManager
    {
        private static readonly Dictionary<string, LoadedPluginInstance> _loadedPlugins = new(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> _loadFailures = new List<string>();
        private static readonly object _failuresLock = new object();
        private static readonly List<string> _extensionFaults = new List<string>();
        private static readonly object _extensionFaultsLock = new object();

        private const int MaxTextTransforms = 16;
        private const int MaxPluginCommands = 24;

        // 单个文本变换超时 / 整条管线预算：插件再慢也不能拖住 OCR 结果的交付。
        private static readonly TimeSpan TextTransformTimeout = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan TextTransformBudget = TimeSpan.FromSeconds(6);

        public static IReadOnlyList<string> LoadFailures { get { lock (_failuresLock) return new List<string>(_loadFailures); } }

        /// <summary>插件扩展点（文本变换/命令）的运行时故障，供设置页诊断使用。</summary>
        public static IReadOnlyList<string> ExtensionFaults { get { lock (_extensionFaultsLock) return new List<string>(_extensionFaults); } }

        private static void RecordExtensionFault(string pluginId, string message)
        {
            string entry = $"[{pluginId}] {message}";
            lock (_extensionFaultsLock)
            {
                if (!_extensionFaults.Contains(entry))
                {
                    _extensionFaults.Add(entry);
                    if (_extensionFaults.Count > 50) _extensionFaults.RemoveAt(0);
                }
            }
            try { DiagLog.Warn("Plugin", "extension fault " + entry); } catch { }
        }

        private static void RecordLoadFailure(string dir, string reason)
        {
            string name = Path.GetFileName(Path.GetFullPath(dir));
            string summary = $"[{name}] {reason}";
            lock (_failuresLock) { if (!_loadFailures.Contains(summary)) _loadFailures.Add(summary); }
            try { DiagLog.Warn("Plugin", "Load failed " + summary); } catch { }
        }

        public static IReadOnlyDictionary<string, LoadedPluginInstance> LoadedPlugins => _loadedPlugins;


        public static LoadedPluginInstance? LoadAndRegisterPlugin(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                return null;
            }

            try
            {
                var instance = PluginLoader.LoadPlugin(dir);
                if (instance == null)
                {
                    RecordLoadFailure(dir, PluginLoader.LastLoadFailure);
                    return null;
                }

                string id = instance.Manifest.Id;
                UnloadPluginByIdOrDirectory(id);

                var host = new HostServices(id, dir, instance.Manifest.Permissions);
                instance.Host = host;

                try
                {
                    var initResult = PluginInvoker.RunAsync(() => instance.Plugin.InitializeAsync(host), PluginLifecycleTimeout).GetAwaiter().GetResult();
                    if (!initResult.Ok)
                    {
                        throw new InvalidOperationException("initialize failed: " + initResult.Error);
                    }

                    if (IsPluginActive(id))
                    {
                        var activateResult = PluginInvoker.RunAsync(() => instance.Plugin.ActivateAsync(), PluginLifecycleTimeout).GetAwaiter().GetResult();
                        if (!activateResult.Ok)
                        {
                            throw new InvalidOperationException("activate failed: " + activateResult.Error);
                        }
                    }
                }
                catch
                {
                    // 初始化/激活失败不得留下“半初始化但已注册”的实例：
                    // 否则它会被当成 active，出现在 OCR 面板/托盘命令/文本管线里。
                    instance.Dispose();
                    throw;
                }

                _loadedPlugins[id] = instance;
                EnsureOcrRoutingInstalled();
                return instance;
            }
            catch (Exception ex)
            {
                RecordLoadFailure(dir, $"{ex.GetType().Name}: {ex.Message}");
                return null;
            }
        }

        /// <summary>插件生命周期调用的超时；超时即视为失败，避免永久挂起（配合 PluginInvoker 在后台线程执行，规避 sync-over-async 死锁）。</summary>
        private static readonly TimeSpan PluginLifecycleTimeout = TimeSpan.FromSeconds(10);

        public static void InitializeAll()
        {
            EnsureOcrRoutingInstalled();

            string pluginsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins");
            if (!Directory.Exists(pluginsDir)) return;

            ApplyPendingPluginUpdates(pluginsDir);

            foreach (var dir in Directory.GetDirectories(pluginsDir))
            {
                if (Path.GetFileName(dir).StartsWith(".", StringComparison.Ordinal)) continue;
                LoadAndRegisterPlugin(dir);
            }
        }

        /// <summary>在加载任何插件 DLL 之前，把上次覆盖导入暂存在 .pending 的新版本原子替换到正式目录。</summary>
        public static void ApplyPendingPluginUpdates(string pluginsDir)
        {
            string pendingRoot = Path.Combine(pluginsDir, ".pending");
            if (!Directory.Exists(pendingRoot)) return;

            foreach (string stagedDir in Directory.GetDirectories(pendingRoot))
            {
                string folderName = Path.GetFileName(stagedDir);
                if (string.IsNullOrWhiteSpace(folderName)) continue;
                string targetDir = Path.Combine(pluginsDir, folderName);

                try
                {
                    if (Directory.Exists(targetDir)) SafeDeleteDirectory(targetDir);
                    MoveOrCopyDirectory(stagedDir, targetDir);
                }
                catch (Exception ex)
                {
                    DiagLog.Warn("Plugins", $"应用待更新插件失败：{folderName} - {ex.Message}");
                }
            }

            try
            {
                if (Directory.GetDirectories(pendingRoot).Length == 0 && Directory.GetFiles(pendingRoot).Length == 0)
                {
                    Directory.Delete(pendingRoot, recursive: true);
                }
            }
            catch { }
        }

        /// <summary>判断目标插件目录当前是否已在进程中加载运行。</summary>
        public static bool IsPluginDirectoryLoaded(string targetDir)
        {
            if (string.IsNullOrWhiteSpace(targetDir)) return false;
            string full = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            foreach (var pair in _loadedPlugins)
            {
                string loadedDir = pair.Value.PluginDirectory;
                if (string.IsNullOrEmpty(loadedDir)) continue;
                string loadedFull = Path.GetFullPath(loadedDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.Equals(loadedFull, full, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>把覆盖更新的插件目录暂存到 plugins\.pending\&lt;folderName&gt;，等待下次启动替换。</summary>
        public static void StagePendingPluginUpdate(string sourceDir, string pluginsDir, string targetFolderName)
        {
            string pendingDir = Path.Combine(pluginsDir, ".pending", targetFolderName);
            if (Directory.Exists(pendingDir)) SafeDeleteDirectory(pendingDir);
            Directory.CreateDirectory(pendingDir);
            MoveOrCopyDirectory(sourceDir, pendingDir);
        }

        /// <summary>
        /// 重新扫描 plugins 目录：加载新出现的插件目录，卸载磁盘上已被删除的插件。
        /// 设置页「刷新」用这个——旧实现只是重画内存里的列表，手动放进目录的插件必须重启才生效。
        /// </summary>
        /// <returns>本次新加载的插件数量。</returns>
        public static int RescanPluginsDirectory()
        {
            int added = 0;
            string pluginsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins");

            try
            {
                if (!Directory.Exists(pluginsDir)) Directory.CreateDirectory(pluginsDir);
            }
            catch
            {
                return 0;
            }

            // 1) 卸载目录已消失的插件；只判断目录不存在，避免误卸安装目录外的内置插件
            var vanished = new List<string>();
            foreach (var pair in _loadedPlugins)
            {
                string dir = pair.Value.PluginDirectory;
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) vanished.Add(pair.Key);
            }
            foreach (var id in vanished) UnloadPluginByIdOrDirectory(id);

            // 2) 加载尚未加载的目录
            string[] dirs;
            try { dirs = Directory.GetDirectories(pluginsDir); }
            catch { return added; }

            foreach (var dir in dirs)
            {
                if (Path.GetFileName(dir).StartsWith(".", StringComparison.Ordinal)) continue;
                string full = Path.GetFullPath(dir);
                bool known = false;
                foreach (var pair in _loadedPlugins)
                {
                    string loadedDir = pair.Value.PluginDirectory;
                    if (!string.IsNullOrEmpty(loadedDir) &&
                        string.Equals(Path.GetFullPath(loadedDir), full, StringComparison.OrdinalIgnoreCase))
                    {
                        known = true;
                        break;
                    }
                }

                if (known) continue;
                if (LoadAndRegisterPlugin(full) != null) added++;
            }

            return added;
        }

        public static FrameworkElement? CreateOcrPanel(string pluginId, System.Windows.Controls.TextBox resultTextBox)
        {
            try
            {
                if (_loadedPlugins.TryGetValue(pluginId, out var instance) && IsPluginActive(pluginId))
                {
                    if (instance.Plugin is IUiContribution ui)
                    {
                        return ui.CreateOcrPanel(resultTextBox);
                    }
                }
            }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, "CreateOcrPanel failed: " + ex.Message);
            }
            return null;
        }

        /// <summary>
        /// 取第一个可用的内嵌 OCR 面板（任何插件的 IUiContribution.CreateOcrPanel 都能接线，
        /// 不再写死某个插件 id）。优先 preferredPluginId，其余按加载顺序尝试。
        /// </summary>
        public static FrameworkElement? CreateFirstOcrPanel(
            System.Windows.Controls.TextBox resultTextBox, string? preferredPluginId = null)
        {
            if (!string.IsNullOrEmpty(preferredPluginId))
            {
                FrameworkElement? preferred = CreateOcrPanel(preferredPluginId, resultTextBox);
                if (preferred != null) return preferred;
            }

            foreach (LoadedPluginInstance instance in SnapshotLoadedPlugins())
            {
                string id;
                try { id = instance.Manifest.Id; }
                catch { continue; }

                if (string.IsNullOrEmpty(id) || !IsPluginActive(id)) continue;
                if (!string.IsNullOrEmpty(preferredPluginId) &&
                    string.Equals(id, preferredPluginId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                FrameworkElement? panel = CreateOcrPanel(id, resultTextBox);
                if (panel != null) return panel;
            }

            return null;
        }

        // ==================== 扩展点 v2：文本变换 / 命令 ====================

        public sealed record PluginTextTransformEntry(string PluginId, string PluginName, ITextTransform Transform);

        public sealed record PluginCommandEntry(string PluginId, string PluginName, string CommandId, IPluginCommand Command);

        public sealed record PluginResultActionEntry(string PluginId, string PluginName, string ActionId, IResultAction Action);

        private static List<LoadedPluginInstance> SnapshotLoadedPlugins()
        {
            // 只在 UI 线程调用（加载/卸载/菜单/诊断都在 UI 线程）。
            return new List<LoadedPluginInstance>(_loadedPlugins.Values);
        }

        private static string PluginDisplayName(PluginManifest manifest)
        {
            return Localization.IsEnglish && !string.IsNullOrEmpty(manifest.NameEn) ? manifest.NameEn! : manifest.Name;
        }

        private static string SafeExtensionId(object extension)
        {
            try
            {
                return extension switch
                {
                    ITextTransform t when !string.IsNullOrWhiteSpace(t.Id) => t.Id,
                    IPluginCommand c when !string.IsNullOrWhiteSpace(c.Id) => c.Id,
                    ISearchProvider s when !string.IsNullOrWhiteSpace(s.Id) => s.Id,
                    IExportSink e when !string.IsNullOrWhiteSpace(e.Id) => e.Id,
                    _ => extension.GetType().Name
                };
            }
            catch
            {
                return extension.GetType().Name;
            }
        }

        private static int SafeOrder(ITextTransform transform)
        {
            try { return transform.Order; } catch { return 1000; }
        }

        private static T[] SafeCollection<T>(Func<IEnumerable<T>?> factory, string pluginId, string what) where T : class
        {
            try
            {
                return factory()?.Where(item => item != null).ToArray() ?? Array.Empty<T>();
            }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, what + " discovery failed: " + ex.Message);
                return Array.Empty<T>();
            }
        }

        /// <summary>当前启用插件的文本变换，按 Order 排序、按 (插件, Id) 去重。</summary>
        public static IReadOnlyList<PluginTextTransformEntry> GetTextTransforms()
        {
            var discovered = new List<PluginTextTransformEntry>();

            foreach (LoadedPluginInstance instance in SnapshotLoadedPlugins())
            {
                string pluginId = instance.Manifest.Id;
                if (!IsPluginActive(pluginId)) continue;

                string pluginName = PluginDisplayName(instance.Manifest);

                try
                {
                    if (instance.Plugin is ITextTransform single)
                    {
                        discovered.Add(new PluginTextTransformEntry(pluginId, pluginName, single));
                    }
                }
                catch (Exception ex)
                {
                    RecordExtensionFault(pluginId, "text transform cast failed: " + ex.Message);
                }

                if (instance.Plugin is ITextTransformProvider provider)
                {
                    foreach (ITextTransform transform in SafeCollection(() => provider.GetTextTransforms(), pluginId, "text transform"))
                    {
                        discovered.Add(new PluginTextTransformEntry(pluginId, pluginName, transform));
                    }
                }
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ordered = new List<PluginTextTransformEntry>();

            foreach (PluginTextTransformEntry entry in discovered
                .OrderBy(e => SafeOrder(e.Transform))
                .ThenBy(e => e.PluginId, StringComparer.OrdinalIgnoreCase))
            {
                string key = entry.PluginId + "|" + SafeExtensionId(entry.Transform);
                if (!seen.Add(key)) continue;

                ordered.Add(entry);
                if (ordered.Count >= MaxTextTransforms) break;
            }

            return ordered;
        }

        /// <summary>
        /// 依次执行插件文本变换。单个插件异常/超时会被隔离；总预算用尽后返回当前文本。
        /// 调用方在 UI 线程取快照，插件代码在后台线程执行。
        /// </summary>
        public static async Task<string> ApplyTextTransformsAsync(string text, string source)
        {
            IReadOnlyList<PluginTextTransformEntry> entries = GetTextTransforms();
            if (entries.Count == 0) return text;

            var input = entries.Select(e => (e.PluginId, e.Transform)).ToList();
            TextTransformOutcome outcome = await PluginPipeline.ApplyTextTransformsAsync(
                input,
                text,
                source,
                TextTransformTimeout,
                TextTransformBudget).ConfigureAwait(false);

            foreach (string fault in outcome.Faults)
            {
                RecordExtensionFault("pipeline", fault);
            }

            return outcome.Text;
        }

        /// <summary>当前启用插件的全局命令（托盘「插件」子菜单）。</summary>
        public static IReadOnlyList<PluginCommandEntry> GetCommands()
        {
            var discovered = new List<PluginCommandEntry>();

            foreach (LoadedPluginInstance instance in SnapshotLoadedPlugins())
            {
                string pluginId = instance.Manifest.Id;
                if (!IsPluginActive(pluginId)) continue;

                string pluginName = PluginDisplayName(instance.Manifest);

                try
                {
                    if (instance.Plugin is IPluginCommand single)
                    {
                        discovered.Add(new PluginCommandEntry(pluginId, pluginName, SafeExtensionId(single), single));
                    }
                }
                catch (Exception ex)
                {
                    RecordExtensionFault(pluginId, "command cast failed: " + ex.Message);
                }

                if (instance.Plugin is IPluginCommandProvider provider)
                {
                    foreach (IPluginCommand command in SafeCollection(() => provider.GetCommands(), pluginId, "command"))
                    {
                        discovered.Add(new PluginCommandEntry(pluginId, pluginName, SafeExtensionId(command), command));
                    }
                }
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<PluginCommandEntry>();

            foreach (PluginCommandEntry entry in discovered.OrderBy(e => e.PluginName, StringComparer.OrdinalIgnoreCase))
            {
                string key = entry.PluginId + "|" + entry.CommandId;
                if (!seen.Add(key)) continue;

                result.Add(entry);
                if (result.Count >= MaxPluginCommands) break;
            }

            return result;
        }

        /// <summary>执行一个插件命令；找不到、被禁用或抛异常时返回失败原因（不向 UI 冒泡异常）。</summary>
        public static async Task<(bool Ok, string Error)> ExecuteCommandAsync(string pluginId, string commandId)
        {
            PluginCommandEntry? entry = GetCommands().FirstOrDefault(e =>
                string.Equals(e.PluginId, pluginId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.CommandId, commandId, StringComparison.OrdinalIgnoreCase));

            if (entry == null) return (false, "Command not found or its plugin is disabled.");

            bool enabled;
            try { enabled = entry.Command.IsEnabled; }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, "command enabled check failed: " + ex.Message);
                enabled = false;
            }
            if (!enabled) return (false, "Command is disabled.");

            try
            {
                (bool ok, string error) = await PluginInvoker
                    .RunOnCallerThreadAsync(() => entry.Command.ExecuteAsync(new PluginCommandContext()), TimeSpan.FromSeconds(10))
                    .ConfigureAwait(true);
                if (!ok) { RecordExtensionFault(pluginId, "command '" + commandId + "' failed: " + error); return (false, error); }
                return (true, "");
            }
            finally { PluginHotkeyRegistry.NotifyExecuted(); }
        }

        // ==================== 扩展点 v2：结果窗口动作 / 事件订阅 / 自定义设置 UI ====================

        /// <summary>当前启用插件在结果窗口提供的动作（IsPrimary 的直接显示为按钮，其余进菜单）。</summary>
        public static IReadOnlyList<PluginResultActionEntry> GetResultActions()
        {
            var discovered = new List<PluginResultActionEntry>();

            foreach (LoadedPluginInstance instance in SnapshotLoadedPlugins())
            {
                string pluginId = instance.Manifest.Id;
                if (!IsPluginActive(pluginId)) continue;

                string pluginName = PluginDisplayName(instance.Manifest);

                try
                {
                    if (instance.Plugin is IResultAction single)
                    {
                        discovered.Add(new PluginResultActionEntry(pluginId, pluginName, SafeExtensionId(single), single));
                    }
                }
                catch (Exception ex)
                {
                    RecordExtensionFault(pluginId, "result action cast failed: " + ex.Message);
                }

                if (instance.Plugin is IResultActionProvider provider)
                {
                    foreach (IResultAction action in SafeCollection(() => provider.GetResultActions(), pluginId, "result action"))
                    {
                        discovered.Add(new PluginResultActionEntry(pluginId, pluginName, SafeExtensionId(action), action));
                    }
                }
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<PluginResultActionEntry>();

            foreach (PluginResultActionEntry entry in discovered.OrderBy(e => e.PluginName, StringComparer.OrdinalIgnoreCase))
            {
                string key = entry.PluginId + "|" + entry.ActionId;
                if (!seen.Add(key)) continue;
                result.Add(entry);
            }

            return result;
        }

        /// <summary>执行结果窗口动作；10 秒超时，失败返回原因。</summary>
        public static async Task<(bool Ok, string Error)> ExecuteResultActionAsync(
            string pluginId,
            string actionId,
            string text,
            IReadOnlyList<string>? blocks,
            string source,
            System.Windows.Window? owner)
        {
            PluginResultActionEntry? entry = GetResultActions().FirstOrDefault(e =>
                string.Equals(e.PluginId, pluginId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.ActionId, actionId, StringComparison.OrdinalIgnoreCase));

            if (entry == null)
            {
                return (false, "Action not found or its plugin is disabled.");
            }

            bool enabled;
            try { enabled = entry.Action.IsEnabled; }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, "result action enabled check failed: " + ex.Message);
                enabled = false;
            }

            if (!enabled) return (false, "Action is disabled.");

            var context = new ResultActionContext
            {
                Text = text ?? "",
                Blocks = blocks ?? Array.Empty<string>(),
                Source = source,
                Owner = owner
            };

            bool reportedSuccess = false;
            (bool ok, string error) = await PluginInvoker.RunOnCallerThreadAsync(async () =>
            {
                reportedSuccess = await entry.Action.ExecuteAsync(context).ConfigureAwait(true);
            }, TimeSpan.FromSeconds(10)).ConfigureAwait(true);

            if (!ok)
            {
                RecordExtensionFault(pluginId, "result action '" + actionId + "' failed: " + error);
                return (false, error);
            }

            return reportedSuccess ? (true, "") : (false, "The extension reported failure.");
        }

        // ==================== 扩展点 v2：搜索源 / 批量导出 ====================

        public sealed record PluginSearchProviderEntry(string PluginId, string PluginName, string ProviderId, ISearchProvider Provider);

        public sealed record PluginExportSinkEntry(string PluginId, string PluginName, string SinkId, IExportSink Sink);

        /// <summary>当前启用插件提供的搜索源（结果窗口搜索菜单）。</summary>
        public static IReadOnlyList<PluginSearchProviderEntry> GetSearchProviders()
        {
            var discovered = new List<PluginSearchProviderEntry>();

            foreach (LoadedPluginInstance instance in SnapshotLoadedPlugins())
            {
                string pluginId = instance.Manifest.Id;
                if (!IsPluginActive(pluginId)) continue;
                string pluginName = PluginDisplayName(instance.Manifest);

                try
                {
                    if (instance.Plugin is ISearchProvider single)
                    {
                        discovered.Add(new PluginSearchProviderEntry(pluginId, pluginName, SafeExtensionId(single), single));
                    }
                }
                catch (Exception ex)
                {
                    RecordExtensionFault(pluginId, "search provider cast failed: " + ex.Message);
                }

                if (instance.Plugin is ISearchProviderProvider provider)
                {
                    foreach (ISearchProvider item in SafeCollection(() => provider.GetSearchProviders(), pluginId, "search provider"))
                    {
                        discovered.Add(new PluginSearchProviderEntry(pluginId, pluginName, SafeExtensionId(item), item));
                    }
                }
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<PluginSearchProviderEntry>();
            foreach (PluginSearchProviderEntry entry in discovered.OrderBy(e => e.PluginName, StringComparer.OrdinalIgnoreCase))
            {
                if (!seen.Add(entry.PluginId + "|" + entry.ProviderId)) continue;
                result.Add(entry);
            }
            return result;
        }

        /// <summary>当前启用插件提供的批量导出目标（暂存抽屉）。</summary>
        public static IReadOnlyList<PluginExportSinkEntry> GetExportSinks()
        {
            var discovered = new List<PluginExportSinkEntry>();

            foreach (LoadedPluginInstance instance in SnapshotLoadedPlugins())
            {
                string pluginId = instance.Manifest.Id;
                if (!IsPluginActive(pluginId)) continue;
                string pluginName = PluginDisplayName(instance.Manifest);

                try
                {
                    if (instance.Plugin is IExportSink single)
                    {
                        discovered.Add(new PluginExportSinkEntry(pluginId, pluginName, SafeExtensionId(single), single));
                    }
                }
                catch (Exception ex)
                {
                    RecordExtensionFault(pluginId, "export sink cast failed: " + ex.Message);
                }

                if (instance.Plugin is IExportSinkProvider provider)
                {
                    foreach (IExportSink item in SafeCollection(() => provider.GetExportSinks(), pluginId, "export sink"))
                    {
                        discovered.Add(new PluginExportSinkEntry(pluginId, pluginName, SafeExtensionId(item), item));
                    }
                }
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<PluginExportSinkEntry>();
            foreach (PluginExportSinkEntry entry in discovered.OrderBy(e => e.PluginName, StringComparer.OrdinalIgnoreCase))
            {
                if (!seen.Add(entry.PluginId + "|" + entry.SinkId)) continue;
                result.Add(entry);
            }
            return result;
        }

        /// <summary>执行批量导出；30 秒超时，失败返回原因。</summary>
        public static async Task<(bool Ok, string Error)> ExecuteExportAsync(
            string pluginId,
            string sinkId,
            IReadOnlyList<string> blocks,
            System.Windows.Window? owner)
        {
            PluginExportSinkEntry? entry = GetExportSinks().FirstOrDefault(e =>
                string.Equals(e.PluginId, pluginId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.SinkId, sinkId, StringComparison.OrdinalIgnoreCase));

            if (entry == null) return (false, "Export target not found or its plugin is disabled.");

            bool enabled;
            try { enabled = entry.Sink.IsEnabled; }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, "export enabled check failed: " + ex.Message);
                enabled = false;
            }
            if (!enabled) return (false, "Export target is disabled.");

            bool reportedSuccess = false;
            var context = new ExportContext { Source = "staged", Owner = owner };
            (bool ok, string error) = await PluginInvoker.RunOnCallerThreadAsync(async () =>
            {
                reportedSuccess = await entry.Sink.ExportAsync(blocks ?? Array.Empty<string>(), context).ConfigureAwait(true);
            }, TimeSpan.FromSeconds(30)).ConfigureAwait(true);

            if (!ok)
            {
                RecordExtensionFault(pluginId, "export '" + sinkId + "' failed: " + error);
                return (false, error);
            }

            return reportedSuccess ? (true, "") : (false, "The extension reported failure.");
        }

        // ==================== 扩展点 v2：OCR 引擎（隐私敏感） ====================

        public sealed record PluginOcrEngineEntry(string PluginId, string PluginName, string ProviderId, IOcrEngineProvider Provider);

        private static readonly HashSet<string> _ocrPermissionWarnings = new(StringComparer.OrdinalIgnoreCase);

        private static bool DeclaresScreenshotPermission(PluginManifest manifest)
        {
            return manifest.Permissions != null &&
                   manifest.Permissions.Any(p => string.Equals(p, PluginPermissions.Screenshot, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 当前启用且声明了 screenshot 权限的插件 OCR 引擎。
        /// 未声明 screenshot 的插件不会出现在列表里，避免截图被静默外发。
        /// </summary>
        public static IReadOnlyList<PluginOcrEngineEntry> GetOcrEngineProviders()
        {
            var discovered = new List<PluginOcrEngineEntry>();

            foreach (LoadedPluginInstance instance in SnapshotLoadedPlugins())
            {
                string pluginId = instance.Manifest.Id;
                if (!IsPluginActive(pluginId)) continue;

                if (!DeclaresScreenshotPermission(instance.Manifest))
                {
                    if (_ocrPermissionWarnings.Add(pluginId))
                    {
                        RecordExtensionFault(pluginId, "OCR engine ignored: plugin.json must declare the 'screenshot' permission");
                    }
                    continue;
                }

                string pluginName = PluginDisplayName(instance.Manifest);

                try
                {
                    if (instance.Plugin is IOcrEngineProvider single)
                    {
                        discovered.Add(new PluginOcrEngineEntry(pluginId, pluginName, SafeExtensionId(single), single));
                    }
                }
                catch (Exception ex)
                {
                    RecordExtensionFault(pluginId, "OCR engine cast failed: " + ex.Message);
                }

                if (instance.Plugin is IOcrEngineProviderProvider provider)
                {
                    foreach (IOcrEngineProvider item in SafeCollection(() => provider.GetOcrEngineProviders(), pluginId, "OCR engine"))
                    {
                        discovered.Add(new PluginOcrEngineEntry(pluginId, pluginName, SafeExtensionId(item), item));
                    }
                }
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<PluginOcrEngineEntry>();
            foreach (PluginOcrEngineEntry entry in discovered.OrderBy(e => e.PluginName, StringComparer.OrdinalIgnoreCase))
            {
                if (!seen.Add(entry.PluginId + "|" + entry.ProviderId)) continue;
                result.Add(entry);
            }
            return result;
        }

        /// <summary>执行插件 OCR；60 秒超时，失败返回原因（不向 UI 冒泡异常）。</summary>
        public static async Task<(string Text, string Error)> ExecuteOcrAsync(
            string pluginId,
            string providerId,
            byte[] pngImage,
            CancellationToken cancellationToken)
        {
            PluginOcrEngineEntry? entry = GetOcrEngineProviders().FirstOrDefault(e =>
                string.Equals(e.PluginId, pluginId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.ProviderId, providerId, StringComparison.OrdinalIgnoreCase));

            if (entry == null) return ("", "OCR engine not found, disabled, or missing the 'screenshot' permission.");

            bool enabled;
            try { enabled = entry.Provider.IsEnabled; }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, "OCR enabled check failed: " + ex.Message);
                enabled = false;
            }
            if (!enabled) return ("", "OCR engine is disabled.");

            var request = new OcrEngineRequest
            {
                PngImage = pngImage ?? Array.Empty<byte>(),
                CancellationToken = cancellationToken
            };

            (bool ok, OcrEngineResult? result, string error) = await PluginInvoker
                .RunWithResultAsync(() => entry.Provider.RecognizeAsync(request), TimeSpan.FromSeconds(60))
                .ConfigureAwait(false);

            if (!ok)
            {
                RecordExtensionFault(pluginId, "OCR engine '" + providerId + "' failed: " + error);
                return ("", error);
            }

            return (result?.Text ?? "", "");
        }

        public sealed record PluginPreProcessorEntry(string PluginId, IOcrPreProcessor Processor);

        private static readonly HashSet<string> _preProcessorPermissionWarnings = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 当前启用、有前置识别能力、且声明了 screenshot 权限的前置处理器，按 Priority 升序。
        /// 与 OCR 引擎同一套隐私约束：没有 screenshot 权限的实现一律不参与截图链路。
        /// </summary>
        public static IReadOnlyList<PluginPreProcessorEntry> GetOcrPreProcessors()
        {
            var discovered = new List<PluginPreProcessorEntry>();
            foreach (LoadedPluginInstance instance in SnapshotLoadedPlugins())
            {
                string pluginId = instance.Manifest.Id;
                if (!IsPluginActive(pluginId)) continue;

                IOcrPreProcessor? single;
                IOcrPreProcessorProvider? provider;
                try
                {
                    single = instance.Plugin as IOcrPreProcessor;
                    provider = instance.Plugin as IOcrPreProcessorProvider;
                }
                catch (Exception ex)
                {
                    RecordExtensionFault(pluginId, "OCR pre-processor cast failed: " + ex.Message);
                    continue;
                }

                // 没有这个能力的插件不参与，也不该因为缺 screenshot 权限被记一笔故障。
                if (single == null && provider == null) continue;

                if (!DeclaresScreenshotPermission(instance.Manifest))
                {
                    if (_preProcessorPermissionWarnings.Add(pluginId))
                    {
                        RecordExtensionFault(pluginId, "OCR pre-processor ignored: plugin.json must declare the 'screenshot' permission");
                    }
                    continue;
                }

                try
                {
                    if (single != null && single.IsEnabled)
                        discovered.Add(new PluginPreProcessorEntry(pluginId, single));
                }
                catch (Exception ex)
                {
                    RecordExtensionFault(pluginId, "OCR pre-processor enabled check failed: " + ex.Message);
                }

                if (provider != null)
                {
                    foreach (IOcrPreProcessor item in SafeCollection(() => provider.GetOcrPreProcessors(), pluginId, "OCR pre-processor"))
                    {
                        if (item == null) continue;
                        try
                        {
                            if (item.IsEnabled)
                                discovered.Add(new PluginPreProcessorEntry(pluginId, item));
                        }
                        catch (Exception ex)
                        {
                            RecordExtensionFault(pluginId, "OCR pre-processor enabled check failed: " + ex.Message);
                        }
                    }
                }
            }

            return discovered.OrderBy(e => e.Processor.Priority).ToList();
        }

        public static async Task<(bool Handled, string Text, string? PrefixText)> TryPreProcessOcrAsync(
            byte[] pngImage,
            CancellationToken cancellationToken)
        {
            var processors = GetOcrPreProcessors();
            if (processors.Count == 0) return (false, string.Empty, null);

            var prefixes = new List<string>();
            foreach (var entry in processors)
            {
                var request = new OcrEngineRequest
                {
                    PngImage = pngImage ?? Array.Empty<byte>(),
                    CancellationToken = cancellationToken
                };

                (bool ok, OcrPreProcessResult? result, string error) = await PluginInvoker
                    .RunWithResultAsync(() => entry.Processor.TryProcessAsync(request), TimeSpan.FromMilliseconds(1500))
                    .ConfigureAwait(false);

                if (!ok)
                {
                    RecordExtensionFault(entry.PluginId, "OCR pre-processor '" + entry.Processor.Id + "' failed: " + error);
                    continue;
                }

                if (result == null) continue;
                if (result.Handled) return (true, result.Text ?? string.Empty, null);
                if (!string.IsNullOrWhiteSpace(result.PrefixText))
                    prefixes.Add(result.PrefixText.Trim());
            }

            string? combinedPrefix = prefixes.Count > 0
                ? string.Join(Environment.NewLine + Environment.NewLine, prefixes)
                : null;
            return (false, string.Empty, combinedPrefix);
        }

        /// <summary>确保 Ocr 层的插件路由已注入（幂等）。</summary>
        public static void EnsureOcrRoutingInstalled()
        {
            if (PluginOcrRouting.Current == null)
            {
                PluginOcrRouting.Current = new PluginOcrDispatcher();
            }
        }

        /// <summary>事件订阅者快照；只在 UI 线程调用。</summary>
        public static IReadOnlyList<(string PluginId, IPluginEventSink Sink)> GetEventSinks()
        {
            var sinks = new List<(string, IPluginEventSink)>();

            foreach (LoadedPluginInstance instance in SnapshotLoadedPlugins())
            {
                string pluginId = instance.Manifest.Id;
                if (!IsPluginActive(pluginId)) continue;
                if (instance.Plugin is IPluginEventSink sink)
                {
                    sinks.Add((pluginId, sink));
                }
            }

            return sinks;
        }

        /// <summary>
        /// 广播宿主事件。逐个插件 1 秒超时、异常隔离；调用方应 fire-and-forget（不要 await 阻塞 UI）。
        /// 首个 await 之前会在调用线程上取快照，所以要从 UI 线程发起。
        /// </summary>
        public static async Task RaiseEventAsync(PluginEvent pluginEvent)
        {
            if (pluginEvent == null) return;

            IReadOnlyList<(string PluginId, IPluginEventSink Sink)> sinks = GetEventSinks();
            foreach (var (pluginId, sink) in sinks)
            {
                (bool ok, string error) = await PluginInvoker
                    .RunAsync(() => sink.OnPluginEventAsync(pluginEvent), TimeSpan.FromSeconds(1))
                    .ConfigureAwait(false);

                if (!ok)
                {
                    RecordExtensionFault(pluginId, $"event {pluginEvent.Kind}: {error}");
                }
            }
        }

        /// <summary>插件是否有设置入口：旧的自带弹窗、新的自绘内容或 schema 任一存在即可。</summary>
        public static bool PluginHasSettingsDialog(string pluginId)
        {
            if (string.IsNullOrWhiteSpace(pluginId)) return false;
            if (!_loadedPlugins.TryGetValue(pluginId, out var instance)) return false;
            if (!IsPluginActive(pluginId)) return false;

            // plugin.json 声明了 schema：宿主一定能渲染统一弹窗，不再要求插件实现 IUiContribution。
            if (GetSettingsSchema(pluginId) != null) return true;

            try
            {
                if (instance.Plugin is IUiContribution ui && ui.HasSettingsDialog) return true;
            }
            catch
            {
                return false;
            }

            // 只自绘内容、没把 HasSettingsDialog 打开的老插件：探测一次内容。
            return CreateSettingsDialogContent(pluginId) != null;
        }

        /// <summary>
        /// 打开插件设置：优先统一弹窗（自绘内容 / schema），没有内容再回落到插件自己的旧弹窗。
        /// </summary>
        public static bool ShowPluginSettingsDialog(string pluginId)
        {
            if (string.IsNullOrWhiteSpace(pluginId)) return false;
            if (!_loadedPlugins.TryGetValue(pluginId, out var instance)) return false;
            if (!IsPluginActive(pluginId)) return false;

            // 1) 统一外壳。App 启动时会把 UI 实现注入到 PluginSettingsDialogRouting；
            //    返回 false 表示“没有可渲染的内容”，不是失败。
            try
            {
                if (PluginSettingsDialogRouting.Show?.Invoke(pluginId) == true) return true;
            }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, "settings dialog shell failed: " + ex.Message);
            }

            // 2) 旧路径：插件完全自己 ShowDialog。
            if (instance.Plugin is not IUiContribution ui || !ui.HasSettingsDialog) return false;

            try
            {
                ui.ShowSettingsDialog();
                return true;
            }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, "settings dialog failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>插件是否实现了设置页动作按钮的回调接口。</summary>
        public static bool SupportsSettingsActions(string pluginId)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(pluginId)) return false;
                if (!_loadedPlugins.TryGetValue(pluginId, out var instance)) return false;
                if (!IsPluginActive(pluginId)) return false;
                return instance.Plugin is IPluginSettingsAction;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 执行设置页里 type=action 的按钮。插件未实现、未启用或抛异常时返回 false，
        /// 异常记入扩展故障（不向 UI 冒泡）。
        /// </summary>
        public static bool ExecuteSettingsAction(string pluginId, string actionId)
        {
            if (string.IsNullOrWhiteSpace(pluginId) || string.IsNullOrWhiteSpace(actionId)) return false;
            if (!_loadedPlugins.TryGetValue(pluginId, out var instance)) return false;
            if (!IsPluginActive(pluginId)) return false;
            if (instance.Plugin is not IPluginSettingsAction action) return false;

            try
            {
                action.ExecuteSettingsAction(actionId);
                return true;
            }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, "settings action '" + actionId + "' failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>让插件提供一段设置 UI（放在扩展插件卡片里）；未实现/未启用时返回 null。</summary>
        public static FrameworkElement? CreateSettingsSection(string pluginId)
        {
            if (!_loadedPlugins.TryGetValue(pluginId, out var instance)) return null;
            if (!IsPluginActive(pluginId)) return null;
            if (instance.Plugin is not IUiContribution ui) return null;

            try
            {
                return ui.CreateSettingsSection();
            }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, "settings section failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// 取插件自绘的设置内容（宿主会把它放进统一外壳）；未实现/未启用/返回 null 时
        /// 由调用方回落到 <see cref="ShowPluginSettingsDialog"/>。
        /// </summary>
        public static FrameworkElement? CreateSettingsDialogContent(string pluginId)
        {
            try
            {
                if (_loadedPlugins.TryGetValue(pluginId, out var instance) && IsPluginActive(pluginId))
                {
                    if (instance.Plugin is IUiContribution ui)
                    {
                        return ui.CreateSettingsDialogContent();
                    }
                }
            }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, "settings dialog content failed: " + ex.Message);
            }

            return null;
        }

        /// <summary>
        /// 取插件在 plugin.json 里声明的设置 schema；未加载/未启用/未声明设置时返回 null。
        /// 宿主据此决定是否用统一外壳渲染设置弹窗。
        /// </summary>
        public static PluginSettingsSchema? GetSettingsSchema(string pluginId)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(pluginId)) return null;
                if (!_loadedPlugins.TryGetValue(pluginId, out var instance)) return null;
                if (!IsPluginActive(pluginId)) return null;

                return PluginSettingsSchema.FromManifest(instance.Manifest);
            }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, "settings schema failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>插件实现了哪些能力（设置页/诊断展示）。</summary>
        public static IReadOnlyList<string> DescribeCapabilities(PluginManifest manifest, IPlugin plugin)
        {
            var capabilities = new List<string>();
            try
            {
                if (plugin is ITextTransform || plugin is ITextTransformProvider) capabilities.Add(PluginCapability.TextTransform);
                if (plugin is IPluginCommand || plugin is IPluginCommandProvider) capabilities.Add(PluginCapability.Command);
                if (plugin is IResultAction || plugin is IResultActionProvider) capabilities.Add(PluginCapability.ResultAction);
                if (plugin is ISearchProvider || plugin is ISearchProviderProvider) capabilities.Add(PluginCapability.SearchProvider);
                if (plugin is IExportSink || plugin is IExportSinkProvider) capabilities.Add(PluginCapability.ExportSink);
                if (plugin is IOcrEngineProvider || plugin is IOcrEngineProviderProvider) capabilities.Add(PluginCapability.OcrEngine);
                if (plugin is IOcrPreProcessor || plugin is IOcrPreProcessorProvider) capabilities.Add(PluginCapability.OcrPreProcessor);
                if (plugin is IPluginEventSink) capabilities.Add(PluginCapability.Events);
                if (plugin is IUiContribution) capabilities.Add(PluginCapability.Ui);
                if (manifest.HasHotkey || (manifest.Hotkeys?.Count ?? 0) > 0) capabilities.Add(PluginCapability.Hotkey);
            }
            catch
            {
                // 能力描述失败不影响加载。
            }
            return capabilities;
        }

        public static bool IsPluginActive(string id)
        {
            // 唯一真值源：DisabledPlugins。历史上翻译插件另外看 EnableTranslation，
            // 两个开关一旦不同步就会出现「设置页显示已启用、热键却没注册」。
            var disabledList = ConfigManager.Current.DisabledPlugins ?? new List<string>();
            return !disabledList.Contains(id);
        }

        public static void SetPluginActive(string id, bool active)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Plugin id is required.", nameof(id));
            }

            if (ConfigManager.Current.DisabledPlugins == null)
            {
                ConfigManager.Current.DisabledPlugins = new List<string>();
            }

            // 记录切换前的配置意图：插件 Activate/Deactivate 抛异常时回滚，
            // 避免“设置页显示已启用、实际没激活”的双真值源不一致。
            bool previousTranslation = ConfigManager.Current.EnableTranslation;
            bool wasDisabled = ConfigManager.Current.DisabledPlugins.Exists(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));

            if (string.Equals(id, "SnapFind.Plugin.Translation", StringComparison.OrdinalIgnoreCase))
            {
                ConfigManager.Current.EnableTranslation = active;
            }

            if (active)
            {
                ConfigManager.Current.DisabledPlugins.RemoveAll(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));
            }
            else if (!ConfigManager.Current.DisabledPlugins.Exists(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase)))
            {
                ConfigManager.Current.DisabledPlugins.Add(id);
            }

            try
            {
                if (_loadedPlugins.TryGetValue(id, out var inst))
                {
                    if (active)
                    {
                        var activateResult = PluginInvoker.RunAsync(() => inst.Plugin.ActivateAsync(), PluginLifecycleTimeout).GetAwaiter().GetResult();
                        if (!activateResult.Ok) throw new InvalidOperationException("activate failed: " + activateResult.Error);
                    }
                    else
                    {
                        var deactivateResult = PluginInvoker.RunAsync(() => inst.Plugin.DeactivateAsync(), PluginLifecycleTimeout).GetAwaiter().GetResult();
                        if (!deactivateResult.Ok) throw new InvalidOperationException("deactivate failed: " + deactivateResult.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                ConfigManager.Current.EnableTranslation = previousTranslation;

                if (wasDisabled)
                {
                    if (!ConfigManager.Current.DisabledPlugins.Exists(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase)))
                    {
                        ConfigManager.Current.DisabledPlugins.Add(id);
                    }
                }
                else
                {
                    ConfigManager.Current.DisabledPlugins.RemoveAll(x => string.Equals(x, id, StringComparison.OrdinalIgnoreCase));
                }

                ConfigManager.Save();
                RecordExtensionFault(id, "activation failed: " + ex.Message);
                throw;
            }

            ConfigManager.Save();
        }

        private static void SafeUnloadPluginInstance(LoadedPluginInstance instance)
        {
            try
            {
                instance.Dispose();
            }
            catch { }

            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        private static void UnloadPluginByIdOrDirectory(string idOrDir)
        {
            string? foundKey = null;
            LoadedPluginInstance? foundInstance = null;

            foreach (var pair in _loadedPlugins)
            {
                if (string.Equals(pair.Key, idOrDir, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(pair.Value.PluginDirectory, idOrDir, StringComparison.OrdinalIgnoreCase))
                {
                    foundKey = pair.Key;
                    foundInstance = pair.Value;
                    break;
                }
            }

            if (foundKey != null && foundInstance != null)
            {
                _loadedPlugins.Remove(foundKey);
                SafeUnloadPluginInstance(foundInstance);
            }
        }

        private static void MoveOrCopyDirectory(string source, string target)
        {
            if (string.Equals(Path.GetPathRoot(Path.GetFullPath(source)), Path.GetPathRoot(Path.GetFullPath(target)), StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Directory.Move(source, target);
                    return;
                }
                catch { }
            }

            Directory.CreateDirectory(target);
            foreach (var file in Directory.GetFiles(source, "*.*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(source, file);
                string destFile = Path.Combine(target, rel);
                string? destDir = Path.GetDirectoryName(destFile);
                if (!string.IsNullOrEmpty(destDir) && !Directory.Exists(destDir))
                {
                    Directory.CreateDirectory(destDir);
                }
                File.Copy(file, destFile, true);
            }
            SafeDeleteDirectory(source);
        }

        private static bool SafeDeleteDirectory(string path, int maxRetries = 3, int delayMs = 50)
        {
            if (!Directory.Exists(path)) return true;

            for (int i = 0; i < maxRetries; i++)
            {
                try
                {
                    Directory.Delete(path, true);
                    return true;
                }
                catch
                {
                    if (i < maxRetries - 1)
                    {
                        System.Threading.Thread.Sleep(delayMs);
                    }
                }
            }

            try
            {
                string tempDeleted = Path.Combine(Path.GetTempPath(), $"SnapFind_{Path.GetFileName(path)}_{Guid.NewGuid():N}.deleted");
                Directory.Move(path, tempDeleted);

                System.Threading.Tasks.Task.Run(() =>
                {
                    for (int i = 0; i < 5; i++)
                    {
                        System.Threading.Thread.Sleep(200);
                        try
                        {
                            if (!Directory.Exists(tempDeleted)) break;
                            Directory.Delete(tempDeleted, true);
                            break;
                        }
                        catch { }
                    }
                });

                return true;
            }
            catch (Exception ex)
            {
                // 这条消息会经 DeletePlugin 的 ex.Message 直接弹到界面上，必须跟随语言
                throw new IOException(Localization.IsEnglish
                    ? $"Could not delete or move the folder '{path}': {ex.Message}"
                    : $"无法删除或移动目录 '{path}': {ex.Message}", ex);
            }
        }

        private static bool SafeDeleteFile(string path, int maxRetries = 3, int delayMs = 50)
        {
            if (!File.Exists(path)) return true;

            for (int i = 0; i < maxRetries; i++)
            {
                try
                {
                    File.Delete(path);
                    return true;
                }
                catch
                {
                    if (i < maxRetries - 1)
                    {
                        System.Threading.Thread.Sleep(delayMs);
                    }
                }
            }

            try
            {
                string tempDeleted = Path.Combine(Path.GetTempPath(), $"SnapFind_{Path.GetFileName(path)}_{Guid.NewGuid():N}.deleted");
                File.Move(path, tempDeleted);

                System.Threading.Tasks.Task.Run(() =>
                {
                    for (int i = 0; i < 5; i++)
                    {
                        System.Threading.Thread.Sleep(200);
                        try
                        {
                            if (!File.Exists(tempDeleted)) break;
                            File.Delete(tempDeleted);
                            break;
                        }
                        catch { }
                    }
                });

                return true;
            }
            catch (Exception ex)
            {
                throw new IOException(Localization.IsEnglish
                    ? $"Could not delete or move the file '{path}': {ex.Message}"
                    : $"无法删除或移动文件 '{path}': {ex.Message}", ex);
            }
        }

        public static bool ImportPluginPackage(string packagePath, out string errorMessage)
        {
            errorMessage = "";
            try
            {
                string pluginsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins");
                if (!Directory.Exists(pluginsDir)) Directory.CreateDirectory(pluginsDir);

                string ext = Path.GetExtension(packagePath).ToLowerInvariant();
                string targetDir = "";

                if (ext == ".zip")
                {
                    string tempExtract = Path.Combine(Path.GetTempPath(), "SnapFind_Plugin_" + Guid.NewGuid().ToString("N"));
                    System.IO.Compression.ZipFile.ExtractToDirectory(packagePath, tempExtract, true);

                    string manifestFile = Path.Combine(tempExtract, "plugin.json");
                    string pluginId = "";

                    if (File.Exists(manifestFile))
                    {
                        try
                        {
                            var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifestFile));
                            if (doc.RootElement.TryGetProperty("id", out var idProp))
                            {
                                pluginId = idProp.GetString() ?? "";
                            }
                        }
                        catch { }
                    }

                    if (string.IsNullOrEmpty(pluginId))
                    {
                        var subDirs = Directory.GetDirectories(tempExtract);
                        if (subDirs.Length == 1 && File.Exists(Path.Combine(subDirs[0], "plugin.json")))
                        {
                            try
                            {
                                var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(subDirs[0], "plugin.json")));
                                if (doc.RootElement.TryGetProperty("id", out var idProp))
                                {
                                    pluginId = idProp.GetString() ?? "";
                                }
                            }
                            catch { }
                        }
                    }

                    if (string.IsNullOrEmpty(pluginId))
                    {
                        pluginId = Path.GetFileNameWithoutExtension(packagePath);
                    }

                    // 安全：导入阶段同样校验插件 id，并断言目标目录落在 pluginsDir 之内，防止目录穿越写。
                    if (!PluginPathSafety.IsValidPluginId(pluginId))
                    {
                        errorMessage = Localization.IsEnglish
                            ? "Invalid plugin id in manifest; import rejected."
                            : "插件清单中的 id 非法，已拒绝导入。";
                        try { SafeDeleteDirectory(tempExtract); } catch { }
                        return false;
                    }

                    if (!PluginPathSafety.TryResolveInside(pluginsDir, pluginId, out string safeTargetDir, out string targetDirError))
                    {
                        errorMessage = (Localization.IsEnglish ? "Invalid plugin target path: " : "插件目标路径非法：") + targetDirError;
                        try { SafeDeleteDirectory(tempExtract); } catch { }
                        return false;
                    }

                    targetDir = safeTargetDir;

                    // 导入前静态体检：代码调用了宿主能力却没在清单里声明权限，
                    // 运行时必然抛 UnauthorizedAccessException，这种包不该放进 plugins 目录。
                    string scanRoot = tempExtract;
                    if (!File.Exists(Path.Combine(scanRoot, "plugin.json")))
                    {
                        string[] scanSubs = Directory.GetDirectories(scanRoot);
                        if (scanSubs.Length == 1 && File.Exists(Path.Combine(scanSubs[0], "plugin.json")))
                        {
                            scanRoot = scanSubs[0];
                        }
                    }
                    List<string> missingPermissions = PluginVerifier.FindUndeclaredPermissions(scanRoot);
                    if (missingPermissions.Count > 0)
                    {
                        errorMessage = (Localization.IsEnglish
                            ? "This plugin calls host features its manifest does not declare: "
                            : "该插件调用了未在清单中声明的宿主能力：")
                            + string.Join(", ", missingPermissions);
                        try { SafeDeleteDirectory(tempExtract); } catch { }
                        return false;
                    }

                    UnloadPluginByIdOrDirectory(pluginId);
                    UnloadPluginByIdOrDirectory(targetDir);

                    if (Directory.Exists(targetDir))
                    {
                        SafeDeleteDirectory(targetDir);
                    }

                    if (File.Exists(Path.Combine(tempExtract, "plugin.json")))
                    {
                        MoveOrCopyDirectory(tempExtract, targetDir);
                    }
                    else
                    {
                        var subDirs = Directory.GetDirectories(tempExtract);
                        if (subDirs.Length == 1)
                        {
                            MoveOrCopyDirectory(subDirs[0], targetDir);
                            SafeDeleteDirectory(tempExtract);
                        }
                        else
                        {
                            MoveOrCopyDirectory(tempExtract, targetDir);
                        }
                    }
                }
                else if (ext == ".dll")
                {
                    string fileName = Path.GetFileName(packagePath);
                    string dest = Path.Combine(pluginsDir, fileName);

                    UnloadPluginByIdOrDirectory(dest);
                    if (File.Exists(dest))
                    {
                        SafeDeleteFile(dest);
                    }

                    File.Copy(packagePath, dest, true);
                    return true;
                }
                else
                {
                    errorMessage = Localization.IsEnglish ? "Unsupported plugin format. Only .zip plugin archives or .dll assemblies are supported." : "不支持的插件文件格式，仅支持 .zip 插件压缩包或 .dll 程序集。";
                    return false;
                }

                if (!string.IsNullOrEmpty(targetDir) && Directory.Exists(targetDir))
                {
                    LoadAndRegisterPlugin(targetDir);
                }

                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        public static (bool ok, string errorMessage) DeletePlugin(string idOrLocation)
        {
            try
            {
                string targetPath = idOrLocation;
                string foundKey = "";
                LoadedPluginInstance? targetInstance = null;

                foreach (var pair in _loadedPlugins)
                {
                    if (string.Equals(pair.Key, idOrLocation, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pair.Value.PluginDirectory, idOrLocation, StringComparison.OrdinalIgnoreCase))
                    {
                        foundKey = pair.Key;
                        targetPath = pair.Value.PluginDirectory;
                        targetInstance = pair.Value;
                        break;
                    }
                }

                if (!string.IsNullOrEmpty(foundKey) && targetInstance != null)
                {
                    _loadedPlugins.Remove(foundKey);
                    SafeUnloadPluginInstance(targetInstance);
                }

                if (Directory.Exists(targetPath))
                {
                    SafeDeleteDirectory(targetPath);
                    return (true, "");
                }
                if (File.Exists(targetPath))
                {
                    SafeDeleteFile(targetPath);
                    return (true, "");
                }

                string pluginsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins", idOrLocation);
                if (Directory.Exists(pluginsDir))
                {
                    SafeDeleteDirectory(pluginsDir);
                    return (true, "");
                }

                return (false, Localization.IsEnglish ? "Target plugin file or directory does not exist." : "目标插件文件或目录不存在。");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public static void OpenPluginFolder(string location)
        {
            try
            {
                string target = Directory.Exists(location) ? location : Path.GetDirectoryName(location) ?? location;
                if (Directory.Exists(target))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"{target}\"",
                        UseShellExecute = true
                    });
                }
            }
            catch { }
        }

        public static List<PluginInfo> GetInstalledPlugins()
        {
            var list = new List<PluginInfo>();
            string pluginsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins");

            if (!Directory.Exists(pluginsDir))
            {
                try { Directory.CreateDirectory(pluginsDir); } catch { return list; }
            }

            foreach (var pair in _loadedPlugins)
            {
                var manifest = pair.Value.Manifest;
                ResolvePluginHotkey(manifest, pair.Value.Plugin, out string hotkeyModifiers, out string hotkeyKey);
                list.Add(new PluginInfo
                {
                    Id = manifest.Id,
                    Name = Localization.IsEnglish && !string.IsNullOrEmpty(manifest.NameEn) ? manifest.NameEn : manifest.Name,
                    Version = manifest.Version,
                    Description = (Localization.IsEnglish && !string.IsNullOrEmpty(manifest.DescriptionEn) ? manifest.DescriptionEn : manifest.Description) ?? "",
                    Icon = manifest.Icon,
                    Author = manifest.Author,
                    IsActive = IsPluginActive(manifest.Id),
                    TypeName = Localization.IsEnglish ? "External Plugin" : "扩展插件",
                    Location = pair.Value.PluginDirectory,
                    HasHotkey = manifest.HasHotkey,
                    HotkeyModifiers = hotkeyModifiers,
                    HotkeyKey = hotkeyKey,
                    DefaultHotkey = manifest.DefaultHotkey ?? "",
                    Hotkeys = BuildPluginHotkeys(manifest, pair.Value),
                    HotkeysInSettings = manifest.HotkeysInSettings,
                    ApiVersion = manifest.ApiVersion,
                    Permissions = manifest.Permissions ?? new List<string>(),
                    Capabilities = DescribeCapabilities(manifest, pair.Value.Plugin).ToList(),
                    Features = Localization.IsEnglish && manifest.FeaturesEn != null && manifest.FeaturesEn.Count > 0 ? manifest.FeaturesEn : (manifest.Features ?? new List<string>())
                });
            }

            return list;
        }

        /// <summary>
        /// 解析插件当前生效的启动快捷键。
        ///
        /// 翻译插件的热键由宿主自己管理，直接读宿主配置；
        /// 外部插件的热键只有插件自己知道（用户可以在插件自己的设置面板里改），
        /// 所以优先问插件要；插件答不上来才回退到 manifest 声明的默认热键。
        ///
        /// 这里绝不能凭空造一个组合（例如历史上的 "Control,Alt" + "T"）：
        /// 卡片上显示的快捷键必须和用户真正按下去的那个一致，否则用户按了没反应却不知道原因。
        /// </summary>
        private static List<PluginHotkeyInfo> BuildPluginHotkeys(PluginManifest manifest, LoadedPluginInstance instance)
        {
            var result = new List<PluginHotkeyInfo>();

            var declarations = manifest.Hotkeys?
                .Where(h => !string.IsNullOrWhiteSpace(h.Id))
                .ToList() ?? new List<PluginHotkeyDeclaration>();

            if (declarations.Count == 0 && !string.IsNullOrWhiteSpace(manifest.DefaultHotkey))
            {
                declarations.Add(new PluginHotkeyDeclaration { Id = "default", Default = manifest.DefaultHotkey });
            }

            if (declarations.Count == 0) return result;

            var registered = instance.Host?.GetRegisteredHotkeys() ?? Array.Empty<PluginHotkeyBinding>();
            var pluginBindings = SafeCollection(() => instance.Plugin.GetHotkeys(), manifest.Id, "hotkey");

            foreach (PluginHotkeyDeclaration declaration in declarations)
            {
                PluginHotkeyBinding? binding = pluginBindings.FirstOrDefault(b =>
                    string.Equals(b.Id, declaration.Id, StringComparison.OrdinalIgnoreCase));

                string gesture = binding?.Gesture ?? "";

            bool isTranslation = string.Equals(manifest.Id, "SnapFind.Plugin.Translation", StringComparison.OrdinalIgnoreCase);
            bool isPrimaryHotkey = string.Equals(declaration.Id, "open-translator", StringComparison.OrdinalIgnoreCase)
                || string.Equals(declaration.Id, "default", StringComparison.OrdinalIgnoreCase);

            // 翻译插件的多条热键由宿主按 hotkeyId 独立持久化：先检查是否被用户显式清空，
            // 再按手势表 -> SettingsStore -> legacy 字段 -> 清单默认值依次回退。
            string mapKey = manifest.Id + "|" + declaration.Id;
            bool hasPersistedEntry = ConfigManager.Current.PluginHotkeyGestures.TryGetValue(mapKey, out string? persisted);
            if (hasPersistedEntry && string.IsNullOrWhiteSpace(persisted))
            {
                // 用户显式清空了此快捷键（存为空串）：即使插件内部仍回报旧值，也以清空为准
                gesture = "";
            }
            else if (string.IsNullOrWhiteSpace(gesture))
            {
                if (hasPersistedEntry && !string.IsNullOrWhiteSpace(persisted))
                {
                    gesture = persisted!;
                }
                else
                {
                    string? storedSetting = instance.Host?.SettingsStore?.GetValue<string>(declaration.Id);
                    if (!string.IsNullOrWhiteSpace(storedSetting))
                    {
                        gesture = storedSetting;
                    }
                    else if (isPrimaryHotkey)
                    {
                        ResolvePluginHotkey(manifest, instance.Plugin, out string modifiers, out string key);
                        gesture = string.IsNullOrWhiteSpace(modifiers) ? key : modifiers + "," + key;
                    }
                    if (string.IsNullOrWhiteSpace(gesture)) gesture = declaration.Default;
                }
            }

                // 两条来源都算「已注册」：
                //   ① 插件通过 host.RegisterHotkeyEx 注册的槽位（registered）
                //   ② 插件自报的 IsRegistered —— 有些插件（如智能截图的低级键盘钩子）
                //      自己装 SetWindowsHookEx，从不经过宿主注册表，
                //      只看 ① 会把它们的热键一律误判成「未注册（冲突）」。
                bool isRegistered = registered.Any(r =>
                    r.IsRegistered &&
                    (string.Equals(r.Id, declaration.Id, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(r.Gesture, gesture, StringComparison.OrdinalIgnoreCase)))
                    || binding?.IsRegistered == true;

                // 主热键（open-translator）历史上由宿主中央槽位托管，所以要以 RuntimeStatus 兼底；
                // 但新版本插件会自己通过 RegisterHotkeyEx 注册并如实回报 IsRegistered，
                // 这时必须采信插件自己的结果——否则插件明明注册成功（如 Alt+R），
                // 却因为宿主那个 legacy 槽位是空的而被判成「未注册」，
                // 卡片与导入提示就会退到第二条热键上（“已就绪，快捷键 Alt+G”就是这么来的）。
                if (isTranslation && isPrimaryHotkey && binding?.IsRegistered != true)
                {
                    isRegistered = RuntimeStatus.TranslationHotkeyRegistered;
                }

                result.Add(new PluginHotkeyInfo
                {
                    Id = declaration.Id,
                    Gesture = gesture,
                    Description = Localization.IsEnglish && !string.IsNullOrWhiteSpace(declaration.DescriptionEn)
                        ? declaration.DescriptionEn!
                        : (declaration.Description ?? ""),
                    IsRegistered = isRegistered,
                    CanRebind = true
                });
            }

            return result;
        }

        /// <summary>由设置页调用：按声明 id 重绑插件热键。</summary>
        public static (bool Ok, string Error) TrySetPluginHotkey(string pluginId, string hotkeyId, string gesture)
        {
            if (!HotkeyGesture.TryParse(gesture, out HotkeyGesture parsed, out string parseError))
            {
                return (false, parseError);
            }

            if (!_loadedPlugins.TryGetValue(pluginId, out LoadedPluginInstance? instance))
            {
                return (false, "Plugin is not loaded.");
            }

            string canonical = parsed.ToString();

            // 插件不能占用 SnapFind 自身的截图/控制中心/翻译热键。
            if (IsReservedCoreGesture(parsed))
            {
                return (false, Localization.MsgHotkeyReservedByApp);
            }

            bool isTranslation = string.Equals(pluginId, "SnapFind.Plugin.Translation", StringComparison.OrdinalIgnoreCase);

            // ── 下发热键（既有接口，非新增 API）──
            // ① 宿主已通过 RegisterHotkeyEx 注册过该 id 的句柄：以 IHotkeyHandle.TryRebind 返回值为准，
            //    失败则不持久化，卡片回滚旧手势。
            bool hasHandle = instance.Host?.GetRegisteredHotkeys()
                .Any(b => string.Equals(b.Id, hotkeyId, StringComparison.OrdinalIgnoreCase)) ?? false;

            bool accepted;
            if (hasHandle)
            {
                try
                {
                    accepted = instance.Host!.TryRebindHotkey(hotkeyId, canonical);
                }
                catch (Exception ex)
                {
                    RecordExtensionFault(pluginId, "host hotkey handle rebind threw: " + ex.Message);
                    accepted = false;
                }
            }
            else if (isTranslation)
            {
                // 翻译插件主热键由宿主中央槽位托管（无宿主句柄）；其余翻译热键若插件自报句柄缺失，
                // 也不在这里用插件回调否决——宿主按持久化配置重绑槽位。回调仅 best-effort 通知。
                accepted = true;
            }
            else
            {
                // 无宿主句柄的普通插件：回退到插件自身回调判断。
                try
                {
                    accepted = instance.Plugin.TryRebindHotkey(hotkeyId, canonical);
                }
                catch (Exception ex)
                {
                    RecordExtensionFault(pluginId, "plugin hotkey rebind threw: " + ex.Message);
                    accepted = false;
                }

                if (!accepted && string.Equals(hotkeyId, "default", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        accepted = instance.Plugin.TrySetHotkey(parsed.Modifiers, parsed.Key);
                    }
                    catch (Exception ex)
                    {
                        RecordExtensionFault(pluginId, "legacy hotkey rebind threw: " + ex.Message);
                    }
                }
            }

            if (!accepted)
            {
                return (false, "The plugin does not accept host rebinding.");
            }

            // ② best-effort 通知插件自身回调（不阻断已成功的句柄/宿主重绑）。
            try
            {
                instance.Plugin.TryRebindHotkey(hotkeyId, canonical);
            }
            catch (Exception ex)
            {
                RecordExtensionFault(pluginId, "plugin hotkey rebind notification threw: " + ex.Message);
            }

            // ③ 持久化：按 hotkeyId 各自存手势表，互不覆盖；主热键额外同步 legacy 字段。
            string mapKey = pluginId + "|" + hotkeyId;
            ConfigManager.Current.PluginHotkeyGestures[mapKey] = canonical;
            if (string.Equals(hotkeyId, "open-translator", StringComparison.OrdinalIgnoreCase)
                || string.Equals(hotkeyId, "default", StringComparison.OrdinalIgnoreCase))
            {
                ConfigManager.Current.TranslateHotkeyModifiers = parsed.Modifiers;
                ConfigManager.Current.TranslateHotkeyKey = parsed.Key;
            }

            try { instance.Host?.SettingsStore?.SetValue(hotkeyId, System.Text.Json.JsonSerializer.SerializeToElement(canonical)); } catch { }
            ConfigManager.Save();

            return (true, "");
        }

        /// <summary>指定插件是否已通过宿主 RegisterHotkeyEx 托管了某条热键。</summary>
        public static bool HasRegisteredHostHotkey(string pluginId, string hotkeyId)
        {
            if (!_loadedPlugins.TryGetValue(pluginId, out LoadedPluginInstance? instance))
            {
                return false;
            }
            return instance.Host?.GetRegisteredHotkeys()
                .Any(b => string.Equals(b.Id, hotkeyId, StringComparison.OrdinalIgnoreCase)) ?? false;
        }

        /// <summary>清空指定插件快捷键：立即注销系统/插件热键，并记录为空串以免回退默认值。</summary>
        public static bool ClearPluginHotkey(string pluginId, string hotkeyId)
        {
            if (!_loadedPlugins.TryGetValue(pluginId, out LoadedPluginInstance? instance))
            {
                return false;
            }

            bool isTranslation = string.Equals(pluginId, "SnapFind.Plugin.Translation", StringComparison.OrdinalIgnoreCase);
            bool hasHandle = instance.Host?.GetRegisteredHotkeys()
                .Any(b => string.Equals(b.Id, hotkeyId, StringComparison.OrdinalIgnoreCase)) ?? false;

            if (hasHandle)
            {
                try { instance.Host?.TryRebindHotkey(hotkeyId, ""); } catch { }
            }
            try { instance.Plugin.TryRebindHotkey(hotkeyId, ""); } catch { }

            string mapKey = pluginId + "|" + hotkeyId;
            ConfigManager.Current.PluginHotkeyGestures[mapKey] = "";
            if (isTranslation && (string.Equals(hotkeyId, "open-translator", StringComparison.OrdinalIgnoreCase)
                || string.Equals(hotkeyId, "default", StringComparison.OrdinalIgnoreCase)))
            {
                ConfigManager.Current.TranslateHotkeyModifiers = "";
                ConfigManager.Current.TranslateHotkeyKey = "";
            }

            try { instance.Host?.SettingsStore?.SetValue(hotkeyId, System.Text.Json.JsonSerializer.SerializeToElement("")); } catch { }
            ConfigManager.Save();
            return true;
        }

        /// <summary>恢复指定插件快捷键到清单声明的默认值。</summary>
        public static (bool Ok, string Error) ResetPluginHotkeyToDefault(string pluginId, string hotkeyId)
        {
            if (!_loadedPlugins.TryGetValue(pluginId, out LoadedPluginInstance? instance))
            {
                return (false, "Plugin is not loaded.");
            }

            string defaultGesture = "";
            PluginHotkeyDeclaration? decl = instance.Manifest.Hotkeys?
                .FirstOrDefault(h => string.Equals(h.Id, hotkeyId, StringComparison.OrdinalIgnoreCase));
            if (decl != null)
            {
                defaultGesture = decl.Default ?? "";
            }
            else if (string.Equals(hotkeyId, "default", StringComparison.OrdinalIgnoreCase))
            {
                defaultGesture = instance.Manifest.DefaultHotkey ?? "";
            }

            string mapKey = pluginId + "|" + hotkeyId;
            ConfigManager.Current.PluginHotkeyGestures.Remove(mapKey);

            if (string.IsNullOrWhiteSpace(defaultGesture))
            {
                ClearPluginHotkey(pluginId, hotkeyId);
                return (true, "");
            }

            return TrySetPluginHotkey(pluginId, hotkeyId, defaultGesture);
        }

        private static bool IsReservedCoreGesture(HotkeyGesture gesture)
        {
            bool Matches(string? modifiers, string? key)
            {
                if (string.IsNullOrWhiteSpace(key)) return false;
                string spec = string.IsNullOrWhiteSpace(modifiers) ? key! : modifiers + "," + key;
                return HotkeyGesture.TryParse(spec, out HotkeyGesture core, out _) && core == gesture;
            }

            if (Matches(ConfigManager.Current.HotkeyModifiers, ConfigManager.Current.HotkeyKey)) return true;
            if (Matches(ConfigManager.Current.ControlPanelHotkeyModifiers, ConfigManager.Current.ControlPanelHotkeyKey)) return true;
            // 翻译快捷键属于插件热键，不属于 SnapFind 核心保留集合。
            return false;
        }

        private static void ResolvePluginHotkey(PluginManifest manifest, IPlugin plugin, out string modifiers, out string key)
        {
            modifiers = "";
            key = "";

            if (manifest.Id == "SnapFind.Plugin.Translation")
            {
                modifiers = ConfigManager.Current.TranslateHotkeyModifiers ?? "";
                key = ConfigManager.Current.TranslateHotkeyKey ?? "";
                return;
            }

            try
            {
                modifiers = plugin.CurrentHotkeyModifiers ?? "";
                key = plugin.CurrentHotkeyKey ?? "";
            }
            catch (Exception)
            {
                modifiers = "";
                key = "";
            }

            if (!string.IsNullOrWhiteSpace(modifiers) && !string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            ParseDefaultHotkey(manifest.DefaultHotkey, out string defaultModifiers, out string defaultKey);
            if (string.IsNullOrWhiteSpace(modifiers)) modifiers = defaultModifiers;
            if (string.IsNullOrWhiteSpace(key)) key = defaultKey;
        }

        /// <summary>
        /// 把 "Control,Shift+A" / "Control,Shift,A" 这类默认热键串拆成修饰键与主键。
        /// </summary>
        public static void ParseDefaultHotkey(string? defaultHotkey, out string modifiers, out string key)
        {
            modifiers = "";
            key = "";
            if (string.IsNullOrWhiteSpace(defaultHotkey)) return;

            string[] parts = defaultHotkey.Split(new[] { ',', '+' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                if (part.Length == 0) continue;

                if (i < parts.Length - 1 && IsModifierName(part))
                {
                    modifiers = modifiers.Length == 0 ? part : modifiers + "," + part;
                }
                else
                {
                    key = part;
                }
            }
        }

        private static bool IsModifierName(string name)
        {
            return name.Equals("Control", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Alt", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Shift", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Windows", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Win", StringComparison.OrdinalIgnoreCase);
        }
    }
}
