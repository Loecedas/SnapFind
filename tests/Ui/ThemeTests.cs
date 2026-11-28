using System;
using System.Windows.Media;
using Xunit;

namespace SnapFind.Tests
{
    public class ThemeTests
    {
        [Fact]
        public void ThemeResources_ContainAllRequiredModernBrushes()
        {
            var app = UiTestHost.EnsureAppWithIcons();

            foreach (var key in UiTestHost.RequiredKeys)
            {
                Assert.True(app.Resources.Contains(key), $"Resource '{key}' should be registered.");
                var brush = app.Resources[key] as SolidColorBrush;
                Assert.NotNull(brush);
                if (brush != null)
                {
                    Assert.True(brush.Color.A > 0, $"Brush '{key}' should have non-zero alpha.");
                }
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ThemeResources_BothDarkAndLightModes_HaveValidBrushesAndAccentContrast(bool isDark)
        {
            var app = UiTestHost.EnsureAppWithIcons();
            try
            {
                App.ApplyTheme(isDark);

                foreach (var key in UiTestHost.RequiredKeys)
                {
                    Assert.True(app.Resources.Contains(key), $"Resource '{key}' should be registered in {(isDark ? "Dark" : "Light")} mode.");
                    var brush = app.Resources[key] as SolidColorBrush;
                    Assert.NotNull(brush);
                    Assert.Equal(255, brush!.Color.A);
                }

                var accentBrush = app.Resources["ThemeAccent"] as SolidColorBrush;
                Assert.NotNull(accentBrush);
                double lum = (0.2126 * accentBrush!.Color.R + 0.7152 * accentBrush.Color.G + 0.0722 * accentBrush.Color.B) / 255.0;
                Assert.True(lum < 0.4, "ThemeAccent must be sufficiently dark to guarantee crisp contrast against White text.");
            }
            finally
            {
                App.ApplyTheme();
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ThemeResources_TextAndBackgroundContrast_MeetsWcagStandard(bool isDark)
        {
            var app = UiTestHost.EnsureAppWithIcons();
            try
            {
                App.ApplyTheme(isDark);

                var textBrush = app.Resources["ThemeText"] as SolidColorBrush;
                var bgBrush = app.Resources["ThemeWindowBg"] as SolidColorBrush;
                var dangerBrush = app.Resources["ThemeDanger"] as SolidColorBrush;

                Assert.NotNull(textBrush);
                Assert.NotNull(bgBrush);
                Assert.NotNull(dangerBrush);

                double lText = (0.2126 * textBrush!.Color.R + 0.7152 * textBrush.Color.G + 0.0722 * textBrush.Color.B) / 255.0;
                double lBg = (0.2126 * bgBrush!.Color.R + 0.7152 * bgBrush.Color.G + 0.0722 * bgBrush.Color.B) / 255.0;
                double lDanger = (0.2126 * dangerBrush!.Color.R + 0.7152 * dangerBrush.Color.G + 0.0722 * dangerBrush.Color.B) / 255.0;

                double l1 = Math.Max(lText, lBg);
                double l2 = Math.Min(lText, lBg);
                double contrast = (l1 + 0.05) / (l2 + 0.05);
                Assert.True(contrast >= 4.5, $"ThemeText to ThemeWindowBg contrast ratio ({contrast:F2}:1) must meet WCAG AA standard (>= 4.5) in {(isDark ? "Dark" : "Light")} mode.");

                double dangerContrast = 1.05 / (lDanger + 0.05);
                Assert.True(dangerContrast >= 3.0, $"ThemeDanger contrast against white ({dangerContrast:F2}:1) must be sufficient for high-visibility buttons.");

                var warningBrush = app.Resources["ThemeWarning"] as SolidColorBrush;
                Assert.NotNull(warningBrush);
                double lWarning = (0.2126 * warningBrush!.Color.R + 0.7152 * warningBrush.Color.G + 0.0722 * warningBrush.Color.B) / 255.0;
                double w1 = Math.Max(lWarning, lBg);
                double w2 = Math.Min(lWarning, lBg);
                double warningContrast = (w1 + 0.05) / (w2 + 0.05);
                Assert.True(warningContrast >= 3.0, $"ThemeWarning contrast against window background ({warningContrast:F2}:1) must be >= 3.0 in {(isDark ? "Dark" : "Light")} mode.");
            }
            finally
            {
                App.ApplyTheme();
            }
        }
    }
}
