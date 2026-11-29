using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
// 宿主工程开了 UseWindowsForms，隐式 using 会把 System.Drawing / System.Windows.Forms
// 一起带进来，Window / Point / Size / Rect / Color / Brush 全部变成二义引用。
// 本工程是 WPF 的，这里一次性固定下来（详见 LESSONS.md 第 5 条）。
using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;
using Size = System.Windows.Size;
using Window = System.Windows.Window;

namespace SnapFind.Plugin.Testing
{
    /// <summary>
    /// 插件的测试宿主环境：STA 线程 + 真实主题资源 + 布局与离屏渲染。
    ///
    /// 目的：把 SKILL.md 里的第 4 关（视觉）和第 5 关（行为）从"人眼比对截图、手动点一遍"
    /// 变成 `dotnet test` 里会红的断言。用法见 .agents/skills/snapfind-plugin-dev/references/test-host.md。
    ///
    /// 三条使用原则：
    /// 1. 一切 WPF 操作都在 <see cref="Run"/> 给的 STA 线程里做（xunit 的线程不是 STA）；
    /// 2. 断言几何（坐标、宽度、基线和间隙），不要断言"看着像"；
    /// 3. 渲染出的 PNG 只是取证材料，可以存盘给人工复核，但**通过与否**由断言决定。
    /// </summary>
    public static class PluginTestHost
    {
        private static readonly object AppGate = new();

        /// <summary>在 STA 线程里执行；宿主主题资源已经装好。UI 断言都从这里进。</summary>
        public static void Run(Action action)
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    EnsureApplication();
                    action();
                }
                catch (Exception ex) { captured = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            thread.Join();
            if (captured != null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(captured).Throw();
        }

        /// <summary>
        /// 装好 Application 与宿主资源字典（Icons.xaml / SettingsResources.xaml），并应用主题。
        /// 一个进程只能有一个 Application，所以多个测试类共用这一份。
        /// </summary>
        public static Application EnsureApplication()
        {
            lock (AppGate)
            {
                // Application 的资源解析依赖 _resourceAssembly，测试宿主没有加载 App.xaml，需要手动补。
                var field = typeof(Application).GetField("_resourceAssembly", BindingFlags.Static | BindingFlags.NonPublic);
                field?.SetValue(null, typeof(SnapFind.App).Assembly);

                var app = Application.Current ?? new Application();
                AddDictionary(app, "GeoGrid", "pack://application:,,,/SnapFind.Ui;component/Theme/Icons.xaml");
                AddDictionary(app, "TextMain", "pack://application:,,,/SnapFind.Ui;component/Theme/SettingsResources.xaml");
                App.ApplyTheme();
                return app;
            }
        }

        private static void AddDictionary(Application app, string probeKey, string uri)
        {
            if (app.Resources.Contains(probeKey)) return;
            try
            {
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(uri) });
            }
            catch (IOException)
            {
                // 资源字典缺失时让断言自己报"颜色是空的"，比在这里抛更难误导。
            }
        }

        /// <summary>跑一次 Dispatcher 到 ContextIdle：让 Loaded / 绑定 / 布局真正落地。</summary>
        public static void Pump(Dispatcher? dispatcher = null)
        {
            var frame = new DispatcherFrame();
            (dispatcher ?? Dispatcher.CurrentDispatcher)
                .BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }

        /// <summary>
        /// 把一棵控件树按给定宽度排版并返回它（不弹窗）。
        /// 适用于"不需要 Window/Loaded 逻辑"的设置区；需要 Loaded 的用 <see cref="Render"/>。
        /// </summary>
        public static T Layout<T>(T content, double width = 420, double height = double.PositiveInfinity)
            where T : FrameworkElement
        {
            content.Measure(new Size(width, height));
            content.Arrange(new Rect(0, 0, width, content.DesiredSize.Height));
            content.UpdateLayout();
            return content;
        }

        /// <summary>
        /// 把控件树放进一个屏幕外的真实 Window 里排版并渲染成位图。
        /// 返回的位图与 <paramref name="content"/> 的尺寸一致（不含窗口边距）。
        ///
        /// 为什么要 Show()：DynamicResource 要到真正进入可视树、跑完 Loaded 才解析，
        /// 直接 Measure 一个游离的元素会得到一堆透明画刷，几何断言就失去意义。
        /// 窗口放在屏幕外并且不进任务栏，看不见也不抢焦点。
        /// </summary>
        public static BitmapSource Render(FrameworkElement content, double width = 420, double height = 0)
        {
            var window = new Window
            {
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                Left = -32000,
                Top = -32000,
                Width = width,
                SizeToContent = height > 0 ? SizeToContent.Manual : SizeToContent.Height,
                Height = height > 0 ? height : 0,
                Content = new Border { Padding = new Thickness(0), Child = content }
            };
            window.SetResourceReference(Window.BackgroundProperty, "ThemeWindowBg");

            try
            {
                window.Show();
                Pump();
                window.UpdateLayout();
                content.UpdateLayout();

                int w = Math.Max(1, (int)Math.Ceiling(content.ActualWidth));
                int h = Math.Max(1, (int)Math.Ceiling(content.ActualHeight));

                // 先画一层不透明底色：透明窗口直接渲染出来的 PNG 是透明的，扫"墨迹"会全空。
                var visual = new DrawingVisual();
                using (DrawingContext dc = visual.RenderOpen())
                {
                    var background = window.Background ?? Brushes.White;
                    dc.DrawRectangle(background, null, new Rect(0, 0, w, h));
                    dc.DrawRectangle(new VisualBrush(content), null, new Rect(0, 0, w, h));
                }

                var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                bitmap.Freeze();
                return bitmap;
            }
            finally
            {
                try { window.Close(); } catch { /* 关窗期间的异常不该盖住真正的断言失败 */ }
                Pump();
            }
        }

        /// <summary>把位图存成 PNG（取证用；断言失败时把路径打进消息里）。</summary>
        public static string SavePng(BitmapSource bitmap, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using FileStream stream = File.Create(path);
            encoder.Save(stream);
            return path;
        }
    }
}
