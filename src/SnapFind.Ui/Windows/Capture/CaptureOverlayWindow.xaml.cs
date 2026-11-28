using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Rectangle = System.Drawing.Rectangle;
using Size = System.Windows.Size;
using WpfApplication = System.Windows.Application;
using WpfBrush = System.Windows.Media.Brush;
using WpfButton = System.Windows.Controls.Button;
using WpfCursors = System.Windows.Input.Cursors;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfOrientation = System.Windows.Controls.Orientation;

namespace SnapFind;

public partial class CaptureOverlayWindow : Window
{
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

    private const int GWL_STYLE = -16;

    private const int WS_CAPTION = 12582912;

    private const int WS_THICKFRAME = 262144;

    private const uint SWP_NOZORDER = 4u;

    private const uint SWP_NOACTIVATE = 16u;

    private const uint SWP_SHOWWINDOW = 64u;

    private const uint MONITOR_DEFAULTTONEAREST = 2u;

    private readonly Screen _screen;

    /// <summary>
    /// 整屏预览图（冻结的 WPF BitmapSource）。整屏像素在内存里只保留这一份：
    /// 抓屏用的一次性 GDI 位图在转换完成后立即释放，取景裁剪按 ROI 从本图拷贝。
    /// </summary>
    private BitmapSource? _screenPreview;

    private Point _startPoint;

    /// <summary>
    /// 覆盖层同一时刻只允许一种鼠标交互。旧实现用 _isDragging / _isRegionDragging /
    /// _isBarDragging 三个 bool，能表达出“同时在拖选区和拖工具条”这种非法组合。
    /// </summary>
    private enum WindowInteraction
    {
        Idle,
        SelectingRegion,
        MovingRegion,
        ResizingRegion,
        DraggingBar
    }

    /// <summary>选区 8 个尺寸控制点：四角 + 四边。</summary>
    private enum ResizeHandle
    {
        TopLeft,
        Top,
        TopRight,
        Right,
        BottomRight,
        Bottom,
        BottomLeft,
        Left
    }

    private static readonly ResizeHandle[] AllResizeHandles =
    {
        ResizeHandle.TopLeft, ResizeHandle.Top, ResizeHandle.TopRight, ResizeHandle.Right,
        ResizeHandle.BottomRight, ResizeHandle.Bottom, ResizeHandle.BottomLeft, ResizeHandle.Left
    };

    private WindowInteraction _interaction = WindowInteraction.Idle;

    private bool _isDragging => _interaction == WindowInteraction.SelectingRegion;

    private double _scaleX = 1.0;

    private double _scaleY = 1.0;

    private readonly List<SelectedRegionItem> _selectedRegions = new List<SelectedRegionItem>();

    private readonly Stack<RegionActionHistoryItem> _historyStack = new Stack<RegionActionHistoryItem>();

    private readonly int _initialRegionOffset = 0;

    private bool _isCompleted = false;

    private bool _isBarDragging => _interaction == WindowInteraction.DraggingBar;

    private bool _isBarManuallyMoved = false;

    private Point _lastCrosshairPos;

    private DispatcherTimer? _crosshairTimer;

    private Point _barDragStartPoint;

    private double _barStartLeft;

    private double _barStartTop;

    private bool _isRegionDragging => _interaction == WindowInteraction.MovingRegion;

    private bool _isRegionResizing => _interaction == WindowInteraction.ResizingRegion;

    private int _draggingRegionIndex = -1;

    private int _resizingRegionIndex = -1;

    private ResizeHandle _activeResizeHandle;

    /// <summary>已提交选区可被拉到的最小尺寸（DIP）。</summary>
    private const double MinRegionSize = 12.0;

    private Point _regionDragStartPoint;

    private Rect _regionOriginalRect;

    private readonly Dictionary<int, Border> _regionBorders = new Dictionary<int, Border>();

    private readonly Dictionary<int, Border> _regionPills = new Dictionary<int, Border>();

    /// <summary>每个已提交选区那 8 个尺寸控制点，按把位索引，拖动/缩放时统一挪位。</summary>
    private readonly Dictionary<int, Dictionary<ResizeHandle, Border>> _regionHandles = new Dictionary<int, Dictionary<ResizeHandle, Border>>();

    /// <summary>
    /// 每个已提交选区在遮罩上的镂空几何。拖动选区时必须同步改它的 Rect：
    /// 否则洞会留在原位，旧位置和新位置同时发亮，看起来像同一块内容被画了两遍。
    /// </summary>
    private readonly Dictionary<int, RectangleGeometry> _regionHoles = new Dictionary<int, RectangleGeometry>();


    public event Action<Bitmap, Rect>? OnScreenshotCompleted;

    public event Action<List<SelectedRegionItem>>? OnMultiScreenshotCompleted;

    public event Action<List<SelectedRegionItem>, bool>? OnSwitchWindowRequested;

    public event Action? OnCancelRequested;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, uint dpiType, out uint dpiX, out uint dpiY);

    private void CancelScreenshot()
    {
        this.OnCancelRequested?.Invoke();
        Close();
    }

    public CaptureOverlayWindow(Screen screen, int initialRegionOffset = 0)
    {
        InitializeComponent();
        _screen = screen;
        _initialRegionOffset = initialRegionOffset;
        GetScreenDpi(_screen, out _scaleX, out _scaleY);
        Left = (double)_screen.Bounds.X / _scaleX;
        Top = (double)_screen.Bounds.Y / _scaleY;
        Width = (double)_screen.Bounds.Width / _scaleX;
        Height = (double)_screen.Bounds.Height / _scaleY;
        ScreenGeometry.Rect = new Rect(0.0, 0.0, Width, Height);
    }

    public bool MatchesScreen(Screen screen)
    {
        return string.Equals(_screen.DeviceName, screen.DeviceName, StringComparison.OrdinalIgnoreCase);
    }

    public void ActivateForCapture()
    {
        Activate();
        Focus();
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            SetForegroundWindow(handle);
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowInteropHelper windowInteropHelper = new WindowInteropHelper(this);
        IntPtr handle = windowInteropHelper.Handle;
        int windowLong = GetWindowLong(handle, -16);
        SetWindowLong(handle, -16, windowLong & -12582913 & -262145);
        SetWindowPos(handle, IntPtr.Zero, _screen.Bounds.X, _screen.Bounds.Y, _screen.Bounds.Width, _screen.Bounds.Height, 84u);
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        if (dpi.DpiScaleX > 0.0 && dpi.DpiScaleY > 0.0)
        {
            _scaleX = dpi.DpiScaleX;
            _scaleY = dpi.DpiScaleY;
            Width = (double)_screen.Bounds.Width / _scaleX;
            Height = (double)_screen.Bounds.Height / _scaleY;
            ScreenGeometry.Rect = new Rect(0.0, 0.0, Width, Height);
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _scaleX = newDpi.DpiScaleX;
        _scaleY = newDpi.DpiScaleY;
        Width = (double)_screen.Bounds.Width / _scaleX;
        Height = (double)_screen.Bounds.Height / _scaleY;
        ScreenGeometry.Rect = new Rect(0.0, 0.0, Width, Height);
        if (BackgroundImg != null)
        {
            BackgroundImg.Width = Width;
            BackgroundImg.Height = Height;
        }
    }

    private void GetScreenDpi(Screen screen, out double scaleX, out double scaleY)
    {
        scaleX = 1.0;
        scaleY = 1.0;
        try
        {
            POINT pt = new POINT(screen.Bounds.X + 1, screen.Bounds.Y + 1);
            IntPtr monitor = MonitorFromPoint(pt, 2u);
            if (monitor != IntPtr.Zero && GetDpiForMonitor(monitor, 0u, out var dpiX, out var dpiY) == 0)
            {
                scaleX = (double)dpiX / 96.0;
                scaleY = (double)dpiY / 96.0;
                return;
            }
        }
        catch
        {
        }
        PresentationSource presentationSource = PresentationSource.FromVisual(this);
        if (presentationSource?.CompositionTarget != null)
        {
            Matrix transformToDevice = presentationSource.CompositionTarget.TransformToDevice;
            scaleX = transformToDevice.M11;
            transformToDevice = presentationSource.CompositionTarget.TransformToDevice;
            scaleY = transformToDevice.M22;
        }
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        ThemeService.ApplyTheme();
        ApplyLocalization();
        CaptureScreen();
        if (_crosshairTimer == null)
        {
            _crosshairTimer = new DispatcherTimer((DispatcherPriority)7)
            {
                Interval = TimeSpan.FromMilliseconds(16.0)
            };
            _crosshairTimer.Tick += CrosshairRenderTick;
            _crosshairTimer.Start();
        }
    }

    private void ApplyLocalization()
    {
        if (DoneBtnText != null)
        {
            DoneBtnText.Text = Localization.BtnFinishOcr;
        }
        if (CancelBtnText != null)
        {
            CancelBtnText.Text = Localization.BtnCancelOcr;
        }
        if (SwitchBtnText != null)
        {
            SwitchBtnText.Text = Localization.BtnSwitchWindow;
        }
        if (InsertBtnText != null)
        {
            InsertBtnText.Text = Localization.BtnInsert;
        }
        if (UndoBtnText != null)
        {
            UndoBtnText.Text = Localization.BtnUndo;
        }
        if (DoneButton != null)
        {
            DoneButton.ToolTip = Localization.BtnFinishOcr + " (Enter)";
        }
        if (UndoButton != null)
        {
            UndoButton.ToolTip = Localization.TipUndo;
        }
        if (InsertButton != null)
        {
            InsertButton.ToolTip = Localization.TipInsert;
        }
        if (SwitchWindowButton != null)
        {
            SwitchWindowButton.ToolTip = Localization.TipSwitchWindow;
        }
        if (CancelOcrButton != null)
        {
            CancelOcrButton.ToolTip = Localization.BtnCancelOcr + " (Esc)";
        }
        if (DragGripBorder != null)
        {
            DragGripBorder.ToolTip = Localization.TipDrag;
        }
    }

    private void CaptureScreen()
    {
        int width = _screen.Bounds.Width;
        int height = _screen.Bounds.Height;
        DisposeScreenSnapshot();

        // 整屏像素只保留一份：先把屏幕拷进一次性 GDI 位图，转成冻结的 WPF BitmapSource 后
        // 立刻释放 GDI 位图；预览与后续 ROI 裁剪都以这份 BitmapSource 为准，不再常驻整屏 GDI 副本。
        using (var full = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (Graphics graphics = Graphics.FromImage(full))
            {
                graphics.CopyFromScreen(_screen.Bounds.X, _screen.Bounds.Y, 0, 0, new System.Drawing.Size(width, height), CopyPixelOperation.SourceCopy);
            }
            _screenPreview = BitmapToImageSource(full);
        }

        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        if (dpi.DpiScaleX > 0.0 && dpi.DpiScaleY > 0.0)
        {
            _scaleX = dpi.DpiScaleX;
            _scaleY = dpi.DpiScaleY;
        }
        Width = (double)width / _scaleX;
        Height = (double)height / _scaleY;
        ScreenGeometry.Rect = new Rect(0.0, 0.0, Width, Height);
        BackgroundImg.Source = _screenPreview;
        BackgroundImg.Width = Width;
        BackgroundImg.Height = Height;
        RenderOptions.SetBitmapScalingMode((DependencyObject)(object)BackgroundImg, BitmapScalingMode.NearestNeighbor);
        RenderOptions.SetEdgeMode((DependencyObject)(object)BackgroundImg, EdgeMode.Aliased);
    }

    private void DisposeScreenSnapshot()
    {
        if (BackgroundImg != null)
        {
            BackgroundImg.Source = null;
        }
        // BitmapSource 不是 IDisposable：解除引用后由 WPF/GC 回收，这里只清掉字段与预览绑定。
        _screenPreview = null;
    }

    public void ReleaseVisualResources()
    {
        DisposeScreenSnapshot();
    }

    private BitmapSource? BitmapToImageSource(Bitmap bitmap)
    {
        if (bitmap == null)
        {
            return null;
        }
        IntPtr hbitmap = bitmap.GetHbitmap();
        try
        {
            BitmapSource bitmapSource = Imaging.CreateBitmapSourceFromHBitmap(hbitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            if (((Freezable)bitmapSource).CanFreeze)
            {
                ((Freezable)bitmapSource).Freeze();
            }
            // Freeze() 会把像素序列化进 WPF 自有的不可变托管存储，与 HBITMAP 解耦；
            // 所以这里立刻 DeleteObject(hbitmap) 是安全的：返回的预览图存活期长于 GDI 位图，
            // 也不再引用这块 HBITMAP。这是 0.3 能只保留一份整屏预览图（不常驻 GDI 副本）的前提。
            return bitmapSource;
        }
        finally
        {
            DeleteObject(hbitmap);
        }
    }

    /// <summary>
    /// 从整屏预览图按设备像素 ROI 拷贝一块小位图。预览图是冻结的 BitmapSource，
    /// 这里 CopyPixels 取出 ROI 像素后封成 GDI 位图交给 OCR；坐标沿用旧 Clone 路径
    /// （局部 DIP 乘缩放系数换算成设备像素，并在预览图边界两侧夹取）。失败返回 null，
    /// 调用方按“未选到有效区域”处理，不产出错位图像。
    /// </summary>
    private Bitmap? CropFromPreview(int x, int y, int w, int h)
    {
        BitmapSource? source = _screenPreview;
        if (source == null || w <= 0 || h <= 0)
        {
            return null;
        }

        // ROI 坐标先夹到预览图边界内，避免 CopyPixels / CroppedBitmap 越界抛异常。
        int rectX = Math.Max(0, Math.Min(x, source.PixelWidth - 1));
        int rectY = Math.Max(0, Math.Min(y, source.PixelHeight - 1));
        int rectW = Math.Min(w, source.PixelWidth - rectX);
        int rectH = Math.Min(h, source.PixelHeight - rectY);
        if (rectW <= 0 || rectH <= 0)
        {
            return null;
        }

        int stride = rectW * 4;
        var buffer = new byte[rectH * stride];
        try
        {
            if (source.Format == PixelFormats.Bgra32)
            {
                // 快速路径：原格式已是 Bgra32，直接按 ROI 取像素。
                source.CopyPixels(new Int32Rect(rectX, rectY, rectW, rectH), buffer, stride, 0);
            }
            else
            {
                // 非 Bgra32 兜底（例如某些显示/驱动路径下 GetHbitmap 丢 alpha 得到 Bgr32）：
                // 只对 ROI 视图做格式转换——CroppedBitmap 是裁剪视图、不分配整屏内存，
                // FormatConvertedBitmap 也只产出 ROI 尺寸结果。不能先转整幅整屏图，
                // 否则等于又把整屏副本加回来一份，0.3 的副本收敛就失效了。
                var croppedView = new CroppedBitmap(source, new Int32Rect(rectX, rectY, rectW, rectH));
                var converted = new FormatConvertedBitmap(croppedView, PixelFormats.Bgra32, null, 0.0);
                converted.CopyPixels(new Int32Rect(0, 0, rectW, rectH), buffer, stride, 0);
            }

            var crop = new Bitmap(rectW, rectH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            BitmapData? data = null;
            try
            {
                data = crop.LockBits(new Rectangle(0, 0, rectW, rectH), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                Marshal.Copy(buffer, 0, data.Scan0, buffer.Length);
            }
            finally
            {
                if (data != null)
                {
                    crop.UnlockBits(data);
                }
            }
            return crop;
        }
        catch
        {
            return null;
        }
    }

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    private void CrosshairRenderTick(object? sender, EventArgs e)
    {
        if (CrosshairH == null || CrosshairV == null || !GetCursorPos(out var lpPoint))
        {
            return;
        }
        Point cursorPoint;
        try
        {
            cursorPoint = PointFromScreen(new Point(lpPoint.X, lpPoint.Y));
        }
        catch (InvalidOperationException)
        {
            return;
        }
        if (cursorPoint.X < 0.0 || cursorPoint.Y < 0.0 || cursorPoint.X > Width || cursorPoint.Y > Height)
        {
            if (CrosshairH.Visibility != Visibility.Collapsed)
            {
                CrosshairH.Visibility = Visibility.Collapsed;
                CrosshairV.Visibility = Visibility.Collapsed;
            }
            return;
        }
        if (cursorPoint != _lastCrosshairPos)
        {
            _lastCrosshairPos = cursorPoint;
            CrosshairH.X1 = 0.0;
            CrosshairH.X2 = Width;
            CrosshairH.Y1 = cursorPoint.Y;
            CrosshairH.Y2 = cursorPoint.Y;
            CrosshairV.X1 = cursorPoint.X;
            CrosshairV.X2 = cursorPoint.X;
            CrosshairV.Y1 = 0.0;
            CrosshairV.Y2 = Height;
        }
        if (CrosshairH.Visibility != Visibility.Visible)
        {
            CrosshairH.Visibility = Visibility.Visible;
            CrosshairV.Visibility = Visibility.Visible;
        }
    }

    private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        CrosshairH.Visibility = Visibility.Visible;
        CrosshairV.Visibility = Visibility.Visible;
    }

    private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragging && !_isRegionDragging && !_isRegionResizing)
        {
            CrosshairH.Visibility = Visibility.Collapsed;
            CrosshairV.Visibility = Visibility.Collapsed;
        }
    }

    private void Window_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isBarDragging && !_isRegionDragging && !_isRegionResizing)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                _interaction = WindowInteraction.SelectingRegion;
                _startPoint = e.GetPosition(this);
                CaptureMouse();
                SelectionBorder.Visibility = Visibility.Visible;
                SizeLabelBorder.Visibility = Visibility.Visible;
            }
            else if (e.ChangedButton == MouseButton.Right)
            {
                CancelScreenshot();
            }
        }
    }

    private void Window_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        Point position = e.GetPosition(this);
        if (_isRegionDragging && _draggingRegionIndex >= 0 && _draggingRegionIndex < _selectedRegions.Count)
        {
            double offsetX = position.X - _regionDragStartPoint.X;
            double offsetY = position.Y - _regionDragStartPoint.Y;
            double newLeft = _regionOriginalRect.Left + offsetX;
            double newTop = _regionOriginalRect.Top + offsetY;
            newLeft = Math.Max(0.0, Math.Min(newLeft, Width - _regionOriginalRect.Width));
            newTop = Math.Max(0.0, Math.Min(newTop, Height - _regionOriginalRect.Height));
            Rect movedRect = new Rect(newLeft, newTop, _regionOriginalRect.Width, _regionOriginalRect.Height);
            _selectedRegions[_draggingRegionIndex].LocalRect = movedRect;
            UpdateRegionDragVisuals(movedRect);
            UpdateFloatingActionBar(movedRect);
        }
        else if (_isRegionResizing && _resizingRegionIndex >= 0 && _resizingRegionIndex < _selectedRegions.Count)
        {
            double dx = position.X - _regionDragStartPoint.X;
            double dy = position.Y - _regionDragStartPoint.Y;
            double left = _regionOriginalRect.Left;
            double top = _regionOriginalRect.Top;
            double right = _regionOriginalRect.Right;
            double bottom = _regionOriginalRect.Bottom;
            bool leftEdge = IsLeftEdgeHandle(_activeResizeHandle);
            bool rightEdge = IsRightEdgeHandle(_activeResizeHandle);
            bool topEdge = IsTopEdgeHandle(_activeResizeHandle);
            bool bottomEdge = IsBottomEdgeHandle(_activeResizeHandle);
            if (leftEdge)
            {
                left += dx;
            }
            if (rightEdge)
            {
                right += dx;
            }
            if (topEdge)
            {
                top += dy;
            }
            if (bottomEdge)
            {
                bottom += dy;
            }
            // 先夹到屏幕内，再保证不小于 MinRegionSize：夹的顺序决定贴边时手感是否发飘
            left = Math.Max(0.0, left);
            top = Math.Max(0.0, top);
            right = Math.Min(Width, right);
            bottom = Math.Min(Height, bottom);
            if (right - left < MinRegionSize)
            {
                if (leftEdge)
                {
                    left = Math.Max(0.0, right - MinRegionSize);
                }
                else if (rightEdge)
                {
                    right = Math.Min(Width, left + MinRegionSize);
                }
            }
            if (bottom - top < MinRegionSize)
            {
                if (topEdge)
                {
                    top = Math.Max(0.0, bottom - MinRegionSize);
                }
                else if (bottomEdge)
                {
                    bottom = Math.Min(Height, top + MinRegionSize);
                }
            }
            Rect resizedRect = new Rect(left, top, Math.Max(MinRegionSize, right - left), Math.Max(MinRegionSize, bottom - top));
            _selectedRegions[_resizingRegionIndex].LocalRect = resizedRect;
            UpdateRegionDragVisuals(resizedRect);
            UpdateFloatingActionBar(resizedRect);
        }
        else if (_isDragging)
        {
            double left = Math.Min(_startPoint.X, position.X);
            double top = Math.Min(_startPoint.Y, position.Y);
            double width = Math.Abs(_startPoint.X - position.X);
            double height = Math.Abs(_startPoint.Y - position.Y);
            // 尺寸标签默认挂在选框上方；上方空间不足时翻到选框下方
            double labelTop = top - 22.0;
            if (labelTop < 0.0)
            {
                labelTop = top + height + 5.0;
            }
            SelectionGeometry.Rect = new Rect(left, top, width, height);
            Canvas.SetLeft(SelectionBorder, left);
            Canvas.SetTop(SelectionBorder, top);
            SelectionBorder.Width = width;
            SelectionBorder.Height = height;
            SizeTextBlock.Text = $"{(int)width} x {(int)height}";
            Canvas.SetLeft(SizeLabelBorder, left);
            Canvas.SetTop(SizeLabelBorder, labelTop);
        }
    }

    private void Window_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
        {
            return;
        }
        if (_isRegionDragging)
        {
            _interaction = WindowInteraction.Idle;
            ReleaseMouseCapture();
            SelectedRegionItem? movedRegion = null;
            if (_draggingRegionIndex >= 0 && _draggingRegionIndex < _selectedRegions.Count)
            {
                movedRegion = _selectedRegions[_draggingRegionIndex];
                RecropRegionBitmap(movedRegion);
            }
            _draggingRegionIndex = -1;
            RedrawCommittedRegions();
            if (movedRegion != null)
            {
                UpdateFloatingActionBar(movedRegion.LocalRect);
            }
        }
        else if (_isRegionResizing)
        {
            _interaction = WindowInteraction.Idle;
            ReleaseMouseCapture();
            SelectedRegionItem? resizedRegion = null;
            if (_resizingRegionIndex >= 0 && _resizingRegionIndex < _selectedRegions.Count)
            {
                resizedRegion = _selectedRegions[_resizingRegionIndex];
                RecropRegionBitmap(resizedRegion);
            }
            _resizingRegionIndex = -1;
            RedrawCommittedRegions();
            if (resizedRegion != null)
            {
                UpdateFloatingActionBar(resizedRegion.LocalRect);
            }
        }
        else
        {
            if (!_isDragging)
            {
                return;
            }
            _interaction = WindowInteraction.Idle;
            ReleaseMouseCapture();
            Rect rect = SelectionGeometry.Rect;
            if (rect.Width > 5.0 && rect.Height > 5.0 && _screenPreview != null)
            {
                int sourceX = (int)Math.Max(0.0, Math.Round(rect.Left * _scaleX));
                int sourceY = (int)Math.Max(0.0, Math.Round(rect.Top * _scaleY));
                int cropWidth = (int)Math.Min(_screenPreview.PixelWidth - sourceX, Math.Round(rect.Width * _scaleX));
                int cropHeight = (int)Math.Min(_screenPreview.PixelHeight - sourceY, Math.Round(rect.Height * _scaleY));
                if (cropWidth > 0 && cropHeight > 0)
                {
                    Bitmap? bitmap = CropFromPreview(sourceX, sourceY, cropWidth, cropHeight);
                    Rect absoluteRect = new Rect(rect.Left + Left, rect.Top + Top, rect.Width, rect.Height);
                    if (bitmap != null)
                    {
                        if (ConfigManager.Current.MultiRegionSelection)
                        {
                            SelectedRegionItem selection = new SelectedRegionItem
                            {
                                Bitmap = bitmap,
                                AbsoluteRect = absoluteRect,
                                LocalRect = rect
                            };
                            _selectedRegions.Add(selection);
                            SelectionGeometry.Rect = new Rect(0.0, 0.0, 0.0, 0.0);
                            SelectionBorder.Visibility = Visibility.Collapsed;
                            SizeLabelBorder.Visibility = Visibility.Collapsed;
                            RedrawCommittedRegions();
                            UpdateFloatingActionBar(rect);
                        }
                        else
                        {
                            _isCompleted = true;
                            OnScreenshotCompleted?.Invoke(bitmap, absoluteRect);
                            Close();
                        }
                        return;
                    }
                }
            }
            SelectionGeometry.Rect = new Rect(0.0, 0.0, 0.0, 0.0);
            SelectionBorder.Visibility = Visibility.Collapsed;
            SizeLabelBorder.Visibility = Visibility.Collapsed;
            if (!ConfigManager.Current.MultiRegionSelection || _selectedRegions.Count == 0)
            {
                CancelScreenshot();
            }
        }
    }

    private void RecropRegionBitmap(SelectedRegionItem item)
    {
        Rect localRect = item.LocalRect;
        item.AbsoluteRect = new Rect(localRect.Left + Left, localRect.Top + Top, localRect.Width, localRect.Height);
        if (_screenPreview == null)
        {
            return;
        }
        int sourceX = (int)Math.Max(0.0, Math.Round(localRect.Left * _scaleX));
        int sourceY = (int)Math.Max(0.0, Math.Round(localRect.Top * _scaleY));
        int cropWidth = (int)Math.Min(_screenPreview.PixelWidth - sourceX, Math.Round(localRect.Width * _scaleX));
        int cropHeight = (int)Math.Min(_screenPreview.PixelHeight - sourceY, Math.Round(localRect.Height * _scaleY));
        if (cropWidth <= 0 || cropHeight <= 0)
        {
            return;
        }
        Bitmap? cropped = CropFromPreview(sourceX, sourceY, cropWidth, cropHeight);
        if (cropped == null)
        {
            return;
        }
        item.Bitmap?.Dispose();
        item.Bitmap = cropped;
    }

    private System.Windows.Media.Brush GetBrush(string resourceKey, System.Windows.Media.Color fallback)
    {
        if (System.Windows.Application.Current.Resources.Contains(resourceKey) && System.Windows.Application.Current.Resources[resourceKey] is System.Windows.Media.Brush result)
        {
            return result;
        }
        return new SolidColorBrush(fallback);
    }

    private static Path CreatePillIcon(string resourceKey, double width, double height)
    {
        Geometry? data = System.Windows.Application.Current.TryFindResource(resourceKey) as Geometry;
        Path icon = new Path
        {
            Data = data,
            Style = System.Windows.Application.Current.TryFindResource("IconGlyphStyle") as Style,
            Width = width,
            Height = height,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        icon.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground")
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(System.Windows.Controls.Button), 1)
        });
        return icon;
    }

    private void RedrawCommittedRegions()
    {
        _regionBorders.Clear();
        _regionPills.Clear();
        _regionHoles.Clear();
        _regionHandles.Clear();
        CommittedRegionsCanvas.Children.Clear();
        HollowGroup.Children.Clear();
        HollowGroup.Children.Add(SelectionGeometry);
        System.Windows.Media.Brush accentBrush = GetBrush("ThemeAccent", System.Windows.Media.Color.FromRgb(0, 103, 192));
        for (int i = 0; i < _selectedRegions.Count; i++)
        {
            SelectedRegionItem regionItem = _selectedRegions[i];
            int regionIndex = i;
            int value = _initialRegionOffset + i + 1;
            RectangleGeometry hole = new RectangleGeometry(regionItem.LocalRect);
            _regionHoles[regionIndex] = hole;
            HollowGroup.Children.Add(hole);
            Rect localRect = regionItem.LocalRect;
            Border regionBorder = new Border
            {
                Width = localRect.Width,
                Height = localRect.Height,
                BorderThickness = new Thickness(1.5),
                Cursor = System.Windows.Input.Cursors.SizeAll,
                SnapsToDevicePixels = true,
                Background = System.Windows.Media.Brushes.Transparent,
                CornerRadius = new CornerRadius(2.0),
                ToolTip = Localization.IsEnglish ? "Hold and drag to move this selection" : "按住此选区可任意拖动平移位置"
            };
            regionBorder.SetResourceReference(Border.BorderBrushProperty, "ThemeAccent");
            regionBorder.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
            {
                _interaction = WindowInteraction.MovingRegion;
                _draggingRegionIndex = regionIndex;
                _regionDragStartPoint = e.GetPosition(this);
                _regionOriginalRect = regionItem.LocalRect;
                CaptureMouse();
                e.Handled = true;
            };
            Canvas.SetLeft(regionBorder, localRect.Left);
            Canvas.SetTop(regionBorder, localRect.Top);
            CommittedRegionsCanvas.Children.Add(regionBorder);
            _regionBorders[regionIndex] = regionBorder;

            Dictionary<ResizeHandle, Border> handles = new Dictionary<ResizeHandle, Border>();
            for (int h = 0; h < AllResizeHandles.Length; h++)
            {
                ResizeHandle handle = AllResizeHandles[h];
                Border handleElement = CreateResizeHandle(regionIndex, handle, accentBrush);
                CommittedRegionsCanvas.Children.Add(handleElement);
                handles[handle] = handleElement;
            }
            _regionHandles[regionIndex] = handles;
            PositionRegionHandles(regionIndex, regionItem.LocalRect);
            Border pill = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(224, 15, 23, 42)),
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(64, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
                BorderThickness = new Thickness(1.0),
                CornerRadius = new CornerRadius(5.0),
                Padding = new Thickness(6.0, 2.0, 4.0, 2.0),
                Height = 22.0,
                SnapsToDevicePixels = true
            };
            pill.Effect = new DropShadowEffect
            {
                BlurRadius = 8.0,
                Direction = 270.0,
                ShadowDepth = 1.0,
                Opacity = 0.28,
                Color = Colors.Black
            };
            StackPanel pillContent = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock indexLabel = new TextBlock
            {
                Text = $"#{value}",
                Foreground = System.Windows.Media.Brushes.White,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0.0, 0.0, 4.0, 0.0)
            };
            pillContent.Children.Add(indexLabel);
            System.Windows.Shapes.Rectangle separator = new System.Windows.Shapes.Rectangle
            {
                Width = 1.0,
                Height = 10.0,
                Fill = new SolidColorBrush(System.Windows.Media.Color.FromArgb(70, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
                Margin = new Thickness(0.0, 0.0, 3.0, 0.0),
                VerticalAlignment = VerticalAlignment.Center
            };
            pillContent.Children.Add(separator);
            Style? moveButtonStyle = FindResource("PillMiniButton") as Style;
            Style? deleteButtonStyle = FindResource("PillDeleteButton") as Style;
            if (_selectedRegions.Count > 1)
            {
                bool canMoveUp = i > 0;
                System.Windows.Controls.Button moveUpButton = new System.Windows.Controls.Button
                {
                    Content = CreatePillIcon("GeoChevronUp", 10.0, 10.0),
                    ToolTip = ((!canMoveUp) ? (Localization.IsEnglish ? "Already at top" : "已是第一项") : (Localization.IsEnglish ? $"Move region #{value} up" : $"将 [{value}] 号前移/插入到上一项之前")),
                    Style = moveButtonStyle,
                    IsEnabled = canMoveUp,
                    Margin = new Thickness(0.0, 0.0, 2.0, 0.0)
                };
                if (canMoveUp)
                {
                    moveUpButton.Click += delegate
                    {
                        MoveRegion(regionIndex, regionIndex - 1);
                    };
                }
                pillContent.Children.Add(moveUpButton);
                bool canMoveDown = i < _selectedRegions.Count - 1;
                System.Windows.Controls.Button moveDownButton = new System.Windows.Controls.Button
                {
                    Content = CreatePillIcon("GeoChevronDown", 10.0, 10.0),
                    ToolTip = ((!canMoveDown) ? (Localization.IsEnglish ? "Already at bottom" : "已是最后一项") : (Localization.IsEnglish ? $"Move region #{value} down" : $"将 [{value}] 号后移/插入到下一项之后")),
                    Style = moveButtonStyle,
                    IsEnabled = canMoveDown,
                    Margin = new Thickness(0.0, 0.0, 2.0, 0.0)
                };
                if (canMoveDown)
                {
                    moveDownButton.Click += delegate
                    {
                        MoveRegion(regionIndex, regionIndex + 1);
                    };
                }
                pillContent.Children.Add(moveDownButton);
            }
            System.Windows.Controls.Button deleteButton = new System.Windows.Controls.Button
            {
                Content = CreatePillIcon("GeoClose", 10.0, 10.0),
                ToolTip = (Localization.IsEnglish ? $"Delete region #{value}" : $"删除此 [{value}] 号选区"),
                Style = deleteButtonStyle
            };
            deleteButton.Click += delegate
            {
                DeleteRegion(regionIndex);
            };
            pillContent.Children.Add(deleteButton);
            pill.Child = pillContent;
            PlaceRegionPill(pill, localRect);
            CommittedRegionsCanvas.Children.Add(pill);
            _regionPills[regionIndex] = pill;
        }
        ApplyLocalization();
        int n = _initialRegionOffset + _selectedRegions.Count;
        CountBadgeTextBlock.Text = Localization.MultiRegionCountBadge(n);
        UndoButton.Visibility = ((_historyStack.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
        InsertButton.Visibility = ((_initialRegionOffset <= 0 || _selectedRegions.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
        if (_selectedRegions.Count == 0 && _initialRegionOffset == 0)
        {
            FloatingActionBar.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateRegionDragVisuals(Rect rect)
    {
        int index = (_isRegionResizing ? _resizingRegionIndex : _draggingRegionIndex);
        if (index < 0)
        {
            return;
        }
        if (_regionBorders.TryGetValue(index, out Border? regionBorder))
        {
            Canvas.SetLeft(regionBorder, rect.Left);
            Canvas.SetTop(regionBorder, rect.Top);
            // 缩放手柄会改尺寸，边框不跟着改就会露出旧边界
            regionBorder.Width = rect.Width;
            regionBorder.Height = rect.Height;
        }
        if (_regionHoles.TryGetValue(index, out RectangleGeometry? hole))
        {
            hole.Rect = rect;
        }
        PositionRegionHandles(index, rect);
        if (_regionPills.TryGetValue(index, out Border? pill))
        {
            PlaceRegionPill(pill, rect);
        }
    }

    /// <summary>
    /// 把序号药丸贴到选区右上角；越界时回落到选区左上，上方空间不足则贴到选区内部顶端。
    /// 药丸宽度依赖内容，未完成布局时 DesiredSize 为 0，退化成固定宽度估计。
    /// </summary>
    private static void PlaceRegionPill(Border pill, Rect rect)
    {
        pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double pillWidth = pill.DesiredSize.Width > 0.0 ? pill.DesiredSize.Width : 48.0;
        double pillLeft = rect.Right - pillWidth + 1.0;
        if (pillLeft < 0.0)
        {
            pillLeft = rect.Left;
        }
        double pillTop = rect.Top - 25.0;
        if (pillTop < 4.0)
        {
            pillTop = rect.Top + 4.0;
        }
        Canvas.SetLeft(pill, pillLeft);
        Canvas.SetTop(pill, pillTop);
    }

    /// <summary>把 8 个控制点摆到选区的四角与四边中点。</summary>
    private void PositionRegionHandles(int index, Rect rect)
    {
        if (!_regionHandles.TryGetValue(index, out Dictionary<ResizeHandle, Border>? handles))
        {
            return;
        }
        foreach (KeyValuePair<ResizeHandle, Border> pair in handles)
        {
            Border handle = pair.Value;
            // 选区很小时边中点的控制点会挤成一团，只留四角（四角始终可见）
            if (pair.Key == ResizeHandle.Left || pair.Key == ResizeHandle.Right)
            {
                handle.Visibility = rect.Width >= 36.0 ? Visibility.Visible : Visibility.Collapsed;
            }
            else if (pair.Key == ResizeHandle.Top || pair.Key == ResizeHandle.Bottom)
            {
                handle.Visibility = rect.Height >= 36.0 ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                handle.Visibility = Visibility.Visible;
            }
            Point center = GetHandleCenter(rect, pair.Key);
            Canvas.SetLeft(handle, center.X - handle.Width / 2.0);
            Canvas.SetTop(handle, center.Y - handle.Height / 2.0);
        }
    }

    private static Point GetHandleCenter(Rect rect, ResizeHandle handle)
    {
        double x = rect.Left + rect.Width / 2.0;
        double y = rect.Top + rect.Height / 2.0;
        if (IsLeftEdgeHandle(handle))
        {
            x = rect.Left;
        }
        else if (IsRightEdgeHandle(handle))
        {
            x = rect.Right;
        }
        if (IsTopEdgeHandle(handle))
        {
            y = rect.Top;
        }
        else if (IsBottomEdgeHandle(handle))
        {
            y = rect.Bottom;
        }
        return new Point(x, y);
    }

    private static bool IsLeftEdgeHandle(ResizeHandle handle)
    {
        return handle == ResizeHandle.Left || handle == ResizeHandle.TopLeft || handle == ResizeHandle.BottomLeft;
    }

    private static bool IsRightEdgeHandle(ResizeHandle handle)
    {
        return handle == ResizeHandle.Right || handle == ResizeHandle.TopRight || handle == ResizeHandle.BottomRight;
    }

    private static bool IsTopEdgeHandle(ResizeHandle handle)
    {
        return handle == ResizeHandle.Top || handle == ResizeHandle.TopLeft || handle == ResizeHandle.TopRight;
    }

    private static bool IsBottomEdgeHandle(ResizeHandle handle)
    {
        return handle == ResizeHandle.Bottom || handle == ResizeHandle.BottomLeft || handle == ResizeHandle.BottomRight;
    }

    private static System.Windows.Input.Cursor GetHandleCursor(ResizeHandle handle)
    {
        switch (handle)
        {
            case ResizeHandle.TopLeft:
            case ResizeHandle.BottomRight:
                return System.Windows.Input.Cursors.SizeNWSE;
            case ResizeHandle.TopRight:
            case ResizeHandle.BottomLeft:
                return System.Windows.Input.Cursors.SizeNESW;
            case ResizeHandle.Top:
            case ResizeHandle.Bottom:
                return System.Windows.Input.Cursors.SizeNS;
            default:
                return System.Windows.Input.Cursors.SizeWE;
        }
    }

    /// <summary>
    /// 造一个尺寸控制点。挂在 CommittedRegionsCanvas 上而不是选区边框里，
    /// 这样角上的手柄可以露到选区外，不被边框尺寸裁掉。
    /// </summary>
    private Border CreateResizeHandle(int regionIndex, ResizeHandle handle, System.Windows.Media.Brush accentBrush)
    {
        Border element = new Border
        {
            Width = 10.0,
            Height = 10.0,
            Background = accentBrush,
            BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(220, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
            BorderThickness = new Thickness(1.0),
            CornerRadius = new CornerRadius(3.0),
            Cursor = GetHandleCursor(handle),
            SnapsToDevicePixels = true,
            ToolTip = Localization.IsEnglish ? "Drag to resize this selection" : "拖动此处可调整选区大小"
        };
        element.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
        {
            _interaction = WindowInteraction.ResizingRegion;
            _resizingRegionIndex = regionIndex;
            _activeResizeHandle = handle;
            _regionDragStartPoint = e.GetPosition(this);
            _regionOriginalRect = _selectedRegions[regionIndex].LocalRect;
            CaptureMouse();
            e.Handled = true;
        };
        return element;
    }

    private void InsertButton_Click(object sender, RoutedEventArgs e)
    {
        SwitchWindow(openDrawer: true);
    }

    private void MoveRegion(int fromIndex, int toIndex)
    {
        if (fromIndex >= 0 && fromIndex < _selectedRegions.Count && toIndex >= 0 && toIndex < _selectedRegions.Count && fromIndex != toIndex)
        {
            SelectedRegionItem item = _selectedRegions[fromIndex];
            _selectedRegions.RemoveAt(fromIndex);
            _selectedRegions.Insert(toIndex, item);
            _historyStack.Push(new RegionActionHistoryItem
            {
                ActionType = RegionActionType.Reorder,
                FromIndex = fromIndex,
                ToIndex = toIndex
            });
            RedrawCommittedRegions();
        }
    }

    private void DeleteRegion(int index)
    {
        if (index < 0 || index >= _selectedRegions.Count)
        {
            return;
        }
        SelectedRegionItem item = _selectedRegions[index];
        _selectedRegions.RemoveAt(index);
        _historyStack.Push(new RegionActionHistoryItem
        {
            ActionType = RegionActionType.Delete,
            Item = item,
            TargetIndex = index
        });
        if (_selectedRegions.Count == 0 && _initialRegionOffset > 0)
        {
            this.OnSwitchWindowRequested?.Invoke(_selectedRegions, arg2: false);
            return;
        }
        RedrawCommittedRegions();
        if (_selectedRegions.Count > 0)
        {
            int index2 = Math.Min(index, _selectedRegions.Count - 1);
            UpdateFloatingActionBar(_selectedRegions[index2].LocalRect);
        }
        else
        {
            FloatingActionBar.Visibility = Visibility.Collapsed;
        }
    }

    public void UndoLastAction()
    {
        if (_historyStack.Count > 0)
        {
            RegionActionHistoryItem regionActionHistoryItem = _historyStack.Pop();
            if (regionActionHistoryItem.ActionType == RegionActionType.Delete && regionActionHistoryItem.Item != null)
            {
                int index = Math.Min(regionActionHistoryItem.TargetIndex, _selectedRegions.Count);
                _selectedRegions.Insert(index, regionActionHistoryItem.Item);
            }
            else if (regionActionHistoryItem.ActionType == RegionActionType.Reorder && regionActionHistoryItem.ToIndex >= 0 && regionActionHistoryItem.ToIndex < _selectedRegions.Count)
            {
                SelectedRegionItem item = _selectedRegions[regionActionHistoryItem.ToIndex];
                _selectedRegions.RemoveAt(regionActionHistoryItem.ToIndex);
                _selectedRegions.Insert(regionActionHistoryItem.FromIndex, item);
            }
            RedrawCommittedRegions();
        }
    }

    private void UndoButton_Click(object sender, RoutedEventArgs e)
    {
        UndoLastAction();
    }

    private void UpdateFloatingActionBar(Rect latestRect)
    {
        FloatingActionBar.Visibility = Visibility.Visible;
        UndoButton.Visibility = ((_historyStack.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
        if (_isBarManuallyMoved)
        {
            return;
        }
        FloatingActionBar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        // 首次布局前 Actual* 为 0，依次回落到 DesiredSize、再到经验值
        double barWidth = FloatingActionBar.ActualWidth > 0.0
            ? FloatingActionBar.ActualWidth
            : (FloatingActionBar.DesiredSize.Width > 0.0 ? FloatingActionBar.DesiredSize.Width : 360.0);
        double barHeight = FloatingActionBar.ActualHeight > 0.0
            ? FloatingActionBar.ActualHeight
            : (FloatingActionBar.DesiredSize.Height > 0.0 ? FloatingActionBar.DesiredSize.Height : 44.0);
        // 默认贴在选区正下方；超出右/下边界时翻转或夹回可视区内
        double barLeft = latestRect.Right - barWidth;
        if (barLeft < 10.0)
        {
            barLeft = latestRect.Left;
        }
        if (barLeft + barWidth > Width - 10.0)
        {
            barLeft = Width - barWidth - 10.0;
        }
        if (barLeft < 10.0)
        {
            barLeft = 10.0;
        }
        double barTop = latestRect.Bottom + 8.0;
        if (barTop + barHeight > Height - 10.0)
        {
            barTop = latestRect.Top - barHeight - 8.0;
        }
        if (barTop < 10.0)
        {
            barTop = 10.0;
        }
        Canvas.SetLeft(FloatingActionBar, barLeft);
        Canvas.SetTop(FloatingActionBar, barTop);
    }

    private void FloatingActionBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        DependencyObject? hit = e.OriginalSource as DependencyObject;
        if (hit == null || FindAncestorOrSelf<System.Windows.Controls.Primitives.ButtonBase>(hit) == null)
        {
            _interaction = WindowInteraction.DraggingBar;
            _isBarManuallyMoved = true;
            _barDragStartPoint = e.GetPosition(this);
            double left = Canvas.GetLeft(FloatingActionBar);
            double top = Canvas.GetTop(FloatingActionBar);
            _barStartLeft = (double.IsNaN(left) ? 0.0 : left);
            _barStartTop = (double.IsNaN(top) ? 0.0 : top);
            FloatingActionBar.CaptureMouse();
            e.Handled = true;
        }
    }

    private void FloatingActionBar_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_isBarDragging)
        {
            Point position = e.GetPosition(this);
            double offsetX = position.X - _barDragStartPoint.X;
            double offsetY = position.Y - _barDragStartPoint.Y;
            double barLeft = _barStartLeft + offsetX;
            double barTop = _barStartTop + offsetY;
            double barWidth = FloatingActionBar.ActualWidth > 0.0 ? FloatingActionBar.ActualWidth : 340.0;
            double barHeight = FloatingActionBar.ActualHeight > 0.0 ? FloatingActionBar.ActualHeight : 44.0;
            // 拖拽时留 5px 边距，避免把手型光标压在屏幕边缘
            barLeft = Math.Max(5.0, Math.Min(barLeft, Width - barWidth - 5.0));
            barTop = Math.Max(5.0, Math.Min(barTop, Height - barHeight - 5.0));
            Canvas.SetLeft(FloatingActionBar, barLeft);
            Canvas.SetTop(FloatingActionBar, barTop);
            e.Handled = true;
        }
    }

    private void FloatingActionBar_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isBarDragging)
        {
            _interaction = WindowInteraction.Idle;
            FloatingActionBar.ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    private static T? FindAncestorOrSelf<T>(DependencyObject? child) where T : DependencyObject
    {
        for (DependencyObject? node = child; node != null; node = VisualTreeHelper.GetParent(node!))
        {
            if (node is T match)
            {
                return match;
            }
        }
        return default(T);
    }

    private void DoneButton_Click(object sender, RoutedEventArgs e)
    {
        FinishMultiSelection();
    }

    private void SwitchWindowButton_Click(object sender, RoutedEventArgs e)
    {
        SwitchWindow();
    }

    private void SwitchWindow(bool openDrawer = false)
    {
        if (_selectedRegions.Count > 0 || _initialRegionOffset > 0)
        {
            _isCompleted = true;
            this.OnSwitchWindowRequested?.Invoke(new List<SelectedRegionItem>(_selectedRegions), openDrawer);
            Close();
        }
    }

    private void CancelOcrButton_Click(object sender, RoutedEventArgs e)
    {
        CancelScreenshot();
    }

    private void FinishMultiSelection()
    {
        if (_selectedRegions.Count > 0)
        {
            _isCompleted = true;
            this.OnMultiScreenshotCompleted?.Invoke(new List<SelectedRegionItem>(_selectedRegions));
            Close();
        }
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if ((int)e.Key == 69 && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            UndoLastAction();
            e.Handled = true;
        }
        else if ((int)e.Key == 13)
        {
            CancelScreenshot();
        }
        else if ((int)e.Key == 6)
        {
            if (ConfigManager.Current.MultiRegionSelection && _selectedRegions.Count > 0)
            {
                FinishMultiSelection();
            }
        }
        else if ((int)e.Key == 3 && ConfigManager.Current.MultiRegionSelection && _selectedRegions.Count > 0)
        {
            SwitchWindow();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_crosshairTimer != null)
        {
            _crosshairTimer.Stop();
            _crosshairTimer.Tick -= CrosshairRenderTick;
            _crosshairTimer = null;
        }
        base.OnClosed(e);
        DisposeScreenSnapshot();
        if (!_isCompleted)
        {
            foreach (SelectedRegionItem selectedRegion in _selectedRegions)
            {
                selectedRegion.Bitmap?.Dispose();
            }
        }
        foreach (RegionActionHistoryItem item in _historyStack)
        {
            if (item.ActionType == RegionActionType.Delete)
            {
                item.Item?.Bitmap?.Dispose();
            }
        }
        _selectedRegions.Clear();
        _historyStack.Clear();
    }

}

public class SelectedRegionItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Bitmap Bitmap { get; set; } = null!;
    public Rect AbsoluteRect { get; set; }
    public Rect LocalRect { get; set; }
}

public enum RegionActionType
{
    Delete,
    Reorder
}

public class RegionActionHistoryItem
{
    public RegionActionType ActionType { get; set; }
    public SelectedRegionItem? Item { get; set; }
    public int TargetIndex { get; set; }
    public int FromIndex { get; set; }
    public int ToIndex { get; set; }
}