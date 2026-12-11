using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SnapFind.Plugin.Abstractions;
using Clipboard = System.Windows.Clipboard;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;



namespace SnapFind

{

    public partial class ResultWindow : Window

    {

        private readonly string _initialText;

        private readonly Rect _selectionRect;

        private bool _isPinned = false;

        /// <summary>结果窗口的显式状态（普通/置顶/关闭中）。</summary>
        public ResultWindowState ResultState => _isClosing ? ResultWindowState.Closing : (_isPinned ? ResultWindowState.Pinned : ResultWindowState.Normal);

        // 尺寸重算的防抖标记与关闭标记

        private bool _resizeScheduled = false;

        private bool _isClosing = false;

        /// <summary>
        /// 展开内嵌译文面板前记录的 Row1（识别文本框）实际像素高度（自然行高）。
        /// 展开期间把 Row1 锁成该固定高度，收起时还原为 *；保证展开前后文本框高度不变。
        /// </summary>
        private double? _row1LockedHeight;

        /// <summary>首次在收起态记录的 Row1 自然行高，作为后续锁定的稳定基准（避免被拉伸后的 Frame 高度污染）。</summary>
        private double? _naturalRow1Height;

        /// <summary>展开译文面板期间锁定的窗口高度（收起态值）；面板可见期间任何重算都不得抬高窗口。</summary>
        private double? _lockedWindowHeight;

        /// <summary>展开译文面板时需要额外加高的像素（实测面板高度 + 间距）；收起或还原时归零。</summary>
        private double _panelExtraHeight;

        /// <summary>GrowWindowForPanel 执行期重入保护标记，屏蔽自身改动 MaxHeight / Height 触发的 SizeChanged。</summary>
        private bool _isGrowingWindowForPanel;

        /// <summary>GrowWindowForPanel 调度合并标记，避免同帧内多次 SizeChanged 重复排队。</summary>
        private bool _growPanelScheduled;

        /// <summary>内嵌译文面板容器当前是否可见。</summary>
        private bool IsTransPanelVisible
        {
            get => OcrTransPanelScroll != null && OcrTransPanelScroll.Visibility == Visibility.Visible;
            set
            {
                if (OcrTransPanelScroll != null)
                {
                    OcrTransPanelScroll.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }

        /// <summary>展开前把 Row1 锁成收起态自然行高（取行定义高度，不用会被拉伸的 Frame 高度）。</summary>
        private void LockRow1Height()
        {
            if (RootGrid == null) return;

            RowDefinition row = RootGrid.RowDefinitions[1];
            if (_row1LockedHeight != null)
            {
                row.Height = new GridLength(_row1LockedHeight.Value, GridUnitType.Pixel);
                return;
            }

            if (!row.Height.IsStar)
            {
                if (_naturalRow1Height is > 0)
                {
                    _row1LockedHeight = _naturalRow1Height.Value;
                    row.Height = new GridLength(_row1LockedHeight.Value, GridUnitType.Pixel);
                }
                return;
            }

            double h = row.ActualHeight;
            if (h <= 0) h = _naturalRow1Height ?? 0;
            if (h > 0)
            {
                _naturalRow1Height ??= h;
                _row1LockedHeight = h;
                row.Height = new GridLength(h, GridUnitType.Pixel);
            }
        }

        /// <summary>收起面板后把 Row1 还原为 * 自适应。</summary>
        private void RestoreRow1Height()
        {
            if (RootGrid == null) return;

            RootGrid.RowDefinitions[1].Height = new GridLength(1, GridUnitType.Star);
            _row1LockedHeight = null;
        }

        /// <summary>记录收起态窗口高度作为锁定基准；展开期间 CalculateOptimalContentSize 不再抬高窗口。</summary>
        private void LockWindowHeight()
        {
            if (!_lockedWindowHeight.HasValue && Height > 0 && !double.IsNaN(Height))
            {
                _lockedWindowHeight = Height;
            }
        }

        /// <summary>
        /// 统一的译文面板可见性入口：启动自动翻译与点击翻译按钮都走这里。
        /// 展开 = 锁定窗口高 + 锁定 Row1 自然行高 + 显示面板；收起 = 还原 Row1 + 释放窗口高锁定。
        /// </summary>
        private void SetTranslationPanelVisible(bool visible)
        {
            if (visible)
            {
                LockWindowHeight();
                LockRow1Height();
                IsTransPanelVisible = true;
                GrowWindowForPanel();
            }
            else
            {
                IsTransPanelVisible = false;
                RestoreRow1Height();
                ResetPanelSpaceSharing();
                _panelExtraHeight = 0;
                if (_lockedWindowHeight.HasValue)
                {
                    Height = Math.Round(Math.Clamp(_lockedWindowHeight.Value, MinWindowHeight, _maxWindowHeight));
                }
                _lockedWindowHeight = null;
            }
        }

        /// <summary>
        /// 展开译文区后的空间分配：
        ///
        ///   ① 都放得下（识别框原高 + 面板想要的高度 ≤ 可用高度）：识别框不动，窗口按需长高；
        ///   ② 放不下（长识别文本）：窗口长到上限，然后**按比例分配**——识别框保底 35%、最多 60%，
        ///      剩下的给译文区，两边各自滚动。
        ///
        /// 之前的写法在情形② 把识别框直接改成 <c>*</c>，结果 Auto 行的面板把空间吃干，
        /// 识别框被压到只剩两行（用户看到的就是“输入区域高度很低”）。
        /// </summary>
        internal readonly record struct PanelLayoutResult(
            double Row1Height,
            double PanelMaxHeight,
            double PanelExtraHeight,
            double WindowHeight,
            bool FitsWithoutSharing);

        /// <summary>
        /// 计算内嵌译文面板展开时的 Row1 高度、面板上限与窗口目标高度（纯函数，便于单测验证临界值）。
        /// </summary>
        internal static PanelLayoutResult ComputePanelLayout(
            double lockedWindowHeight,
            double row1Natural,
            double panelWant,
            double panelRowMargin,
            double minWindowHeight,
            double maxWindowHeight,
            double row1MinHeight = 48.0)
        {
            double safeRow1 = Math.Max(0, row1Natural);
            double safeMargin = Math.Max(0, panelRowMargin);

            // 窗口高度里不归 Row1/Row2 的部分：标题栏 + 底栏 + 边距
            double chrome = Math.Max(0, lockedWindowHeight - safeRow1);
            double available = Math.Max(0, maxWindowHeight - chrome);

            // 面板尚未完成首次布局测量时，不再用 190px 兜底高估（会导致加载态底栏下方出现大块留白）；
            // 待面板渲染出真实高度并触发 SizeChanged 后再按实测值精确长高。
            if (panelWant <= 0 || double.IsNaN(panelWant) || double.IsInfinity(panelWant))
            {
                double baseHeight = Math.Round(Math.Clamp(lockedWindowHeight, minWindowHeight, maxWindowHeight));
                return new PanelLayoutResult(safeRow1, double.PositiveInfinity, 0, baseHeight, true);
            }

            if (safeRow1 + panelWant + safeMargin <= available)
            {
                // ① 都放得下：把 Row1 复原为自然行高，窗口按需精确长高，面板不限高
                double panelExtra = panelWant + safeMargin;
                double fit = chrome + safeRow1 + panelExtra;
                double targetHeight = Math.Round(Math.Clamp(fit, minWindowHeight, maxWindowHeight));
                return new PanelLayoutResult(safeRow1, double.PositiveInfinity, panelExtra, targetHeight, true);
            }

            // ② 放不下：窗口长到上限，优先满足译文面板按内容自适扩展（封顶 360px，超出内部滚动），
            // 其余空间全部分给识别框（保底至少 160px 或可用高度的 28%，不低于 row1MinHeight）。
            double maxPanelSpace = Math.Max(0, available - safeMargin);
            double ocrFloor = Math.Max(row1MinHeight, Math.Min(safeRow1, Math.Max(160.0, available * 0.28)));
            double panelCap = Math.Max(0, maxPanelSpace - ocrFloor);
            double panelTarget = Math.Min(panelWant, Math.Max(360.0, maxPanelSpace - safeRow1));
            double panelShare = Math.Min(panelTarget, panelCap);
            double ocrShare = Math.Max(row1MinHeight, maxPanelSpace - panelShare);

            double clampedMax = Math.Round(Math.Max(minWindowHeight, maxWindowHeight));
            return new PanelLayoutResult(ocrShare, panelShare, panelShare + safeMargin, clampedMax, false);
        }

        private void GrowWindowForPanel()
        {
            if (_isGrowingWindowForPanel || _growPanelScheduled) return;
            _growPanelScheduled = true;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _growPanelScheduled = false;
                if (_isGrowingWindowForPanel || !IsTransPanelVisible || !_lockedWindowHeight.HasValue) return;

                _isGrowingWindowForPanel = true;
                try
                {
                    RootGrid.UpdateLayout();

                    double row1Natural = _row1LockedHeight ?? _naturalRow1Height ?? 0;
                    if (row1Natural <= 0) row1Natural = RootGrid.RowDefinitions[1].ActualHeight;

                    // 实读 XAML 中 OcrTransPanelScroll 的上下 Margin，避免硬编码与 XAML 脱节
                    double panelRowMargin = Math.Max(0, OcrTransPanelScroll.Margin.Top + OcrTransPanelScroll.Margin.Bottom);

                    // 先放开上限量一次“面板内容到底想要多高”
                    // 注意：当长文本把 Row1 撑满 MaxHeight 窗口时，RootGrid 分给 Row2 的可用槽位只剩底部几十像素，
                    // 仅靠 RootGrid.UpdateLayout() 会让 OcrTransPanel 在受限槽位下被裁剪，DesiredSize.Height 严重偏小。
                    // 这里按当前可用宽度、无限高度单独 Measure 一次 OcrTransPanel，拿到真实自然高度。
                    OcrTransPanelScroll.MaxHeight = double.PositiveInfinity;
                    RootGrid.UpdateLayout();

                    double measureWidth = OcrTransPanelScroll.ActualWidth;
                    if (measureWidth <= 0)
                    {
                        double lrMargin = Math.Max(0, OcrTransPanelScroll.Margin.Left + OcrTransPanelScroll.Margin.Right);
                        measureWidth = Math.Max(120, RootGrid.ActualWidth - lrMargin);
                    }
                    OcrTransPanel.Measure(new System.Windows.Size(measureWidth, double.PositiveInfinity));

                    double panelWant = OcrTransPanel.DesiredSize.Height;
                    if (panelWant <= 0 && OcrTransPanelScroll.DesiredSize.Height > panelRowMargin)
                    {
                        panelWant = OcrTransPanelScroll.DesiredSize.Height - panelRowMargin;
                    }

                    PanelLayoutResult layout = ComputePanelLayout(
                        _lockedWindowHeight.Value,
                        row1Natural,
                        panelWant,
                        panelRowMargin,
                        MinWindowHeight,
                        _maxWindowHeight,
                        RootGrid.RowDefinitions[1].MinHeight);

                    if (!layout.FitsWithoutSharing)
                    {
                        // 长文分栏模式：Row1 用 Star 自适应让出空间，OcrTransPanelScroll.MaxHeight 预留到分栏上限，
                        // 避免 Loading 态的 ~70px 临时高度把 MaxHeight 锁死，导致译文异步到达后 SizeChanged 无法触发。
                        double chrome = Math.Max(0, _lockedWindowHeight.Value - row1Natural);
                        double available = Math.Max(0, _maxWindowHeight - chrome - panelRowMargin);
                        double ocrFloor = Math.Max(RootGrid.RowDefinitions[1].MinHeight, Math.Min(row1Natural, Math.Max(160.0, available * 0.28)));
                        double panelCap = Math.Max(layout.PanelMaxHeight, Math.Min(360.0, Math.Max(0, available - ocrFloor)));

                        RootGrid.RowDefinitions[1].Height = new GridLength(1, GridUnitType.Star);
                        OcrTransPanelScroll.MaxHeight = panelCap;
                    }
                    else
                    {
                        RootGrid.RowDefinitions[1].Height = new GridLength(layout.Row1Height, GridUnitType.Pixel);
                        OcrTransPanelScroll.MaxHeight = layout.PanelMaxHeight;
                    }
                    _panelExtraHeight = layout.PanelExtraHeight;
                    Height = layout.WindowHeight;

                    // 在重入保护期内提交一次布局，吸收本次 MaxHeight / Height 改动引发的 SizeChanged
                    RootGrid.UpdateLayout();
                }
                finally
                {
                    _isGrowingWindowForPanel = false;
                }
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        /// <summary>收起面板时把识别框恢复成自适应，并清掉面板的高度上限。</summary>
        private void ResetPanelSpaceSharing()
        {
            OcrTransPanelScroll.MaxHeight = double.PositiveInfinity;
        }



        public ResultWindow(string text, Rect selectionRect)

        {

            InitializeComponent();

            _initialText = text;

            _selectionRect = selectionRect;



            OcrTextBox.Text = _initialText;

            // 像主流截图工具：焦点离开结果窗口就自动收起，不需要用户手动点关闭。
            // 钉住的窗口不关；展开着译文面板时也不关（用户正在读译文）。
            Deactivated += ResultWindow_Deactivated;
            Activated += (_, _) => _autoCloseSeq++;

            // 窗口进场：内容层淡入 + 0.98→1；窗口本身不做透明度动画，避免文字发虚

            Motion.AnimateWindowIn(this);
            Motion.EnableAnimatedClose(this);

        }

        private int _autoCloseSeq;

        private async void ResultWindow_Deactivated(object? sender, EventArgs e)
        {
            if (_isPinned || _isClosing) return;
            int seq = ++_autoCloseSeq;
            await System.Threading.Tasks.Task.Delay(600);
            if (seq != _autoCloseSeq || _isClosing || _isPinned || IsActive) return;
            // 译文面板也不再豁免：离开窗口就收起，中文档由用户在托盘/设置里回看，
            // 想留在屏幕上读译文就点图钉固定。
            Close();
        }



        [DllImport("dwmapi.dll")]

        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);



        [DllImport("user32.dll", SetLastError = true)]

        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);



        [DllImport("user32.dll")]

        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);



        private const int GWL_STYLE = -16;

        private const int WS_SYSMENU = 0x00080000;



        private void BuildPluginActions()

        {

            if (PluginActionsPanel == null) return;



            PluginActionsPanel.Children.Clear();

            PluginActionsPanel.Visibility = Visibility.Collapsed;



            IReadOnlyList<PluginManager.PluginResultActionEntry> actions;

            try { actions = PluginManager.GetResultActions(); }

            catch { return; }

            if (actions.Count == 0) return;



            var overflow = new List<PluginManager.PluginResultActionEntry>();

            int primaryCount = 0;



            foreach (PluginManager.PluginResultActionEntry entry in actions)

            {

                bool enabled;

                try { enabled = entry.Action.IsEnabled; }

                catch { enabled = false; }

                if (!enabled) continue;



                bool primary;

                try { primary = entry.Action.IsPrimary; }

                catch { primary = false; }



                if (primary && primaryCount < 2)

                {

                    PluginActionsPanel.Children.Add(CreatePluginActionButton(entry));

                    primaryCount++;

                }

                else

                {

                    overflow.Add(entry);

                }

            }



            if (overflow.Count > 0)

            {

                var menuButton = new System.Windows.Controls.Button

                {

                    Content = Localization.BtnPluginActions,

                    Style = TryFindResource("ModernButton") as Style,

                    Padding = new Thickness(11, 0, 11, 0),

                    Margin = new Thickness(0, 0, 8, 0)

                };



                var menu = new System.Windows.Controls.ContextMenu();

                foreach (PluginManager.PluginResultActionEntry entry in overflow)

                {

                    PluginManager.PluginResultActionEntry captured = entry;

                    var item = new System.Windows.Controls.MenuItem

                    {

                        Header = SafeActionLabel(captured)

                    };

                    item.Click += (_, _) => _ = RunPluginActionAsync(captured);

                    menu.Items.Add(item);

                }



                menuButton.ContextMenu = menu;

                menuButton.Click += (_, _) =>

                {

                    menu.PlacementTarget = menuButton;

                    menu.IsOpen = true;

                };

                PluginActionsPanel.Children.Add(menuButton);

            }



            PluginActionsPanel.Visibility = PluginActionsPanel.Children.Count > 0

                ? Visibility.Visible

                : Visibility.Collapsed;

            if (PluginActionsPanel.Visibility == Visibility.Visible)
            {
                _minWindowWidth = Math.Max(_minWindowWidth, Math.Min(_maxWindowWidth, 410.0));
                MinWidth = Math.Max(MinWidth, _minWindowWidth);
                if (!double.IsNaN(Width) && Width < _minWindowWidth)
                {
                    Width = _minWindowWidth;
                }
            }

        }



        private System.Windows.Controls.Button CreatePluginActionButton(PluginManager.PluginResultActionEntry entry)

        {

            var button = new System.Windows.Controls.Button

            {

                Content = SafeActionLabel(entry),

                ToolTip = SafeActionTooltip(entry),

                Style = TryFindResource("ModernButton") as Style,

                Padding = new Thickness(11, 0, 11, 0),

                Margin = new Thickness(0, 0, 8, 0)

            };

            button.Click += (_, _) => _ = RunPluginActionAsync(entry);

            return button;

        }



        private static string SafeActionLabel(PluginManager.PluginResultActionEntry entry)

        {

            try

            {

                string name = entry.Action.DisplayName;

                return string.IsNullOrWhiteSpace(name) ? entry.ActionId : name;

            }

            catch

            {

                return entry.ActionId;

            }

        }



        private static string? SafeActionTooltip(PluginManager.PluginResultActionEntry entry)

        {

            try { return entry.Action.Tooltip; }

            catch { return null; }

        }



        private async Task RunPluginActionAsync(PluginManager.PluginResultActionEntry entry)

        {

            try

            {

                (bool ok, string error) = await PluginManager.ExecuteResultActionAsync(

                    entry.PluginId,

                    entry.ActionId,

                    OcrTextBox.Text ?? "",

                    null,

                    "single",

                    this);



                if (!ok)

                {

                    ModernDialog.Show(Localization.MsgPluginCommandFailed, Localization.TitleError,

                        MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: error);

                }

            }

            catch (Exception ex)

            {

                try { DiagLog.Error("Plugin", "result action failed", ex); } catch { }

            }

        }





        private void Window_Loaded(object sender, RoutedEventArgs e)

        {

            try

            {

                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;

                if (Environment.OSVersion.Version.Major >= 10 && Environment.OSVersion.Version.Build >= 22000)

                {

                    int preference = 2; // DWMWCP_ROUND

                    DwmSetWindowAttribute(hwnd, 33, ref preference, sizeof(int));

                }



                // Remove system menu and buttons to prevent default OS caption buttons from showing up on click/drag

                int value = GetWindowLong(hwnd, GWL_STYLE);

                SetWindowLong(hwnd, GWL_STYLE, value & ~WS_SYSMENU);

            }

            catch { }



            // Dynamically refresh system theme resources before rendering

            ThemeService.ApplyTheme();



            // Set result font size before calculating window layout metrics

            int fontSize = ConfigManager.Current.ResultFontSize;

            if (fontSize > 0)

            {

                OcrTextBox.FontSize = fontSize;

            }



            // Position the window near the selection

            PositionWindow();



            // 文本变化时：更新字数统计，并在用户编辑后重新适配窗口尺寸

            OcrTextBox.TextChanged += OcrTextBox_TextChanged;



            // 订阅 OCR 后台精修结果（多语言自动路由重赛成功后会把更准确的结果回传）

            OcrHelper.RefinedTextReady += OnRefinedTextReady;



            // Apply localized text and initial visuals

            ApplyLocalization();



            OcrTextBox.Focus();

            OcrTextBox.SelectAll();



            if (ConfigManager.Current.AutoCopyToClipboard)

            {

                if (!string.IsNullOrEmpty(_initialText))

                {

                    ClipboardHelper.SetText(_initialText);

                }

            }



            SetupTextBoxContextMenu();

            BuildPluginActions();
            // 底栖响应式：宽度不够时把按钮文字收起，只留图标，避免文字被裁、按钮互压。
            // 注意：Window_Loaded 里再挂 Loaded 已经没机会触发了，所以这里直接调一次。
            UpdateBottomBarDensity();
            SizeChanged += (_, _) => UpdateBottomBarDensity();

            // 底栖换行的真正信号：它自己的实际高度变了。
            // 不依赖“测量时机”（插件按钮可能在本轮布局之后才就位），只要底栖从 1 行变成 2 行，
            // 就把窗口的高补上同样的差值，反之亦然。
            if (BottomBar != null)
            {
                _bottomBarHeight = BottomBar.ActualHeight;
                BottomBar.SizeChanged += (_, e) => FollowBottomBarHeight(e.NewSize.Height);
            }

            // 装了翻译插件时给结果窗口一个最小宽度：内嵌译文区那行「自动检测 / 翻译 / 在窗口中打开」
            // 在 240px 下会被挤成两行、语言名被裁，所以把它抬到 360（只有插件在时才抬，纯净版不受影响）。
            if (PluginManager.IsTranslationPluginAvailable)
            {
                _minWindowWidth = 360;
                MinWidth = Math.Max(MinWidth, _minWindowWidth);
            }



            if (PluginManager.IsTranslationPluginAvailable && ConfigManager.Current.AutoTranslateOcrResult)

            {

                EnsureInlineTranslationPanel();

                SetTranslationPanelVisible(true);

                TranslateBtn.Visibility = Visibility.Visible;

                // 不再主动抬高窗口高度/最小高度：译文面板由 ScrollViewer 限高 190 内部滚动，
                // 文本框 Row1 保持自然高度，窗口只随面板自身的限高内容增长。

            }

            else

            {

                SetTranslationPanelVisible(false);

                TranslateBtn.Visibility = PluginManager.IsTranslationPluginAvailable ? Visibility.Visible : Visibility.Collapsed;

            }



            // 窗口渲染完成并进入空闲后，延迟 800ms 触发一次平滑工作集整理，

            // 将 OCR 推理及全屏截图产生的临时位图与显存页释放给操作系统，

            // 使得任务管理器中的内存占用快速回落至平稳基线（约 25MB~35MB）。

            Dispatcher.BeginInvoke(new Action(() =>
            {
                OcrHelper.TrimAfterUiRender(150);
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);

        }



        /// <summary>

        /// 文本变化处理：更新字数统计；若内容被用户编辑过，则重新按内容适配窗口尺寸。

        /// </summary>

        private void OcrTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)

        {

            UpdateCharCount();



            if (_suppressTextChangedResize)

            {

                return;

            }



            // 合并同一轮编辑产生的多次触发，避免每敲一个字符就重排一次

            if (!_resizeScheduled)

            {

                _resizeScheduled = true;

                Dispatcher.BeginInvoke(new Action(() =>

                {

                    _resizeScheduled = false;

                    if (!IsVisible || _isClosing)

                    {

                        return;

                    }

                    try

                    {

                        CalculateOptimalContentSize();

                    }

                    catch { }

                }), System.Windows.Threading.DispatcherPriority.Background);

            }

        }



        /// <summary>

        /// 接收 OCR 后台精修后的文本（多语言降级重试的结果），就地更新并重新适配尺寸。

        /// </summary>

        private void OnRefinedTextReady(string refinedText)

        {

            if (string.IsNullOrWhiteSpace(refinedText))

            {

                return;

            }



            try

            {

                // 插件文本变换要在 UI 线程取快照（插件列表只在 UI 线程变更），

                // 变换本身在后台线程执行，完成后再回 UI 应用文本。

                Dispatcher.BeginInvoke(new Action(async () =>

                {

                    try

                    {

                        string finalText = await PluginManager.ApplyTextTransformsAsync(refinedText, "refined");

                        ApplyRefinedText(finalText);

                    }

                    catch { }

                }), System.Windows.Threading.DispatcherPriority.Background);

            }

            catch { }

        }



        private void ApplyRefinedText(string refinedText)

        {

            try

            {

                if (_isClosing || !IsVisible)

                {

                    return;

                }

                if (string.Equals(OcrTextBox.Text, refinedText, StringComparison.Ordinal))

                {

                    return;

                }

                _suppressTextChangedResize = true;

                OcrTextBox.Text = refinedText;

                _suppressTextChangedResize = false;

                UpdateCharCount();

                CalculateOptimalContentSize();

            }

            catch { }

        }



        private void PinButton_Click(object sender, RoutedEventArgs e)

        {

            TogglePin();

        }



        private void TogglePin()

        {

            _isPinned = !_isPinned;

            Topmost = _isPinned;

            UpdatePinButtonVisual();

        }



        private void UpdatePinButtonVisual()

        {

            if (PinButton == null || PinIconPath == null) return;



            if (_isPinned)

            {

                PinIconPath.Fill = System.Windows.Media.Brushes.Transparent;

                PinIconPath.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty, "ThemeAccent");

                PinButton.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "ThemeHoverBg");

                PinButton.ToolTip = Localization.TipUnpin;

            }

            else

            {

                PinIconPath.Fill = System.Windows.Media.Brushes.Transparent;

                PinIconPath.SetBinding(System.Windows.Shapes.Path.StrokeProperty, new System.Windows.Data.Binding("Foreground")

                {

                    RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(System.Windows.Controls.Button), 1)

                });

                PinButton.ClearValue(System.Windows.Controls.Control.BackgroundProperty);

                PinButton.ToolTip = Localization.TipPin;

            }

        }



        private void UpdateCharCount()

        {

            if (CharCountText == null || OcrTextBox == null) return;

            // “字”只数实际字符：换行、缩进空格、首尾空白都不计入，
            // 否则一段两行的文字会凭空多出 2–3 个字，和用户肉眼数的对不上。
            int count = OcrTextBox.Text?.Count(c => !char.IsWhiteSpace(c)) ?? 0;

            CharCountText.Text = Localization.CharCount(count);

        }



        private void ApplyLocalization()

        {

            TitleTextBlock.Text = Localization.EditResultTitle;

            SettingsBtnText.Text = Localization.BtnSettings;

            TranslateBtnText.Text = Localization.BtnTranslate;

            CopyBtnText.Text = Localization.BtnCopy;

            SearchBtnText.Text = Localization.BtnSearch;



            SettingsBtn.ToolTip = Localization.BtnSettings;

            TranslateBtn.ToolTip = $"{Localization.BtnTranslate} (Ctrl+T)";

            CopyBtn.ToolTip = $"{Localization.BtnCopy} (Ctrl+C)";

            SearchBtn.ToolTip = $"{Localization.BtnSearch} (Enter)";

            MinimizeBtn.ToolTip = Localization.TipMinimize;

            CloseBtn.ToolTip = Localization.TipClose;



            UpdatePinButtonVisual();

            UpdateCharCount();

        }



        // ===================== 尺寸自适应相关常量 =====================

        // 窗口最小宽度（DIP）：短文本时的下限，避免窗口小到无法操作。

        private const double MinWindowWidth = 320.0;

        /// <summary>本窗口实际生效的最小宽度：装了翻译插件时抬高到 360，保证内嵌译文区工具行不被挤。</summary>
        private double _minWindowWidth = MinWindowWidth;

        private const double MinWindowHeight = 150.0;

        // 文本排版宽度上限（DIP）：既不能让每行只剩几个字，也不能超出屏幕可用区域。

        // 480 既是可读性较好的行宽上限，也能保证窗口不会过宽。

        private const double MaxContentWidth = 480.0;

        private const double MinContentWidth = 80.0;

        // 二分收敛精度（DIP）

        private const double MeasureTolerance = 0.5;

        // 排版测量与 TextBox 实际渲染之间的安全余量（DIP）。

        // TextBox 内部还包含插入符与内部留白，测量值偏小时多出的这一两个像素

        // 会让最后一行"差一点点"折行，反而在右侧留下整行空白，所以必须留一点余量。

        private const double LayoutSlack = 8.0;

        // 窗口尺寸上限（相对屏幕工作区的比例）

        private const double MaxWindowWidthLimit = 720.0;

        private const double MaxWindowHeightLimit = 600.0;



        // 重新排版期间抑制 TextChanged 触发的递归计算

        private bool _suppressTextChangedResize;

        private double _maxWindowWidth = MaxWindowWidthLimit;

        private double _maxWindowHeight = MaxWindowHeightLimit;



        /// <summary>

        /// 用与 OcrTextBox 完全一致的排版属性测量文本。

        /// 这里刻意使用 TextBlock 而不是 FormattedText：

        /// FormattedText 走的是 Ideal 排版模式，测量结果比实际渲染窄 3% 左右（中西文混排更明显），

        /// 而 TextBlock 会继承窗口上的 TextOptions.TextFormattingMode="Display"，与 TextBox 的渲染一致。

        /// 返回值：Width = 折行后最长一行的宽度，Height = 折行后所有行的总高度。

        /// </summary>

        private (double Width, double Height) MeasureTextLayout(string text, double maxWidth)

        {

            var block = new System.Windows.Controls.TextBlock

            {

                Text = text,

                TextWrapping = TextWrapping.Wrap,

                FontFamily = OcrTextBox.FontFamily,

                FontSize = OcrTextBox.FontSize,

                FontStyle = OcrTextBox.FontStyle,

                FontWeight = OcrTextBox.FontWeight,

                FontStretch = OcrTextBox.FontStretch

            };



            // 显式同步文本格式化/渲染模式，保证测量与 TextBox 实际渲染完全一致

            TextOptions.SetTextFormattingMode(block, TextOptions.GetTextFormattingMode(OcrTextBox));

            TextOptions.SetTextRenderingMode(block, TextOptions.GetTextRenderingMode(OcrTextBox));



            block.Measure(new System.Windows.Size(maxWidth, double.PositiveInfinity));

            var size = block.DesiredSize;

            return (size.Width, size.Height);

        }



        /// <summary>

        /// 计算文本内容应有的宽度（DIP），使 TextBox 的可用内容宽度刚好容纳最长的一行。

        ///

        /// 关键在于"最长的一行"指的是【折行之后】真正渲染出来的最长行，而不是折行宽度本身：

        /// TextBlock 在有限宽度约束下测量时，DesiredSize.Width 就是折行后最长那一行的宽度。

        /// 于是可以迭代逼近：先用排版上限折行，拿到最长行宽，再以它为新的折行宽度重折一次，

        /// 直到稳定 —— 此时窗口宽度就真正"紧贴最长一行的末尾"，右侧不会留下死白区。

        /// </summary>

        private double ComputeTargetContentWidth(string text, double maxContentWidth)

        {

            // 1) 自然行宽（不折行）：文本本身比排版上限还短时，直接贴紧最长行

            double naturalWidth = MeasureTextLayout(text, double.PositiveInfinity).Width;

            if (naturalWidth <= maxContentWidth)

            {

                return naturalWidth;

            }



            // 2) 长文本：迭代逼近"折行后最长行"的宽度

            double wrapWidth = maxContentWidth;

            for (int i = 0; i < 6; i++)

            {

                double longest = MeasureTextLayout(text, wrapWidth).Width;

                if (longest <= 0 || Math.Abs(longest - wrapWidth) < MeasureTolerance)

                {

                    break;

                }

                wrapWidth = longest;

            }



            return wrapWidth;

        }



        /// <summary>

        /// 计算窗口宽度方向的"固定装饰"总量（边框 + 外边距 + Padding），

        /// 全部从真实元素上读取，XAML 改了布局也不会算错。

        /// </summary>

        private double GetHorizontalChrome()

        {

            double chrome = 0;



            // 最外层 Border（窗口边框）

            if (Content is System.Windows.Controls.Border rootBorder)

            {

                chrome += rootBorder.BorderThickness.Left + rootBorder.BorderThickness.Right;

            }



            // 包裹 TextBox 的 Border（外边距 + 自身边框）

            if (TextBoxFrame != null)

            {

                chrome += TextBoxFrame.Margin.Left + TextBoxFrame.Margin.Right;

                chrome += TextBoxFrame.BorderThickness.Left + TextBoxFrame.BorderThickness.Right;

            }



            // TextBox 自身内边距与边框

            chrome += OcrTextBox.Padding.Left + OcrTextBox.Padding.Right;

            chrome += OcrTextBox.BorderThickness.Left + OcrTextBox.BorderThickness.Right;



            return chrome;

        }



        /// <summary>

        /// 读取元素的实际高度：优先用布局完成后的 ActualHeight；

        /// 若尚未完成布局则退回显式 Height（Auto 时为 NaN）；

        /// 再不行就用 Measure/DesiredSize 兜底（Measure 不依赖布局通道，随时可用）。

        /// </summary>

        private static double SafeActualHeight(FrameworkElement element)

        {

            if (element == null) return 0;

            if (element.ActualHeight > 0) return element.ActualHeight;



            double h = element.Height;

            if (!double.IsNaN(h) && !double.IsInfinity(h) && h > 0) return h;



            try

            {

                element.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));

                double d = element.DesiredSize.Height;

                if (!double.IsNaN(d) && !double.IsInfinity(d) && d > 0) return d;

            }

            catch { }



            return 0;

        }



        /// <summary>

        /// 计算窗口高度方向的"固定装饰"总量（标题栏 + 底部按钮栏 + 文本框内边距等）。

        /// </summary>

        private double GetVerticalChrome()

        {

            double chrome = 0;



            if (Content is System.Windows.Controls.Border rootBorder)

            {

                chrome += rootBorder.BorderThickness.Top + rootBorder.BorderThickness.Bottom;

            }



            if (HeaderBar != null)

            {

                chrome += HeaderBar.Margin.Top + HeaderBar.Margin.Bottom;

                chrome += SafeActualHeight(HeaderBar);

            }



            if (TextBoxFrame != null)

            {

                chrome += TextBoxFrame.Margin.Top + TextBoxFrame.Margin.Bottom;

                chrome += TextBoxFrame.BorderThickness.Top + TextBoxFrame.BorderThickness.Bottom;

            }



            chrome += OcrTextBox.Padding.Top + OcrTextBox.Padding.Bottom;

            chrome += OcrTextBox.BorderThickness.Top + OcrTextBox.BorderThickness.Bottom;



            if (BottomBar != null)

            {

                chrome += BottomBar.Margin.Top + BottomBar.Margin.Bottom;

                chrome += SafeActualHeight(BottomBar);

            }



            // 嵌入式翻译面板不参与窗口高度测量：面板限高 190 内部滚动，不叠加到窗口总高。



            return chrome;

        }



        /// <summary>

        /// 按目标窗口宽度测量整棵内容树的期望高度。

        ///

        /// 直接让真实的布局系统给答案（标题栏 + 文本框实际行高 + 底栏 + 全部 Margin），

        /// 比手工累加各控件高度可靠得多，XAML 里改任何一处间距都不会算错。

        /// </summary>

        private double MeasureDesiredWindowHeight(double windowWidth)

        {

            try

            {

                if (Content is System.Windows.Controls.Border border && border.Child is System.Windows.Controls.Grid root)

                {

                    // 根 Border 的边框宽度要先扣掉，否则文本框实际可用宽度会多算 2px

                    double contentWidth = windowWidth - border.BorderThickness.Left - border.BorderThickness.Right;

                    // 译文面板的可见性绝不参与窗口高度测量：测量期间按 Collapsed 口径处理，
                    // 面板超高只在自身 ScrollViewer 内滚动，不计入窗口总高。
                    System.Windows.Controls.ScrollViewer? panelScroll = OcrTransPanelScroll;
                    bool panelWasVisible = panelScroll != null && panelScroll.Visibility == Visibility.Visible;
                    if (panelWasVisible) panelScroll!.Visibility = Visibility.Collapsed;

                    root.Measure(new System.Windows.Size(Math.Max(1.0, contentWidth), double.PositiveInfinity));

                    if (panelWasVisible) panelScroll!.Visibility = Visibility.Visible;



                    double h = root.DesiredSize.Height;

                    if (!double.IsNaN(h) && !double.IsInfinity(h) && h > 0)

                    {

                        return h + border.BorderThickness.Top + border.BorderThickness.Bottom;

                    }

                }

            }

            catch { }



            return 0;

        }



        /// <summary>

        /// 依据当前文本重新计算窗口尺寸：宽度贴合最长行，高度贴合实际行数。

        /// </summary>

        private void CalculateOptimalContentSize()

        {

            string text = OcrTextBox.Text ?? string.Empty;

            if (string.IsNullOrWhiteSpace(text))

            {

                Width = _minWindowWidth;

                Height = MinWindowHeight;

                return;

            }



            double chrome = GetHorizontalChrome();

            double maxContent = Math.Clamp(_maxWindowWidth - chrome, MinContentWidth, MaxContentWidth);



            // 目标内容宽度（折行后最长一行的宽度）

            double targetContent = ComputeTargetContentWidth(text, maxContent);



            // 窗口宽度 = 内容宽度 + 固定装饰；不再叠加多余的 Margin/Padding/滚动条预留

            double targetWidth = targetContent + chrome + LayoutSlack;

            Width = Math.Round(Math.Clamp(targetWidth, _minWindowWidth, _maxWindowWidth));

            // 面板可见期间：窗口高度锁定为收起态值，译文面板只在自身 ScrollViewer 内滚动，
            // 不参与窗口高度测量；TextChanged / 精修回传触发的重算也不得抬高窗口。
            if (_lockedWindowHeight.HasValue)
            {
                // 面板可见：锁定的收起态高度 + 展开时实测出的面板高度，绝不把差额算给识别文本框。
                double expanded = _lockedWindowHeight.Value + _panelExtraHeight;
                Height = Math.Round(Math.Clamp(expanded, MinWindowHeight, _maxWindowHeight));
                return;
            }



            // 实际生效的内容宽度（可能被窗口上限截断）

            double effectiveContent = Math.Max(MinContentWidth, Width - chrome);



            // 高度：优先用真实布局测量，失败时退回手工累加

            double targetHeight = MeasureDesiredWindowHeight(Width);

            if (targetHeight <= 0)

            {

                targetHeight = Math.Ceiling(MeasureTextLayout(text, effectiveContent).Height) + GetVerticalChrome();

            }



            if (targetHeight > _maxWindowHeight)

            {

                // 高度触顶 → TextBox 会出现垂直滚动条，占掉一部分内容宽度。

                // 此时若不把窗口同步收窄，右侧就会多出"一整个滚动条宽度"的死白区。

                double scrollbar = SystemParameters.VerticalScrollBarWidth;

                double narrowed = Math.Max(MinContentWidth, effectiveContent - scrollbar);

                double narrowedWidth = narrowed + chrome;

                if (narrowedWidth >= _minWindowWidth)

                {

                    Width = Math.Round(Math.Min(narrowedWidth, _maxWindowWidth));

                    effectiveContent = Math.Max(MinContentWidth, Width - chrome);

                    targetHeight = MeasureDesiredWindowHeight(Width);

                    if (targetHeight <= 0)

                    {

                        targetHeight = Math.Ceiling(MeasureTextLayout(text, effectiveContent).Height) + GetVerticalChrome();

                    }

                }

            }



            Height = Math.Round(Math.Clamp(targetHeight, MinWindowHeight, _maxWindowHeight));

        }



        private void PositionWindow()

        {

            // Find the screen containing the center of the selection

            double centerX = _selectionRect.Left + _selectionRect.Width / 2;

            double centerY = _selectionRect.Top + _selectionRect.Height / 2;



            // Retrieve screen metrics for the current monitor via Win32 MonitorHelper
            var screen = MonitorHelper.FromPoint((int)centerX, (int)centerY);



            // Get DPI of the monitor containing the selection

            double scaleX = 1.0;

            double scaleY = 1.0;

            try

            {

                POINT pt = new POINT((int)centerX, (int)centerY);

                IntPtr hMonitor = MonitorFromPoint(pt, 2); // MONITOR_DEFAULTTONEAREST

                if (hMonitor != IntPtr.Zero)

                {

                    uint dpiX, dpiY;

                    if (GetDpiForMonitor(hMonitor, 0, out dpiX, out dpiY) == 0) // MDT_EFFECTIVE_DPI = 0

                    {

                        scaleX = dpiX / 96.0;

                        scaleY = dpiY / 96.0;

                    }

                }

            }

            catch { }



            // Screen bounds in WPF pixels (DIP)

            double screenLeft = (screen?.Bounds.X ?? 0) / scaleX;

            double screenTop = (screen?.Bounds.Y ?? 0) / scaleY;

            double screenWidth = (screen?.Bounds.Width ?? (int)SystemParameters.PrimaryScreenWidth) / scaleX;

            double screenHeight = (screen?.Bounds.Height ?? (int)SystemParameters.PrimaryScreenHeight) / scaleY;



            // Clamp max bounds against screen work area (85% safe guard)

            _maxWindowWidth = Math.Min(MaxWindowWidthLimit, screenWidth * 0.85);

            _maxWindowHeight = Math.Min(MaxWindowHeightLimit, screenHeight * 0.85);

            MaxWidth = _maxWindowWidth;

            MaxHeight = _maxWindowHeight;



            // 先按内容计算尺寸（宽度/高度都贴合真实排版结果）

            // 先强制完成一次布局，保证 HeaderBar / BottomBar 的 ActualHeight 已经有效，

            // 否则高度计算会少算标题栏与按钮栏，窗口底部会被截断。

            try { UpdateLayout(); } catch { }

            CalculateOptimalContentSize();



            double w = Width;

            double h = Height;



            // Position at the exact center of this monitor

            Left = screenLeft + (screenWidth - w) / 2;

            Top = screenTop + (screenHeight - h) / 2;

        }



        private void OcrTextBox_PreviewKeyDown(object sender, KeyEventArgs e)

        {

            // Enter key searches; Shift+Enter inserts newline

            if (e.Key == Key.Enter)

            {

                if (Keyboard.Modifiers == ModifierKeys.None)

                {

                    e.Handled = true;

                    PerformSearch();

                }

            }

            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)

            {

                e.Handled = true;

                HandleCopyAndClose();

            }

        }



        private void HandleCopyAndClose()

        {

            string textToCopy = OcrTextBox.SelectionLength > 0 ? OcrTextBox.SelectedText : OcrTextBox.Text;

            if (!string.IsNullOrEmpty(textToCopy))

            {

                ClipboardHelper.SetText(textToCopy);

            }

            else

            {

                ClipboardHelper.Clear();

            }

            Close();

        }



        private void SearchButton_Click(object sender, RoutedEventArgs e)

        {

            PerformSearch();

        }



        private void PerformSearch()

        {

            string query = OcrTextBox.Text.Trim();

            if (string.IsNullOrEmpty(query)) return;



            // Replace newlines with spaces for a clean single-line search query

            string cleanQuery = query.Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ");

            string escapedQuery = Uri.EscapeDataString(cleanQuery);



            var providers = PluginManager.GetSearchProviders();

            if (providers.Count == 0)

            {

                OpenSearchUrl(ConfigManager.Current.SearchEngineUrl + escapedQuery);

                Close();

                return;

            }



            // 插件提供搜索源时，先让用户选目标；未选择则保持窗口不关。

            var menu = new System.Windows.Controls.ContextMenu();

            var defaultItem = new System.Windows.Controls.MenuItem { Header = Localization.BtnSearch };

            defaultItem.Click += (_, _) =>

            {

                OpenSearchUrl(ConfigManager.Current.SearchEngineUrl + escapedQuery);

                Close();

            };

            menu.Items.Add(defaultItem);

            menu.Items.Add(new System.Windows.Controls.Separator());



            foreach (var entry in providers)

            {

                bool enabled;

                try { enabled = entry.Provider.IsEnabled; } catch { enabled = false; }

                if (!enabled) continue;



                string name;

                try { name = entry.Provider.DisplayName; } catch { name = entry.ProviderId; }



                var item = new System.Windows.Controls.MenuItem { Header = entry.PluginName + " - " + name };

                var captured = entry;

                item.Click += (_, _) =>

                {

                    try

                    {

                        OpenSearchUrl(captured.Provider.BuildUrl(cleanQuery));

                        Close();

                    }

                    catch (Exception ex)

                    {

                        ModernDialog.Show(Localization.MsgPluginCommandFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: ex.Message);

                    }

                };

                menu.Items.Add(item);

            }



            menu.PlacementTarget = SearchBtn;

            menu.IsOpen = true;

        }



        private static void OpenSearchUrl(string url)

        {

            if (string.IsNullOrWhiteSpace(url)) return;

            try

            {

                Process.Start(new ProcessStartInfo

                {

                    FileName = url,

                    UseShellExecute = true

                });

            }

            catch { }

        }



        private void CopyButton_Click(object sender, RoutedEventArgs e)

        {

            string text = OcrTextBox.Text;

            bool copied = false;

            if (!string.IsNullOrEmpty(text))

            {

                copied = ClipboardHelper.SetText(text);

            }

            else

            {

                copied = ClipboardHelper.Clear();

            }

            if (copied)

            {

                _ = PluginManager.RaiseEventAsync(new PluginEvent

                {

                    Kind = PluginEventKind.TextCopied,

                    Text = text,

                    Source = "result-copy"

                });

            }

            Close();

        }



        private void TranslateButton_Click(object sender, RoutedEventArgs e)

        {

            string text = !string.IsNullOrEmpty(OcrTextBox.SelectedText) ? OcrTextBox.SelectedText : OcrTextBox.Text;

            // 有插件提供内嵌译文区时：在识别框下方就地展开，再点一次收起。
            // 旧行为（弹独立窗口）只在没有插件面板时兜底。
            FrameworkElement? inline = EnsureInlineTranslationPanel();

            if (inline != null)

            {

                bool willShow = !IsTransPanelVisible;

                // 统一入口：展开 = 锁定窗口高 + 锁定 Row1 自然行高；收起 = 还原。
                SetTranslationPanelVisible(willShow);

                return;

            }

            PluginManager.ShowTranslationWindow(text);

        }

        /// <summary>
        /// 保证 OcrTransPanel 里有一个插件提供的内嵌译文区；没有插件面板时返回 null。
        /// 面板自己监听 IsVisibleChanged，第一次可见时读取识别框文本并翻译。
        /// </summary>
        private FrameworkElement? EnsureInlineTranslationPanel()

        {

            if (OcrTransPanel.Content is FrameworkElement existing) return existing;

            FrameworkElement? panel = PluginManager.CreateFirstOcrPanel(OcrTextBox, "SnapFind.Plugin.Translation");

            if (panel == null) return null;

            OcrTransPanel.Content = panel;

            // 译文是异步回来的，面板内容变高时窗口要跟着再长一次；
            // 否则用户会看到结果区被窗口底边切掉（宽度不变，不会自激）。
            panel.SizeChanged += (_, e) =>
            {
                if (!_isGrowingWindowForPanel && IsTransPanelVisible && e.HeightChanged) GrowWindowForPanel();
            };

            return panel;

        }



        /// <summary>
        /// 底栏响应式密度：窗口够宽时「图标 + 文字」，窄了先收文字（图标仍完整），
        /// 再窄就把内边距收紧。WrapPanel 负责换行，任何宽度都不裁字、不互压。
        /// </summary>
        private void UpdateBottomBarDensity()
        {
            if (BottomBar == null || SettingsBtn == null || PluginActionsWrap == null) return;

            // 插件贡献的动作按钮固定在 WrapPanel 里，宽度不受这里的密度逻辑控制；
            // 它们只影响“要不要换行”，而换行已经由 EnsureHeightFitsContent 把窗口高度补上，
            // 所以这里仍然只按宿主按钮自己的宽度算密度，避免一装插件就把宿主按钮全收成图标。
            double available = BottomBar.ActualWidth - SettingsBtn.ActualWidth - 6;
            if (available <= 0)
            {
                EnsureHeightFitsContent();
                return;
            }

            bool iconsOnly = available < 330;

            SetLabelVisible(SettingsBtnText, !iconsOnly);
            SetLabelVisible(TranslateBtnText, !iconsOnly);
            SetLabelVisible(CopyBtnText, !iconsOnly);
            SetLabelVisible(SearchBtnText, !iconsOnly);

            // 文字收起后必须把图标右侧的 4px 间距也去掉，否则图标会偏左、不居中
            var iconMargin = iconsOnly ? new Thickness(0) : new Thickness(0, 0, 4, 0);
            if (SettingsBtnIcon != null) SettingsBtnIcon.Margin = iconMargin;
            if (TranslateBtnIcon != null) TranslateBtnIcon.Margin = iconMargin;
            if (CopyBtnIcon != null) CopyBtnIcon.Margin = iconMargin;
            if (SearchBtnIcon != null) SearchBtnIcon.Margin = iconMargin;

            double padding = iconsOnly ? 7 : 8;
            foreach (System.Windows.Controls.Button button in new[] { SettingsBtn, TranslateBtn, CopyBtn, SearchBtn })
            {
                if (button == null) continue;
                button.Padding = new Thickness(padding, 0, padding, 0);
                button.Margin = new Thickness(button == SettingsBtn ? 0 : 4, 0, 0, 0);
            }

            // 文字收起后按钮已有 ToolTip，图标不会失去语义。
            SettingsBtn.ToolTip ??= Localization.BtnSettings;
            TranslateBtn.ToolTip ??= Localization.BtnTranslate;
            CopyBtn.ToolTip ??= Localization.BtnCopy;
            SearchBtn.ToolTip ??= Localization.BtnSearch;

            // 密度切换会改变按钮宽度 → 底栏行数可能变 → 窗口高度必须跟着重算，
            // 否则换行后的那一行按钮会落在窗口底边之外（表现：按钮被裁一半）。
            EnsureHeightFitsContent();
        }

        private bool _isEnsuringContentHeight;

        /// <summary>上一次观察到的底栖实际高度（用于识别换行/回行）。</summary>
        private double _bottomBarHeight;

        private bool _isFollowingBottomBar;

        /// <summary>
        /// 底栏实际高度变了（换行 / 回行 / 插件按钮增减）：窗口高度跟着加减同样的差值。
        /// 这比“整窗重测”更可靠——换行是布局结束才确定的事实，重测容易受到时点影响。
        /// </summary>
        private void FollowBottomBarHeight(double newHeight)
        {
            if (_isFollowingBottomBar || _isClosing) return;
            if (_lockedWindowHeight.HasValue || IsTransPanelVisible) return;
            if (newHeight <= 0) return;

            double delta = newHeight - _bottomBarHeight;
            _bottomBarHeight = newHeight;
            if (Math.Abs(delta) < 0.5) return;

            try
            {
                _isFollowingBottomBar = true;
                double target = Math.Round(Math.Clamp(Height + delta, MinWindowHeight, _maxWindowHeight));
                if (Math.Abs(target - Height) > 0.5) Height = target;
            }
            catch { }
            finally
            {
                _isFollowingBottomBar = false;
            }
        }

        /// <summary>
        /// 只重算高度、不碰宽度：让窗口容得下当前已排版的内容（底栏换行、插件按钮增减）。
        /// 译文面板展开（高度锁定）期间不动窗口，避免与面板分配逻辑互相覆盖。
        /// </summary>
        private void EnsureHeightFitsContent()
        {
            if (_isEnsuringContentHeight || _isClosing) return;
            if (_lockedWindowHeight.HasValue || IsTransPanelVisible) return;
            if (double.IsNaN(Width) || Width <= 0) return;

            try
            {
                _isEnsuringContentHeight = true;

                double required = MeasureDesiredWindowHeight(Width);
                if (required <= 0 || double.IsNaN(required) || double.IsInfinity(required)) return;

                double target = Math.Round(Math.Clamp(required, MinWindowHeight, _maxWindowHeight));
                if (Math.Abs(target - Height) > 0.5)
                {
                    Height = target;
                }

                // 重测后底栏的真实行数已定，同步基线，避免后面的 FollowBottomBarHeight
                // 把同一次换行重复计一次（会多长一行、底栏下方留白）。
                try { UpdateLayout(); } catch { }
                if (BottomBar != null && BottomBar.ActualHeight > 0) _bottomBarHeight = BottomBar.ActualHeight;
            }
            catch { }
            finally
            {
                _isEnsuringContentHeight = false;
            }
        }

        private static void SetLabelVisible(System.Windows.UIElement? label, bool visible)
        {
            if (label == null) return;
            label.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SetupTextBoxContextMenu()

        {

            var menu = new System.Windows.Controls.ContextMenu();



            var miCut = new System.Windows.Controls.MenuItem { Header = Localization.IsEnglish ? "Cut (Ctrl+X)" : "剪切 (Ctrl+X)" };

            miCut.Click += (s, e) => OcrTextBox.Cut();



            var miCopy = new System.Windows.Controls.MenuItem { Header = Localization.IsEnglish ? "Copy (Ctrl+C)" : "复制 (Ctrl+C)" };

            miCopy.Click += (s, e) =>

            {

                string textToCopy = OcrTextBox.SelectedText.Length > 0 ? OcrTextBox.SelectedText : OcrTextBox.Text;

                if (!string.IsNullOrEmpty(textToCopy))

                {

                    ClipboardHelper.SetText(textToCopy);

                }

            };



            var miPaste = new System.Windows.Controls.MenuItem { Header = Localization.IsEnglish ? "Paste (Ctrl+V)" : "粘贴 (Ctrl+V)" };

            miPaste.Click += (s, e) => OcrTextBox.Paste();



            menu.Items.Add(miCut);

            menu.Items.Add(miCopy);

            menu.Items.Add(miPaste);

            menu.Items.Add(new System.Windows.Controls.Separator());



            if (PluginManager.IsTranslationPluginAvailable)

            {

                var miTranslate = new System.Windows.Controls.MenuItem { Header = $"{Localization.BtnTranslate} (Ctrl+T)" };

                miTranslate.Click += (s, e) =>

                {

                    string textToTranslate = !string.IsNullOrEmpty(OcrTextBox.SelectedText) ? OcrTextBox.SelectedText : OcrTextBox.Text;

                    PluginManager.ShowTranslationWindow(textToTranslate, this);

                };



                var miToTrad = new System.Windows.Controls.MenuItem { Header = Localization.BtnToTraditional };

                miToTrad.Click += (s, e) =>

                {

                    if (!string.IsNullOrEmpty(OcrTextBox.SelectedText))

                    {

                        OcrTextBox.SelectedText = PluginManager.ConvertToTraditional(OcrTextBox.SelectedText);

                    }

                    else

                    {

                        OcrTextBox.Text = PluginManager.ConvertToTraditional(OcrTextBox.Text);

                    }

                };



                var miToSimp = new System.Windows.Controls.MenuItem { Header = Localization.BtnToSimplified };

                miToSimp.Click += (s, e) =>

                {

                    if (!string.IsNullOrEmpty(OcrTextBox.SelectedText))

                    {

                        OcrTextBox.SelectedText = PluginManager.ConvertToSimplified(OcrTextBox.SelectedText);

                    }

                    else

                    {

                        OcrTextBox.Text = PluginManager.ConvertToSimplified(OcrTextBox.Text);

                    }

                };



                menu.Items.Add(miTranslate);

                menu.Items.Add(miToTrad);

                menu.Items.Add(miToSimp);

                menu.Items.Add(new System.Windows.Controls.Separator());

            }



            var miSelectAll = new System.Windows.Controls.MenuItem { Header = Localization.IsEnglish ? "Select All (Ctrl+A)" : "全选 (Ctrl+A)" };

            miSelectAll.Click += (s, e) => OcrTextBox.SelectAll();

            menu.Items.Add(miSelectAll);







            OcrTextBox.ContextMenu = menu;

        }





        private System.Windows.Threading.DispatcherTimer? _fontSizeTipTimer;



        private void ShowFontSizeFeedback(double size)

        {

            if (CharCountText == null) return;

            _fontSizeTipTimer?.Stop();

            CharCountText.Text = Localization.FontSizeLabel((int)System.Math.Round(size));

            _fontSizeTipTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };

            _fontSizeTipTimer.Tick += (s, e) =>

            {

                _fontSizeTipTimer.Stop();

                UpdateCharCount();

            };

            _fontSizeTipTimer.Start();

        }



        private void OcrTextBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e)

        {

            if (Keyboard.Modifiers == ModifierKeys.Control)

            {

                e.Handled = true;

                double current = OcrTextBox.FontSize;

                double delta = e.Delta > 0 ? 1 : -1;

                double newSize = Math.Clamp(current + delta, 11, 32);

                if (Math.Abs(newSize - current) > 0.01)

                {

                    OcrTextBox.FontSize = newSize;

                    ConfigManager.Current.ResultFontSize = (int)Math.Round(newSize);

                    ConfigManager.Save();

                    CalculateOptimalContentSize();

                    ShowFontSizeFeedback(newSize);

                }

            }

        }



        private void CloseButton_Click(object sender, RoutedEventArgs e)

        {

            Close();

        }



        private static T? FindAncestorOrSelf<T>(DependencyObject? child) where T : DependencyObject

        {

            DependencyObject? current = child;

            while (current != null)

            {

                if (current is T correctlyTyped) return correctlyTyped;

                current = VisualTreeHelper.GetParent(current);

            }

            return null;

        }



        private static bool IsDescendantOf(DependencyObject? child, DependencyObject ancestor)

        {

            if (child == null) return false;

            DependencyObject? current = child;

            while (current != null)

            {

                if (current == ancestor) return true;

                current = VisualTreeHelper.GetParent(current);

            }

            return false;

        }



        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

        {

            // 只允许从顶部标题栏拖动，内容区保留正常的文本选择/点击行为

            if (e.OriginalSource is not DependencyObject origin || !IsDescendantOf(origin, HeaderBar))

            {

                return;

            }

            if (e.OriginalSource is DependencyObject dep)

            {

                if (FindAncestorOrSelf<System.Windows.Controls.Primitives.ButtonBase>(dep) != null ||

                    FindAncestorOrSelf<System.Windows.Controls.TextBox>(dep) != null ||

                    FindAncestorOrSelf<System.Windows.Controls.ScrollViewer>(dep) != null ||

                    (IsTransPanelVisible && IsDescendantOf(dep, OcrTransPanel)))

                {

                    return;

                }

            }



            if (e.ButtonState == MouseButtonState.Pressed)

            {

                try

                {

                    DragMove();

                }

                catch (InvalidOperationException) { }

            }

        }



        private void Window_KeyDown(object sender, KeyEventArgs e)

        {

            if (e.Key == Key.Escape)

            {

                Close();

            }

            else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)

            {

                if (Keyboard.FocusedElement is not System.Windows.Controls.Primitives.ButtonBase)

                {

                    e.Handled = true;

                    PerformSearch();

                }

            }

            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)

            {

                e.Handled = true;

                HandleCopyAndClose();

            }

            else if (e.Key == Key.T && Keyboard.Modifiers == ModifierKeys.Control)

            {

                e.Handled = true;

                TranslateButton_Click(sender, e);

            }

            else if (e.Key == Key.P && Keyboard.Modifiers == ModifierKeys.Control)

            {

                e.Handled = true;

                TogglePin();

            }

        }



        private void SettingsButton_Click(object sender, RoutedEventArgs e)

        {

            // Close the current ResultWindow (Figure 2) first

            Close();



            foreach (Window win in System.Windows.Application.Current.Windows)

            {

                if (win is SettingsWindow)

                {

                    win.Activate();

                    return;

                }

            }



            var settingsWin = new SettingsWindow();

            settingsWin.Show();

        }



        private void MinimizeButton_Click(object sender, RoutedEventArgs e)

        {

            SystemCommands.MinimizeWindow(this);

        }



        protected override void OnClosed(EventArgs e)

        {

            _isClosing = true;
            _fontSizeTipTimer?.Stop();

            OcrHelper.RefinedTextReady -= OnRefinedTextReady;

            base.OnClosed(e);

            OcrHelper.OptimizeMemory();

        }



        [DllImport("user32.dll")]

        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);



        [DllImport("shcore.dll")]

        private static extern int GetDpiForMonitor(IntPtr hmonitor, uint dpiType, out uint dpiX, out uint dpiY);



        [StructLayout(LayoutKind.Sequential)]

        private struct POINT

        {

            public int X;

            public int Y;

            public POINT(int x, int y)

            {

                X = x;

                Y = y;

            }

        }

    }

}
