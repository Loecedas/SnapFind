using System.Windows;
using System.Windows.Media;

namespace SnapFind
{
    /// <summary>
    /// 阶段 1.1 主题令牌（ThemeTokens）：颜色 / 字号 / 圆角 / 间距的集中定义。
    /// 每个令牌的中文注释标注旧出处（对应 SettingsResources.xaml 资源键，或 ThemeService.cs 内的字面量）。
    /// 本批次只把 ThemeService.cs 侧的硬编码值改为引用本表；SettingsResources.xaml 原有资源键与
    /// 内联度量暂时保留（过渡期与 XAML 两处并存）。
    /// 注意：本类只登记数值事实，不改变任何既有资源键名、公共 API 签名与运行时观感。
    /// 规约一：本文件禁止出现与 BCL / WPF 类型同名的嵌套类型或字段（如 Thickness、Size、Color、
    /// FontFamily、GridLength、CornerRadius 等），避免在引用方造成类型遮蔽（CS0723）。
    /// 规约二：本文件凡是引用 WPF / BCL 类型（Thickness、Size、Color、GridLength、FontFamily、
    /// CornerRadius 等）的地方，一律写全限定名，不靠 using 简写，也不靠调用方写全限定名来回避遮蔽。
    /// </summary>
    public static class ThemeTokens
    {
        // ──────────────────────────────────────────────────────────────────
        // 强调色默认值（深 / 浅两主题共用；运行时可被系统强调色覆盖）
        // ──────────────────────────────────────────────────────────────────

        /// <summary>强调色主色 #0067C0。旧出处：ThemeService.cs ApplyTheme 两分支 ThemeAccent、EnsureStaticThemeResources ThemeAccent、GetSystemAccent 回退值；XAML 资源键 BrandBlue。</summary>
        public static readonly System.Windows.Media.Color Accent = System.Windows.Media.Color.FromRgb(0, 103, 192);

        /// <summary>强调色悬停 #005FB8。旧出处：ThemeService.cs ApplyTheme 两分支 ThemeAccentHover；XAML 资源键 BrandBlueHover。</summary>
        public static readonly System.Windows.Media.Color AccentHover = System.Windows.Media.Color.FromRgb(0, 95, 184);

        /// <summary>强调色按下 #0052A3。旧出处：ThemeService.cs ApplyTheme 两分支 ThemeAccentActive；XAML 资源键 BrandBlueActive。</summary>
        public static readonly System.Windows.Media.Color AccentActive = System.Windows.Media.Color.FromRgb(0, 82, 163);

        /// <summary>强调色描边 #004080。旧出处：ThemeService.cs ApplyTheme 两分支 ThemeAccentBorder；XAML 资源键 BrandBlueBorder（XAML 初始值为 #B9D9F3，运行时由浅色调色板覆盖为 #004080）。</summary>
        public static readonly System.Windows.Media.Color AccentBorder = System.Windows.Media.Color.FromRgb(0, 64, 128);

        // ──────────────────────────────────────────────────────────────────
        // 深色主题（旧出处：ThemeService.cs ApplyTheme 暗色分支 resources["..."]）
        // ──────────────────────────────────────────────────────────────────

        /// <summary>深色窗口底色 #1E1E22。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeWindowBg。</summary>
        public static readonly System.Windows.Media.Color DarkWindowBg = System.Windows.Media.Color.FromRgb(30, 30, 34);

        /// <summary>深色窗口边框 #3F3F46。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeWindowBorder。</summary>
        public static readonly System.Windows.Media.Color DarkWindowBorder = System.Windows.Media.Color.FromRgb(63, 63, 70);

        /// <summary>深色主文字 #FFFFFF。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeText。</summary>
        public static readonly System.Windows.Media.Color DarkText = System.Windows.Media.Color.FromRgb(255, 255, 255);

        /// <summary>深色次要文字 #8E8E93。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeSubText。</summary>
        public static readonly System.Windows.Media.Color DarkSubText = System.Windows.Media.Color.FromRgb(142, 142, 147);

        /// <summary>深色输入框底色 #121215。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeInputBg。</summary>
        public static readonly System.Windows.Media.Color DarkInputBg = System.Windows.Media.Color.FromRgb(18, 18, 21);

        /// <summary>深色输入框前景 #F1F1F1。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeInputFg。</summary>
        public static readonly System.Windows.Media.Color DarkInputFg = System.Windows.Media.Color.FromRgb(241, 241, 241);

        /// <summary>深色输入框边框 #2D2D32。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeInputBorder。</summary>
        public static readonly System.Windows.Media.Color DarkInputBorder = System.Windows.Media.Color.FromRgb(45, 45, 50);

        /// <summary>深色按钮底色 #2D2D30。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeBtnBg。</summary>
        public static readonly System.Windows.Media.Color DarkBtnBg = System.Windows.Media.Color.FromRgb(45, 45, 48);

        /// <summary>深色按钮前景 #E1E1E1。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeBtnFg。</summary>
        public static readonly System.Windows.Media.Color DarkBtnFg = System.Windows.Media.Color.FromRgb(225, 225, 225);

        /// <summary>深色按钮边框 #3F3F46。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeBtnBorder。</summary>
        public static readonly System.Windows.Media.Color DarkBtnBorder = System.Windows.Media.Color.FromRgb(63, 63, 70);

        /// <summary>深色悬停底色 #3F3F46。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeHoverBg。</summary>
        public static readonly System.Windows.Media.Color DarkHoverBg = System.Windows.Media.Color.FromRgb(63, 63, 70);

        /// <summary>深色悬停边框 #8E8E93。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeHoverBorder。</summary>
        public static readonly System.Windows.Media.Color DarkHoverBorder = System.Windows.Media.Color.FromRgb(142, 142, 147);

        /// <summary>深色危险色 #E81123。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeDanger。</summary>
        public static readonly System.Windows.Media.Color DarkDanger = System.Windows.Media.Color.FromRgb(232, 17, 35);

        /// <summary>深色危险悬停 #B81D13。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeDangerHover。</summary>
        public static readonly System.Windows.Media.Color DarkDangerHover = System.Windows.Media.Color.FromRgb(184, 29, 19);

        /// <summary>深色警告色 #FFB900。旧出处：ThemeService.cs ApplyTheme 暗色分支 ThemeWarning。</summary>
        public static readonly System.Windows.Media.Color DarkWarning = System.Windows.Media.Color.FromRgb(255, 185, 0);

        // ──────────────────────────────────────────────────────────────────
        // 浅色主题（旧出处：ThemeService.cs ApplyTheme 浅色分支 resources["..."]）
        // ──────────────────────────────────────────────────────────────────

        /// <summary>浅色窗口底色 #FFFFFF。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeWindowBg。</summary>
        public static readonly System.Windows.Media.Color LightWindowBg = System.Windows.Media.Color.FromRgb(255, 255, 255);

        /// <summary>浅色窗口边框 #E2E8F0。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeWindowBorder。</summary>
        public static readonly System.Windows.Media.Color LightWindowBorder = System.Windows.Media.Color.FromRgb(226, 232, 240);

        /// <summary>浅色主文字 #0F172A。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeText。</summary>
        public static readonly System.Windows.Media.Color LightText = System.Windows.Media.Color.FromRgb(15, 23, 42);

        /// <summary>浅色次要文字 #64748B。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeSubText。</summary>
        public static readonly System.Windows.Media.Color LightSubText = System.Windows.Media.Color.FromRgb(100, 116, 139);

        /// <summary>浅色输入框底色 #FFFFFF。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeInputBg。</summary>
        public static readonly System.Windows.Media.Color LightInputBg = System.Windows.Media.Color.FromRgb(255, 255, 255);

        /// <summary>浅色输入框前景 #0F172A。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeInputFg。</summary>
        public static readonly System.Windows.Media.Color LightInputFg = System.Windows.Media.Color.FromRgb(15, 23, 42);

        /// <summary>浅色输入框边框 #CBD5E1。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeInputBorder。</summary>
        public static readonly System.Windows.Media.Color LightInputBorder = System.Windows.Media.Color.FromRgb(203, 213, 225);

        /// <summary>浅色按钮底色 #FFFFFF。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeBtnBg。</summary>
        public static readonly System.Windows.Media.Color LightBtnBg = System.Windows.Media.Color.FromRgb(255, 255, 255);

        /// <summary>浅色按钮前景 #0F172A。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeBtnFg。</summary>
        public static readonly System.Windows.Media.Color LightBtnFg = System.Windows.Media.Color.FromRgb(15, 23, 42);

        /// <summary>浅色按钮边框 #CBD5E1。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeBtnBorder。</summary>
        public static readonly System.Windows.Media.Color LightBtnBorder = System.Windows.Media.Color.FromRgb(203, 213, 225);

        /// <summary>浅色悬停底色 #F1F5F9。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeHoverBg。</summary>
        public static readonly System.Windows.Media.Color LightHoverBg = System.Windows.Media.Color.FromRgb(241, 245, 249);

        /// <summary>浅色悬停边框 #94A3B8。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeHoverBorder。</summary>
        public static readonly System.Windows.Media.Color LightHoverBorder = System.Windows.Media.Color.FromRgb(148, 163, 184);

        /// <summary>浅色危险色 #C42B1C。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeDanger。</summary>
        public static readonly System.Windows.Media.Color LightDanger = System.Windows.Media.Color.FromRgb(196, 43, 28);

        /// <summary>浅色危险悬停 #B91C1C。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeDangerHover。</summary>
        public static readonly System.Windows.Media.Color LightDangerHover = System.Windows.Media.Color.FromRgb(185, 28, 28);

        /// <summary>浅色警告色 #6E3800。旧出处：ThemeService.cs ApplyTheme 浅色分支 ThemeWarning。</summary>
        public static readonly System.Windows.Media.Color LightWarning = System.Windows.Media.Color.FromRgb(110, 56, 0);

        // ──────────────────────────────────────────────────────────────────
        // 设置面板调色板 · 深色（旧出处：ThemeService.cs ApplySettingsPalette 暗色分支；
        // 资源键同名见 SettingsResources.xaml）
        // ──────────────────────────────────────────────────────────────────

        /// <summary>设置面板深色主文字 #F4F4F6。旧出处：ThemeService.cs ApplySettingsPalette 暗色分支 TextMain；XAML 资源键 TextMain。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkTextMain = System.Windows.Media.Color.FromRgb(0xF4, 0xF4, 0xF6);

        /// <summary>设置面板深色次要文字 #D2D2D9。旧出处：ApplySettingsPalette 暗色分支 TextSecondary；XAML 资源键 TextSecondary。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkTextSecondary = System.Windows.Media.Color.FromRgb(0xD2, 0xD2, 0xD9);

        /// <summary>设置面板深色弱化文字 #B4B4BD。旧出处：ApplySettingsPalette 暗色分支 TextMuted；XAML 资源键 TextMuted。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkTextMuted = System.Windows.Media.Color.FromRgb(0xB4, 0xB4, 0xBD);

        /// <summary>设置面板深色浅边框 #50505A。旧出处：ApplySettingsPalette 暗色分支 BorderLight；XAML 资源键 BorderLight。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkBorderLight = System.Windows.Media.Color.FromRgb(0x50, 0x50, 0x5A);

        /// <summary>设置面板深色中边框 #50505A。旧出处：ApplySettingsPalette 暗色分支 BorderMedium；XAML 资源键 BorderMedium。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkBorderMedium = System.Windows.Media.Color.FromRgb(0x50, 0x50, 0x5A);

        /// <summary>设置面板深色极浅边框 #38383F。旧出处：ApplySettingsPalette 暗色分支 BorderSubLight；XAML 资源键 BorderSubLight。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkBorderSubLight = System.Windows.Media.Color.FromRgb(0x38, 0x38, 0x3F);

        /// <summary>弹窗外框深色 #5A5A66。旧出处：ApplySettingsPalette 暗色分支 DialogBorder；XAML 资源键 DialogBorder。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkDialogBorder = System.Windows.Media.Color.FromRgb(0x5A, 0x5A, 0x66);

        /// <summary>设置面板深色浅底 #1A1A1E。旧出处：ApplySettingsPalette 暗色分支 SubtleBg；XAML 资源键 SubtleBg。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkSubtleBg = System.Windows.Media.Color.FromRgb(0x1A, 0x1A, 0x1E);

        /// <summary>标题栏深色 #242429。旧出处：ApplySettingsPalette 暗色分支 TitlebarBg；XAML 资源键 TitlebarBg。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkTitlebarBg = System.Windows.Media.Color.FromRgb(0x24, 0x24, 0x29);

        /// <summary>深色表面白 #26262B。旧出处：ApplySettingsPalette 暗色分支 SurfaceWhite；XAML 资源键 SurfaceWhite。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkSurfaceWhite = System.Windows.Media.Color.FromRgb(0x26, 0x26, 0x2B);

        /// <summary>深色卡片底 #26262B。旧出处：ApplySettingsPalette 暗色分支 CardBg；XAML 资源键 CardBg。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkCardBg = System.Windows.Media.Color.FromRgb(0x26, 0x26, 0x2B);

        /// <summary>深色输入底 #17171A。旧出处：ApplySettingsPalette 暗色分支 InputBg；XAML 资源键 InputBg。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkInputBg = System.Windows.Media.Color.FromRgb(0x17, 0x17, 0x1A);

        /// <summary>深色备注底 #232328。旧出处：ApplySettingsPalette 暗色分支 SubtleNoteBg；XAML 资源键 SubtleNoteBg。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkSubtleNoteBg = System.Windows.Media.Color.FromRgb(0x23, 0x23, 0x28);

        /// <summary>设置页底色深色 #202020。v4 新增，用于卡片与页面分离。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkPageBg = System.Windows.Media.Color.FromRgb(0x20, 0x20, 0x20);

        /// <summary>深色成功绿 #7EE0A6。旧出处：ApplySettingsPalette 暗色分支 SuccessGreen；XAML 资源键 SuccessGreen。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkSuccessGreen = System.Windows.Media.Color.FromRgb(0x7E, 0xE0, 0xA6);

        /// <summary>深色成功绿浅底 #1B3324。旧出处：ApplySettingsPalette 暗色分支 SuccessGreenSoft；XAML 资源键 SuccessGreenSoft。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkSuccessGreenSoft = System.Windows.Media.Color.FromRgb(0x1B, 0x33, 0x24);

        /// <summary>深色成功绿边框 #2F5B44。旧出处：ApplySettingsPalette 暗色分支 SuccessGreenBorder；XAML 资源键 SuccessGreenBorder。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkSuccessGreenBorder = System.Windows.Media.Color.FromRgb(0x2F, 0x5B, 0x44);

        /// <summary>深色警告墨 #F0B85A。旧出处：ApplySettingsPalette 暗色分支 WarningInk；XAML 资源键 WarningInk。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkWarningInk = System.Windows.Media.Color.FromRgb(0xF0, 0xB8, 0x5A);

        /// <summary>深色品牌蓝 #5AA8F0。旧出处：ApplySettingsPalette 暗色分支 BrandBlue；XAML 资源键 BrandBlue。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkBrandBlue = System.Windows.Media.Color.FromRgb(0x5A, 0xA8, 0xF0);

        /// <summary>深色品牌蓝悬停 #74B8F6。旧出处：ApplySettingsPalette 暗色分支 BrandBlueHover；XAML 资源键 BrandBlueHover。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkBrandBlueHover = System.Windows.Media.Color.FromRgb(0x74, 0xB8, 0xF6);

        /// <summary>深色品牌蓝按下 #8CC6FA。旧出处：ApplySettingsPalette 暗色分支 BrandBlueActive；XAML 资源键 BrandBlueActive。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkBrandBlueActive = System.Windows.Media.Color.FromRgb(0x8C, 0xC6, 0xFA);

        /// <summary>深色品牌蓝边框 #3A6A9E。旧出处：ApplySettingsPalette 暗色分支 BrandBlueBorder；XAML 资源键 BrandBlueBorder。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkBrandBlueBorder = System.Windows.Media.Color.FromRgb(0x3A, 0x6A, 0x9E);

        /// <summary>深色品牌蓝浅底 #1E2A38。旧出处：ApplySettingsPalette 暗色分支 BrandBlueSoft；XAML 资源键 BrandBlueSoft。</summary>
        public static readonly System.Windows.Media.Color SettingsDarkBrandBlueSoft = System.Windows.Media.Color.FromRgb(0x1E, 0x2A, 0x38);

        // ──────────────────────────────────────────────────────────────────
        // 设置面板调色板 · 浅色（旧出处：ThemeService.cs ApplySettingsPalette 浅色分支；
        // 资源键同名见 SettingsResources.xaml）
        // ──────────────────────────────────────────────────────────────────

        /// <summary>设置面板浅色主文字 #0F172A。旧出处：ApplySettingsPalette 浅色分支 TextMain；XAML 资源键 TextMain。</summary>
        public static readonly System.Windows.Media.Color SettingsLightTextMain = System.Windows.Media.Color.FromRgb(0x1A, 0x1A, 0x1A);

        /// <summary>设置面板浅色次要文字 #475569。旧出处：ApplySettingsPalette 浅色分支 TextSecondary；XAML 资源键 TextSecondary。</summary>
        public static readonly System.Windows.Media.Color SettingsLightTextSecondary = System.Windows.Media.Color.FromRgb(0x5C, 0x5C, 0x5C);

        /// <summary>设置面板浅色弱化文字 #64748B。旧出处：ApplySettingsPalette 浅色分支 TextMuted；XAML 资源键 TextMuted。</summary>
        public static readonly System.Windows.Media.Color SettingsLightTextMuted = System.Windows.Media.Color.FromRgb(0x76, 0x76, 0x76);

        /// <summary>设置面板浅色浅边框 #E2E8F0。旧出处：ApplySettingsPalette 浅色分支 BorderLight；XAML 资源键 BorderLight。</summary>
        public static readonly System.Windows.Media.Color SettingsLightBorderLight = System.Windows.Media.Color.FromRgb(0xE5, 0xE5, 0xE5);

        /// <summary>设置面板浅色中边框 #CBD5E1。旧出处：ApplySettingsPalette 浅色分支 BorderMedium；XAML 资源键 BorderMedium。</summary>
        public static readonly System.Windows.Media.Color SettingsLightBorderMedium = System.Windows.Media.Color.FromRgb(0xD6, 0xD6, 0xD6);

        /// <summary>设置面板浅色极浅边框 #EEF2F6。旧出处：ApplySettingsPalette 浅色分支 BorderSubLight；XAML 资源键 BorderSubLight。</summary>
        public static readonly System.Windows.Media.Color SettingsLightBorderSubLight = System.Windows.Media.Color.FromRgb(0xED, 0xED, 0xED);

        /// <summary>弹窗外框浅色 #CBD5E1。旧出处：ApplySettingsPalette 浅色分支 DialogBorder；XAML 资源键 DialogBorder。</summary>
        public static readonly System.Windows.Media.Color SettingsLightDialogBorder = System.Windows.Media.Color.FromRgb(0xD6, 0xD6, 0xD6);

        /// <summary>设置面板浅色浅底 #F7F9FC。旧出处：ApplySettingsPalette 浅色分支 SubtleBg；XAML 资源键 SubtleBg。</summary>
        public static readonly System.Windows.Media.Color SettingsLightSubtleBg = System.Windows.Media.Color.FromRgb(0xF3, 0xF3, 0xF3);

        /// <summary>标题栏浅色 #F1F4F8。旧出处：ApplySettingsPalette 浅色分支 TitlebarBg；XAML 资源键 TitlebarBg。</summary>
        public static readonly System.Windows.Media.Color SettingsLightTitlebarBg = System.Windows.Media.Color.FromRgb(0xF3, 0xF3, 0xF3);

        /// <summary>浅色表面白 #FFFFFF。旧出处：ApplySettingsPalette 浅色分支 SurfaceWhite；XAML 资源键 SurfaceWhite。</summary>
        public static readonly System.Windows.Media.Color SettingsLightSurfaceWhite = System.Windows.Media.Color.FromRgb(0xFF, 0xFF, 0xFF);

        /// <summary>浅色卡片底 #FFFFFF。旧出处：ApplySettingsPalette 浅色分支 CardBg；XAML 资源键 CardBg。</summary>
        public static readonly System.Windows.Media.Color SettingsLightCardBg = System.Windows.Media.Color.FromRgb(0xFF, 0xFF, 0xFF);

        /// <summary>浅色输入底 #FFFFFF。旧出处：ApplySettingsPalette 浅色分支 InputBg；XAML 资源键 InputBg。</summary>
        public static readonly System.Windows.Media.Color SettingsLightInputBg = System.Windows.Media.Color.FromRgb(0xFF, 0xFF, 0xFF);

        /// <summary>浅色备注底 #F8FAFC。旧出处：ApplySettingsPalette 浅色分支 SubtleNoteBg；XAML 资源键 SubtleNoteBg。</summary>
        public static readonly System.Windows.Media.Color SettingsLightSubtleNoteBg = System.Windows.Media.Color.FromRgb(0xFA, 0xFA, 0xFA);

        /// <summary>设置页底色浅色 #F3F3F3。v4 新增，用于卡片与页面分离。</summary>
        public static readonly System.Windows.Media.Color SettingsLightPageBg = System.Windows.Media.Color.FromRgb(0xF3, 0xF3, 0xF3);

        /// <summary>浅色成功绿 #0F6B3F。旧出处：ApplySettingsPalette 浅色分支 SuccessGreen；XAML 资源键 SuccessGreen。</summary>
        public static readonly System.Windows.Media.Color SettingsLightSuccessGreen = System.Windows.Media.Color.FromRgb(0x0F, 0x6B, 0x3F);

        /// <summary>浅色成功绿浅底 #EFF8F3。旧出处：ApplySettingsPalette 浅色分支 SuccessGreenSoft；XAML 资源键 SuccessGreenSoft。</summary>
        public static readonly System.Windows.Media.Color SettingsLightSuccessGreenSoft = System.Windows.Media.Color.FromRgb(0xEF, 0xF8, 0xF3);

        /// <summary>浅色成功绿边框 #CDE8DA。旧出处：ApplySettingsPalette 浅色分支 SuccessGreenBorder；XAML 资源键 SuccessGreenBorder。</summary>
        public static readonly System.Windows.Media.Color SettingsLightSuccessGreenBorder = System.Windows.Media.Color.FromRgb(0xCD, 0xE8, 0xDA);

        /// <summary>浅色警告墨 #B45309。旧出处：ApplySettingsPalette 浅色分支 WarningInk；XAML 资源键 WarningInk。</summary>
        public static readonly System.Windows.Media.Color SettingsLightWarningInk = System.Windows.Media.Color.FromRgb(0xB4, 0x53, 0x09);

        /// <summary>浅色品牌蓝 #0067C0。旧出处：ApplySettingsPalette 浅色分支 BrandBlue；XAML 资源键 BrandBlue。</summary>
        public static readonly System.Windows.Media.Color SettingsLightBrandBlue = System.Windows.Media.Color.FromRgb(0x00, 0x67, 0xC0);

        /// <summary>浅色品牌蓝悬停 #005FB8。旧出处：ApplySettingsPalette 浅色分支 BrandBlueHover；XAML 资源键 BrandBlueHover。</summary>
        public static readonly System.Windows.Media.Color SettingsLightBrandBlueHover = System.Windows.Media.Color.FromRgb(0x00, 0x5F, 0xB8);

        /// <summary>浅色品牌蓝按下 #0052A3。旧出处：ApplySettingsPalette 浅色分支 BrandBlueActive；XAML 资源键 BrandBlueActive。</summary>
        public static readonly System.Windows.Media.Color SettingsLightBrandBlueActive = System.Windows.Media.Color.FromRgb(0x00, 0x52, 0xA3);

        /// <summary>浅色品牌蓝边框 #004080。旧出处：ApplySettingsPalette 浅色分支 BrandBlueBorder；XAML 资源键 BrandBlueBorder（XAML 初始值 #B9D9F3）。</summary>
        public static readonly System.Windows.Media.Color SettingsLightBrandBlueBorder = System.Windows.Media.Color.FromRgb(0x00, 0x40, 0x80);

        /// <summary>浅色品牌蓝浅底 #EDF5FC。旧出处：ApplySettingsPalette 浅色分支 BrandBlueSoft；XAML 资源键 BrandBlueSoft。</summary>
        public static readonly System.Windows.Media.Color SettingsLightBrandBlueSoft = System.Windows.Media.Color.FromRgb(0xED, 0xF5, 0xFC);

        // ──────────────────────────────────────────────────────────────────
        // 静态兜底资源（旧出处：ThemeService.cs EnsureStaticThemeResources）
        // ──────────────────────────────────────────────────────────────────

        /// <summary>兜底表面白 #FFFFFF。旧出处：EnsureStaticThemeResources ThemeSurface。</summary>
        public static readonly System.Windows.Media.Color StaticSurface = System.Windows.Media.Color.FromRgb(255, 255, 255);

        /// <summary>兜底主文字 #0F172A。旧出处：EnsureStaticThemeResources ThemeSurfaceText。</summary>
        public static readonly System.Windows.Media.Color StaticSurfaceText = System.Windows.Media.Color.FromRgb(15, 23, 42);

        /// <summary>兜底次要文字 #475569。旧出处：EnsureStaticThemeResources ThemeSurfaceTextSecondary。</summary>
        public static readonly System.Windows.Media.Color StaticSurfaceTextSecondary = System.Windows.Media.Color.FromRgb(71, 85, 105);

        /// <summary>兜底弱化文字 #475569。旧出处：EnsureStaticThemeResources ThemeSurfaceTextMuted。</summary>
        public static readonly System.Windows.Media.Color StaticSurfaceTextMuted = System.Windows.Media.Color.FromRgb(71, 85, 105);

        // ──────────────────────────────────────────────────────────────────
        // 焦点环度量（旧出处：ThemeService.cs EnsureStaticThemeResources FocusRing）
        // ──────────────────────────────────────────────────────────────────

        /// <summary>焦点环外边距 -2。旧出处：EnsureStaticThemeResources Border.Margin Thickness(-2)。</summary>
        public static readonly System.Windows.Thickness FocusRingMargin = new System.Windows.Thickness(-2);

        /// <summary>焦点环圆角 6。旧出处：EnsureStaticThemeResources Border.CornerRadius 6。</summary>
        public const double FocusRingCornerRadius = 6;

        /// <summary>焦点环描边厚度 2。旧出处：EnsureStaticThemeResources Border.BorderThickness 2。</summary>
        public const double FocusRingBorderThickness = 2;

        // ──────────────────────────────────────────────────────────────────
        // 圆角 / 字号 / 间距度量（旧出处：SettingsResources.xaml 内联字面量；
        // 本批次 XAML 尚未改为引用本表，仅在此登记数值事实，便于后续核账）
        // ──────────────────────────────────────────────────────────────────

        /// <summary>圆角令牌（CornerRadius 数值，单位 px）。</summary>
        public static class Radius
        {
            /// <summary>按钮 / 下拉框圆角 6。旧出处：SettingsResources.xaml ModernButton、PrimaryButton、ThemeComboBoxTemplate CornerRadius="6"。</summary>
            public const double Button = 6;

            /// <summary>侧边栏条目圆角 7。旧出处：SettingsResources.xaml SidebarRadio CornerRadius="7"。</summary>
            public const double SidebarItem = 7;

            /// <summary>开关轨道圆角 11。旧出处：SettingsResources.xaml FluentSwitchStyle track CornerRadius="11"。</summary>
            public const double SwitchTrack = 11;

            /// <summary>开关滑块圆角 6。旧出处：SettingsResources.xaml FluentSwitchStyle thumb CornerRadius="6"。</summary>
            public const double SwitchThumb = 6;

            /// <summary>复选框方框圆角 4。旧出处：SettingsResources.xaml FluentCheckBoxStyle box CornerRadius="4"。</summary>
            public const double CheckBoxBox = 4;

            /// <summary>下拉条目圆角 4。旧出处：SettingsResources.xaml ComboBoxItem itemBorder CornerRadius="4"。</summary>
            public const double ComboBoxItem = 4;

            /// <summary>滚动条滑块圆角 1.5。旧出处：SettingsResources.xaml ScrollBar thumbBorder CornerRadius="1.5"。</summary>
            public const double ScrollThumb = 1.5;

            /// <summary>弹窗外框圆角 8。旧出处：SettingsResources.xaml DialogFrameStyle CornerRadius="8"。</summary>
            public const double DialogFrame = 8;

            /// <summary>弹窗内关闭按钮圆角 4。旧出处：SettingsResources.xaml DialogCloseButtonStyle btnBorder CornerRadius="4"。</summary>
            public const double DialogCloseButton = 4;
        }

        /// <summary>字号令牌（FontSize 数值，单位 px）。</summary>
        public static class FontSize
        {
            /// <summary>普通按钮字号 12.5。旧出处：SettingsResources.xaml ModernButton FontSize="12.5"。</summary>
            public const double Button = 12.5;

            /// <summary>工具条按钮字号 12。旧出处：SettingsResources.xaml BarButton、BarDangerButton FontSize="12"。</summary>
            public const double BarButton = 12;

            /// <summary>侧边栏条目字号 13。旧出处：SettingsResources.xaml SidebarRadio FontSize="13"。</summary>
            public const double SidebarItem = 13;

            /// <summary>下拉条目字号 12.5。旧出处：SettingsResources.xaml ComboBoxItem FontSize="12.5"。</summary>
            public const double ComboBoxItem = 12.5;
        }

        /// <summary>尺寸 / 间距令牌（Height、Padding、Width、Margin 等数值，单位 px）。</summary>
        public static class ControlSize
        {
            /// <summary>普通按钮高度 32。旧出处：SettingsResources.xaml ModernButton Height="32"。</summary>
            public const double ButtonHeight = 32;

            /// <summary>普通按钮水平内边距 14。旧出处：SettingsResources.xaml ModernButton Padding="14,0"。</summary>
            public const double ButtonPaddingX = 14;

            /// <summary>工具条按钮高度 28。旧出处：SettingsResources.xaml BarButton、BarDangerButton Height="28"。</summary>
            public const double BarButtonHeight = 28;

            /// <summary>工具条按钮水平内边距 11。旧出处：SettingsResources.xaml BarButton、BarDangerButton Padding="11,0"。</summary>
            public const double BarButtonPaddingX = 11;

            /// <summary>开关轨道宽 40。旧出处：SettingsResources.xaml FluentSwitchStyle track Width="40"。</summary>
            public const double SwitchTrackWidth = 40;

            /// <summary>开关轨道高 22。旧出处：SettingsResources.xaml FluentSwitchStyle track Height="22"。</summary>
            public const double SwitchTrackHeight = 22;

            /// <summary>开关滑块边长 12。旧出处：SettingsResources.xaml FluentSwitchStyle thumb Width/Height="12"。</summary>
            public const double SwitchThumbSize = 12;

            /// <summary>侧边栏条目高度 36。旧出处：SettingsResources.xaml SidebarRadio Height="36"。</summary>
            public const double SidebarItemHeight = 36;

            /// <summary>侧边栏条目水平内边距 11。旧出处：SettingsResources.xaml SidebarRadio Padding="11,0"。</summary>
            public const double SidebarPaddingX = 11;

            /// <summary>侧边栏条目下边距 3。旧出处：SettingsResources.xaml SidebarRadio Margin="0,0,0,3"。</summary>
            public const double SidebarMarginBottom = 3;

            /// <summary>复选框方框边长 16。旧出处：SettingsResources.xaml FluentCheckBoxStyle box Width/Height="16"。</summary>
            public const double CheckBoxBoxSize = 16;

            /// <summary>复选框勾形视口边长 10。旧出处：SettingsResources.xaml FluentCheckBoxStyle checkHost Width/Height="10"。</summary>
            public const double CheckCheckSize = 10;

            /// <summary>滚动条宽 4。旧出处：SettingsResources.xaml ScrollBar Width="4"。</summary>
            public const double ScrollBarWidth = 4;

            /// <summary>窗口关闭按钮边长 44。旧出处：SettingsResources.xaml CloseButtonStyle Width/Height="44"。</summary>
            public const double CloseButtonSize = 44;

            /// <summary>窗口关闭按钮图标视口 17。旧出处：SettingsResources.xaml CloseButtonStyle Viewbox Width/Height="17"。</summary>
            public const double CloseButtonIconSize = 17;

            /// <summary>弹窗内关闭按钮边长 26。旧出处：SettingsResources.xaml DialogCloseButtonStyle Width/Height="26"。</summary>
            public const double DialogCloseButtonSize = 26;

            /// <summary>弹窗内关闭按钮图标视口 19（GeoClose 占 24 网格的 14 单位 → 字形 11.1px，线宽 1.8×19/24≈1.4px）。旧出处：SettingsResources.xaml DialogCloseButtonStyle Viewbox Width/Height。</summary>
            public const double DialogCloseButtonIconSize = 19;
        }

        /// <summary>描边厚度令牌（BorderThickness / StrokeThickness 数值）。</summary>
        public static class Spacing
        {
            /// <summary>复选框方框描边 1.5。旧出处：SettingsResources.xaml FluentCheckBoxStyle box BorderThickness="1.5"。</summary>
            public const double CheckBoxBorder = 1.5;

            /// <summary>复选框勾形笔画 1.8。旧出处：SettingsResources.xaml FluentCheckBoxStyle check StrokeThickness="1.8"。</summary>
            public const double CheckStroke = 1.8;
        }
    }
}
