using System;
using System.Collections.Generic;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 宿主提供给插件的服务。API v2 新增成员一律带默认实现，
/// 保证旧插件（针对 v1 编译）在新宿主上仍可加载。
/// </summary>
public interface IHostServices
{
    string AppVersion { get; }
    string PluginDirectory { get; }
    string PluginsRootDirectory { get; }
    string ConfigDirectory { get; }
    void Log(string message, LogLevel level = LogLevel.Info);
    bool RegisterHotkey(string key, Action callback);
    void UnregisterHotkey(string key);

    /// <summary>按声明 id 注册热键，返回可重绑句柄；失败返回 null。</summary>
    IHotkeyHandle? RegisterHotkeyEx(string id, string gesture, Action callback) => null;

    /// <summary>当前插件已注册的热键快照。</summary>
    IReadOnlyList<PluginHotkeyBinding> GetRegisteredHotkeys() => Array.Empty<PluginHotkeyBinding>();


    /// <summary>该插件专属的可写目录（%LOCALAPPDATA%\SnapFind\plugin-data\{id}）。</summary>
    string PluginDataDirectory => ConfigDirectory;

    /// <summary>读取该插件的 JSON 配置；不存在/损坏时返回 default。</summary>
    T? LoadPluginConfig<T>(string name = "config") => default;

    /// <summary>原子写入该插件的 JSON 配置（先写临时文件再替换）。</summary>
    bool SavePluginConfig<T>(T value, string name = "config") => false;

    /// <summary>写入系统剪贴板；失败返回 false。</summary>
    bool SetClipboardText(string text) => false;

    /// <summary>显示一条托盘通知（非阻塞）。</summary>
    void ShowNotification(string title, string message) { }

    /// <summary>用默认浏览器打开 http/https/mailto 链接。</summary>
    void OpenUrl(string url) { }

    /// <summary>把回调切到 UI 线程（文本变换等在后台线程运行）。</summary>
    void RunOnUiThread(Action action) => action();

    /// <summary>
    /// 宿主能力总线（API v2）：截图、OCR、结果窗口、设置页、搜索、暂存片段等。
    /// 旧宿主/旧插件拿不到时为 null；新插件请先判空。
    /// </summary>
    IHostCommands? Commands => null;

    /// <summary>
    /// 表格能力总线（API v3）：框选表格并返回文本块坐标。
    /// 旧宿主/旧插件拿不到时为 null；新插件请先判空。
    /// </summary>
    IHostTableCommands? Tables => null;

    /// <summary>宿主当前界面语言："zh-CN" 或 "en-US"。</summary>
    string Language => "zh-CN";

    /// <summary>
    /// 读取一项声明式设置（plugin.json 的 settings[]，值由宿主统一存储）。
    /// 键不存在或类型不匹配时返回 default，不抛异常。
    /// </summary>
    T? GetSetting<T>(string key) => default;

    /// <summary>写入一项声明式设置。返回是否成功（失败只记日志，不抛异常）。</summary>
    bool SetSetting<T>(string key, T value) => false;

    /// <summary>读取一项密钥设置（DPAPI 解密后的明文）；不存在/解密失败返回 null。</summary>
    string? GetSecret(string key) => null;

    /// <summary>是否已经存过该密钥（不解密，仅判断存在性）。</summary>
    bool HasSecret(string key) => false;

    /// <summary>写入一项密钥设置（宿主用 DPAPI 加密落盘）；传入空值等价于删除。</summary>
    bool SetSecret(string key, string? value) => false;

    /// <summary>删除一项密钥设置。</summary>
    bool ClearSecret(string key) => false;

    /// <summary>订阅宿主语言变化；返回的句柄用于取消订阅（插件卸载时宿主也会自动清理）。</summary>
    IDisposable OnLanguageChanged(Action<string> callback) => NoopDisposable.Instance;
}
