using System;
using System.IO;
using System.Threading;
using Microsoft.UI.Xaml;
using TranscodeStudio.Services;
using TranscodeStudio.Views;

namespace TranscodeStudio;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // 先装文案，后面所有界面和提示都从这里取
        Localization.Initialize();

        // 快捷用法：TranscodeStudio.exe --chart "D:\video\out.mp4" 直接看码率曲线
        var cmd = Environment.GetCommandLineArgs();
        var index = Array.IndexOf(cmd, "--chart");

        if (index >= 0 && index + 1 < cmd.Length)
        {
            OpenChart(cmd[index + 1]);
            return;
        }

        _window = new MainWindow();
        _window.Activate();
    }

    private async void OpenChart(string filePath)
    {
        if (!File.Exists(filePath))
        {
            Exit();
            return;
        }

        var (_, ffprobePath) = FfmpegRunner.Locate();
        var report = await BitrateAnalyzer.AnalyzeAsync(ffprobePath, filePath, null, CancellationToken.None);

        if (report is null)
        {
            Exit();
            return;
        }

        _window = new BitrateChartWindow(filePath, report, null);
        _window.Activate();
    }
}
