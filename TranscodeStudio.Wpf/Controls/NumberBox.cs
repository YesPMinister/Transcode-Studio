using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace TranscodeStudio.Controls
{
    /// <summary>
    /// 数值输入框：只吃数字，越界自动夹回来，滚轮可以加减。
    /// 没有 WinUI NumberBox 的上下小钮，但方角、精确到像素，符合这个项目的审美。
    /// </summary>
    public class NumberBox : TextBox
    {
        private bool _syncing;

        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
            "Value", typeof(double), typeof(NumberBox),
            new FrameworkPropertyMetadata(0d,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnValueChanged, CoerceValue));

        public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
            "Minimum", typeof(double), typeof(NumberBox),
            new PropertyMetadata(double.MinValue, OnLimitChanged));

        public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
            "Maximum", typeof(double), typeof(NumberBox),
            new PropertyMetadata(double.MaxValue, OnLimitChanged));

        public static readonly DependencyProperty SmallChangeProperty = DependencyProperty.Register(
            "SmallChange", typeof(double), typeof(NumberBox),
            new PropertyMetadata(1d));

        /// <summary>小数位；0 表示只认整数（宽度、帧率这类都当整数用）。</summary>
        public static readonly DependencyProperty DecimalsProperty = DependencyProperty.Register(
            "Decimals", typeof(int), typeof(NumberBox),
            new PropertyMetadata(0));

        public NumberBox()
        {
            VerticalContentAlignment = VerticalAlignment.Center;
            TextAlignment = TextAlignment.Left;
            SyncText(Value);
        }

        public double Value
        {
            get { return (double)GetValue(ValueProperty); }
            set { SetValue(ValueProperty, value); }
        }

        public double Minimum
        {
            get { return (double)GetValue(MinimumProperty); }
            set { SetValue(MinimumProperty, value); }
        }

        public double Maximum
        {
            get { return (double)GetValue(MaximumProperty); }
            set { SetValue(MaximumProperty, value); }
        }

        public double SmallChange
        {
            get { return (double)GetValue(SmallChangeProperty); }
            set { SetValue(SmallChangeProperty, value); }
        }

        public int Decimals
        {
            get { return (int)GetValue(DecimalsProperty); }
            set { SetValue(DecimalsProperty, value); }
        }

        private static object CoerceValue(DependencyObject d, object baseValue)
        {
            var box = (NumberBox)d;
            var value = (double)baseValue;

            if (double.IsNaN(value))
                return box.Minimum;

            if (value < box.Minimum)
                return box.Minimum;

            if (value > box.Maximum)
                return box.Maximum;

            return value;
        }

        private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var box = (NumberBox)d;

            if (box._syncing)
                return;

            box.SyncText((double)e.NewValue);
        }

        private static void OnLimitChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var box = (NumberBox)d;
            box.CoerceValue(ValueProperty);
            box.SyncText(box.Value);
        }

        private void SyncText(double value)
        {
            _syncing = true;

            try
            {
                var text = Format(value);

                if (Text != text)
                    Text = text;
            }
            finally
            {
                _syncing = false;
            }
        }

        private string Format(double value)
        {
            if (Decimals <= 0)
                return Math.Round(value).ToString(CultureInfo.InvariantCulture);

            return value.ToString("0." + new string('#', Decimals), CultureInfo.InvariantCulture);
        }

        protected override void OnPreviewTextInput(TextCompositionEventArgs e)
        {
            foreach (var ch in e.Text)
            {
                if (char.IsDigit(ch) || ch == '.' || ch == '-' || ch == ',')
                    continue;

                e.Handled = true;
                return;
            }

            base.OnPreviewTextInput(e);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                Commit();
                SelectAll();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Up)
            {
                Nudge(SmallChange);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Down)
            {
                Nudge(-SmallChange);
                e.Handled = true;
                return;
            }

            base.OnPreviewKeyDown(e);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (IsKeyboardFocused)
            {
                Nudge(e.Delta > 0 ? SmallChange : -SmallChange);
                e.Handled = true;
                return;
            }

            base.OnMouseWheel(e);
        }

        protected override void OnLostFocus(RoutedEventArgs e)
        {
            Commit();
            base.OnLostFocus(e);
        }

        private void Nudge(double delta)
        {
            var next = Value + delta;
            Value = next;
            SyncText(Value);
            CaretIndex = Text.Length;
        }

        private void Commit()
        {
            double parsed;

            var text = (Text ?? string.Empty).Replace(',', '.').Trim();

            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                Value = parsed; // Coerce 会把它夹进范围
            else
                SyncText(Value);
        }
    }
}
