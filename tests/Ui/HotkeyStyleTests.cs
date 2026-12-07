using System.Windows;
using System.Windows.Controls;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 快捷键槽位与重置按钮的尺寸来自 <c>SettingsResources.xaml</c> 的共享样式
    /// （<c>HotkeySlotBorder</c> / <c>HotkeyResetButton</c>）。XAML 与插件热键行都靠它，
    /// 资源键被改名或漏合并时，Border 会静默变成 0 尺寸——这里把几何锁住。
    /// </summary>
    public class HotkeyStyleTests
    {
        [Fact]
        public void SlotBorder_KeepsSlotGeometry()
        {
            UiTestHost.RunOnSta(() =>
            {
                var app = UiTestHost.EnsureAppWithIcons();

                var border = new Border { Style = Assert.IsType<Style>(app.TryFindResource("HotkeySlotBorder")) };
                border.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

                Assert.Equal(200, border.DesiredSize.Width, 1);
                Assert.Equal(38, border.DesiredSize.Height, 1);
            });
        }

        [Fact]
        public void ResetButton_IsSquareWithSlotHeight()
        {
            UiTestHost.RunOnSta(() =>
            {
                var app = UiTestHost.EnsureAppWithIcons();

                var button = new Button { Style = Assert.IsType<Style>(app.TryFindResource("HotkeyResetButton")) };
                button.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

                // DesiredSize 含 Margin(8,0,0,0)，所以直接看样式给的宽高。
                Assert.Equal(38, button.Width, 1);
                Assert.Equal(38, button.Height, 1);
                Assert.Equal(new Thickness(0), button.Padding);
            });
        }
    }
}
