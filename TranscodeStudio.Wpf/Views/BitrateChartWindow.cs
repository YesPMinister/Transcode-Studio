using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using TranscodeStudio.Services;
using Localization = TranscodeStudio.Services.Localization;

namespace TranscodeStudio
{
    /// <summary>
    /// 码率曲线窗口：逐秒折线 + 上限红虚线 + 峰值红点。
    /// 全部用 WPF Canvas 现画，不引任何图表库。
    /// 标题栏与主窗共用一套 32px 自绘直角样式。
    /// </summary>
    public class BitrateChartWindow : Window
    {
        private readonly BitrateReport _report;
        private readonly double? _limit;
        private readonly Canvas _canvas;
        private readonly System.Windows.Shapes.Path _maxGlyph;

        private static readonly Brush LineBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0xC2, 0xFF));
        private static readonly Brush LimitBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));
        private static readonly Brush GridBrush = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33));
        private static readonly Brush TextBrush = new SolidColorBrush(Color.FromRgb(0xB0, 0xB0, 0xB0));

        static BitrateChartWindow()
        {
            LineBrush.Freeze();
            LimitBrush.Freeze();
            GridBrush.Freeze();
            TextBrush.Freeze();
        }

        public BitrateChartWindow(string filePath, BitrateReport report, double? limit)
        {
            _report = report;
            _limit = limit;

            Title = Localization.F("chart.title", System.IO.Path.GetFileName(filePath));
            Width = 900;
            Height = 560;
            MinWidth = 520;
            MinHeight = 320;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = (Brush)Application.Current.FindResource("WindowBrush");
            Foreground = (Brush)Application.Current.FindResource("TextBrush");
            FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
            FontSize = 12;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

            try
            {
                Icon = LoadAppIcon();
            }
            catch
            {
                // 图标丢了不影响功能
            }

            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 32,
                ResizeBorderThickness = new Thickness(6),
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false
            });

            var outer = new Grid();
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _maxGlyph = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 0,0 L 9,0 L 9,9 L 0,9 Z"),
                Stroke = (Brush)Application.Current.FindResource("TextBrush"),
                StrokeThickness = 1
            };

            outer.Children.Add(BuildTitleBar());

            var root = new Grid { Margin = new Thickness(16, 12, 16, 12) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var header = new TextBlock
            {
                Margin = new Thickness(0, 0, 0, 10),
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)Application.Current.FindResource("TextSecondBrush"),
                Text = Localization.F(
                    "chart.summary",
                    report.AverageKbps.ToString("0"),
                    report.PeakKbps.ToString("0"),
                    report.PeakAt.TotalSeconds.ToString("0"),
                    report.Duration.ToString(@"mm\:ss"),
                    limit.HasValue ? Localization.F("chart.limit", limit.Value.ToString("0")) : Localization.T("summary.noCap"),
                    report.PacketCount)
            };

            Grid.SetRow(header, 0);
            root.Children.Add(header);

            _canvas = new Canvas
            {
                Background = new SolidColorBrush(Color.FromRgb(0x1F, 0x1F, 0x1F)),
                ClipToBounds = true
            };

            _canvas.SizeChanged += (sender, e) => Draw();

            var border = new Border
            {
                BorderBrush = (Brush)Application.Current.FindResource("LineBrush"),
                BorderThickness = new Thickness(1),
                Child = _canvas
            };

            Grid.SetRow(border, 1);
            root.Children.Add(border);

            var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };

            footer.Children.Add(new TextBlock
            {
                Text = Localization.T("chart.hint"),
                Foreground = TextBrush,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11
            });

            if (report.SecondsAboveLimit > 0)
            {
                footer.Children.Add(new TextBlock
                {
                    Text = Localization.F("chart.over", report.SecondsAboveLimit),
                    Foreground = LimitBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 6, 0, 0)
                });
            }

            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            Grid.SetRow(root, 1);
            outer.Children.Add(root);

            Content = outer;

            StateChanged += (sender, e) => UpdateMaxGlyph();
        }

        private UIElement BuildTitleBar()
        {
            var bar = new Grid
            {
                Background = (Brush)Application.Current.FindResource("WindowBrush"),
                Height = 32
            };

            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };

            try
            {
                titleRow.Children.Add(new Image
                {
                    Source = LoadAppIcon(),
                    Width = 16,
                    Height = 16,
                    Stretch = Stretch.Uniform,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            catch
            {
                // 图标丢了不影响功能
            }

            titleRow.Children.Add(new TextBlock
            {
                Text = Title,
                Margin = new Thickness(9, 0, 0, 0),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            Grid.SetColumn(titleRow, 0);
            bar.Children.Add(titleRow);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            WindowChrome.SetIsHitTestVisibleInChrome(buttons, true);

            var maxButton = new Button
            {
                Style = (Style)Application.Current.FindResource("CaptionButton"),
                Content = _maxGlyph
            };

            maxButton.Click += (sender, e) =>
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

            var closeButton = new Button
            {
                Style = (Style)Application.Current.FindResource("CloseCaptionButton"),
                Content = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 0,0 L 9,9 M 9,0 L 0,9"),
                    Stroke = (Brush)Application.Current.FindResource("TextBrush"),
                    StrokeThickness = 1
                }
            };

            closeButton.Click += (sender, e) => Close();

            buttons.Children.Add(maxButton);
            buttons.Children.Add(closeButton);

            Grid.SetColumn(buttons, 1);
            bar.Children.Add(buttons);

            // 标题栏底边 1px 分隔线，和主体内容拉开层次
            var line = new Border
            {
                Height = 1,
                Background = (Brush)Application.Current.FindResource("LineBrush"),
                VerticalAlignment = VerticalAlignment.Bottom
            };

            Grid.SetColumnSpan(line, 2);
            bar.Children.Add(line);

            return bar;
        }

        /// <summary>和主窗 XAML 里 &lt;Image Source="/Assets/TranscodeStudio.ico"&gt; 走同一条解码路径，多尺寸 ICO 会自己挑一帧。</summary>
        private static ImageSource LoadAppIcon()
        {
            var converter = new ImageSourceConverter();
            return (ImageSource)converter.ConvertFromString("pack://application:,,,/Assets/TranscodeStudio.ico");
        }

        private void UpdateMaxGlyph()
        {
            // 还原态：两个错开的小方框
            _maxGlyph.Data = WindowState == WindowState.Maximized
                ? Geometry.Parse("M 2,0 L 9,0 L 9,7 M 0,2 L 7,2 L 7,9 M 2,2 L 2,7 L 7,7")
                : Geometry.Parse("M 0,0 L 9,0 L 9,9 L 0,9 Z");
        }

        private void Draw()
        {
            _canvas.Children.Clear();

            var series = _report.PerSecondKbps;

            if (series == null || series.Count == 0)
                return;

            var width = _canvas.ActualWidth;
            var height = _canvas.ActualHeight;

            if (width < 40 || height < 40)
                return;

            var left = 52d;
            var right = 16d;
            var top = 12d;
            var bottom = 26d;

            var plotWidth = width - left - right;
            var plotHeight = height - top - bottom;

            if (plotWidth <= 10 || plotHeight <= 10)
                return;

            // 纵轴上限：峰值和上限里取大的，再留 10% 余量，别让线贴顶
            var max = _report.PeakKbps;

            if (_limit.HasValue && _limit.Value > max)
                max = _limit.Value;

            if (max <= 0)
                max = 1;

            max *= 1.1;

            // 横轴：秒数
            var count = series.Count;
            var span = Math.Max(count - 1, 1);

            // 横向网格 + 纵轴刻度
            const int Steps = 4;

            for (var i = 0; i <= Steps; i++)
            {
                var value = max * i / Steps;
                var y = top + plotHeight - plotHeight * i / Steps;

                var line = new Line
                {
                    X1 = left,
                    X2 = left + plotWidth,
                    Y1 = y,
                    Y2 = y,
                    Stroke = GridBrush,
                    StrokeThickness = 1,
                    SnapsToDevicePixels = true
                };

                _canvas.Children.Add(line);

                var label = new TextBlock
                {
                    Text = value.ToString("0"),
                    FontSize = 10,
                    Foreground = TextBrush,
                    TextAlignment = TextAlignment.Right,
                    Width = 44
                };

                Canvas.SetLeft(label, left - 50);
                Canvas.SetTop(label, y - 8);
                _canvas.Children.Add(label);
            }

            // 纵向时间刻度（最多 8 个）
            var tickStep = Math.Max(1, (int)Math.Ceiling(count / 8d));
            for (var sec = 0; sec < count; sec += tickStep)
            {
                var x = left + plotWidth * sec / span;

                _canvas.Children.Add(new Line
                {
                    X1 = x,
                    X2 = x,
                    Y1 = top,
                    Y2 = top + plotHeight,
                    Stroke = GridBrush,
                    StrokeThickness = 1
                });

                var label = new TextBlock
                {
                    Text = TimeSpan.FromSeconds(sec).ToString(@"m\:ss"),
                    FontSize = 10,
                    Foreground = TextBrush
                };

                Canvas.SetLeft(label, x - 10);
                Canvas.SetTop(label, top + plotHeight + 6);
                _canvas.Children.Add(label);
            }

            // 码率折线
            var polyline = new Polyline { Stroke = LineBrush, StrokeThickness = 1.4 };

            for (var i = 0; i < count; i++)
            {
                var x = left + plotWidth * i / span;
                var y = top + plotHeight - Math.Min(series[i], max) / max * plotHeight;
                polyline.Points.Add(new Point(x, y));
            }

            // 填一层淡淡的底色，比纯线条好看
            var fill = new Polygon
            {
                Fill = new SolidColorBrush(Color.FromArgb(0x30, 0x4C, 0xC2, 0xFF))
            };

            fill.Points.Add(new Point(left, top + plotHeight));

            foreach (var p in polyline.Points)
                fill.Points.Add(p);

            fill.Points.Add(new Point(left + plotWidth, top + plotHeight));

            _canvas.Children.Add(fill);
            _canvas.Children.Add(polyline);

            // 上限红虚线
            if (_limit.HasValue && _limit.Value > 0)
            {
                var y = top + plotHeight - Math.Min(_limit.Value, max) / max * plotHeight;

                _canvas.Children.Add(new Line
                {
                    X1 = left,
                    X2 = left + plotWidth,
                    Y1 = y,
                    Y2 = y,
                    Stroke = LimitBrush,
                    StrokeThickness = 1.2,
                    StrokeDashArray = new DoubleCollection { 5, 4 }
                });

                var label = new TextBlock
                {
                    Text = Localization.F("chart.limit", _limit.Value.ToString("0")),
                    FontSize = 10,
                    Foreground = LimitBrush
                };

                Canvas.SetLeft(label, left + 6);
                Canvas.SetTop(label, y - 15);
                _canvas.Children.Add(label);
            }

            // 峰值红点
            var peakX = left + plotWidth * _report.PeakAt.TotalSeconds / span;
            var peakY = top + plotHeight - Math.Min(_report.PeakKbps, max) / max * plotHeight;

            var dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = LimitBrush
            };

            Canvas.SetLeft(dot, peakX - 3);
            Canvas.SetTop(dot, peakY - 3);
            _canvas.Children.Add(dot);

            var peakLabel = new TextBlock
            {
                Text = _report.PeakKbps.ToString("0"),
                FontSize = 10,
                Foreground = LimitBrush
            };

            Canvas.SetLeft(peakLabel, Math.Min(peakX + 7, left + plotWidth - 30));
            Canvas.SetTop(peakLabel, Math.Max(peakY - 16, top));
            _canvas.Children.Add(peakLabel);
        }
    }
}
