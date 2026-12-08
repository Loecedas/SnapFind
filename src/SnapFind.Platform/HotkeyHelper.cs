using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using SnapFind.Plugin.Abstractions;

namespace SnapFind
{
    public class HotkeyHelper : IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_ID_SCREENSHOT = 9000;
        private const int HOTKEY_ID_CONTROLPANEL = 9001;

        // 插件热键保留段：9100–9599（500 个槽位），与核心热键互不覆盖。
        private const int HOTKEY_ID_PLUGIN_BASE = 9100;
        private const int HOTKEY_ID_PLUGIN_MAX = 9599;
        private readonly Dictionary<int, Action> _pluginHotkeys = new();
        private readonly HashSet<string> _coreGestures = new(StringComparer.OrdinalIgnoreCase);
        private readonly object _pluginHotkeyGate = new();
        private int _nextPluginHotkeyId = HOTKEY_ID_PLUGIN_BASE;

        private IntPtr _hWnd;
        private HwndSource? _hwndSource;
        private Action? _onScreenshotPressed;
        private Action? _onControlPanelPressed;

        public bool ScreenshotHotkeyRegistered { get; private set; }

        public bool ControlPanelHotkeyRegistered { get; private set; }

        /// <summary>最近一次注册的完整结果（只读快照，诊断用）。</summary>
        public HotkeyRegistrationResult LastResult { get; private set; } = HotkeyRegistrationResult.None;

        public HotkeyRegistrationResult Register(Window window,
                            string? modifiersStr, string? keyStr, Action onScreenshotPressed,
                            string? cpModifiersStr, string? cpKeyStr, Action onControlPanelPressed)
        {
            return RegisterCore(() => new WindowInteropHelper(window).EnsureHandle(),
                modifiersStr, keyStr, onScreenshotPressed,
                cpModifiersStr, cpKeyStr, onControlPanelPressed);
        }

        public HotkeyRegistrationResult Register(IntPtr hwnd,
                            string? modifiersStr, string? keyStr, Action onScreenshotPressed,
                            string? cpModifiersStr, string? cpKeyStr, Action onControlPanelPressed)
        {
            return RegisterCore(() => hwnd,
                modifiersStr, keyStr, onScreenshotPressed,
                cpModifiersStr, cpKeyStr, onControlPanelPressed);
        }

        private HotkeyRegistrationResult RegisterCore(Func<IntPtr> resolveHandle,
                            string? modifiersStr, string? keyStr, Action onScreenshotPressed,
                            string? cpModifiersStr, string? cpKeyStr, Action onControlPanelPressed)
        {
            _onScreenshotPressed = onScreenshotPressed;
            _onControlPanelPressed = onControlPanelPressed;

            // 三个标志位必须在每次注册前归零：它们是本次注册的结果，不是历史记录。
            ScreenshotHotkeyRegistered = false;
            ControlPanelHotkeyRegistered = false;
            LastResult = HotkeyRegistrationResult.None;

            if (_hWnd == IntPtr.Zero)
            {
                _hWnd = resolveHandle();

                _hwndSource = HwndSource.FromHwnd(_hWnd);
                _hwndSource?.AddHook(WndProc);
            }
            else
            {
                // Just unregister the old hotkeys, keeping window and hook alive
                UnregisterHotKey(_hWnd, HOTKEY_ID_SCREENSHOT);
                UnregisterHotKey(_hWnd, HOTKEY_ID_CONTROLPANEL);
            }

            bool screenshotRequested = !string.IsNullOrWhiteSpace(keyStr);
            bool panelRequested = !string.IsNullOrWhiteSpace(cpKeyStr);

            // 核心热键只有截图与控制中心；插件热键（包括翻译）走 9100+ 段。
            UpdateCoreGestures(modifiersStr, keyStr, cpModifiersStr, cpKeyStr, null, null);

            bool ok1 = !screenshotRequested || RegisterCoreHotkey(HOTKEY_ID_SCREENSHOT, "screenshot", modifiersStr, keyStr);
            bool ok2 = !panelRequested || RegisterCoreHotkey(HOTKEY_ID_CONTROLPANEL, "controlPanel", cpModifiersStr, cpKeyStr);

            // 这两个属性表示“此刻真的注册着”，被禁用的热键永远是 false。
            ScreenshotHotkeyRegistered = screenshotRequested && ok1;
            ControlPanelHotkeyRegistered = panelRequested && ok2;

            LastResult = new HotkeyRegistrationResult(ok1, ok2, false, false, screenshotRequested, panelRequested);

            try { DiagLog.Info("Hotkey", LastResult.Describe()); } catch { }

            return LastResult;
        }

        private bool RegisterCoreHotkey(int id, string label, string? modifiersStr, string? keyStr)
        {
            if (!HotkeyCombo.TryBuild(modifiersStr, keyStr, out uint modifiers, out uint vk))
            {
                try { DiagLog.Warn("Hotkey", $"{label} hotkey rejected: mods='{modifiersStr}' key='{keyStr}'"); } catch { }
                return false;
            }

            if (RegisterHotKey(_hWnd, id, modifiers, vk)) return true;

            int error = Marshal.GetLastWin32Error();
            try { DiagLog.Warn("Hotkey", $"{label} hotkey register failed mods=0x{modifiers:X} vk=0x{vk:X} err={error}"); } catch { }
            return false;
        }

        public void Unregister()
        {
            if (_hWnd != IntPtr.Zero)
            {
                UnregisterHotKey(_hWnd, HOTKEY_ID_SCREENSHOT);
                UnregisterHotKey(_hWnd, HOTKEY_ID_CONTROLPANEL);
            }

            // 注销后不得保留“已注册”的陈旧状态，否则诊断报告会误报。
            // 注意：这里只释放核心热键，插件热键由各自 HostServices 在卸载/停用时释放，
            // 否则每次保存设置重注册都会静默弄丢插件热键。
            ScreenshotHotkeyRegistered = false;
            ControlPanelHotkeyRegistered = false;
            LastResult = HotkeyRegistrationResult.None;
        }

        /// <summary>
        /// 注册一个插件热键。语法见 <see cref="HotkeyGesture"/>（如 "Control,Shift+D"）。
        /// 返回 false 时 error 说明原因（语法错误 / 宿主未就绪 / 被占用 / 槽位耗尽）。
        /// </summary>
        /// <summary>把 Win32 热键调用切到拥有窗口的 UI 线程执行（跨线程注册会被系统拒绝）。</summary>
        private bool RunOnUi(Func<bool> action)
        {
            if (_hwndSource == null || _hwndSource.Dispatcher.CheckAccess()) return action();
            return _hwndSource.Dispatcher.Invoke(action);
        }

        public bool TryRegisterExtra(string gestureString, Action callback, out int id, out string error)
        {
            id = 0;
            error = "";

            if (callback == null)
            {
                error = "Callback is required.";
                return false;
            }

            if (!HotkeyGesture.TryParse(gestureString, out HotkeyGesture gesture, out string parseError))
            {
                error = parseError;
                return false;
            }

            // 用 WPF Key 枚举做二次校验，绝不像旧实现那样“解析失败就回退到 S 键”。
            if (!Enum.TryParse<Key>(gesture.Key, ignoreCase: true, out Key key) || key == Key.None)
            {
                error = $"Unsupported key '{gesture.Key}'.";
                return false;
            }

            // 插件不得占用 SnapFind 自身的截图/控制中心/翻译热键。
            lock (_pluginHotkeyGate)
            {
                if (_coreGestures.Contains(gesture.ToString()))
                {
                    error = "This hotkey is reserved by SnapFind.";
                    return false;
                }
            }

            lock (_pluginHotkeyGate)
            {
                if (_hWnd == IntPtr.Zero)
                {
                    error = "Hotkey host is not ready yet.";
                    return false;
                }

                int slot = _nextPluginHotkeyId;
                bool found = false;
                for (int i = 0; i <= HOTKEY_ID_PLUGIN_MAX - HOTKEY_ID_PLUGIN_BASE; i++)
                {
                    if (!_pluginHotkeys.ContainsKey(slot))
                    {
                        found = true;
                        break;
                    }
                    slot = slot >= HOTKEY_ID_PLUGIN_MAX ? HOTKEY_ID_PLUGIN_BASE : slot + 1;
                }

                if (!found)
                {
                    error = "No plugin hotkey slots left.";
                    return false;
                }

                uint modifiers = HotkeyCombo.ParseModifiers(gesture.Modifiers);
                uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);

                // RegisterHotKey 必须由拥有窗口的 UI 线程调用，跨线程注册会被拒（Win32 1408）。
                // 插件激活是在后台线程上同步进行的，UI 线程此时正等着它返回，
                // 所以绝不能在这里 Invoke 等待（会死锁）；改为把注册排到 UI 线程队列里异步执行。
                if (_hwndSource != null && !_hwndSource.Dispatcher.CheckAccess())
                {
                    _pluginHotkeys[slot] = callback;
                    _nextPluginHotkeyId = slot >= HOTKEY_ID_PLUGIN_MAX ? HOTKEY_ID_PLUGIN_BASE : slot + 1;
                    id = slot;

                    IntPtr hwnd = _hWnd;
                    int targetSlot = slot;
                    string label = gesture.ToString();
                    HwndSource source = _hwndSource;
                    source.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (RegisterHotKey(hwnd, targetSlot, modifiers, vk))
                        {
                            try { DiagLog.Info("Hotkey", $"plugin hotkey registered id={targetSlot} gesture={label}"); } catch { }
                        }
                        else
                        {
                            int lateErr = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                            lock (_pluginHotkeyGate) { _pluginHotkeys.Remove(targetSlot); }
                            try { DiagLog.Warn("Hotkey", $"deferred register failed id={targetSlot} gesture={label} err={lateErr}"); } catch { }
                        }
                    }));

                    return true;
                }

                int err = 0;
                bool ok = RunOnUi(() =>
                {
                    bool registered = RegisterHotKey(_hWnd, slot, modifiers, vk);
                    err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                    return registered;
                });

                if (!ok)
                {
                    error = err == 1409
                        ? "The hotkey is already used by another application."
                        : $"RegisterHotKey failed (Win32 error {err}).";
                    try { DiagLog.Warn("Hotkey", $"extra register failed id={slot} gesture={gesture} mods=0x{modifiers:X} vk=0x{vk:X} err={err} uiThread={_hwndSource?.Dispatcher.CheckAccess()}"); } catch { }
                    return false;
                }

                _pluginHotkeys[slot] = callback;
                _nextPluginHotkeyId = slot >= HOTKEY_ID_PLUGIN_MAX ? HOTKEY_ID_PLUGIN_BASE : slot + 1;
                id = slot;
                try { DiagLog.Info("Hotkey", $"plugin hotkey registered id={slot} gesture={gesture}"); } catch { }
                return true;
            }
        }

        public void UnregisterExtra(int id)
        {
            lock (_pluginHotkeyGate)
            {
                if (!_pluginHotkeys.Remove(id)) return;
                if (_hWnd != IntPtr.Zero)
                {
                    // 注销同样不能阻塞等待：排到 UI 线程队列即可（随后注册会用新槽位）。
                    IntPtr hwnd = _hWnd;
                    int target = id;
                    if (_hwndSource != null && !_hwndSource.Dispatcher.CheckAccess())
                    {
                        _hwndSource.Dispatcher.BeginInvoke(new Action(() => UnregisterHotKey(hwnd, target)));
                    }
                    else
                    {
                        UnregisterHotKey(hwnd, target);
                    }
                }
                try { DiagLog.Info("Hotkey", $"plugin hotkey released id={id}"); } catch { }
            }
        }

        /// <summary>该插件热键槽位当前是否真的注册着（可能被核心热键释放）。</summary>
        public bool IsExtraRegistered(int id)
        {
            lock (_pluginHotkeyGate) { return _pluginHotkeys.ContainsKey(id); }
        }

        /// <summary>该手势是否被 SnapFind 自身的核心热键保留。</summary>
        public bool IsCoreGesture(string gestureString)
        {
            if (!HotkeyGesture.TryParse(gestureString, out HotkeyGesture gesture, out _)) return false;
            lock (_pluginHotkeyGate) { return _coreGestures.Contains(gesture.ToString()); }
        }

        private void UpdateCoreGestures(
            string? screenshotMods, string? screenshotKey,
            string? panelMods, string? panelKey,
            string? translateMods, string? translateKey)
        {
            var gestures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddCoreGesture(gestures, screenshotMods, screenshotKey);
            AddCoreGesture(gestures, panelMods, panelKey);
            AddCoreGesture(gestures, translateMods, translateKey);

            lock (_pluginHotkeyGate)
            {
                _coreGestures.Clear();
                foreach (string gesture in gestures) _coreGestures.Add(gesture);
            }
        }

        private static void AddCoreGesture(HashSet<string> gestures, string? modifiers, string? key)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            string spec = string.IsNullOrWhiteSpace(modifiers) ? key! : modifiers + "," + key;
            if (HotkeyGesture.TryParse(spec, out HotkeyGesture gesture, out _))
            {
                gestures.Add(gesture.ToString());
            }
        }

        /// <summary>核心热键优先：释放与核心手势冲突的插件热键槽位。</summary>
        private void ReleasePluginHotkeysConflictingWithCore()
        {
            // 保留方法以兼容旧行为；当前策略是“核心键被插件占用时注册失败并回滚”，
            // 不再静默释放插件热键。
        }

        private void UnregisterAllExtra()
        {
            lock (_pluginHotkeyGate)
            {
                if (_hWnd != IntPtr.Zero)
                {
                    foreach (int id in _pluginHotkeys.Keys)
                    {
                        UnregisterHotKey(_hWnd, id);
                    }
                }
                _pluginHotkeys.Clear();
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HOTKEY_ID_SCREENSHOT)
                {
                    _onScreenshotPressed?.Invoke();
                    handled = true;
                }
                else if (id == HOTKEY_ID_CONTROLPANEL)
                {
                    try { _onControlPanelPressed?.Invoke(); }
                    catch (Exception ex) { try { DiagLog.Error("Hotkey", "control panel hotkey threw", ex); } catch { } }
                    handled = true;
                }
                else
                {
                    Action? pluginCallback = null;
                    lock (_pluginHotkeyGate)
                    {
                        _pluginHotkeys.TryGetValue(id, out pluginCallback);
                    }

                    if (pluginCallback != null)
                    {
                        try { pluginCallback(); }
                        catch (Exception ex)
                        {
                            try { DiagLog.Error("Hotkey", $"plugin hotkey {id} threw", ex); } catch { }
                        }
                        handled = true;
                    }
                }
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            UnregisterAllExtra();
            Unregister();
            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource.Dispose();
                _hwndSource = null;
            }
            _hWnd = IntPtr.Zero;
        }
    }
}
