using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace SnapFind.Tests
{
    /// <summary>UI 测试共享宿主：主题资源、STA 线程、必需的画笔键。</summary>
    internal static class UiTestHost
    {
        public static readonly string[] RequiredKeys = new[]
        {
            "ThemeWindowBg",
            "ThemeWindowBorder",
            "ThemeText",
            "ThemeSubText",
            "ThemeInputBg",
            "ThemeInputFg",
            "ThemeInputBorder",
            "ThemeBtnBg",
            "ThemeBtnFg",
            "ThemeBtnBorder",
            "ThemeHoverBg",
            "ThemeHoverBorder",
            "ThemeAccent",
            "ThemeAccentHover",
            "ThemeAccentActive",
            "ThemeAccentBorder",
            "ThemeDanger",
            "ThemeDangerHover",
            "ThemeWarning"
        };

        /// <summary>
        /// 测试宿主没有加载 App.xaml，需手动补上共享图标资源字典，否则窗口 XAML 里的
        /// StaticResource Geo* 会解析失败。
        /// </summary>
        public static Application EnsureAppWithIcons()
        {
            var field = typeof(Application).GetField("_resourceAssembly", BindingFlags.Static | BindingFlags.NonPublic);
            field?.SetValue(null, typeof(SnapFind.App).Assembly);
            var app = Application.Current ?? new Application();
            if (!app.Resources.Contains("GeoGrid"))
            {
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/SnapFind.Ui;component/Theme/Icons.xaml")
                });
            }
            if (!app.Resources.Contains("TextMain"))
            {
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/SnapFind.Ui;component/Theme/SettingsResources.xaml")
                });
            }
            App.ApplyTheme();
            return app;
        }

        public static void RunOnSta(Action action)
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try { action(); }
                catch (Exception ex) { captured = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (captured != null) ExceptionDispatchInfo.Capture(captured).Throw();
        }
    }
}
