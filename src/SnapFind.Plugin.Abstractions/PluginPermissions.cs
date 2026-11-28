namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 插件声明的权限。
/// <para>注意：这些权限是<b>强制</b>的。宿主在转发能力前会校验 manifest 的 permissions，
/// 未声明就调用（截图 / OCR / 剪贴板 / 通知 / 打开宿主界面）会抛 UnauthorizedAccessException。</para>
/// 写在 plugin.json 的 permissions 数组里，让用户在导入前知道插件会碰什么；漏写会直接导致运行时被拒。
/// </summary>
public static class PluginPermissions
{
    public const string Hotkey = "hotkey";
    public const string Clipboard = "clipboard";
    public const string Config = "config";
    public const string Notifications = "notifications";
    public const string Network = "network";

    /// <summary>OCR 引擎插件会接触截图数据；必须在 manifest 里显式声明。</summary>
    public const string Screenshot = "screenshot";

    /// <summary>调用宿主截图（用户框选）。</summary>
    public const string Capture = "capture";

    /// <summary>调用宿主 OCR 引擎。</summary>
    public const string Ocr = "ocr";

    /// <summary>打开宿主窗口（结果窗口 / 设置页）。</summary>
    public const string Ui = "ui";

    /// <summary>调用宿主搜索。</summary>
    public const string Search = "search";
}
