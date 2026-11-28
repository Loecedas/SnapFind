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
    }
}
