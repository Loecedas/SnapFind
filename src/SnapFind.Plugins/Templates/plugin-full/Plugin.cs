using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using SnapFind.Plugin.Abstractions;

namespace SnapFind.Plugin.Sample;

/// <summary>
/// 示例插件：一个类同时实现多个能力（文本变换、结果动作、托盘命令、事件订阅、设置 UI、热键）。
/// 不需要全部保留：删掉不用的接口即可，宿主按“实现了哪个接口”自动接入。
/// </summary>
public sealed class SamplePlugin :
    IPlugin,
    ITextTransform,
    IResultAction,
    IPluginCommand,
    IPluginEventSink,
    IUiContribution
{
    private IHostServices _host = null!;
    private SampleConfig _config = new();
    private IHotkeyHandle? _hotkeyHandle;

    // 宽松比较：遗留宿主/系统区域可能给出 "en" 或 "en-GB"，写死 "en-US" 会失效。
    private bool IsEnglish => _host?.Language?.StartsWith("en", StringComparison.OrdinalIgnoreCase) == true;

    public PluginManifest Manifest { get; } = new()
    {
        Id = "SnapFind.Plugin.Sample",
        Name = "示例插件",
        NameEn = "Sample Plugin",
        Version = "1.0.0",
        Entry = "SnapFind.Plugin.Sample.dll",
        ApiVersion = 2
    };

    // ---------- 生命周期 ----------

    public Task InitializeAsync(IHostServices host)
    {
        _host = host;
        _config = host.LoadPluginConfig<SampleConfig>() ?? new SampleConfig();

        // 热键**不在这里注册**：InitializeAsync 只做初始化。
        // 宿主停用插件时只会调 DeactivateAsync，不会碰 InitializeAsync；
        // 若在 Initialize 注册、在 Deactivate 释放，用户"停用再启用"后热键就永久失效了
        // （再也不会有人重新注册）。正确配对是 Activate 注册 / Deactivate 释放。
        host.Log($"初始化完成，数据目录：{host.PluginDataDirectory}");
        return Task.CompletedTask;
    }

    public Task ActivateAsync()
    {
        RegisterHotkey();
        _host.Log("已启用");
        return Task.CompletedTask;
    }

    public Task DeactivateAsync()
    {
        _hotkeyHandle?.Dispose();
        _hotkeyHandle = null;
        _host.Log("已停用");
        return Task.CompletedTask;
    }

    /// <summary>注册（或重新注册）示例热键；Activate 与重绑都走这里，保证只有一份注册。</summary>
    private void RegisterHotkey()
    {
        if (_host == null || !_config.EnableHotkey) return;

        _hotkeyHandle?.Dispose();
        _hotkeyHandle = _host.RegisterHotkeyEx("sample-hotkey", CurrentGesture, OnHotkey);
        if (_hotkeyHandle == null)
        {
            _host.Log("示例热键注册失败（可能被其它程序占用）", LogLevel.Warn);
        }
    }

    /// <summary>当前生效的手势；用户重绑过就以配置为准，不要回落到出厂默认。</summary>
    private string CurrentGesture => string.IsNullOrWhiteSpace(_config.HotkeyGesture)
        ? "Control,Shift+Y"
        : _config.HotkeyGesture;

    public void Dispose()
    {
        _hotkeyHandle?.Dispose();
        _hotkeyHandle = null;
    }

    // ---------- 多热键：设置页展示 / 宿主重绑 ----------

    public IReadOnlyList<PluginHotkeyBinding> GetHotkeys() => new[]
    {
        new PluginHotkeyBinding
        {
            Id = "sample-hotkey",
            // 读配置而不是读句柄：句柄在停用期间是 null，读它会显示成出厂默认
            Gesture = CurrentGesture,
            Description = IsEnglish ? "Capture and copy" : "截图并复制",
            IsRegistered = _hotkeyHandle?.IsRegistered == true || _config.EnableHotkey
        }
    };

    public bool TryRebindHotkey(string id, string gesture)
    {
        if (!string.Equals(id, "sample-hotkey", StringComparison.OrdinalIgnoreCase)) return false;
        if (string.IsNullOrWhiteSpace(gesture)) return false;

        // 顺序很重要：先落盘，再重注册。注册失败也别回滚配置，
        // 否则用户下次进来会看到"按键没变过"，更难查。
        _config.HotkeyGesture = gesture;
        _host.SavePluginConfig(_config);
        RegisterHotkey();

        return _hotkeyHandle?.IsRegistered == true;
    }

    // ---------- 能力：文本变换 ----------

    string ITextTransform.Id => "collapse-spaces";
    string ITextTransform.DisplayName => IsEnglish ? "Collapse extra spaces" : "合并多余空格";
    int ITextTransform.Order => 100;

    public Task<string> TransformAsync(string text, TextTransformContext context)
    {
        // 只在“去掉行内连续空格”这种安全操作上演示；不要在这里做联网等慢操作。
        string cleaned = Regex.Replace(text, @"[ \t]{2,}", " ");
        return Task.FromResult(cleaned);
    }

    // ---------- 能力：结果窗口动作 ----------

    string IResultAction.Id => "copy-upper";
    string IResultAction.DisplayName => IsEnglish ? "Copy as uppercase" : "复制为大写";
    string? IResultAction.Tooltip => IsEnglish ? "Uppercase the current result and copy it" : "把当前结果转成大写并复制到剪贴板";
    bool IResultAction.IsPrimary => true;

    public Task<bool> ExecuteAsync(ResultActionContext context)
    {
        bool ok = _host.SetClipboardText((context.Text ?? "").ToUpperInvariant());
        return Task.FromResult(ok);
    }

    // ---------- 能力：托盘命令 ----------

    string IPluginCommand.Id => "sample-command";
    string IPluginCommand.DisplayName => IsEnglish ? "Sample: capture and copy" : "示例：截图并复制";

    public async Task ExecuteAsync(PluginCommandContext context)
    {
        if (_host.Commands is not { } commands)
        {
            _host.ShowNotification(IsEnglish ? "Sample plugin" : "示例插件", IsEnglish ? "This host does not expose the command bus." : "当前宿主不支持宿主能力总线");
            return;
        }

        try
        {
            // 直接复用宿主截图 + OCR，不再自己实现一遍
            var capture = await commands.CaptureAsync();
            if (capture.Canceled) return;

            await commands.SetClipboardTextAsync(capture.Text);
            _host.ShowNotification("示例插件", $"已截图并复制 {capture.Text.Length} 字");
        }
        catch (UnauthorizedAccessException)
        {
            _host.ShowNotification("示例插件", "缺少 capture / screenshot / clipboard 权限");
        }
    }

    // ---------- 能力：事件订阅 ----------

    public Task OnPluginEventAsync(PluginEvent pluginEvent)
    {
        if (pluginEvent.Kind == PluginEventKind.OcrCompleted)
        {
            _host.Log($"OCR 完成：source={pluginEvent.Source} chars={pluginEvent.Text?.Length ?? 0}");
        }
        return Task.CompletedTask;
    }

    // ---------- 能力：自定义 UI ----------

    public FrameworkElement? CreateOcrPanel(TextBox resultTextBox)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var button = new Button { Content = IsEnglish ? "Count" : "字数", Padding = new Thickness(10, 2, 10, 2) };
        var count = new TextBlock { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) => count.Text = (resultTextBox.Text ?? "").Length.ToString();
        panel.Children.Add(button);
        panel.Children.Add(count);
        return panel;
    }

    public FrameworkElement? CreateSettingsSection() => null; // 卡片正文只留描述 + 权限

    public bool HasSettingsDialog => true;

    public void ShowSettingsDialog()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };

        var enable = new CheckBox
        {
            Content = IsEnglish ? "Enable Control+Shift+Y hotkey" : "启用 Control+Shift+Y 热键",
            IsChecked = _config.EnableHotkey,
            Margin = new Thickness(0, 0, 0, 6)
        };

        var save = new Button { Content = IsEnglish ? "Save" : "保存", Height = 30, Padding = new Thickness(12, 0, 12, 0) };
        save.Click += (_, _) =>
        {
            _config.EnableHotkey = enable.IsChecked == true;
            bool ok = _host.SavePluginConfig(_config);
            if (ok) _host.ShowNotification("示例插件", "设置已保存");
            else _host.ShowNotification("示例插件", "设置保存失败");
        };

        panel.Children.Add(enable);
        panel.Children.Add(save);

        var dialog = new Window
        {
            Title = IsEnglish ? "Settings" : "设置",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new Border { Padding = new Thickness(14), Child = panel }
        };
        dialog.SetResourceReference(Window.BackgroundProperty, "ThemeWindowBg");
        dialog.ShowDialog();
    }

    // ---------- 内部 ----------

    private void OnHotkey()
    {
        _host.ShowNotification("示例插件", "热键被触发（Control+Shift+Y）");
    }

    private sealed class SampleConfig
    {
        public bool EnableHotkey { get; set; } = true;

        /// <summary>
        /// 用户重绑后的手势。**必须自己持久化**：宿主只负责把新键回调给你，
        /// 不会替你写进配置；不存的话重启后热键会悄悄回到出厂默认。
        /// </summary>
        public string HotkeyGesture { get; set; } = "";
    }
}
