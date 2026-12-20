using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TranscodeStudio.Services;
using Localization = TranscodeStudio.Services.Localization;

namespace TranscodeStudio
{
    /// <summary>
    /// 两个小对话框：输入预设名、删除确认。
    /// WPF 的 MessageBox 是系统浅色样式，和整套深色方角界面格格不入，干脆自己搭。
    /// </summary>
    public static class Dialogs
    {
        public static string Prompt(Window owner, string title, string placeholder)
        {
            var window = CreateShell(owner, title, 420);

            var panel = new StackPanel();
            var box = new Controls.HintTextBox
            {
                Placeholder = placeholder,
                Margin = new Thickness(0, 0, 0, 14)
            };

            panel.Children.Add(box);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var ok = new Button
            {
                Content = Localization.T("btn.save"),
                MinWidth = 84,
                Style = (Style)Application.Current.FindResource("AccentButton"),
                IsDefault = true
            };

            var cancel = new Button
            {
                Content = Localization.T("btn.cancel"),
                MinWidth = 84,
                Margin = new Thickness(8, 0, 0, 0),
                IsCancel = true
            };

            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            panel.Children.Add(buttons);

            window.Content = new Border { Padding = new Thickness(18), Child = panel };

            string result = null;

            ok.Click += (sender, e) =>
            {
                result = box.Text;
                window.DialogResult = true;
            };

            box.Loaded += (sender, e) => box.Focus();
            box.KeyDown += (sender, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter)
                {
                    result = box.Text;
                    window.DialogResult = true;
                }
            };

            window.ShowDialog();
            return result;
        }

        public static bool Confirm(Window owner, string title, string message, string okText, bool danger)
        {
            var window = CreateShell(owner, title, 420);

            var panel = new StackPanel();
            panel.Children.Add(new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 16),
                Foreground = (Brush)Application.Current.FindResource("TextSecondBrush")
            });

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var ok = new Button
            {
                Content = okText,
                MinWidth = 84,
                IsDefault = danger == false
            };

            var cancel = new Button
            {
                Content = Localization.T("btn.cancel"),
                MinWidth = 84,
                Margin = new Thickness(8, 0, 0, 0),
                IsCancel = true,
                IsDefault = danger
            };

            if (danger)
            {
                ok.Background = (Brush)Application.Current.FindResource("ErrorBrush");
                ok.Foreground = Brushes.White;
                ok.BorderBrush = ok.Background;
            }

            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            panel.Children.Add(buttons);

            window.Content = new Border { Padding = new Thickness(18), Child = panel };

            ok.Click += (sender, e) => window.DialogResult = true;

            return window.ShowDialog() == true;
        }

        private static Window CreateShell(Window owner, string title, double width)
        {
            var window = new Window
            {
                Title = title,
                Width = width,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = (Brush)Application.Current.FindResource("CardBrush"),
                Foreground = (Brush)Application.Current.FindResource("TextBrush"),
                FontFamily = (FontFamily)Application.Current.FindResource("UiFont"),
                FontSize = 12,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.ToolWindow
            };

            if (owner != null)
                window.Owner = owner;

            return window;
        }
    }
}
