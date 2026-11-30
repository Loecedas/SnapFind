using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using SnapFind.Plugin.Abstractions;

namespace SnapFind.Plugin.Testing
{
    /// <summary>
    /// 测试用宿主：把 IHostServices 变成可观察、可断言的对象。
    ///
    /// 只实现 IHostServices 的 7 个必需成员 —— 其余成员在契约里都有默认实现，
    /// 这正是「只增不改」的兼容策略带来的好处：插件针对 v1 编的，在 v2 宿主上照样能加载。
    ///
    /// 每一项副作用都被记下来，测试直接断言，不需要弹窗、不需要看日志：
    /// <see cref="Logs"/> / <see cref="Notifications"/> / <see cref="OpenedUrls"/> /
    /// <see cref="Clipboard"/> / <see cref="RegisteredHotkeys"/> / <see cref="SavedConfigs"/>。
    /// </summary>
    public sealed class TestHostServices : IHostServices, IDisposable
    {
        private readonly string _root;
        private readonly List<Action<string>> _languageHandlers = new();
        private readonly object _gate = new();
        private readonly TestHostCommands _commands;

        public TestHostServices(
            string? rootDirectory = null,
            IEnumerable<string>? permissions = null,
            string language = "zh-CN")
        {
            _root = rootDirectory ?? Path.Combine(Path.GetTempPath(), "snapfind-pth", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            Permissions = new HashSet<string>(permissions ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            Language = language;
            _commands = new TestHostCommands(this);
        }

        /// <summary>工作目录（插件目录 / 配置 / 数据都落在这下面，测试结束随临时目录一起删）。</summary>
        public string Root => _root;

        public HashSet<string> Permissions { get; }

        public string Language { get; private set; }

        public List<string> Logs { get; } = new();

        public List<string> Notifications { get; } = new();

        public List<string> OpenedUrls { get; } = new();

        public List<string> RegisteredHotkeys { get; } = new();

        /// <summary>写过的配置名（配合 <see cref="ReadConfigFile"/> 断言"真的落盘了"）。</summary>
        public List<string> SavedConfigs { get; } = new();

        public string? Clipboard { get; private set; }

        /// <summary>最后一次 SetClipboardTableAsync 写入的 TSV（便于断言双格式复制）。</summary>
        public string? LastTableTsv => _commands.LastTableTsv;

        /// <summary>最后一次 SetClipboardTableAsync 写入的 HTML（null = 无格式复制）。</summary>
        public string? LastTableHtml => _commands.LastTableHtml;

        public bool Disposed { get; private set; }

        // ───────────────────────── IHostServices ─────────────────────────

        public string AppVersion => "3.0.0.0";

        public string PluginDirectory => Path.Combine(_root, "plugin");

        public string PluginsRootDirectory => Path.Combine(_root, "plugins");

        public string ConfigDirectory => Path.Combine(_root, "config");

        public string PluginDataDirectory => Path.Combine(_root, "data");

        public void Log(string message, LogLevel level = LogLevel.Info)
        {
            lock (_gate) { Logs.Add($"[{level}] {message}"); }
        }

        public bool RegisterHotkey(string key, Action callback)
        {
            lock (_gate) { if (!RegisteredHotkeys.Contains(key)) RegisteredHotkeys.Add(key); }
            HotkeyCallbacks[key] = callback;
            return true;
        }

        public void UnregisterHotkey(string key)
        {
            lock (_gate)
            {
                RegisteredHotkeys.Remove(key);
                HotkeyCallbacks.Remove(key);
            }
        }

        public Dictionary<string, Action> HotkeyCallbacks { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>注册的热键句柄（id → 句柄），用于断言"停用后真的反注册了"。</summary>
        public Dictionary<string, TestHotkeyHandle> HotkeyHandles { get; } = new(StringComparer.OrdinalIgnoreCase);

        public IHotkeyHandle? RegisterHotkeyEx(string id, string gesture, Action callback)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(gesture)) return null;
            var handle = new TestHotkeyHandle(this, id, gesture);
            lock (_gate) { HotkeyHandles[id] = handle; }
            HotkeyCallbacks[gesture] = callback;
            return handle;
        }

        public IReadOnlyList<PluginHotkeyBinding> GetRegisteredHotkeys()
        {
            lock (_gate)
            {
                return HotkeyHandles.Values
                    .Select(h => new PluginHotkeyBinding { Id = h.Id, Gesture = h.Gesture, IsRegistered = h.IsRegistered })
                    .ToArray();
            }
        }

        /// <summary>按声明的默认手势触发一次热键回调（模拟用户按键）。</summary>
        public bool PressHotkey(string gestureOrId)
        {
            Action? callback = null;
            lock (_gate)
            {
                if (HotkeyCallbacks.TryGetValue(gestureOrId, out callback)) { }
                else if (HotkeyHandles.TryGetValue(gestureOrId, out var handle))
                    HotkeyCallbacks.TryGetValue(handle.Gesture, out callback);
            }
            if (callback == null) return false;
            callback();
            return true;
        }

        public T? LoadPluginConfig<T>(string name = "config") => ReadConfig<T>(name);

        public bool SavePluginConfig<T>(T value, string name = "config")
        {
            string path = ConfigPath(name);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, JsonSerializer.Serialize(value, JsonOptions));
                lock (_gate) { if (!SavedConfigs.Contains(name)) SavedConfigs.Add(name); }
                return true;
            }
            catch (Exception ex)
            {
                Log($"config write failed ({name}): {ex.Message}", LogLevel.Error);
                return false;
            }
        }

        public bool SetClipboardText(string text)
        {
            Clipboard = text;
            return true;
        }

        public void ShowNotification(string title, string message)
        {
            lock (_gate) { Notifications.Add(title + ": " + message); }
        }

        public void OpenUrl(string url)
        {
            lock (_gate) { OpenedUrls.Add(url); }
        }

        public void RunOnUiThread(Action action) => action();

        public IHostCommands? Commands => _commands;

        public IHostTableCommands? Tables => _commands;

        public IDisposable OnLanguageChanged(Action<string> callback)
        {
            lock (_gate) { _languageHandlers.Add(callback); }
            return new Unsubscriber(() =>
            {
                lock (_gate) { _languageHandlers.Remove(callback); }
            });
        }

        // ───────────────────────── 测试辅助 ─────────────────────────

        /// <summary>模拟用户在设置里切换语言：触发所有订阅者，并让之后读到的是新语言。</summary>
        public void SetLanguage(string language)
        {
            Language = language;
            Action<string>[] handlers;
            lock (_gate) { handlers = _languageHandlers.ToArray(); }
            foreach (Action<string> handler in handlers)
            {
                try { handler(language); } catch (Exception ex) { Log($"language handler threw: {ex.Message}", LogLevel.Error); }
            }
        }

        public string ConfigPath(string name = "config") =>
            Path.Combine(ConfigDirectory, name + ".json");

        public string? ReadConfigFile(string name = "config")
            => File.Exists(ConfigPath(name)) ? File.ReadAllText(ConfigPath(name)) : null;

        private T? ReadConfig<T>(string name)
        {
            string path = ConfigPath(name);
            if (!File.Exists(path)) return default;
            try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions); }
            catch (Exception ex)
            {
                // 读失败 = 未知，不是"没有配置"。这里记下来，别让它静默变成 default。
                Log($"config read failed ({name}): {ex.Message}", LogLevel.Warn);
                return default;
            }
        }

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        public void Dispose() => Disposed = true;

        private sealed class Unsubscriber : IDisposable
        {
            private readonly Action _action;
            public Unsubscriber(Action action) => _action = action;
            public void Dispose() => _action();
        }
    }

    /// <summary>测试用热键句柄：真的会"反注册"和"重绑失败回退"，不是永远返回 true。</summary>
    public sealed class TestHotkeyHandle : IHotkeyHandle
    {
        private readonly TestHostServices _host;

        public TestHotkeyHandle(TestHostServices host, string id, string gesture)
        {
            _host = host;
            Id = id;
            Gesture = gesture;
            IsRegistered = true;
        }

        public string Id { get; }

        public string Gesture { get; private set; }

        public bool IsRegistered { get; private set; }

        /// <summary>下一次 TryRebind 是否应失败（用来测"失败要保留原手势"这条契约）。</summary>
        public bool FailNextRebind { get; set; }

        public bool TryRebind(string gesture)
        {
            if (FailNextRebind) return false;
            if (string.IsNullOrWhiteSpace(gesture)) return false;
            Gesture = gesture;
            return true;
        }

        public void Dispose()
        {
            IsRegistered = false;
            _host.HotkeyCallbacks.Remove(Gesture);
        }
    }

    /// <summary>
    /// 测试用 <see cref="IHostCommands"/>：权限检查与真实宿主一致（未声明就抛），
    /// 截图/识别等无法在测试里真的执行的动作返回可预期的假数据。
    /// </summary>
    internal sealed class TestHostCommands : IHostCommands, IHostTableCommands
    {
        private readonly TestHostServices _host;

        public TestHostCommands(TestHostServices host) => _host = host;

        /// <summary>测试里让 CaptureAsync 返回的文本；null 表示"用户取消"。</summary>
        public string? NextCaptureText { get; set; } = "captured text";

        /// <summary>测试里让 CaptureTableAsync 返回的文本；null 表示"用户取消"。</summary>
        public string? NextCaptureTableText { get; set; } = "captured table";

        /// <summary>测试里让 CaptureTableAsync 返回的块坐标。</summary>
        public IReadOnlyList<OcrTextBlock> NextCaptureBlocks { get; set; } = Array.Empty<OcrTextBlock>();

        /// <summary>测试里让 CaptureTableAsync 返回的 BlocksAvailable。</summary>
        public bool NextCaptureBlocksAvailable { get; set; } = true;

        /// <summary>测试里让 RecognizeBlocksAsync 返回的文本。</summary>
        public string NextRecognizeText { get; set; } = "recognized blocks";

        /// <summary>测试里让 RecognizeBlocksAsync 返回的块坐标。</summary>
        public IReadOnlyList<OcrTextBlock> NextRecognizeBlocks { get; set; } = Array.Empty<OcrTextBlock>();

        /// <summary>测试里让 RecognizeBlocksAsync 返回的 BlocksAvailable。</summary>
        public bool NextRecognizeBlocksAvailable { get; set; } = true;

        /// <summary>最后一次 SetClipboardTableAsync 写入的 TSV。</summary>
        public string? LastTableTsv { get; private set; }

        /// <summary>最后一次 SetClipboardTableAsync 写入的 HTML。</summary>
        public string? LastTableHtml { get; private set; }

        public List<string> AskedToOpenSettings { get; } = new();

        public List<string> AskedToSearch { get; } = new();

        public List<string> ShownResults { get; } = new();

        private void Require(string permission)
        {
            if (!_host.Permissions.Contains(permission))
                throw new UnauthorizedAccessException($"插件未声明 \"{permission}\" 权限");
        }

        public Task<CaptureResult> CaptureAsync(System.Threading.CancellationToken cancellationToken = default)
        {
            Require(PluginPermissions.Capture);
            Require(PluginPermissions.Screenshot);
            if (NextCaptureText == null)
                return Task.FromResult(new CaptureResult { Canceled = true });
            return Task.FromResult(new CaptureResult { Text = NextCaptureText, PngImage = Array.Empty<byte>() });
        }

        public Task<TableCaptureResult> CaptureTableAsync(System.Threading.CancellationToken cancellationToken = default)
        {
            Require(PluginPermissions.Capture);
            Require(PluginPermissions.Screenshot);
            if (NextCaptureTableText == null)
                return Task.FromResult(new TableCaptureResult { Canceled = true });
            return Task.FromResult(new TableCaptureResult
            {
                Text = NextCaptureTableText,
                PngImage = Array.Empty<byte>(),
                Blocks = NextCaptureBlocks,
                BlocksAvailable = NextCaptureBlocksAvailable
            });
        }

        public Task<OcrBlockResult> RecognizeBlocksAsync(byte[] pngImage, System.Threading.CancellationToken cancellationToken = default)
        {
            Require(PluginPermissions.Ocr);
            return Task.FromResult(new OcrBlockResult
            {
                Text = NextRecognizeText,
                Blocks = NextRecognizeBlocks,
                BlocksAvailable = NextRecognizeBlocksAvailable
            });
        }

        public Task<bool> SetClipboardTableAsync(string tsv, string? html, System.Threading.CancellationToken cancellationToken = default)
        {
            Require(PluginPermissions.Clipboard);
            LastTableTsv = tsv;
            LastTableHtml = html;
            return Task.FromResult(true);
        }

        public Task<string> RecognizeAsync(byte[] pngImage, System.Threading.CancellationToken cancellationToken = default)
        {
            Require(PluginPermissions.Ocr);
            return Task.FromResult("");
        }

        public Task ShowResultAsync(string text)
        {
            Require(PluginPermissions.Ui);
            ShownResults.Add(text);
            return Task.CompletedTask;
        }

        public Task OpenSettingsAsync(string tab = "general")
        {
            Require(PluginPermissions.Ui);
            AskedToOpenSettings.Add(tab);
            return Task.CompletedTask;
        }

        public Task<bool> OpenSearchAsync(string query)
        {
            Require(PluginPermissions.Search);
            AskedToSearch.Add(query);
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<string>> GetStagedTextsAsync()
        {
            Require(PluginPermissions.Capture);
            return Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
        }

        public Task<string?> GetClipboardTextAsync()
        {
            Require(PluginPermissions.Clipboard);
            return Task.FromResult<string?>(_host.Clipboard);
        }

        public Task<bool> SetClipboardTextAsync(string text)
        {
            Require(PluginPermissions.Clipboard);
            return Task.FromResult(_host.SetClipboardText(text));
        }

        public Task ShowNotificationAsync(string title, string message)
        {
            Require(PluginPermissions.Notifications);
            _host.ShowNotification(title, message);
            return Task.CompletedTask;
        }
    }
}
