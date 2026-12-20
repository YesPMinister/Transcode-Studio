using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TranscodeStudio.Controls
{
    /// <summary>
    /// 带占位提示的文本框。WPF 的 TextBox 没有 PlaceholderText，
    /// 这里在 OnRender 里直接用 FormattedText 画一行灰字，一个像素都不多占。
    /// 模板里的 Border 必须透明背景，否则会把水印盖住（见 App.xaml）。
    /// </summary>
    public class HintTextBox : TextBox
    {
        private static readonly Brush HintBrush = new SolidColorBrush(Color.FromRgb(0x7A, 0x7A, 0x7A));

        public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(
            "Placeholder", typeof(string), typeof(HintTextBox),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

        public HintTextBox()
        {
            HintBrush.Freeze();
            VerticalContentAlignment = VerticalAlignment.Center;
        }

        public string Placeholder
        {
            get { return (string)GetValue(PlaceholderProperty); }
            set { SetValue(PlaceholderProperty, value); }
        }

        protected override void OnRender(DrawingContext dc)
        {
            // 自己铺底色，模板那层只留边框
            var background = Background;

            if (background != null)
                dc.DrawRectangle(background, null, new Rect(0, 0, ActualWidth, ActualHeight));

            base.OnRender(dc);

            if (!string.IsNullOrEmpty(Text) || string.IsNullOrEmpty(Placeholder))
                return;

            var dpi = VisualTreeHelper.GetDpi(this);

            var formatted = new FormattedText(
                Placeholder,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily, FontStyle, FontWeight, FontStretch),
                FontSize,
                HintBrush,
                dpi.PixelsPerDip);

            var top = (ActualHeight - formatted.Height) / 2;

            if (top < 0)
                top = 0;

            dc.DrawText(formatted, new Point(Padding.Left + 1, top));
        }

        protected override void OnTextChanged(TextChangedEventArgs e)
        {
            base.OnTextChanged(e);
            InvalidateVisual();
        }
    }
}
