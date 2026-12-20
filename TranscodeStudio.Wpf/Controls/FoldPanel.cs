using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TranscodeStudio.Controls
{
    /// <summary>
    /// 方角折叠面板：标题行点一下，内容区高度平滑收放，不瞬移。
    /// 逻辑与 WinUI 版的 SmoothExpander 一致：展开时先量出内容高度再动画过去，
    /// 动画结束把 Height 还原成 Auto，窗口缩放时内容不会被切成固定高度。
    /// </summary>
    public class FoldPanel : HeaderedContentControl
    {
        private Border _body;

        static FoldPanel()
        {
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(FoldPanel), new FrameworkPropertyMetadata(typeof(FoldPanel)));
        }

        public FoldPanel()
        {
            // 默认不展开，和 WinUI 版一样由 XAML 显式指定
        }

        public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
            "IsExpanded", typeof(bool), typeof(FoldPanel),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnIsExpandedChanged));

        public static readonly DependencyProperty TransitionMillisecondsProperty = DependencyProperty.Register(
            "TransitionMilliseconds", typeof(int), typeof(FoldPanel), new PropertyMetadata(180));

        public bool IsExpanded
        {
            get { return (bool)GetValue(IsExpandedProperty); }
            set { SetValue(IsExpandedProperty, value); }
        }

        /// <summary>展开状态变了。内容里的控件这时才进视觉树，文案要补一遍。</summary>
        public event EventHandler<bool> IsExpandedChanged;

        public int TransitionMilliseconds
        {
            get { return (int)GetValue(TransitionMillisecondsProperty); }
            set { SetValue(TransitionMillisecondsProperty, value); }
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            if (_body != null)
                _body.SizeChanged -= OnBodySizeChanged;

            _body = GetTemplateChild("PART_Body") as Border;

            if (_body != null)
            {
                _body.Height = IsExpanded ? double.NaN : 0;
                _body.SizeChanged += OnBodySizeChanged;
            }
        }

        private static void OnIsExpandedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var panel = (FoldPanel)d;
            panel.Animate((bool)e.NewValue);

            var handler = panel.IsExpandedChanged;

            if (handler != null)
                handler(panel, (bool)e.NewValue);
        }

        private void OnBodySizeChanged(object sender, SizeChangedEventArgs e)
        {
            // 展开状态下内容高度变了（换语言、换字体、拖窗口把文字挤成两行）：
            // 保持 Auto，别让上一次动画的固定高度把内容夹住
            if (IsExpanded && _body != null && !double.IsNaN(_body.Height))
                _body.Height = double.NaN;
        }

        private void Animate(bool expand)
        {
            if (_body == null)
                return;

            var presenter = VisualTreeHelper.GetChildrenCount(_body) > 0
                ? VisualTreeHelper.GetChild(_body, 0) as FrameworkElement
                : null;

            if (presenter == null)
            {
                _body.Height = expand ? double.NaN : 0;
                return;
            }

            _body.BeginAnimation(HeightProperty, null);

            if (!IsVisible)
            {
                // 面板本身还没显示，动画没人看，直接给结果
                _body.Height = expand ? double.NaN : 0;
                return;
            }

            double from;
            double to;

            if (expand)
            {
                from = 0;
                to = MeasureContentHeight(presenter);

                if (double.IsNaN(to) || to < 0)
                    to = from;
            }
            else
            {
                from = double.IsNaN(_body.Height) ? _body.ActualHeight : _body.Height;
                to = 0;
            }

            if (Math.Abs(to - from) < 0.5 || TransitionMilliseconds <= 0)
            {
                _body.BeginAnimation(HeightProperty, null);
                _body.Height = expand ? double.NaN : 0;
                return;
            }

            var animation = new DoubleAnimation
            {
                From = from,
                To = to,
                Duration = TimeSpan.FromMilliseconds(TransitionMilliseconds),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };

            var target = _body;

            animation.Completed += (sender, e) =>
            {
                target.BeginAnimation(HeightProperty, null);
                target.Height = expand ? double.NaN : 0;
            };

            _body.BeginAnimation(HeightProperty, animation);
        }

        private double MeasureContentHeight(FrameworkElement presenter)
        {
            var width = _body.ActualWidth;

            if (width <= 0 && ActualWidth > 0)
                width = ActualWidth;

            if (width <= 0)
                width = 400;

            presenter.Measure(new Size(width, double.PositiveInfinity));
            return presenter.DesiredSize.Height;
        }
    }
}
