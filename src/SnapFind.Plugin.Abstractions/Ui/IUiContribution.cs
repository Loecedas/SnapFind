using System.Windows;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 自定义 UI 扩展点：结果窗口内嵌面板 + 设置页区块。
/// 返回 null 表示本次不提供（例如功能未启用）。
/// </summary>
public interface IUiContribution
{
    FrameworkElement? CreateOcrPanel(WpfTextBox resultTextBox);
    FrameworkElement? CreateSettingsSection();

    /// <summary>
    /// 插件是否自带设置弹窗。实现为 true 时，宿主会把「设置」按钮放进插件卡片的操作栏
    /// （和目录/删除并排），卡片正文只留描述与权限，不再塞插件自绘的摘要行。
    /// </summary>
    bool HasSettingsDialog => false;

    /// <summary>打开插件自己的设置弹窗（由宿主操作栏的「设置」按钮触发）。</summary>
    void ShowSettingsDialog() { }

    /// <summary>
    /// 返回设置内容（由宿主放进统一外壳里渲染）。返回 null 时宿主回落到 <see cref="ShowSettingsDialog"/>。
    /// 新增成员带默认实现，旧插件二进制无需重编译。
    /// </summary>
    FrameworkElement? CreateSettingsDialogContent() => null;
}
