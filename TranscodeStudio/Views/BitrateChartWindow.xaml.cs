using System;
using System.IO;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TranscodeStudio.Services;
using Windows.Foundation;
using Windows.UI;

namespace TranscodeStudio.Views;

public sealed partial class BitrateChartWindow : Window
{
    private static readonly Color LineColor = Color.FromArgb(255, 0, 120, 215);
    private static readonly Color GridColor = Color.FromArgb(45, 128, 128, 128);
    private static readonly Color LimitColor = Color.FromArgb(255, 232, 17, 35);
    private static readonly Color AxisColor = Color.FromArgb(200, 128, 128, 128);

    private readonly BitrateReport _report;
    private readonly double? _limit;

    public BitrateChartWindow(string filePath, BitrateReport report, double? limit)
    {
        InitializeComponent();

        TranscodeStudio.Services.WindowStyle.MakeSquareCorners(this);
        SystemBackdrop = new Microsoft.UI.Xaml.Media.DesktopAcrylicBackdrop();
        TranscodeStudio.Services.Corners.SquareTreeAndWatchPopups(ChartRoot);

        _report = report;
        _limit = limit;

        var fileName = System.IO.Path.GetFileName(filePath);

        Title = Localization.F("chart.title", fileName);
        TitleText.Text = fileName;

        var limitText = limit is { } l ? $"{l:0} kbps" : Localization.T("log.noCap");

        StatsText.Text = Localization.F(
            "chart.summary",
            report.AverageKbps.ToString("0"),
            report.PeakKbps.ToString("0"),
            report.PeakAt.ToString(@"hh\:mm\:ss"),
            report.Duration.ToString(@"hh\:mm\:ss"),
            limitText,
            report.PacketCount);

        HintText.Text = Localization.T("chart.hint");

        Activated += (_, _) => Draw();
    }

    private void Chart_SizeChanged(object sender, SizeChangedEventArgs e) => Draw();

    private void Draw()
    {
        ChartCanvas.Children.Clear();

        var width = ChartCanvas.ActualWidth;
        var height = ChartCanvas.ActualHeight;

        if (width < 120 || height < 100)
            return;

        var data = _report.PerSecondKbps;

        if (data.Count == 0)
        {
            ChartCanvas.Children.Add(new TextBlock
            {
                Text = Localization.T("chart.empty"),
                FontSize = 12,
                Foreground = new SolidColorBrush(AxisColor),
                Margin = new Thickness(16)
            });
            return;
        }

        const double left = 58;
        const double right = 18;
        const double top = 14;
        const double bottom = 28;

        var plotWidth = width - left - right;
        var plotHeight = height - top - bottom;

        if (plotWidth <= 10 || plotHeight <= 10)
            return;

        var maxValue = Math.Max(_report.PeakKbps, _limit ?? 0) * 1.15;
        maxValue = Math.Max(maxValue, 100);

        double X(int index) => data.Count <= 1
            ? left
            : left + plotWidth * index / (data.Count - 1);

        double Y(double value) => top + plotHeight * (1 - value / maxValue);

        var gridBrush = new SolidColorBrush(GridColor);
        var axisBrush = new SolidColorBrush(AxisColor);

        // 横向网格与纵轴刻度
        for (var i = 0; i <= 4; i++)
        {
            var value = maxValue * i / 4;
            var y = Y(value);

            ChartCanvas.Children.Add(new Line
            {
                X1 = left,
                Y1 = y,
                X2 = left + plotWidth,
                Y2 = y,
                Stroke = gridBrush,
                StrokeThickness = 1
            });

            var label = new TextBlock
            {
                Text = value.ToString("0"),
                FontSize = 10,
                Foreground = axisBrush
            };

            Canvas.SetLeft(label, 4);
            Canvas.SetTop(label, y - 8);
            ChartCanvas.Children.Add(label);
        }

        // 横轴刻度
        var step = Math.Max(1, data.Count / 8);
        for (var i = 0; i < data.Count; i += step)
        {
            var label = new TextBlock
            {
                Text = i.ToString(),
                FontSize = 10,
                Foreground = axisBrush
            };

            Canvas.SetLeft(label, X(i) - 6);
            Canvas.SetTop(label, top + plotHeight + 5);
            ChartCanvas.Children.Add(label);
        }

        // 码率曲线
        var polyline = new Polyline
        {
            Stroke = new SolidColorBrush(LineColor),
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round
        };

        for (var i = 0; i < data.Count; i++)
            polyline.Points.Add(new Point(X(i), Y(data[i])));

        ChartCanvas.Children.Add(polyline);

        // 上限线
        if (_limit is { } limit && limit > 0 && limit < maxValue)
        {
            var y = Y(limit);

            ChartCanvas.Children.Add(new Line
            {
                X1 = left,
                Y1 = y,
                X2 = left + plotWidth,
                Y2 = y,
                Stroke = new SolidColorBrush(LimitColor),
                StrokeThickness = 1.2,
                StrokeDashArray = new DoubleCollection { 4, 3 }
            });

            var limitLabel = new TextBlock
            {
                Text = Localization.F("chart.limit", limit.ToString("0")),
                FontSize = 10,
                Foreground = new SolidColorBrush(LimitColor)
            };

            Canvas.SetLeft(limitLabel, left + plotWidth - 78);
            Canvas.SetTop(limitLabel, y - 16);
            ChartCanvas.Children.Add(limitLabel);
        }

        // 峰值标记
        var peakIndex = (int)Math.Round(_report.PeakAt.TotalSeconds);

        if (peakIndex >= 0 && peakIndex < data.Count)
        {
            var dot = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = new SolidColorBrush(LimitColor)
            };

            Canvas.SetLeft(dot, X(peakIndex) - 3.5);
            Canvas.SetTop(dot, Y(data[peakIndex]) - 3.5);
            ChartCanvas.Children.Add(dot);

            var peakLabel = new TextBlock
            {
                Text = $"{data[peakIndex]:0} kbps",
                FontSize = 10,
                Foreground = new SolidColorBrush(LimitColor)
            };

            var labelX = Math.Min(X(peakIndex) + 6, left + plotWidth - 60);
            var labelY = Math.Max(Y(data[peakIndex]) - 18, top);

            Canvas.SetLeft(peakLabel, labelX);
            Canvas.SetTop(peakLabel, labelY);
            ChartCanvas.Children.Add(peakLabel);
        }
    }
}
