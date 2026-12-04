using System.Linq;
using System.Reflection;
using System.Windows;
using Xunit;

namespace SnapFind.Tests
{
    public class ResultWindowSizingTests
    {
        [Fact]
        public void EditWindow_CalculateOptimalContentSize_EliminatesDeadWhite()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();

                string spanishMultiline = "Laura tiene quince años y trabaja todos los sábados en un refugio de\r\nanimales. El refugio está en un pueblo pequeño junto al río. Allí viven\r\nveinte perros y treinta gatos.";
                var win1 = new ResultWindow(spanishMultiline, new Rect(0, 0, 500, 300));
                var method = typeof(ResultWindow).GetMethod("CalculateOptimalContentSize", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.NotNull(method);
                method!.Invoke(win1, null);

                Assert.True(win1.Width >= 480.0 && win1.Width <= 540.0, $"Width ({win1.Width}) must tightly hug text, not bloat to 650px.");
                Assert.True(win1.Height >= 160.0 && win1.Height <= 220.0, $"Height ({win1.Height}) must tightly fit 3 lines.");

                var win2 = new ResultWindow("Hello World", Rect.Empty);
                method.Invoke(win2, null);
                Assert.Equal(320.0, win2.Width);
                Assert.Equal(150.0, win2.Height);

                string longSingleLine = "Laura tiene quince años y trabaja todos los sábados en un refugio de animales. El refugio está en un pueblo pequeño junto al río. Allí viven veinte perros y treinta gatos.";
                var win3 = new ResultWindow(longSingleLine, Rect.Empty);
                method.Invoke(win3, null);
                Assert.True(win3.Width >= 460.0 && win3.Width <= 550.0, $"Wrapped width ({win3.Width}) must hug longest rendered line.");
                Assert.True(win3.Width <= 720.0, "Must not exceed MaxWidth 720.");

                string chinese = "SnapFind 智能 OCR 识别引擎与高精度紧凑排版系统，消除死白区。";
                var win4 = new ResultWindow(chinese, Rect.Empty);
                method.Invoke(win4, null);
                Assert.True(win4.Width >= 320.0 && win4.Width <= 720.0);
            });
        }

        [Fact]
        public void ResultWindow_GrowsHeightWhenPluginActionsWrapBottomBar()
        {
            // 回归护栏：插件往底栏加动作按钮时（如二维码插件贡献「生成二维码」+「插件」菜单），
            // 窄窗口下按钮会换到第二行。宿主必须把窗口高度一起长高，
            // 否则换行那一排会落到窗口底边之外（用户看到的是按钮被裁一半）。
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();

                var win = new ResultWindow("[二维码/条码]\r\n\r\nhttps://example.com/hello?x=1", Rect.Empty)
                {
                    Left = -4000,
                    Top = -4000,
                    ShowInTaskbar = false
                };

                var panel = (System.Windows.Controls.StackPanel)win.FindName("PluginActionsPanel")!;

                try
                {
                    win.Show();
                    win.UpdateLayout();

                    double heightBefore = win.Height;

                    // 模拟插件贡献动作按钮（真实路径：Window_Loaded 里 BuildPluginActions 之后紧接重算高度）。
                    for (int i = 0; i < 3; i++)
                    {
                        panel.Children.Add(new System.Windows.Controls.Button
                        {
                            Content = "生成二维码并悬浮钉屏供手机扫码",
                            Style = win.TryFindResource("ModernButton") as Style,
                            Padding = new Thickness(11, 0, 11, 0),
                            Margin = new Thickness(0, 0, 8, 0)
                        });
                    }
                    panel.Visibility = Visibility.Visible;

                    // 只靠布局：插件按钮就位后底栏会重排，宿主必须自己跟上，不靠调用方协助
                    win.UpdateLayout();
                    win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
                    win.UpdateLayout();

                    var bottom = (System.Windows.Controls.Grid)win.FindName("BottomBar")!;
                    var root = (FrameworkElement)win.FindName("RootGrid")!;

                    Assert.True(bottom.ActualHeight > 40,
                        $"三个长标签动作按钮在窄窗口下应换行，实际底栏高 {bottom.ActualHeight:0.#}");
                    Assert.True(root.ActualHeight <= win.Height - 0.5,
                        $"底栏换行后窗口高度必须跟着长（内容高 {root.ActualHeight:0.#} / 窗口高 {win.Height:0.#}）");
                    Assert.True(win.Height > heightBefore,
                        $"窗口应因换行而长高（前 {heightBefore:0.#} / 后 {win.Height:0.#}）");
                }
                finally
                {
                    win.Close();
                }
            });
        }

        [Fact]
        public void ComputePanelLayout_CriticalHeightBoundary_EntersSharingInsteadOfClipping()
        {
            // locked=450, row1=350 => chrome=100, available=700 (max=800), margin=16
            // row1 + panelWant = 350 + 340 = 690 <= 700, 但加上 margin 16 后 706 > 700，必须走按比例分配而非截断
            var layout = ResultWindow.ComputePanelLayout(
                lockedWindowHeight: 450,
                row1Natural: 350,
                panelWant: 340,
                panelRowMargin: 16,
                minWindowHeight: 150,
                maxWindowHeight: 800);

            Assert.False(layout.FitsWithoutSharing);
            Assert.Equal(344, layout.Row1Height);
            Assert.Equal(340, layout.PanelMaxHeight);
            Assert.Equal(356, layout.PanelExtraHeight);
            Assert.Equal(800, layout.WindowHeight);
            Assert.True(layout.Row1Height + layout.PanelMaxHeight + 16 <= 700);
        }

        [Fact]
        public void ComputePanelLayout_LoadingState_NoOverInflationOrBlankSpace()
        {
            // 未测量出高度（panelWant=0）时不再按 190px 兜底高估
            var pending = ResultWindow.ComputePanelLayout(
                lockedWindowHeight: 400,
                row1Natural: 300,
                panelWant: 0,
                panelRowMargin: 16,
                minWindowHeight: 150,
                maxWindowHeight: 800);

            Assert.True(pending.FitsWithoutSharing);
            Assert.Equal(0, pending.PanelExtraHeight);
            Assert.Equal(400, pending.WindowHeight);

            // 加载态实际渲染 88px 时，窗口精确长高 88 + 16 = 104px，底栏下方零留白
            var loading = ResultWindow.ComputePanelLayout(
                lockedWindowHeight: 400,
                row1Natural: 300,
                panelWant: 88,
                panelRowMargin: 16,
                minWindowHeight: 150,
                maxWindowHeight: 800);

            Assert.True(loading.FitsWithoutSharing);
            Assert.Equal(300, loading.Row1Height);
            Assert.True(double.IsPositiveInfinity(loading.PanelMaxHeight));
            Assert.Equal(104, loading.PanelExtraHeight);
            Assert.Equal(504, loading.WindowHeight);
        }

        [Fact]
        public void ComputePanelLayout_ReboundFromSharingToFit_RestoresRow1NaturalHeight()
        {
            // 先经历超高分屏（row1Natural=500，译文封顶 360px，识别框拿剩余 324px）
            var shared = ResultWindow.ComputePanelLayout(
                lockedWindowHeight: 600,
                row1Natural: 500,
                panelWant: 450,
                panelRowMargin: 16,
                minWindowHeight: 150,
                maxWindowHeight: 800);

            Assert.False(shared.FitsWithoutSharing);
            Assert.Equal(324, shared.Row1Height);
            Assert.Equal(360, shared.PanelMaxHeight);

            // 面板变矮后重新回到“放得下”分支，Row1 必须复原为 500
            var rebound = ResultWindow.ComputePanelLayout(
                lockedWindowHeight: 600,
                row1Natural: 500,
                panelWant: 120,
                panelRowMargin: 16,
                minWindowHeight: 150,
                maxWindowHeight: 800);

            Assert.True(rebound.FitsWithoutSharing);
            Assert.Equal(500, rebound.Row1Height);
            Assert.True(double.IsPositiveInfinity(rebound.PanelMaxHeight));
            Assert.Equal(136, rebound.PanelExtraHeight);
            Assert.Equal(736, rebound.WindowHeight);
        }

        [Fact]
        public void ResultWindow_OcrTransPanelScroll_DisablesOuterVerticalScrollbar()
        {
            UiTestHost.RunOnSta(() =>
            {
                UiTestHost.EnsureAppWithIcons();
                var win = new ResultWindow("Sample OCR text", Rect.Empty);
                var scroll = win.FindName("OcrTransPanelScroll") as System.Windows.Controls.ScrollViewer;
                var panel = win.FindName("OcrTransPanel") as System.Windows.Controls.ContentControl;
                Assert.NotNull(scroll);
                Assert.NotNull(panel);
                Assert.Equal(System.Windows.Controls.ScrollBarVisibility.Disabled, scroll!.VerticalScrollBarVisibility);
                Assert.False(scroll.Focusable);
                Assert.False(panel!.Focusable);
            });
        }
    }
}
