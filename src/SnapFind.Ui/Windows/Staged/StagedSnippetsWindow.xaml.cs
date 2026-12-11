using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfApplication = System.Windows.Application;
using WpfBrush = System.Windows.Media.Brush;
using WpfButton = System.Windows.Controls.Button;
using WpfCursors = System.Windows.Input.Cursors;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfOrientation = System.Windows.Controls.Orientation;

namespace SnapFind
{
    public partial class StagedSnippetsWindow : Window
    {
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        public event Action? OnContinueRequested;
        public event Action? OnCompleteRequested;
        public event Action? OnCancelRequested;
        public event Func<Task<bool>>? OnCopyRequested;
        public event Func<string, Task<bool>>? OnExportRequested;
        public event Action? OnClearRequested;
        public event Action<int>? OnDeleteRegionRequested;
        public event Action<int, int>? OnReorderRequested;
        public event Action? OnUndoRequested;

        private readonly string _hotkeyDisplay;
        private List<SelectedRegionItem> _stagedRegions = new List<SelectedRegionItem>();
        private bool _hasUndoHistory = false;

        public StagedSnippetsWindow(List<SelectedRegionItem> stagedRegions, string hotkeyDisplay, bool hasUndoHistory = false, bool openDrawer = false)
        {
            InitializeComponent();
            _hotkeyDisplay = hotkeyDisplay;
            _stagedRegions = stagedRegions;
            _hasUndoHistory = hasUndoHistory;

            if (openDrawer)
            {
                ManageToggleButton.IsChecked = true;
                ManagementPanel.Visibility = Visibility.Visible;
            }

            ThemeService.ApplyTheme();
            RefreshStagedList(_stagedRegions, _hasUndoHistory);

            // 窗口进场：内容层淡入 + 0.98→1
            Motion.AnimateWindowIn(this);
            Motion.EnableAnimatedClose(this);
        }

        private ImageSource? BitmapToImageSource(Bitmap? bitmap)
        {
            if (bitmap == null) return null;
            int maxSide = Math.Max(bitmap.Width, bitmap.Height);
            BitmapSizeOptions sizeOptions = maxSide > 256
                ? BitmapSizeOptions.FromWidthAndHeight(
                    Math.Max(1, (int)Math.Round(bitmap.Width * 256.0 / maxSide)),
                    Math.Max(1, (int)Math.Round(bitmap.Height * 256.0 / maxSide)))
                : BitmapSizeOptions.FromEmptyOptions();
            IntPtr hBitmap = bitmap.GetHbitmap();
            try
            {
                BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    sizeOptions);
                // Freezing detaches the GDI handle from the dispatcher lifecycle so repeated
                // refreshes of the session bar do not leak GDI Bitmap objects.
                if (source.CanFreeze)
                {
                    source.Freeze();
                }
                return source;
            }
            finally
            {
                DeleteObject(hBitmap);
            }
        }

        private WpfBrush GetBrush(string resourceKey, Color fallback)
        {
            if (WpfApplication.Current.Resources.Contains(resourceKey) && WpfApplication.Current.Resources[resourceKey] is WpfBrush b)
            {
                return b;
            }
            return new SolidColorBrush(fallback);
        }

        public void RefreshStagedList(List<SelectedRegionItem> stagedRegions, bool hasUndoHistory)
        {
            _stagedRegions = stagedRegions;
            _hasUndoHistory = hasUndoHistory;

            ApplyLocalization();

            BadgeTextBlock.Text = Localization.SwitchSessionBadge(_stagedRegions.Count);
            TipTextBlock.Text = Localization.SwitchSessionTip(_hotkeyDisplay);

            UndoButton.IsEnabled = _hasUndoHistory;

            if (ExportButton != null)
            {
                ExportButton.Visibility = PluginManager.GetExportSinks().Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            StagedItemsContainer.Children.Clear();

            var modernBtnStyle = FindResource("ModernButton") as Style;
            var dangerBtnStyle = FindResource("DangerButton") as Style;

            for (int i = 0; i < _stagedRegions.Count; i++)
            {
                int index = i;
                int displayNum = i + 1;
                var region = _stagedRegions[i];

                var rowBorder = new Border
                {
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(0, 3, 0, 3),
                    SnapsToDevicePixels = true
                };
                rowBorder.SetResourceReference(Border.BackgroundProperty, "ThemeWindowBg");
                rowBorder.SetResourceReference(Border.BorderBrushProperty, "ThemeWindowBorder");

                var rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Badge
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Thumbnail
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Info
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Actions

                // 1. Badge Number (Accent squircle pill)
                var badgeBorder = new Border
                {
                    Width = 20,
                    Height = 20,
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(0, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                badgeBorder.SetResourceReference(Border.BackgroundProperty, "ThemeAccent");
                var badgeText = new TextBlock
                {
                    Text = displayNum.ToString(),
                    Foreground = Brushes.White,
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    FontFamily = new WpfFontFamily("Segoe UI, Microsoft YaHei UI"),
                    HorizontalAlignment = WpfHorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                badgeBorder.Child = badgeText;
                Grid.SetColumn(badgeBorder, 0);
                rowGrid.Children.Add(badgeBorder);

                // 2. Real Image Thumbnail Preview
                var thumbnailBorder = new Border
                {
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(2),
                    Margin = new Thickness(0, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    SnapsToDevicePixels = true
                };
                thumbnailBorder.SetResourceReference(Border.BackgroundProperty, "ThemeInputBg");
                thumbnailBorder.SetResourceReference(Border.BorderBrushProperty, "ThemeInputBorder");
                var thumbImg = new System.Windows.Controls.Image
                {
                    Source = BitmapToImageSource(region.Bitmap),
                    MaxHeight = 32,
                    MaxWidth = 140,
                    Stretch = Stretch.Uniform,
                    SnapsToDevicePixels = true
                };
                thumbnailBorder.Child = thumbImg;
                Grid.SetColumn(thumbnailBorder, 1);
                rowGrid.Children.Add(thumbnailBorder);

                // 3. Info text
                string regionPrefix = Localization.IsEnglish ? "Region" : "选区";
                var infoText = new TextBlock
                {
                    Text = $"{regionPrefix} #{displayNum}  ({(int)region.LocalRect.Width} × {(int)region.LocalRect.Height} px)",
                    FontSize = 12,
                    FontFamily = new WpfFontFamily("Segoe UI, Microsoft YaHei UI"),
                    VerticalAlignment = VerticalAlignment.Center
                };
                infoText.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
                Grid.SetColumn(infoText, 2);
                rowGrid.Children.Add(infoText);

                // 4. Action buttons (Move Up, Move Down, Delete)
                var actionsPanel = new StackPanel
                {
                    Orientation = WpfOrientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };

                // Move Up Button (Always visible, disabled when first item)
                bool canMoveUp = i > 0;
                var upBtn = new WpfButton
                {
                    Content = Localization.BtnMoveUp,
                    ToolTip = canMoveUp
                        ? (Localization.IsEnglish ? $"Move item #{displayNum} up" : $"将 [{displayNum}] 号前移/插入到上一项之前")
                        : (Localization.IsEnglish ? "Already at top" : "已是第一项"),
                    Style = modernBtnStyle,
                    Padding = new Thickness(8, 0, 8, 3),
                    Height = 24,
                    IsEnabled = canMoveUp,
                    Margin = new Thickness(0, 0, 5, 0)
                };
                if (canMoveUp)
                {
                    upBtn.Click += (s, e) =>
                    {
                        OnReorderRequested?.Invoke(index, index - 1);
                    };
                }
                actionsPanel.Children.Add(upBtn);

                // Move Down Button (Always visible, disabled when last item)
                bool canMoveDown = i < _stagedRegions.Count - 1;
                var downBtn = new WpfButton
                {
                    Content = Localization.BtnMoveDown,
                    ToolTip = canMoveDown
                        ? (Localization.IsEnglish ? $"Move item #{displayNum} down" : $"将 [{displayNum}] 号后移/插入到下一项之后")
                        : (Localization.IsEnglish ? "Already at bottom" : "已是最后一项"),
                    Style = modernBtnStyle,
                    Padding = new Thickness(8, 0, 8, 3),
                    Height = 24,
                    IsEnabled = canMoveDown,
                    Margin = new Thickness(0, 0, 5, 0)
                };
                if (canMoveDown)
                {
                    downBtn.Click += (s, e) =>
                    {
                        OnReorderRequested?.Invoke(index, index + 1);
                    };
                }
                actionsPanel.Children.Add(downBtn);

                // Delete Button
                var deleteBtn = new WpfButton
                {
                    Content = Localization.BtnDelete,
                    ToolTip = Localization.IsEnglish ? $"Delete region #{displayNum}" : $"删除第 [{displayNum}] 处选区",
                    Style = dangerBtnStyle,
                    Padding = new Thickness(8, 0, 8, 0),
                    Height = 24
                };
                bool removing = false;
                deleteBtn.Click += (s, e) =>
                {
                    if (removing) return;
                    removing = true;
                    deleteBtn.IsEnabled = false;
                    // 先让这一行淡出并折叠（120 ms），下面的行连续补位，再交回上层删除：
                    // 直接重建会让整块列表在下一帧硬跳。
                    Motion.Dismiss(rowBorder, () => OnDeleteRegionRequested?.Invoke(index));
                };
                actionsPanel.Children.Add(deleteBtn);

                Grid.SetColumn(actionsPanel, 3);
                rowGrid.Children.Add(actionsPanel);

                rowBorder.Child = rowGrid;
                StagedItemsContainer.Children.Add(rowBorder);
            }
        }

        private void ManageToggleButton_Click(object sender, RoutedEventArgs e)
        {
            // 抽屉不再硬切 Visibility：240 ms 高度 + 透明度，窗口由 SizeToContent 跟着长高
            if (ManageToggleButton.IsChecked == true)
            {
                Motion.Expand(ManagementPanel, Motion.SlowMs);
            }
            else
            {
                Motion.Collapse(ManagementPanel, Motion.SlowMs);
            }
        }

        private void UndoButton_Click(object sender, RoutedEventArgs e)
        {
            OnUndoRequested?.Invoke();
        }

        private void ApplyLocalization()
        {
            // 窗口标题也要跟随语言切换（任务栏 / 窗口标题栏会显示）
            Title = Localization.MultiSessionBarTitle;

            if (ManageToggleText != null) ManageToggleText.Text = Localization.BtnPreviewStaged;
            if (UndoButtonText != null) UndoButtonText.Text = Localization.BtnUndo;
            if (CopyButtonText != null) CopyButtonText.Text = Localization.BtnCopy;
            if (ClearButtonText != null) ClearButtonText.Text = Localization.BtnClear;
            if (ContinueButtonText != null) ContinueButtonText.Text = Localization.BtnSwitchContinue;
            if (DoneButtonText != null) DoneButtonText.Text = Localization.BtnFinishOcr;
            if (StagedHeaderTextBlock != null) StagedHeaderTextBlock.Text = Localization.StagedListHeader;

            if (ManageToggleButton != null) ManageToggleButton.ToolTip = Localization.TipToggleSnippets;
            if (UndoButton != null) UndoButton.ToolTip = Localization.TipUndo;
            if (CopyButton != null) CopyButton.ToolTip = Localization.TipCopyAll;
            if (ClearButton != null) ClearButton.ToolTip = Localization.TipClear;
            if (ContinueButton != null) ContinueButton.ToolTip = Localization.TipContinueSelection;
            if (DoneButton != null) DoneButton.ToolTip = $"{Localization.BtnFinishOcr} (Enter)";
            if (CancelButton != null) CancelButton.ToolTip = $"{Localization.BtnCancel} (Esc)";
            if (DragGripBorder != null) DragGripBorder.ToolTip = Localization.TipDrag;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            ApplyLocalization();
            PositionWindow();
            Activate();
            Focus();
        }

        private void PositionWindow()
        {
            try
            {
                var (mouseX, mouseY) = MonitorHelper.GetCursorPosition();
                var screen = MonitorHelper.FromPoint(mouseX, mouseY);

                double scaleX = 1.0;
                double scaleY = 1.0;
                try
                {
                    POINT pt = new POINT(mouseX, mouseY);
                    IntPtr hMonitor = MonitorFromPoint(pt, 2); // MONITOR_DEFAULTTONEAREST
                    if (hMonitor != IntPtr.Zero)
                    {
                        uint dpiX, dpiY;
                        if (GetDpiForMonitor(hMonitor, 0, out dpiX, out dpiY) == 0)
                        {
                            scaleX = dpiX / 96.0;
                            scaleY = dpiY / 96.0;
                        }
                    }
                }
                catch { }

                double screenLeft = (screen?.Bounds.X ?? 0) / scaleX;
                double screenTop = (screen?.Bounds.Y ?? 0) / scaleY;
                double screenWidth = (screen?.Bounds.Width ?? (int)SystemParameters.PrimaryScreenWidth) / scaleX;

                double actualW = ActualWidth > 0 ? ActualWidth : 520;
                Left = screenLeft + Math.Round((screenWidth - actualW) / 2);
                Top = screenTop + 16;
            }
            catch
            {
                double screenWidth = SystemParameters.PrimaryScreenWidth;
                Left = Math.Round((screenWidth - ActualWidth) / 2);
                Top = 16;
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                OnUndoRequested?.Invoke();
                e.Handled = true;
            }
            else if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                CopyButton_Click(sender, e);
            }
            else if (e.Key == Key.Enter)
            {
                if (Keyboard.FocusedElement is not System.Windows.Controls.Primitives.ButtonBase)
                {
                    e.Handled = true;
                    OnCompleteRequested?.Invoke();
                }
            }
            else if (e.Key == Key.Escape)
            {
                OnCancelRequested?.Invoke();
            }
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

        private void Window_MouseDown(object sender, MouseButtonEventArgs e)
        {
            // 只允许左侧拖拽手柄拖动整条会话栏；其余区域交给按钮/滚动条
            if (e.OriginalSource is not DependencyObject dragOrigin || !IsDescendantOf(dragOrigin, DragGripBorder))
            {
                return;
            }

            if (e.ChangedButton == MouseButton.Left)
            {
                if (e.OriginalSource is DependencyObject dep)
                {
                    if (FindAncestorOrSelf<System.Windows.Controls.Primitives.ButtonBase>(dep) != null ||
                        FindAncestorOrSelf<System.Windows.Controls.Primitives.ToggleButton>(dep) != null ||
                        FindAncestorOrSelf<System.Windows.Controls.ScrollViewer>(dep) != null ||
                        (ManagementPanel.Visibility == Visibility.Visible && IsDescendantOf(dep, ManagementPanel)))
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
        }

        private bool _isCopying = false;
        private async void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isCopying) return;
            try
            {
                _isCopying = true;
                CopyButton.IsEnabled = false;
                string originalText = CopyButtonText.Text;
                CopyButtonText.Text = Localization.MsgCopying;

                // 复制结果是显式的：之前无论 OCR 失败还是剪贴板不可写，都会显示“已复制”。
                bool ok = false;
                try
                {
                    if (OnCopyRequested != null)
                    {
                        ok = await OnCopyRequested.Invoke();
                    }
                }
                catch
                {
                    ok = false;
                }

                if (CopyButtonText != null)
                {
                    CopyButtonText.Text = ok ? Localization.MsgCopied : Localization.MsgCopyFailed;
                }

                await Task.Delay(ok ? 1200 : 2000);

                if (CopyButtonText != null && IsLoaded)
                {
                    CopyButtonText.Text = originalText;
                }
            }
            catch { }
            finally
            {
                _isCopying = false;
                if (CopyButton != null && IsLoaded)
                {
                    CopyButton.IsEnabled = true;
                }
            }
        }

        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            OnClearRequested?.Invoke();
        }

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            var sinks = PluginManager.GetExportSinks();
            if (sinks.Count == 0) return;

            var menu = new System.Windows.Controls.ContextMenu();
            foreach (var sink in sinks)
            {
                bool enabled;
                try { enabled = sink.Sink.IsEnabled; } catch { enabled = false; }
                if (!enabled) continue;

                string name;
                try { name = sink.Sink.DisplayName; } catch { name = sink.SinkId; }

                var item = new System.Windows.Controls.MenuItem { Header = sink.PluginName + " - " + name };
                var captured = sink;
                item.Click += async (_, _) =>
                {
                    bool ok = false;
                    try { ok = OnExportRequested != null && await OnExportRequested.Invoke(captured.PluginId + "|" + captured.SinkId); }
                    catch { ok = false; }

                    if (!ok)
                    {
                        ModernDialog.Show(Localization.MsgPluginCommandFailed, Localization.TitleError,
                            MessageBoxButton.OK, MessageBoxImage.Error, owner: this);
                    }
                };
                menu.Items.Add(item);
            }

            menu.PlacementTarget = ExportButton;
            menu.IsOpen = true;
        }

        private void ContinueButton_Click(object sender, RoutedEventArgs e)
        {
            OnContinueRequested?.Invoke();
        }

        private void DoneButton_Click(object sender, RoutedEventArgs e)
        {
            OnCompleteRequested?.Invoke();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            OnCancelRequested?.Invoke();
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
