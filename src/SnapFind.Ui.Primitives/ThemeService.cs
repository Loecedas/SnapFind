using System;
using System.Windows;

namespace SnapFind
{
    /// <summary>主题资源应用（App 与共享对话框/控件共用；不依赖 App 类型）。</summary>
    public static class ThemeService
    {
        public static bool IsWindowsDarkMode()

        {

            try

            {

                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");

                if (key != null)

                {

                    object? value = key.GetValue("AppsUseLightTheme");

                    if (value is int intVal)

                    {

                        return intVal == 0;

                    }

                }

            }

            catch { }

            return false; // Default to Light Mode

        }



        public static void ApplyTheme(bool? isDarkOverride = null, (byte r, byte g, byte b)? accentOverride = null)

        {

            bool isDark = isDarkOverride ?? IsWindowsDarkMode();
            var accent = accentOverride ?? GetSystemAccent();

            var resources = System.Windows.Application.Current.Resources;

            EnsureStaticThemeResources(resources);

            ApplySettingsPalette(resources, isDark);
            ApplyAccentPalette(resources, isDark, accent);




            if (isDark)

            {

                resources["ThemeWindowBg"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkWindowBg); // #1E1E22

                resources["ThemeWindowBorder"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkWindowBorder); // #3F3F46

                resources["ThemeText"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkText); // #FFFFFF

                resources["ThemeSubText"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkSubText); // #8E8E93

                resources["ThemeInputBg"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkInputBg); // #121215

                resources["ThemeInputFg"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkInputFg); // #F1F1F1

                resources["ThemeInputBorder"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkInputBorder); // #2D2D32

                resources["ThemeBtnBg"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkBtnBg); // #2D2D30

                resources["ThemeBtnFg"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkBtnFg); // #E1E1E1

                resources["ThemeBtnBorder"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkBtnBorder); // #3F3F46

                resources["ThemeHoverBg"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkHoverBg); // #3F3F46

                resources["ThemeHoverBorder"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkHoverBorder); // #8E8E93

                resources["ThemeAccent"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.Accent); // #0067C0

                resources["ThemeAccentHover"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.AccentHover); // #005FB8

                resources["ThemeAccentActive"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.AccentActive); // #0052A3

                resources["ThemeAccentBorder"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.AccentBorder); // #004080

                resources["ThemeDanger"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkDanger); // #E81123

                resources["ThemeDangerHover"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkDangerHover); // #B81D13

                resources["ThemeWarning"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.DarkWarning); // #FFB900

            }

            else

            {

                resources["ThemeWindowBg"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightWindowBg); // #FFFFFF

                resources["ThemeWindowBorder"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightWindowBorder); // #E2E8F0

                resources["ThemeText"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightText); // #0F172A

                resources["ThemeSubText"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightSubText); // #64748B

                resources["ThemeInputBg"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightInputBg); // #FFFFFF

                resources["ThemeInputFg"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightInputFg); // #0F172A

                resources["ThemeInputBorder"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightInputBorder); // #CBD5E1

                resources["ThemeBtnBg"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightBtnBg); // #FFFFFF

                resources["ThemeBtnFg"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightBtnFg); // #0F172A

                resources["ThemeBtnBorder"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightBtnBorder); // #CBD5E1

                resources["ThemeHoverBg"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightHoverBg); // #F1F5F9

                resources["ThemeHoverBorder"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightHoverBorder); // #94A3B8

                resources["ThemeAccent"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.Accent); // #0067C0

                resources["ThemeAccentHover"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.AccentHover); // #005FB8

                resources["ThemeAccentActive"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.AccentActive); // #0052A3

                resources["ThemeAccentBorder"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.AccentBorder); // #004080

                resources["ThemeDanger"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightDanger); // #C42B1C

                resources["ThemeDangerHover"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightDangerHover); // #B91C1C

                resources["ThemeWarning"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.LightWarning); // #6E3800

            }

        }



        /// <summary>读取 Windows 强调色（DWM\AccentColor，0xAABBGGRR）；无则回退 #0067C0。</summary>
        public static (byte r, byte g, byte b) GetSystemAccent()
        {
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
                if (k?.GetValue("AccentColor") is int v)
                {
                    byte rr = (byte)(v & 0xFF), gg = (byte)((v >> 8) & 0xFF), bb = (byte)((v >> 16) & 0xFF);
                    if (!(rr == 0 && gg == 0 && bb == 0)) return (rr, gg, bb);
                }
            }
            catch { }
            return (ThemeTokens.Accent.R, ThemeTokens.Accent.G, ThemeTokens.Accent.B);
        }

        private static (byte r, byte g, byte b) Scl((byte r, byte g, byte b) c, double f)
            => ((byte)Math.Max(0, Math.Min(255, Math.Round(c.r * f))), (byte)Math.Max(0, Math.Min(255, Math.Round(c.g * f))), (byte)Math.Max(0, Math.Min(255, Math.Round(c.b * f))));

        private static (byte r, byte g, byte b) Mx((byte r, byte g, byte b) a, (byte r, byte g, byte b) b, double t)
            => ((byte)Math.Round(a.r * (1 - t) + b.r * t), (byte)Math.Round(a.g * (1 - t) + b.g * t), (byte)Math.Round(a.b * (1 - t) + b.b * t));

        private static void ApplyAccentPalette(System.Windows.ResourceDictionary r, bool isDark, (byte r, byte g, byte b) accent)
        {
            void SetB(string k, (byte r, byte g, byte b) c) => r[k] = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(c.r, c.g, c.b));
            var hover = Scl(accent, 0.88); var active = Scl(accent, 0.78); var border = Scl(accent, 0.66);
            SetB("ThemeAccent", accent); SetB("ThemeAccentHover", hover); SetB("ThemeAccentActive", active); SetB("ThemeAccentBorder", border);
            // 文本/链接用的强调色：深色下提亮以满足对比度
            var ink = isDark ? Mx(accent, (ThemeTokens.LightWindowBg.R, ThemeTokens.LightWindowBg.G, ThemeTokens.LightWindowBg.B), 0.42) : accent;
            SetB("BrandBlue", ink);
            SetB("BrandBlueHover", isDark ? Mx(accent, (ThemeTokens.LightWindowBg.R, ThemeTokens.LightWindowBg.G, ThemeTokens.LightWindowBg.B), 0.30) : hover);
            SetB("BrandBlueActive", isDark ? Mx(accent, (ThemeTokens.LightWindowBg.R, ThemeTokens.LightWindowBg.G, ThemeTokens.LightWindowBg.B), 0.55) : active);
            SetB("BrandBlueBorder", isDark ? Scl(accent, 0.75) : border);
            var soft = isDark ? Mx(accent, (ThemeTokens.DarkWindowBg.R, ThemeTokens.DarkWindowBg.G, ThemeTokens.DarkWindowBg.B), 0.80) : Mx(accent, (ThemeTokens.LightWindowBg.R, ThemeTokens.LightWindowBg.G, ThemeTokens.LightWindowBg.B), 0.88);
            SetB("BrandBlueSoft", soft);
        }

        private static void ApplySettingsPalette(System.Windows.ResourceDictionary r, bool isDark)
        {
            void Set(string key, System.Windows.Media.Color c) => r[key] = new System.Windows.Media.SolidColorBrush(c);
            if (isDark)
            {
                Set("TextMain", ThemeTokens.SettingsDarkTextMain); Set("TextSecondary", ThemeTokens.SettingsDarkTextSecondary); Set("TextMuted", ThemeTokens.SettingsDarkTextMuted);
                Set("BorderLight", ThemeTokens.SettingsDarkBorderLight); Set("BorderMedium", ThemeTokens.SettingsDarkBorderMedium); Set("BorderSubLight", ThemeTokens.SettingsDarkBorderSubLight);
                // 弹窗外框在暗色下要比 BorderLight 略亮，才能在深色卡片上分离出来
                Set("DialogBorder", ThemeTokens.SettingsDarkDialogBorder);
                Set("SubtleBg", ThemeTokens.SettingsDarkSubtleBg); Set("TitlebarBg", ThemeTokens.SettingsDarkTitlebarBg); Set("SurfaceWhite", ThemeTokens.SettingsDarkSurfaceWhite);
                Set("SettingsPageBg", ThemeTokens.SettingsDarkPageBg);
                Set("CardBg", ThemeTokens.SettingsDarkCardBg); Set("InputBg", ThemeTokens.SettingsDarkInputBg); Set("SubtleNoteBg", ThemeTokens.SettingsDarkSubtleNoteBg);
                Set("SuccessGreen", ThemeTokens.SettingsDarkSuccessGreen); Set("SuccessGreenSoft", ThemeTokens.SettingsDarkSuccessGreenSoft);
                Set("SuccessGreenBorder", ThemeTokens.SettingsDarkSuccessGreenBorder); Set("WarningInk", ThemeTokens.SettingsDarkWarningInk);
                Set("BrandBlue", ThemeTokens.SettingsDarkBrandBlue); Set("BrandBlueHover", ThemeTokens.SettingsDarkBrandBlueHover); Set("BrandBlueActive", ThemeTokens.SettingsDarkBrandBlueActive); Set("BrandBlueBorder", ThemeTokens.SettingsDarkBrandBlueBorder); Set("BrandBlueSoft", ThemeTokens.SettingsDarkBrandBlueSoft);
            }
            else
            {
                Set("TextMain", ThemeTokens.SettingsLightTextMain); Set("TextSecondary", ThemeTokens.SettingsLightTextSecondary); Set("TextMuted", ThemeTokens.SettingsLightTextMuted);
                Set("BorderLight", ThemeTokens.SettingsLightBorderLight); Set("BorderMedium", ThemeTokens.SettingsLightBorderMedium); Set("BorderSubLight", ThemeTokens.SettingsLightBorderSubLight);
                // 弹窗外框：白底上必须比页内卡片明显，统一用 BorderMedium 这一档
                Set("DialogBorder", ThemeTokens.SettingsLightDialogBorder);
                Set("SubtleBg", ThemeTokens.SettingsLightSubtleBg); Set("TitlebarBg", ThemeTokens.SettingsLightTitlebarBg); Set("SurfaceWhite", ThemeTokens.SettingsLightSurfaceWhite);
                Set("SettingsPageBg", ThemeTokens.SettingsLightPageBg);
                Set("CardBg", ThemeTokens.SettingsLightCardBg); Set("InputBg", ThemeTokens.SettingsLightInputBg); Set("SubtleNoteBg", ThemeTokens.SettingsLightSubtleNoteBg);
                Set("SuccessGreen", ThemeTokens.SettingsLightSuccessGreen); Set("SuccessGreenSoft", ThemeTokens.SettingsLightSuccessGreenSoft);
                Set("SuccessGreenBorder", ThemeTokens.SettingsLightSuccessGreenBorder); Set("WarningInk", ThemeTokens.SettingsLightWarningInk);
                Set("BrandBlue", ThemeTokens.SettingsLightBrandBlue); Set("BrandBlueHover", ThemeTokens.SettingsLightBrandBlueHover); Set("BrandBlueActive", ThemeTokens.SettingsLightBrandBlueActive); Set("BrandBlueBorder", ThemeTokens.SettingsLightBrandBlueBorder); Set("BrandBlueSoft", ThemeTokens.SettingsLightBrandBlueSoft);
            }
        }

        private static void EnsureStaticThemeResources(ResourceDictionary resources)
        {
            if (!resources.Contains("ThemeAccent"))
            {
                resources["ThemeAccent"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.Accent);
            }
            if (!resources.Contains("ThemeSurface"))
            {
                resources["ThemeSurface"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.StaticSurface);
            }
            if (!resources.Contains("ThemeSurfaceText"))
            {
                resources["ThemeSurfaceText"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.StaticSurfaceText);
            }
            if (!resources.Contains("ThemeSurfaceTextSecondary"))
            {
                resources["ThemeSurfaceTextSecondary"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.StaticSurfaceTextSecondary);
            }
            if (!resources.Contains("ThemeSurfaceTextMuted"))
            {
                resources["ThemeSurfaceTextMuted"] = new System.Windows.Media.SolidColorBrush(ThemeTokens.StaticSurfaceTextMuted);
            }
            if (!resources.Contains("FocusRing"))
            {
                var focusBorder = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.Border));
                focusBorder.SetValue(System.Windows.Controls.Border.MarginProperty, ThemeTokens.FocusRingMargin);
                focusBorder.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new System.Windows.CornerRadius(ThemeTokens.FocusRingCornerRadius));
                focusBorder.SetValue(System.Windows.Controls.Border.BorderThicknessProperty, new System.Windows.Thickness(ThemeTokens.FocusRingBorderThickness));
                focusBorder.SetValue(System.Windows.Controls.Border.BorderBrushProperty, resources["ThemeAccent"]);
                focusBorder.SetValue(System.Windows.FrameworkElement.SnapsToDevicePixelsProperty, true);

                var focusTemplate = new System.Windows.Controls.ControlTemplate(typeof(System.Windows.Controls.Control));
                focusTemplate.VisualTree = focusBorder;

                var focusStyle = new System.Windows.Style(typeof(System.Windows.Controls.Control));
                focusStyle.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Control.TemplateProperty, focusTemplate));
                resources["FocusRing"] = focusStyle;
            }
        }


    }
}
