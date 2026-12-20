using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;

namespace TranscodeStudio.Controls;

/// <summary>
/// 带高度动画的折叠面板。换掉 WinUI 自带 Expander —— 后者展开时布局高度瞬间跳到位，
/// 下面的内容会“瞬移”，这里改成对高度做补间，兄弟元素跟着一起动。
/// </summary>
public sealed partial class SmoothExpander : UserControl
{
    private const int DurationMs = 190;

    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
        nameof(Header), typeof(string), typeof(SmoothExpander),
        new PropertyMetadata(string.Empty, (d, e) =>
        {
            var control = (SmoothExpander)d;
            var text = (string)(e.NewValue ?? string.Empty);
            control.HeaderText.Text = text;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(control.HeaderButton, text);
        }));

    public static readonly DependencyProperty ChildProperty = DependencyProperty.Register(
        nameof(Child), typeof(object), typeof(SmoothExpander),
        new PropertyMetadata(null, (d, e) => ((SmoothExpander)d).ContentHost.Content = e.NewValue));

    public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
        nameof(IsExpanded), typeof(bool), typeof(SmoothExpander),
        new PropertyMetadata(false, (d, e) => ((SmoothExpander)d).OnIsExpandedChanged((bool)e.NewValue)));

    private bool _ready;
    private Storyboard? _heightStoryboard;
    private Storyboard? _chevronStoryboard;

    public SmoothExpander()
    {
        InitializeComponent();
        ContentClip.SizeChanged += (_, e) =>
            ContentClip.Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        Loaded += (_, _) => { _ready = true; SetExpanded(IsExpanded, animate: false); };
    }

    public string Header
    {
        get => (string)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public object? Child
    {
        get => GetValue(ChildProperty);
        set => SetValue(ChildProperty, value);
    }

    public bool IsExpanded
    {
        get => (bool)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    /// <summary>展开时触发。折叠状态下内容不在视觉树上，宿主可以借此补做一次初始化。</summary>
    public event EventHandler? Expanded;

    private void HeaderButton_Click(object sender, RoutedEventArgs e) => IsExpanded = !IsExpanded;

    private void OnIsExpandedChanged(bool expand)
    {
        _chevronStoryboard?.Stop();
        AnimateChevron(expand, _ready);
        SetExpanded(expand, _ready);
    }

    private void SetExpanded(bool expand, bool animate)
    {
        _heightStoryboard?.Stop();
        _heightStoryboard = null;

        if (expand)
        {
            ContentClip.Visibility = Visibility.Visible;

            // 先按自然高度量一次，拿到目标高度
            ContentClip.Height = double.NaN;
            ContentClip.UpdateLayout();
            var target = ContentClip.ActualHeight;

            // 展开前内容不在视觉树上，量过一轮后通知宿主补初始化（比如本地化文字）
            Expanded?.Invoke(this, EventArgs.Empty);

            if (!animate || target <= 0)
            {
                ContentClip.Height = double.NaN;
                return;
            }

            ContentClip.Height = 0;
            ContentClip.UpdateLayout();
            AnimateHeight(0, target, expand: true);
        }
        else
        {
            var start = ContentClip.ActualHeight;

            if (!animate || start <= 0)
            {
                ContentClip.Height = 0;
                ContentClip.Visibility = Visibility.Collapsed;
                return;
            }

            ContentClip.Height = start;
            AnimateHeight(start, 0, expand: false);
        }
    }

    private void AnimateHeight(double from, double to, bool expand)
    {
        var animation = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(DurationMs)),
            EnableDependentAnimation = true,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        Storyboard.SetTarget(animation, ContentClip);
        Storyboard.SetTargetProperty(animation, "Height");

        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        storyboard.Completed += (_, _) =>
        {
            if (expand)
            {
                // 回到 Auto，之后内容变高变矮都能自适应
                ContentClip.Height = double.NaN;
            }
            else
            {
                ContentClip.Height = 0;
                ContentClip.Visibility = Visibility.Collapsed;
            }

            _heightStoryboard = null;
        };

        _heightStoryboard = storyboard;
        storyboard.Begin();
    }

    private void AnimateChevron(bool expand, bool animate)
    {
        var to = expand ? 90.0 : 0.0;

        if (!animate)
        {
            ChevronRotate.Angle = to;
            return;
        }

        var animation = new DoubleAnimation
        {
            From = ChevronRotate.Angle,
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(DurationMs)),
            EnableDependentAnimation = true,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        Storyboard.SetTarget(animation, ChevronRotate);
        Storyboard.SetTargetProperty(animation, "Angle");

        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        _chevronStoryboard = storyboard;
        storyboard.Begin();
    }
}
