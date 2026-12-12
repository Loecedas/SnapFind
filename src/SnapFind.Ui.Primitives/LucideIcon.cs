using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using ShapesPath = System.Windows.Shapes.Path;

namespace SnapFind
{
    /// <summary>
    /// 统一规范的 Lucide 24×24 矢量图标控件（零外部依赖）。
    /// 内置 24×24 画布容器，避免非正方形几何体被 Viewbox 拉伸变形。
    /// </summary>
    public sealed class LucideIcon : Viewbox
    {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            nameof(Data), typeof(Geometry), typeof(LucideIcon),
            new FrameworkPropertyMetadata(null, OnVisualPropertyChanged));

        public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
            nameof(Stroke), typeof(System.Windows.Media.Brush), typeof(LucideIcon),
            new FrameworkPropertyMetadata(null, OnVisualPropertyChanged));

        public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
            nameof(StrokeThickness), typeof(double), typeof(LucideIcon),
            new FrameworkPropertyMetadata(1.8, OnVisualPropertyChanged));

        private readonly ShapesPath _path;

        public LucideIcon()
        {
            Stretch = Stretch.Uniform;
            IsHitTestVisible = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            _path = new ShapesPath
            {
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = System.Windows.Media.Brushes.Transparent
            };

            // 默认继承最近祖先 Control 的 Foreground，无需每处手写 RelativeSource 绑定
            _path.SetBinding(ShapesPath.StrokeProperty, new System.Windows.Data.Binding("Foreground")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(System.Windows.Controls.Control), 1)
            });

            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(_path);
            Child = canvas;
        }

        public Geometry? Data
        {
            get => (Geometry?)GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        public System.Windows.Media.Brush? Stroke
        {
            get => (System.Windows.Media.Brush?)GetValue(StrokeProperty);
            set => SetValue(StrokeProperty, value);
        }

        public double StrokeThickness
        {
            get => (double)GetValue(StrokeThicknessProperty);
            set => SetValue(StrokeThicknessProperty, value);
        }

        private static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not LucideIcon icon) return;

            if (e.Property == DataProperty)
            {
                icon._path.Data = e.NewValue as Geometry;
            }
            else if (e.Property == StrokeProperty)
            {
                if (e.NewValue is System.Windows.Media.Brush b)
                {
                    icon._path.Stroke = b;
                }
                else
                {
                    icon._path.SetBinding(ShapesPath.StrokeProperty, new System.Windows.Data.Binding("Foreground")
                    {
                        RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(System.Windows.Controls.Control), 1)
                    });
                }
            }
            else if (e.Property == StrokeThicknessProperty)
            {
                icon._path.StrokeThickness = (double)e.NewValue;
            }
        }
    }
}
