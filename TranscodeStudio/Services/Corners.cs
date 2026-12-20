using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace TranscodeStudio.Services;

/// <summary>
/// 把视觉树里所有圆角压成 0。WinUI 有些控件模板（比如 ComboBox 的 7/4、ProgressBar 的 1.5、
/// ScrollBar 的 3）是写死的数字，改资源字典压不住，只能在加载后直接改实例。
/// </summary>
public static class Corners
{
    private static readonly CornerRadius Zero = new(0);

    public static void Square(UIElement root)
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            var node = queue.Dequeue();

            switch (node)
            {
                case Border border:
                    border.CornerRadius = Zero;
                    break;
                case Control control:
                    control.CornerRadius = Zero;
                    break;
                case Grid grid:
                    grid.CornerRadius = Zero;
                    break;
            }

            var count = VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count; i++)
                queue.Enqueue(VisualTreeHelper.GetChild(node, i));
        }
    }

    /// <summary>加载后扫一遍，并给每个 ComboBox 挂上下拉展开时再扫一次（下拉项在弹出层里）。</summary>
    public static void SquareTreeAndWatchPopups(FrameworkElement root)
    {
        void Sweep()
        {
            Square(root);

            var queue = new Queue<DependencyObject>();
            queue.Enqueue(root);

            while (queue.Count > 0)
            {
                var node = queue.Dequeue();

                if (node is ComboBox combo)
                {
                    combo.DropDownOpened -= Combo_DropDownOpened;
                    combo.DropDownOpened += Combo_DropDownOpened;
                }

                var count = VisualTreeHelper.GetChildrenCount(node);
                for (var i = 0; i < count; i++)
                    queue.Enqueue(VisualTreeHelper.GetChild(node, i));
            }
        }

        if (root.IsLoaded)
            Sweep();
        else
            root.Loaded += (_, _) => Sweep();
    }

    private static void Combo_DropDownOpened(object? sender, object e)
    {
        if (sender is UIElement element)
            Square(element);
    }
}
