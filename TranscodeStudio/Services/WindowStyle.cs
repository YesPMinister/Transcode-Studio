using System;
using System.Runtime.InteropServices;

namespace TranscodeStudio.Services;

/// <summary>窗口外观微调：Win11 默认给窗口加圆角，这里直接关掉。</summary>
public static class WindowStyle
{
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpDoNotRound = 1;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void MakeSquareCorners(Microsoft.UI.Xaml.Window window)
    {
        try
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
            var preference = DwmwcpDoNotRound;
            DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref preference, sizeof(int));
        }
        catch
        {
            // 老系统上属性不存在，忽略
        }
    }
}
