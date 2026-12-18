using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using SnapFind.Plugin.Abstractions;

namespace SnapFind
{
    /// <summary>
    /// 宿主服务的真实实现（API v2）：
    /// 插件配置存储、真实热键注册、剪贴板、通知、打开链接、UI 线程调度。
    /// 每个插件实例一个 HostServices；卸载/停用时 <see cref="Dispose"/> 自动释放它注册的热键。
    /// </summary>
    public sealed class HostServices : IHostServices, IDisposable
    {
        private readonly string _pluginId;
        private readonly PluginDataStore _store;
        private readonly PluginSettingsStore _settings;
        private readonly Dictionary<string, HostHotkeyHandle> _hotkeys = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _hotkeyNotifications = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _hotkeyGate = new();
        private bool _disposed;

        public HostServices(string pluginId, string pluginDirectory, IReadOnlyList<string>? permissions = null)
        {
            _pluginId = PluginPathSafety.ToSafeDirectoryName(pluginId);
            PluginDirectory = pluginDirectory;
            var commands = new PluginHostCommands(_pluginId, permissions);
            Commands = commands;
            Tables = commands;

            string root = PluginSettingsStore.GetDefaultRoot(_pluginId);
            _store = new PluginDataStore(root);
            _settings = new PluginSettingsStore(_store, _pluginId);
        }

        public string AppVersion => HostVersion;

        public string PluginDirectory { get; }

        public string PluginsRootDirectory => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins");

        public string ConfigDirectory => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache");

        public string PluginDataDirectory => _store.Root;

        /// <summary>宿主当前界面语言。</summary>
        public string Language => Localization.IsEnglish ? "en-US" : "zh-CN";

        private readonly List<Action> _languageHandlers = new();
        private readonly object _languageGate = new();

        public IDisposable OnLanguageChanged(Action<string> callback)
        {
            if (callback == null) return NoopDisposable.Instance;

            Action handler = () => callback(Language);
            lock (_languageGate) { _languageHandlers.Add(handler); }
            Localization.LanguageChanged += handler;

            return new LanguageSubscription(this, handler);
        }

        private void UnsubscribeLanguage(Action handler)
        {
            Localization.LanguageChanged -= handler;
            lock (_languageGate) { _languageHandlers.Remove(handler); }
        }

        /// <summary>宿主能力总线（截图/OCR/结果窗口/设置页/搜索/暂存片段）。</summary>
        public IHostCommands? Commands { get; }

        /// <summary>表格能力总线（API v3：框选表格 + 文本块坐标）。</summary>
        public IHostTableCommands? Tables { get; }

        /// <summary>宿主版本（来自程序集元数据，不再手写硬编码）。</summary>
        public static string HostVersion
        {
            get
            {
                try
                {
                    // 取“应用入口程序集”的版本（SnapFind.exe，如 3.2.8），而不是 Plugins 类库自身的 1.0.0，
                    // 否则 minAppVersion 校验会拿错误的宿主版本，导致正常插件被判为“宿主版本过低”。
                    Assembly assembly = Assembly.GetEntryAssembly() ?? typeof(HostServices).Assembly;
                    string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                    if (!string.IsNullOrWhiteSpace(informational))
                    {
                        int plus = informational!.IndexOf('+');
                        return plus > 0 ? informational.Substring(0, plus) : informational;
                    }

                    Version? version = assembly.GetName().Version;
                    return version == null ? "0.0.0" : version.ToString(3);
                }
                catch
                {
                    return "0.0.0";
                }
            }
        }

        public void Log(string message, LogLevel level = LogLevel.Info)
        {
            string text = DiagRedactor.Redact(message);
            if (text.Length > 2000) text = text.Substring(0, 2000) + " (truncated)";

            text = "[" + _pluginId + "] " + text;
            if (level == LogLevel.Error) DiagLog.Error("Plugin", text);
            else if (level == LogLevel.Warn) DiagLog.Warn("Plugin", text);
            else if (level == LogLevel.Debug) DiagLog.Info("Plugin", text);
            else DiagLog.Info("Plugin", text);
        }

        public bool RegisterHotkey(string key, Action callback)
        {
            return RegisterHotkeyEx(key, key, callback) != null;
        }

        public IHotkeyHandle? RegisterHotkeyEx(string id, string gesture, Action callback)
        {
            if (_disposed || string.IsNullOrWhiteSpace(id) || callback == null) return null;

            string key = id.Trim();
            HostHotkeyHandle? old;
            lock (_hotkeyGate) { _hotkeys.TryGetValue(key, out old); }
            old?.Dispose();

            if (!HotkeyGesture.TryParse(gesture, out HotkeyGesture parsed, out string parseError))
            {
                Log($"hotkey '{id}' invalid: {parseError}", LogLevel.Warn);
                return null;
            }

            string canonical = parsed.ToString();
            if (!PluginHotkeyRegistry.TryRegister(canonical, callback, out int slot, out string error))
            {
                string reason = PluginHotkeyRegistry.IsReservedByCore(canonical)
                    ? Localization.MsgHotkeyReservedByApp
                    : error;

                Log($"hotkey '{canonical}' not registered: {reason}", LogLevel.Warn);
                NotifyHotkeyConflict(canonical, reason);
                return null;
            }

            var handle = new HostHotkeyHandle(this, key, canonical, callback, slot);
            lock (_hotkeyGate) { _hotkeys[key] = handle; }
            return handle;
        }

        public void UnregisterHotkey(string key)
        {
            HostHotkeyHandle? handle;
            lock (_hotkeyGate)
            {
                if (!_hotkeys.TryGetValue(key ?? "", out handle)) return;
                _hotkeys.Remove(key ?? "");
            }
            handle?.Dispose();
        }

        public IReadOnlyList<PluginHotkeyBinding> GetRegisteredHotkeys()
        {
            List<HostHotkeyHandle> snapshot;
            lock (_hotkeyGate) { snapshot = new List<HostHotkeyHandle>(_hotkeys.Values); }

            return snapshot
                .Select(h => new PluginHotkeyBinding
                {
                    Id = h.Id,
                    Gesture = h.Gesture,
                    IsRegistered = h.IsRegistered
                })
                .ToList();
        }

        public bool TryRebindHotkey(string id, string gesture)
        {
            HostHotkeyHandle? handle;
            lock (_hotkeyGate) { _hotkeys.TryGetValue(id ?? "", out handle); }
            return handle?.TryRebind(gesture) ?? false;
        }

        internal void RemoveHandle(string id, HostHotkeyHandle handle)
        {
            lock (_hotkeyGate)
            {
                if (_hotkeys.TryGetValue(id, out HostHotkeyHandle? current) && ReferenceEquals(current, handle))
                {
                    _hotkeys.Remove(id);
                }
            }
        }

        /// <summary>
        /// 热键注册失败时只记日志，不再弹系统通知：
        /// 插件卡片的热键行已经用「未注册（冲突）」表达了同一件事，
        /// 再叠一条右下角 toast 会和导入提示互相打架（一条说已就绪、一条说未生效）。
        /// 同一插件+手势只记一次，避免刷屏。
        /// </summary>
        private void NotifyHotkeyConflict(string gesture, string reason)
        {
            lock (_hotkeyGate)
            {
                if (!_hotkeyNotifications.Add(gesture + "|" + reason)) return;
            }

            Log($"Hotkey conflict: plugin {_pluginId} could not register {gesture} — {reason}", LogLevel.Warn);
        }

        public T? LoadPluginConfig<T>(string name = "config")
        {
            return _store.Load<T>(name);
        }

        public bool SavePluginConfig<T>(T value, string name = "config")
        {
            return _store.Save(value, name);
        }

        /// <summary>
        /// 声明式设置的存储（宿主统一设置外壳与插件共用同一份）。
        /// 普通值在 settings.json，密钥在 DPAPI 加密的 secrets.bin。
        /// </summary>
        public PluginSettingsStore SettingsStore => _settings;

        public T? GetSetting<T>(string key)
        {
            // 只读已存值；没存过时返回 default。
            // 「没存过 → 用 schema 里的 default」由设置外壳负责（它持有清单），
            // 避免插件在本方法里越权访问 manifest。
            return _settings.GetValue<T>(key);
        }

        public bool SetSetting<T>(string key, T value)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;

            try
            {
                JsonElement element = JsonSerializer.SerializeToElement(value);
                bool saved = _settings.SetValue(key, element);
                if (!saved) Log($"setting '{key}' write failed", LogLevel.Warn);
                return saved;
            }
            catch (Exception ex)
            {
                Log($"setting '{key}' write failed: {ex.Message}", LogLevel.Warn);
                return false;
            }
        }

        public string? GetSecret(string key)
        {
            return _settings.GetSecret(key);
        }

        public bool HasSecret(string key)
        {
            return _settings.HasSecret(key);
        }

        public bool SetSecret(string key, string? value)
        {
            return _settings.SetSecret(key, value);
        }

        public bool ClearSecret(string key)
        {
            return _settings.ClearSecret(key);
        }

        public bool SetClipboardText(string text)
        {
            try { return ClipboardHelper.SetText(text); }
            catch (Exception ex)
            {
                Log("clipboard write failed: " + ex.Message, LogLevel.Warn);
                return false;
            }
        }

        public void ShowNotification(string title, string message)
        {
            try { AppNotifications.Show(title, message); } catch { }
        }

        public void OpenUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;

            try
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return;
                if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != "mailto")
                {
                    Log($"blocked non-web URL scheme: {uri.Scheme}", LogLevel.Warn);
                    return;
                }

                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Log("open url failed: " + ex.Message, LogLevel.Warn);
            }
        }

        public void RunOnUiThread(Action action)
        {
            if (action == null) return;

            try
            {
                System.Windows.Application? app = System.Windows.Application.Current;
                if (app == null || app.Dispatcher.HasShutdownStarted)
                {
                    return;
                }

                if (app.Dispatcher.CheckAccess())
                {
                    action();
                }
                else
                {
                    app.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try { action(); }
                        catch (Exception ex) { Log("UI callback threw: " + ex.Message, LogLevel.Error); }
                    }));
                }
            }
            catch (Exception ex)
            {
                Log("RunOnUiThread failed: " + ex.Message, LogLevel.Warn);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            List<HostHotkeyHandle> handles;
            lock (_hotkeyGate)
            {
                handles = new List<HostHotkeyHandle>(_hotkeys.Values);
                _hotkeys.Clear();
            }

            foreach (HostHotkeyHandle handle in handles)
            {
                try { handle.Dispose(); } catch { }
            }

            List<Action> languageHandlers;
            lock (_languageGate)
            {
                languageHandlers = new List<Action>(_languageHandlers);
                _languageHandlers.Clear();
            }
            foreach (Action handler in languageHandlers)
            {
                try { Localization.LanguageChanged -= handler; } catch { }
            }
        }

        private sealed class LanguageSubscription : IDisposable
        {
            private HostServices? _owner;
            private Action? _handler;

            public LanguageSubscription(HostServices owner, Action handler)
            {
                _owner = owner;
                _handler = handler;
            }

            public void Dispose()
            {
                HostServices? owner = _owner;
                Action? handler = _handler;
                _owner = null;
                _handler = null;
                if (owner != null && handler != null) owner.UnsubscribeLanguage(handler);
            }
        }

        /// <summary>单个插件热键句柄：重绑失败会恢复旧手势。</summary>
        internal sealed class HostHotkeyHandle : IHotkeyHandle
        {
            private readonly HostServices _owner;
            private readonly Action _callback;
            private int _slotId;
            private string _gesture;

            public HostHotkeyHandle(HostServices owner, string id, string gesture, Action callback, int slotId)
            {
                _owner = owner;
                Id = id;
                _gesture = gesture;
                _callback = callback;
                _slotId = slotId;
            }

            public string Id { get; }
            public string Gesture => _gesture;
            public bool IsRegistered => _slotId != 0 && PluginHotkeyRegistry.IsRegistered(_slotId);

            public bool TryRebind(string gesture)
            {
                if (string.IsNullOrWhiteSpace(gesture))
                {
                    int slotToFree = _slotId;
                    _slotId = 0;
                    _gesture = "";
                    if (slotToFree != 0) PluginHotkeyRegistry.Unregister(slotToFree);
                    return true;
                }

                if (!HotkeyGesture.TryParse(gesture, out HotkeyGesture parsed, out string parseError))
                {
                    _owner.Log($"hotkey rebind invalid: {parseError}", LogLevel.Warn);
                    return false;
                }

                string canonical = parsed.ToString();
                if (IsRegistered && string.Equals(canonical, _gesture, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                int oldSlot = _slotId;
                if (oldSlot != 0) PluginHotkeyRegistry.Unregister(oldSlot);
                _slotId = 0;

                if (PluginHotkeyRegistry.TryRegister(canonical, _callback, out int newSlot, out string error))
                {
                    _slotId = newSlot;
                    _gesture = canonical;
                    return true;
                }

                // 恢复旧手势，避免“改键失败后热键彻底失效”
                if (!string.IsNullOrWhiteSpace(_gesture)
                    && PluginHotkeyRegistry.TryRegister(_gesture, _callback, out int restored, out _))
                {
                    _slotId = restored;
                }

                _owner.Log($"hotkey rebind to '{canonical}' failed: {error}", LogLevel.Warn);
                return false;
            }

            public void Dispose()
            {
                int slot = _slotId;
                _slotId = 0;
                if (slot != 0) PluginHotkeyRegistry.Unregister(slot);
                _owner.RemoveHandle(Id, this);
            }
        }
    }
}