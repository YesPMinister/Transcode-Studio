using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TranscodeStudio.Controls;
using TranscodeStudio.Models;
using TranscodeStudio.Services;
using TranscodeStudio.Views;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace TranscodeStudio;

public sealed partial class MainWindow : Window
{
    private readonly DispatcherQueue _dispatcher;
    private readonly FfmpegRunner _runner;
    private readonly ObservableCollection<TranscodeTask> _tasks = new();

    private BitrateChartWindow? _chartWindow;

    // 最近一次转码成功的成品，供“查看码率曲线”在输出框已被清空时兜底
    private string _lastOutputPath = string.Empty;
    private double? _lastOutputLimit;

    private CancellationTokenSource? _cts;
    private bool _busy;
    private bool _loadingPreset;
    private DateTime _lastProgressPush = DateTime.MinValue;
    private string _autoOutput = string.Empty;
    private const int MaxLogChars = 400_000;

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".ts", ".m2ts", ".flv", ".webm", ".mpg", ".mpeg", ".m4v", ".rmvb"
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".m4a", ".aac", ".mp3", ".wav", ".flac", ".ac3", ".ogg", ".opus", ".dts", ".wma"
    };

    private const string CustomPresetKey = "preset.custom";

    private readonly List<SavedPreset> _customPresets = new();

    private enum PresetKind
    {
        BuiltIn,
        Custom,
        CustomSlot
    }

    /// <summary>预设下拉里的一项。内置预设存 key（显示文字按当前语言翻译），自定义预设直接用用户起的名字。</summary>
    private sealed class PresetItem
    {
        public PresetItem(PresetKind kind, string key)
        {
            Kind = kind;
            Key = key;
        }

        public PresetKind Kind { get; }

        public string Key { get; }

        public override string ToString() => Kind == PresetKind.Custom ? Key : Localization.T(Key);
    }

    private static readonly string[] Presets =
    {
        "preset.n81.anim",
        "preset.n81.real",
        "preset.n81.xvid.anim",
        "preset.n81.xvid.real",
        "preset.generic.h264",
        "preset.small720p"
    };

    public MainWindow()
    {
        InitializeComponent();
        _dispatcher = DispatcherQueue.GetForCurrentThread();

        var (ffmpeg, ffprobe) = FfmpegRunner.Locate();
        _runner = new FfmpegRunner(ffmpeg, ffprobe);

        QueueList.ItemsSource = _tasks;

        FillCombos();

        _customPresets.AddRange(PresetStore.Load());
        RefreshPresetCombo(Presets[0]);

        EnvText.Text = File.Exists(ffmpeg) ? ffmpeg : Localization.T("msg.ffmpegMissing");

        ApplyPreset(Presets[0]);
        LogBox.Text = Localization.T("log.hello") + "\r\n";

        HookWindowSizing();
        Services.WindowStyle.MakeSquareCorners(this);

        // Fluent 2 的外观：亚克力背板 + 内容延伸进标题栏
        SystemBackdrop = new Microsoft.UI.Xaml.Media.DesktopAcrylicBackdrop();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        Services.Corners.SquareTreeAndWatchPopups(RootGrid);
        RootGrid.Loaded += (_, _) => Services.Localization.ApplyTo(RootGrid);

        // 任务栏 / 标题栏图标。exe 里那份是编译进去的，这里再显式设一遍，
        // 保证解包目录被挪动、exe 图标被系统缓存坑了的时候窗口图标也正常
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "TranscodeStudio.ico");

            if (File.Exists(iconPath))
                AppWindow.SetIcon(iconPath);
        }
        catch
        {
            // 图标只是个装饰，读不出来也不能影响启动
        }

        // 折叠面板的内容在展开前不在视觉树上，展开时补一次文案/提示填充
        foreach (var group in new[] { InputGroup, VideoGroup, PictureGroup, AviSynthGroup, AudioGroup, AdvancedGroup })
        {
            group.Expanded += (sender, _) =>
            {
                var panel = (SmoothExpander)sender!;
                var filled = Services.Localization.ApplyTo(panel);
                DiagLog($"expand {panel.Name}: fill={filled}");
            };
        }

        InitLayoutDiag();
    }

    // ---------- 临时布局诊断（TS_DIAG=1 时写 layout.log） ----------

    private string _lastDiag = "";


    private void LogCorners()
    {
        try
        {
            var found = new HashSet<string>();
            var queue = new Queue<DependencyObject>();
            queue.Enqueue(RootGrid);

            while (queue.Count > 0)
            {
                var node = queue.Dequeue();

                if (node is Border b && (b.CornerRadius.TopLeft > 0 || b.CornerRadius.TopRight > 0 || b.CornerRadius.BottomLeft > 0 || b.CornerRadius.BottomRight > 0))
                {
                    var owner = node;
                    while (owner is not null && owner is not Control)
                        owner = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(owner);
                    var ownerName = (owner as FrameworkElement)?.Name ?? "";
                    found.Add($"Border({b.CornerRadius.TopLeft}) in {owner?.GetType().Name}#{ownerName}");
                }
                else if (node is Control c && (c.CornerRadius.TopLeft > 0 || c.CornerRadius.TopRight > 0))
                    found.Add($"{c.GetType().Name}({c.CornerRadius.TopLeft})");

                var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
                for (var i = 0; i < count; i++)
                    queue.Enqueue(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
            }

            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "layout.log"),
                $"corners: {(found.Count == 0 ? "全部为 0" : string.Join(", ", found))}\r\n");
        }
        catch
        {
            // 诊断用
        }
    }

    private static void DiagLog(string line)
    {
        if (Environment.GetEnvironmentVariable("TS_DIAG") != "1")
            return;

        try
        {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "layout.log"), line + "\r\n");
        }
        catch
        {
            // 诊断用
        }
    }

    private void LogTexts()
    {
        try
        {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "layout.log"),
                $"i18n: {Services.Localization.Summary}\r\n");
        }
        catch
        {
            // 诊断用
        }
    }

    private void InitLayoutDiag()
    {
        if (Environment.GetEnvironmentVariable("TS_DIAG") != "1")
            return;

        RootGrid.Loaded += (_, _) => LogCorners();
        RootGrid.Loaded += (_, _) => LogTexts();

        RootGrid.LayoutUpdated += (_, _) =>
        {
            try
            {
                var row = X264PresetCombo.Parent as FrameworkElement;
                var presetX = X264PresetCombo.TransformToVisual(RootGrid).TransformPoint(new Windows.Foundation.Point(0, 0)).X;
                var tuneX = TuneCombo.TransformToVisual(RootGrid).TransformPoint(new Windows.Foundation.Point(0, 0)).X;
                var presetLabelX = ((FrameworkElement)((StackPanel)((Grid)row!).Children[0])).TransformToVisual(RootGrid).TransformPoint(new Windows.Foundation.Point(0, 0)).X;

                var line = $"backdrop={SystemBackdrop?.GetType().Name} acrylicSupported={Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController.IsSupported()} extendTitle={ExtendsContentIntoTitleBar} win={AppWindow.Size.Width} root={RootGrid.ActualWidth:F1} left={LeftScroll.ActualWidth:F1} group={VideoGroup.ActualWidth:F1} row={row.ActualWidth:F1} vgH={VideoGroup.ActualHeight:F1} " +
                           $"presetLabelX={presetLabelX:F1} presetX={presetX:F1} presetW={X264PresetCombo.ActualWidth:F1} tuneX={tuneX:F1} tuneW={TuneCombo.ActualWidth:F1}";

                if (line == _lastDiag)
                    return;

                _lastDiag = line;
                File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "layout.log"), $"{DateTime.Now:HH:mm:ss.fff} {line}\r\n");
            }
            catch
            {
                // 诊断用，失败就算了
            }
        };
    }

    // ---------- 窗口尺寸约束 ----------

    private const int GwlpWndProc = -4;
    private const int WmGetMinMaxInfo = 0x0024;
    private const double MinWindowWidth = 960;
    private const double MinWindowHeight = 640;
    private const double DefaultWindowWidth = 1180;
    private const double DefaultWindowHeight = 780;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
    private static extern IntPtr CallWindowProc(IntPtr lpPrevWndFunc, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    private WndProcDelegate? _wndProc;
    private IntPtr _oldWndProc;

    /// <summary>拦截 WM_GETMINMAXINFO，给窗口定死最小尺寸；顺便把初始尺寸按 DPI 放大。</summary>
    private void HookWindowSizing()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (hwnd == IntPtr.Zero)
            return;

        _wndProc = WindowProc;
        _oldWndProc = SetWindowLongPtr(hwnd, GwlpWndProc, Marshal.GetFunctionPointerForDelegate(_wndProc));

        var scale = GetDpiForWindow(hwnd) / 96.0;
        var appWindow = AppWindow;

        if (appWindow is null)
            return;

        var width = (int)(DefaultWindowWidth * scale);
        var height = (int)(DefaultWindowHeight * scale);

        if (appWindow.Size.Width < (int)(MinWindowWidth * scale) ||
            appWindow.Size.Height < (int)(MinWindowHeight * scale))
        {
            appWindow.Resize(new Windows.Graphics.SizeInt32(width, height));
        }
    }

    private IntPtr WindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WmGetMinMaxInfo)
        {
            var scale = GetDpiForWindow(hWnd) / 96.0;
            var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);

            info.MinTrackSize.X = (int)(MinWindowWidth * scale);
            info.MinTrackSize.Y = (int)(MinWindowHeight * scale);

            Marshal.StructureToPtr(info, lParam, false);
            return IntPtr.Zero;
        }

        return CallWindowProc(_oldWndProc, hWnd, msg, wParam, lParam);
    }

    /// <summary>swscale 的算法名，顺序和界面下拉一致。</summary>
    private static readonly string[] ScaleFlags = { "lanczos", "bicubic", "bilinear", "neighbor", "area" };

    /// <summary>AviSynth 核内缩放滤镜，界面顺序与之一致（第 0 项是"不处理"）。</summary>
    private static readonly string[] AvsResizeFilters =
    {
        "LanczosResize", "Lanczos4Resize", "Spline36Resize", "Spline64Resize",
        "BicubicResize", "BilinearResize", "PointResize", "GaussResize", "BlackmanResize"
    };

    private void FillCombos()
    {
        SourceTypeCombo.Items.Add(Localization.T("item.source.video"));
        SourceTypeCombo.Items.Add(Localization.T("item.source.avs"));
        SourceTypeCombo.SelectedIndex = 0;

        CodecCombo.Items.Add(Localization.T("item.codec.h264"));
        CodecCombo.Items.Add(Localization.T("item.codec.xvid"));
        CodecCombo.SelectedIndex = 0;

        foreach (var s in new[] { "ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow", "placebo" })
            X264PresetCombo.Items.Add(s);
        X264PresetCombo.SelectedItem = "veryslow";

        foreach (var s in new[] { "none", "animation", "film", "grain", "stillimage", "fastdecode", "zerolatency" })
            TuneCombo.Items.Add(s);
        TuneCombo.SelectedItem = "animation";

        foreach (var s in new[] { "auto", "baseline", "main", "high" })
            ProfileCombo.Items.Add(s);
        ProfileCombo.SelectedItem = "baseline";

        foreach (var s in new[] { "auto", "3.0", "3.1", "4.0", "4.1" })
            LevelCombo.Items.Add(s);
        LevelCombo.SelectedItem = "3.1";

        ColorCombo.Items.Add(Localization.T("item.color.bt709"));
        ColorCombo.Items.Add(Localization.T("item.color.bt601"));
        ColorCombo.Items.Add(Localization.T("item.color.none"));
        ColorCombo.SelectedIndex = 0;

        ContainerCombo.Items.Add(Localization.T("item.container.mp4"));
        ContainerCombo.Items.Add(Localization.T("item.container.avi"));
        ContainerCombo.Items.Add(Localization.T("item.container.mkv"));
        ContainerCombo.SelectedIndex = 0;

        WeightPCombo.Items.Add(Localization.T("item.weightp.none"));
        WeightPCombo.Items.Add(Localization.T("item.weightp.simple"));
        WeightPCombo.Items.Add(Localization.T("item.weightp.smart"));
        WeightPCombo.SelectedIndex = 0;

        AudioModeCombo.Items.Add(Localization.T("item.audio.aac"));
        AudioModeCombo.Items.Add(Localization.T("item.audio.mp3"));
        AudioModeCombo.Items.Add(Localization.T("item.audio.copy"));
        AudioModeCombo.SelectedIndex = 0;

        foreach (var s in ScaleFlags)
            ScaleFlagsCombo.Items.Add(Localization.T("item.scaleflags." + s));
        ScaleFlagsCombo.SelectedIndex = 0;


        RateModeCombo.Items.Add(Localization.T("item.rate.quality"));
        RateModeCombo.Items.Add(Localization.T("item.rate.cbr"));
        RateModeCombo.SelectedIndex = 0;
        TargetRateBox.Text = "800k";

        InterpModeCombo.Items.Add(Localization.T("item.interp.mci"));
        InterpModeCombo.Items.Add(Localization.T("item.interp.blend"));
        InterpModeCombo.SelectedIndex = 0;

        // 第一项是"不处理"，其余是 AviSynth 核内自带的缩放滤镜名
        AvsResizeCombo.Items.Add(Localization.T("item.avsResize.off"));
        foreach (var f in AvsResizeFilters)
            AvsResizeCombo.Items.Add(f);
        AvsResizeCombo.SelectedIndex = 0;

        // 顺序必须和 AviSynthDeinterlace 的枚举值对齐：None / DiscardField / Bob
        DeinterlaceCombo.Items.Add(Localization.T("item.deint.none"));
        DeinterlaceCombo.Items.Add(Localization.T("item.deint.discard"));
        DeinterlaceCombo.Items.Add(Localization.T("item.deint.bob"));
        DeinterlaceCombo.SelectedIndex = 0;

        UpdateCodecUi();
    }

    private void CodecCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateCodecUi();

    private void RateModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateRateUi();

    /// <summary>切编码器时，把 x264 专属的控件关掉，顺便换掉质量档位的语义和输出容器提示。</summary>
    private void UpdateCodecUi()
    {
        if (CrfBox is null || CodecCombo is null || AudioModeCombo is null)
            return;

        if (X264PresetCombo is null || TuneCombo is null || ProfileCombo is null || LevelCombo is null ||
            RefsBox is null || BfBox is null || X264ParamsBox is null ||
            QualityLabel is null || QualityHint is null || ContainerCombo is null)
            return;

        var xvid = CodecCombo.SelectedIndex == 1;

        X264PresetCombo.IsEnabled = !xvid;
        TuneCombo.IsEnabled = !xvid;
        ProfileCombo.IsEnabled = !xvid;
        LevelCombo.IsEnabled = !xvid;
        RefsBox.IsEnabled = !xvid;
        BfBox.IsEnabled = !xvid;
        X264ParamsBox.IsEnabled = !xvid;

        // XviD 走 mpeg4 编码器，这三项是 x264 专有的，禁掉免得以为调了有用
        KeyIntBox.IsEnabled = !xvid;
        WeightPCombo.IsEnabled = !xvid;
        DeblockCheck.IsEnabled = !xvid;

        QualityLabel.Text = Localization.T(xvid ? "label.qv" : "label.crf");
        ToolTipService.SetToolTip(QualityHint, Localization.T(xvid ? "hint.qv" : "hint.crf"));

        CrfBox.Minimum = xvid ? 1 : 0;
        CrfBox.Maximum = xvid ? 31 : 51;

        // CRF 和 qv 语义不同：CRF 18 换到 XviD 就是 qv 18，直接糊成马赛克。
        // 只有落在目标编码器合理档位内才沿用，否则回到推荐值。
        if (double.IsNaN(CrfBox.Value))
        {
            CrfBox.Value = xvid ? 3 : 18;
        }
        else if (xvid)
        {
            if (CrfBox.Value < 1 || CrfBox.Value > 8)
                CrfBox.Value = 3;
        }
        else if (CrfBox.Value < 9 || CrfBox.Value > 51)
        {
            CrfBox.Value = 18;
        }

        // 换编码器就把容器和音轨拨到这款编码器的推荐组合，之后用户自己改
        if (ContainerCombo.Items.Count == 3)
            ContainerCombo.SelectedIndex = xvid ? 1 : 0;

        if (AudioModeCombo.Items.Count == 3)
            AudioModeCombo.SelectedIndex = xvid ? 1 : 0;

        // 码率那块的可编辑状态依赖编码器（XviD 质量模式不吃 maxrate/bufsize）
        UpdateRateUi();
    }

    /// <summary>切码率模式时，质量档位和 maxrate 跟目标码率互斥，别让人以为改了有用。</summary>
    private void UpdateRateUi()
    {
        if (RateModeCombo is null || CrfBox is null || MaxRateBox is null || TargetRateBox is null)
            return;

        var cbr = RateModeCombo.SelectedIndex == 1;
        var xvid = CodecCombo?.SelectedIndex == 1;

        CrfBox.IsEnabled = !cbr;
        TargetRateBox.IsEnabled = cbr;

        // XviD 的质量模式是纯 qscale，给了 maxrate 反而把 qscale 顶掉（实测 q3 → q13）
        MaxRateBox.IsEnabled = !cbr && !xvid;

        if (BufSizeBox is not null)
            BufSizeBox.IsEnabled = !xvid || cbr;   // CBR 下 bufsize 仍然有用；XviD 质量模式无效
    }

    // ---------- 预设 ----------

    private void RefreshPresetCombo(string? select = null)
    {
        _loadingPreset = true;
        try
        {
            PresetCombo.Items.Clear();

            foreach (var key in Presets)
                PresetCombo.Items.Add(new PresetItem(PresetKind.BuiltIn, key));

            foreach (var p in _customPresets)
                PresetCombo.Items.Add(new PresetItem(PresetKind.Custom, p.Name));

            PresetCombo.Items.Add(new PresetItem(PresetKind.CustomSlot, CustomPresetKey));

            var index = 0;
            if (select is not null)
            {
                for (var i = 0; i < PresetCombo.Items.Count; i++)
                {
                    if (PresetCombo.Items[i] is PresetItem item && item.Key == select)
                    {
                        index = i;
                        break;
                    }
                }
            }

            PresetCombo.SelectedIndex = index;
        }
        finally
        {
            _loadingPreset = false;
        }
    }

    private void ApplyPreset(string key)
    {
        if (key == CustomPresetKey)
            return;

        var settings = _customPresets.FirstOrDefault(p => p.Name == key)?.Settings
                       ?? BuiltInSettings(key);

        if (settings is null)
            return;

        ApplySettings(settings);

        _loadingPreset = true;
        foreach (var item in PresetCombo.Items)
        {
            if (item is PresetItem preset && preset.Key == key)
            {
                PresetCombo.SelectedItem = preset;
                break;
            }
        }
        _loadingPreset = false;
    }

    private static EncodeProfile? BuiltInSettings(string name) => name switch
    {
        "preset.n81.anim" => new EncodeProfile
        {
            Preset = "veryslow", Profile = "baseline", Level = "3.1", Crf = 18,
            MaxRate = "2200k", BufSize = "1300k", Refs = 1, BFrames = 0, Tune = "animation",
            X264Params = "aq-mode=3:psy-rd=1.0,0.15:deblock=-3,-3",
            Color = ColorTag.Bt709, AudioMode = AudioMode.Aac, AudioBitrate = "128k", Threads = 24,
            Container = ContainerKind.Mp4,
            ScaleWidth = 320, ScaleHeight = 240, ScaleFlags = "lanczos"
        },
        "preset.n81.real" => new EncodeProfile
        {
            Preset = "veryslow", Profile = "baseline", Level = "3.1", Crf = 20,
            MaxRate = "2200k", BufSize = "1300k", Refs = 1, BFrames = 0, Tune = "none",
            X264Params = "aq-mode=2:psy-rd=1.0,0.15:deblock=-2,-2",
            Color = ColorTag.Bt709, AudioMode = AudioMode.Aac, AudioBitrate = "128k", Threads = 24,
            Container = ContainerKind.Mp4,
            ScaleWidth = 320, ScaleHeight = 240, ScaleFlags = "lanczos"
        },
        "preset.n81.xvid.anim" => new EncodeProfile
        {
            Codec = VideoCodecKind.Xvid, Crf = 3,
            MaxRate = "2200k", BufSize = "1300k",
            Color = ColorTag.Bt709, AudioMode = AudioMode.Mp3, AudioBitrate = "128k", Threads = 24,
            Container = ContainerKind.Avi,
            ScaleWidth = 320, ScaleHeight = 240, ScaleFlags = "lanczos"
        },
        "preset.n81.xvid.real" => new EncodeProfile
        {
            Codec = VideoCodecKind.Xvid, Crf = 4,
            MaxRate = "2200k", BufSize = "1300k",
            Color = ColorTag.Bt709, AudioMode = AudioMode.Mp3, AudioBitrate = "128k", Threads = 24,
            Container = ContainerKind.Avi,
            ScaleWidth = 320, ScaleHeight = 240, ScaleFlags = "lanczos"
        },
        "preset.generic.h264" => new EncodeProfile
        {
            Preset = "slow", Profile = "high", Level = "4.1", Crf = 18,
            MaxRate = "", BufSize = "", Refs = 4, BFrames = 3, Tune = "none",
            X264Params = "aq-mode=3:psy-rd=1.0,0.15",
            Color = ColorTag.Bt709, AudioMode = AudioMode.Copy, AudioBitrate = "128k", Threads = 0,
            Container = ContainerKind.Mp4,
            ScaleFlags = "lanczos"
        },
        "preset.small720p" => new EncodeProfile
        {
            Preset = "slower", Profile = "high", Level = "3.1", Crf = 26,
            MaxRate = "1500k", BufSize = "3000k", Refs = 3, BFrames = 3, Tune = "none",
            X264Params = "aq-mode=3",
            Color = ColorTag.Bt709, AudioMode = AudioMode.Aac, AudioBitrate = "96k", Threads = 0,
            Container = ContainerKind.Mp4,
            ScaleWidth = 1280, ScaleHeight = 0, ScaleFlags = "lanczos"
        },
        _ => null
    };

    private void ApplySettings(EncodeProfile s)
    {
        _loadingPreset = true;
        try
        {
            SelectOrAdd(X264PresetCombo, s.Preset);
            SelectOrAdd(TuneCombo, s.Tune);
            SelectOrAdd(ProfileCombo, s.Profile);
            SelectOrAdd(LevelCombo, s.Level);

            CodecCombo.SelectedIndex = s.Codec == VideoCodecKind.Xvid ? 1 : 0;
            UpdateCodecUi();

            CrfBox.Value = s.Crf;
            RateModeCombo.SelectedIndex = s.Rate == RateMode.Cbr ? 1 : 0;
            TargetRateBox.Text = s.TargetRate;
            MaxRateBox.Text = s.MaxRate;
            BufSizeBox.Text = s.BufSize;
            RefsBox.Value = s.Refs;
            BfBox.Value = s.BFrames;
            KeyIntBox.Value = s.KeyInterval;
            DeblockCheck.IsChecked = s.Deblock;
            WeightPCombo.SelectedIndex = s.WeightP switch
            {
                "simple" => 1,
                "smart" => 2,
                _ => 0
            };
            X264ParamsBox.Text = s.X264Params;
            ThreadsBox.Value = s.Threads;

            ColorCombo.SelectedIndex = s.Color switch
            {
                ColorTag.Bt601 => 1,
                ColorTag.None => 2,
                _ => 0
            };

            ContainerCombo.SelectedIndex = s.EffectiveContainer switch
            {
                ContainerKind.Avi => 1,
                ContainerKind.Mkv => 2,
                _ => 0
            };

            // 老预设没有容器字段：音轨按编码器推荐走，但明确写了"复制"的保留
            var audioIndex = s.Container is null
                ? (s.AudioMode == AudioMode.Copy ? 2 : (s.Codec == VideoCodecKind.Xvid ? 1 : 0))
                : s.AudioMode switch
                {
                    AudioMode.Mp3 => 1,
                    AudioMode.Copy => 2,
                    _ => 0
                };
            AudioModeCombo.SelectedIndex = audioIndex;
            AudioBitrateBox.Text = s.AudioBitrate;
            UpdateAudioUi();
            UpdateRateUi();

            ScaleWBox.Value = s.ScaleWidth;
            ScaleHBox.Value = s.ScaleHeight;
            ScaleFlagsCombo.SelectedIndex = Math.Max(0, Array.IndexOf(ScaleFlags,
                string.IsNullOrWhiteSpace(s.ScaleFlags) ? "lanczos" : s.ScaleFlags));

            CropWBox.Value = s.CropWidth;
            CropHBox.Value = s.CropHeight;
            CropXBox.Value = s.CropX;
            CropYBox.Value = s.CropY;

            DeinterlaceCombo.SelectedIndex = s.Deinterlace switch
            {
                AviSynthDeinterlace.DiscardField => 1,
                AviSynthDeinterlace.Bob => 2,
                _ => 0
            };
            DenoiseBox.Value = s.Denoise;
            SharpenBox.Value = s.Sharpen;

            InterpFpsBox.Value = s.InterpFps;
            InterpModeCombo.SelectedIndex = s.InterpMode == InterpMode.Blend ? 1 : 0;

            var resizeIndex = 0;
            if (!string.IsNullOrWhiteSpace(s.AvsResizeFilter))
            {
                var found = Array.IndexOf(AvsResizeFilters, s.AvsResizeFilter);
                if (found >= 0)
                    resizeIndex = found + 1;
            }
            AvsResizeCombo.SelectedIndex = resizeIndex;
            AvsResizeWBox.Value = s.AvsResizeWidth;
            AvsResizeHBox.Value = s.AvsResizeHeight;
        }
        finally
        {
            _loadingPreset = false;
        }
    }

    private static void SelectOrAdd(ComboBox combo, string value)
    {
        if (string.IsNullOrEmpty(value))
            return;

        if (!combo.Items.Contains(value))
            combo.Items.Add(value);

        combo.SelectedItem = value;
    }

    private async void SavePreset_Click(object sender, RoutedEventArgs e)
    {
        var nameBox = new TextBox { PlaceholderText = Localization.T("dlg.name.ph") };

        var dialog = new ContentDialog
        {
            Title = Localization.T("btn.savePreset"),
            Content = nameBox,
            PrimaryButtonText = Localization.T("btn.save"),
            CloseButtonText = Localization.T("btn.cancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        var name = nameBox.Text.Trim();

        if (name.Length == 0)
        {
            ShowInfo(InfoBarSeverity.Warning, Localization.T("msg.nameEmpty.title"), Localization.T("msg.nameEmpty.body"));
            return;
        }

        if (name == CustomPresetKey || Presets.Any(k => Localization.T(k) == name))
        {
            ShowInfo(InfoBarSeverity.Warning, Localization.T("msg.nameTaken.title"), Localization.T("msg.nameTaken.body"));
            return;
        }

        var settings = ReadProfile();
        settings.InputPath = string.Empty;
        settings.AudioSourcePath = string.Empty;
        settings.OutputPath = string.Empty;

        var existing = _customPresets.FirstOrDefault(p => p.Name == name);
        if (existing is null)
            _customPresets.Add(new SavedPreset { Name = name, Settings = settings });
        else
            existing.Settings = settings;

        PresetStore.Save(_customPresets);
        RefreshPresetCombo(name);

        ShowInfo(InfoBarSeverity.Success, Localization.T("msg.saved.title"), Localization.F("msg.saved.body", name, PresetStore.FilePath));
    }

    private async void DeletePreset_Click(object sender, RoutedEventArgs e)
    {
        if (PresetCombo.SelectedItem is not PresetItem item ||
            item.Kind != PresetKind.Custom ||
            _customPresets.All(p => p.Name != item.Key))
        {
            ShowInfo(InfoBarSeverity.Warning, Localization.T("msg.cannotDelete.title"),
                Localization.T("msg.cannotDelete.body"));
            return;
        }

        var name = item.Key;

        var dialog = new ContentDialog
        {
            Title = Localization.T("btn.deletePreset"),
            Content = Localization.F("dlg.deletePreset.body", name),
            PrimaryButtonText = Localization.T("btn.delete"),
            CloseButtonText = Localization.T("btn.cancel"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        _customPresets.RemoveAll(p => p.Name == name);
        PresetStore.Save(_customPresets);
        RefreshPresetCombo(Presets[0]);
        ApplyPreset(Presets[0]);

        ShowInfo(InfoBarSeverity.Informational, Localization.T("msg.deleted.title"), Localization.F("msg.deleted.body", name));
    }

    private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingPreset || PresetCombo.SelectedItem is not PresetItem item || item.Kind == PresetKind.CustomSlot)
            return;

        ApplyPreset(item.Key);
    }

    private void SourceTypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // AviSynth 那组只在脚本源时才有意义，切成普通视频就收起来
        if (AviSynthGroup is null)
            return;

        AviSynthGroup.Visibility = SourceTypeCombo.SelectedIndex == 1
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void AudioModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateAudioUi();

    private void UpdateAudioUi()
    {
        if (AudioBitrateBox is null)
            return;

        AudioBitrateBox.IsEnabled = AudioModeCombo.SelectedIndex != 2;
    }

    // ---------- 读取参数 ----------

    private EncodeProfile ReadProfile()
    {
        return new EncodeProfile
        {
            InputPath = InputBox.Text.Trim(),
            InputIsAviSynth = SourceTypeCombo.SelectedIndex == 1,
            AudioSourcePath = AudioSourceBox.Text.Trim(),
            OutputPath = EnsureOutputExtension(OutputBox.Text.Trim()),

            Codec = CodecCombo.SelectedIndex == 1 ? VideoCodecKind.Xvid : VideoCodecKind.X264,
            Preset = X264PresetCombo.SelectedItem as string ?? "medium",
            Profile = ProfileCombo.SelectedItem as string ?? "auto",
            Level = LevelCombo.SelectedItem as string ?? "auto",
            Crf = double.IsNaN(CrfBox.Value) ? 18 : CrfBox.Value,
            Rate = RateModeCombo.SelectedIndex == 1 ? RateMode.Cbr : RateMode.Quality,
            TargetRate = string.IsNullOrWhiteSpace(TargetRateBox.Text) ? "800k" : TargetRateBox.Text.Trim(),
            MaxRate = MaxRateBox.Text.Trim(),
            BufSize = BufSizeBox.Text.Trim(),
            Refs = double.IsNaN(RefsBox.Value) ? 1 : RefsBox.Value,
            BFrames = double.IsNaN(BfBox.Value) ? 0 : BfBox.Value,
            KeyInterval = double.IsNaN(KeyIntBox.Value) ? 0 : KeyIntBox.Value,
            Deblock = DeblockCheck.IsChecked == true,
            WeightP = WeightPCombo.SelectedIndex switch
            {
                1 => "simple",
                2 => "smart",
                _ => "none"
            },
            Tune = TuneCombo.SelectedItem as string ?? "none",
            X264Params = X264ParamsBox.Text.Trim(),
            Color = ColorCombo.SelectedIndex switch
            {
                1 => ColorTag.Bt601,
                2 => ColorTag.None,
                _ => ColorTag.Bt709
            },
            Threads = double.IsNaN(ThreadsBox.Value) ? 0 : ThreadsBox.Value,
            ExtraArgs = ExtraArgsBox.Text.Trim(),

            ScaleWidth = ToInt(ScaleWBox),
            ScaleHeight = ToInt(ScaleHBox),
            ScaleFlags = ScaleFlagsCombo.SelectedIndex >= 0 && ScaleFlagsCombo.SelectedIndex < ScaleFlags.Length
                ? ScaleFlags[ScaleFlagsCombo.SelectedIndex]
                : "lanczos",

            CropWidth = ToInt(CropWBox),
            CropHeight = ToInt(CropHBox),
            CropX = ToInt(CropXBox),
            CropY = ToInt(CropYBox),
            Deinterlace = DeinterlaceCombo.SelectedIndex switch
            {
                1 => AviSynthDeinterlace.DiscardField,
                2 => AviSynthDeinterlace.Bob,
                _ => AviSynthDeinterlace.None
            },
            Denoise = ToInt(DenoiseBox),
            Sharpen = double.IsNaN(SharpenBox.Value) ? 0 : SharpenBox.Value,

            InterpFps = ToInt(InterpFpsBox),
            InterpMode = InterpModeCombo.SelectedIndex == 1 ? InterpMode.Blend : InterpMode.Mci,

            AvsResizeFilter = AvsResizeCombo.SelectedIndex > 0
                ? AvsResizeFilters[Math.Min(AvsResizeCombo.SelectedIndex, AvsResizeFilters.Length) - 1]
                : string.Empty,
            AvsResizeWidth = ToInt(AvsResizeWBox),
            AvsResizeHeight = ToInt(AvsResizeHBox),

            AudioMode = AudioModeCombo.SelectedIndex switch
            {
                1 => AudioMode.Mp3,
                2 => AudioMode.Copy,
                _ => AudioMode.Aac
            },
            Container = ContainerCombo.SelectedIndex switch
            {
                1 => ContainerKind.Avi,
                2 => ContainerKind.Mkv,
                _ => ContainerKind.Mp4
            },
            AudioBitrate = AudioBitrateBox.Text.Trim()
        };
    }

    /// <summary>NumberBox 清空后 Value 是 NaN，统一压成 0（对于这些字段 0 就是"不启用"）。</summary>
    private static int ToInt(NumberBox box) => double.IsNaN(box.Value) ? 0 : (int)box.Value;

    private string OutputExtension => ContainerCombo.SelectedIndex switch
    {
        1 => ".avi",
        2 => ".mkv",
        _ => ".mp4"
    };

    private string EnsureOutputExtension(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return path;

        return Path.HasExtension(path) ? path : path + OutputExtension;
    }

    // ---------- 文件选择 ----------

    private async Task<string?> PickFileAsync(params string[] filters)
    {
        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.VideosLibrary
        };

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

        foreach (var f in filters)
            picker.FileTypeFilter.Add(f);

        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    private async void BrowseInput_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(".mp4", ".mkv", ".avi", ".mov", ".wmv", ".avs", ".ts", ".m2ts");
        if (path is null)
            return;

        ImportFiles(new[] { path });
    }

    private async void BrowseAudio_Click(object sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(".m4a", ".aac", ".mp3", ".wav", ".flac", ".ac3", ".ogg", ".mp4", ".mkv");
        if (path is not null)
            AudioSourceBox.Text = path;
    }

    private async void BrowseOutput_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.VideosLibrary,
            SuggestedFileName = "output"
        };

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

        picker.FileTypeChoices.Add(Localization.T("picker.mp4"), new List<string> { ".mp4" });
        picker.FileTypeChoices.Add(Localization.T("picker.mkv"), new List<string> { ".mkv" });
        picker.FileTypeChoices.Add(Localization.T("picker.avi"), new List<string> { ".avi" });

        var file = await picker.PickSaveFileAsync();
        if (file is not null)
            OutputBox.Text = file.Path;
    }

    // ---------- 拖拽导入 ----------

    private void Root_DragEnter(object sender, DragEventArgs e) => UpdateDropOverlay(e);

    private void Root_DragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }

        e.AcceptedOperation = DataPackageOperation.Copy;

        if (e.DragUIOverride is not null)
        {
            e.DragUIOverride.Caption = Localization.T("drag.caption");
            e.DragUIOverride.IsCaptionVisible = true;
            e.DragUIOverride.IsGlyphVisible = true;
        }

        UpdateDropOverlay(e);
    }

    private void Root_DragLeave(object sender, DragEventArgs e) => DropOverlay.Visibility = Visibility.Collapsed;

    private void UpdateDropOverlay(DragEventArgs e)
    {
        DropOverlay.Visibility = e.DataView.Contains(StandardDataFormats.StorageItems)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private async void Root_Drop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;

        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            return;

        var deferral = e.GetDeferral();

        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            var paths = items.OfType<StorageFile>()
                .Select(f => f.Path)
                .Where(p => !string.IsNullOrEmpty(p))
                .ToList();

            if (paths.Count > 0)
                ImportFiles(paths);
        }
        catch (Exception ex)
        {
            AppendLog(Localization.F("log.importFail", ex.Message));
        }
        finally
        {
            deferral.Complete();
        }
    }

    /// <summary>
    /// 统一处理导入：单个填面板，多个视频全部入队。
    /// </summary>
    private void ImportFiles(IReadOnlyList<string> paths)
    {
        var videos = new List<string>();
        string? avs = null;
        string? audio = null;

        foreach (var p in paths)
        {
            var ext = Path.GetExtension(p);

            if (ext.Equals(".avs", StringComparison.OrdinalIgnoreCase))
                avs ??= p;
            else if (VideoExtensions.Contains(ext))
                videos.Add(p);
            else if (AudioExtensions.Contains(ext))
                audio ??= p;
        }

        if (avs is not null)
        {
            InputBox.Text = avs;
            SourceTypeCombo.SelectedIndex = 1;
            SetAutoOutput(avs);
        }
        else if (videos.Count > 0)
        {
            InputBox.Text = videos[0];
            SourceTypeCombo.SelectedIndex = 0;
            SetAutoOutput(videos[0]);
        }

        if (audio is not null)
            AudioSourceBox.Text = audio;

        if (videos.Count > 1)
        {
            foreach (var v in videos)
            {
                var profile = ReadProfile();
                profile.InputPath = v;
                profile.InputIsAviSynth = false;
                profile.OutputPath = BuildAutoOutput(v);
                _tasks.Add(new TranscodeTask(profile));
            }

            StatusText.Text = Localization.F("status.importedVideos", videos.Count);
            ShowInfo(InfoBarSeverity.Informational, Localization.T("msg.importedQueue.title"),
                Localization.F("msg.importedQueue.body", videos.Count));
        }
        else if (videos.Count == 1)
        {
            StatusText.Text = Localization.F("status.importedOne", Path.GetFileName(videos[0]));
        }
    }

    private string BuildAutoOutput(string inputPath)
    {
        var dir = Path.GetDirectoryName(inputPath) ?? string.Empty;
        var name = Path.GetFileNameWithoutExtension(inputPath);
        return Path.Combine(dir, name + "_out" + OutputExtension);
    }

    private void SetAutoOutput(string inputPath)
    {
        _autoOutput = BuildAutoOutput(inputPath);
        OutputBox.Text = _autoOutput;
    }

    // ---------- 队列 ----------

    private void AddToQueue_Click(object sender, RoutedEventArgs e)
    {
        var profile = ReadProfile();
        var error = profile.Validate();
        if (error is not null)
        {
            ShowInfo(InfoBarSeverity.Warning, Localization.T("msg.badParams.title"), error);
            return;
        }

        _tasks.Add(new TranscodeTask(profile));
        StatusText.Text = Localization.F("status.queued", _tasks.Count);

        // 进队之后把左侧清空，免得下一个文件还顶着上一个的路径
        InputBox.Text = string.Empty;
        AudioSourceBox.Text = string.Empty;
        OutputBox.Text = string.Empty;
        _autoOutput = string.Empty;
    }

    private void RemoveSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            ShowInfo(InfoBarSeverity.Warning, Localization.T("msg.busy.title"), Localization.T("msg.busy.modify"));
            return;
        }

        if (QueueList.SelectedItem is TranscodeTask task)
            _tasks.Remove(task);
    }

    private void ClearQueue_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            ShowInfo(InfoBarSeverity.Warning, Localization.T("msg.busy.title"), Localization.T("msg.busy.clear"));
            return;
        }

        _tasks.Clear();
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
            return;

        var profile = ReadProfile();
        var error = profile.Validate();
        if (error is not null)
        {
            ShowInfo(InfoBarSeverity.Warning, Localization.T("msg.badParams.title"), error);
            return;
        }

        await ExecuteAsync(new[] { new TranscodeTask(profile) });
    }

    private async void StartQueue_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
            return;

        var pending = _tasks.Where(t => t.State is TaskState.Pending or TaskState.Cancelled or TaskState.Failed).ToList();
        if (pending.Count == 0)
        {
            ShowInfo(InfoBarSeverity.Informational, Localization.T("msg.nothingPending.title"), Localization.T("msg.nothingPending.body"));
            return;
        }

        foreach (var t in pending)
        {
            t.State = TaskState.Pending;
            t.Progress = 0;
        }

        await ExecuteAsync(pending);
    }

    private async Task ExecuteAsync(IReadOnlyList<TranscodeTask> tasks)
    {
        if (!File.Exists(_runner.FfmpegPath))
        {
            ShowInfo(InfoBarSeverity.Error, Localization.T("msg.noFfmpeg.title"), Localization.F("msg.noFfmpeg.body", _runner.FfmpegPath));
            return;
        }

        var degree = ConcurrencyBox.Value is double d && !double.IsNaN(d) ? (int)d : 1;
        degree = Math.Clamp(degree, 1, 4);
        degree = Math.Min(degree, Math.Max(tasks.Count, 1));

        _busy = true;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        SetRunning(true);
        Info.IsOpen = false;
        Progress.Value = 0;
        AppendLog(Localization.F("log.batchStart", tasks.Count, degree));

        var ok = 0;
        var failed = 0;
        var cancelled = 0;
        var done = 0;
        var total = tasks.Count;
        var pending = new ConcurrentQueue<TranscodeTask>(tasks);

        async Task WorkerAsync()
        {
            while (pending.TryDequeue(out var task))
            {
                if (token.IsCancellationRequested)
                {
                    if (task.State == TaskState.Pending)
                        task.State = TaskState.Cancelled;

                    Interlocked.Increment(ref cancelled);
                    continue;
                }

                if (await RunSingleTaskAsync(task, token))
                    Interlocked.Increment(ref ok);
                else if (task.State == TaskState.Failed)
                    Interlocked.Increment(ref failed);
                else
                    Interlocked.Increment(ref cancelled);

                var finished = Interlocked.Increment(ref done);

                _dispatcher.TryEnqueue(() =>
                    StatusText.Text = Localization.F("status.progressDone", finished, total, ok, failed, cancelled));
            }
        }

        try
        {
            await Task.WhenAll(Enumerable.Range(0, degree).Select(_ => WorkerAsync()));
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _busy = false;
            SetRunning(false);
        }

        var parts = new List<string> { Localization.F("status.ok", ok) };
        if (failed > 0) parts.Add(Localization.F("status.failed", failed));
        if (cancelled > 0) parts.Add(Localization.F("status.cancelled", cancelled));
        var summary = string.Join(" · ", parts);

        StatusText.Text = summary;

        var severity = failed > 0 ? InfoBarSeverity.Warning
            : cancelled > 0 ? InfoBarSeverity.Warning
            : InfoBarSeverity.Success;

        ShowInfo(severity, Localization.T("msg.queueDone.title"), summary);
    }

    private async Task<bool> RunSingleTaskAsync(TranscodeTask task, CancellationToken token)
    {
        var profile = task.Profile;
        _lastProgressPush = DateTime.MinValue;

        var outputDir = Path.GetDirectoryName(profile.OutputPath);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
        {
            try
            {
                Directory.CreateDirectory(outputDir);
            }
            catch (Exception ex)
            {
                ShowInfo(InfoBarSeverity.Error, Localization.T("msg.mkdirFail.title"), ex.Message);
                task.State = TaskState.Failed;
                return false;
            }
        }

        task.Progress = 0;
        task.State = TaskState.Running;

        AppendLog($"───── {task.Title} ─────");

        // AviSynth 处理项要落成一份包装脚本，ffmpeg 读它而不是原脚本
        string? avsPath = null;
        if (profile.HasAviSynthFilters)
        {
            try
            {
                avsPath = AviSynthScript.Build(profile);
            }
            catch (Exception ex)
            {
                AppendLog($"[AviSynth] 包装脚本生成失败：{ex.Message}");
            }

            if (avsPath is null)
                AppendLog("[AviSynth] 本次跳过去隔行/降噪/锐化，直接使用原脚本");
        }

        AppendLog(profile.ToDisplayCommand(_runner.FfmpegPath, avsPath));

        TimeSpan? total = null;
        try
        {
            total = await _runner.GetDurationAsync(profile.InputPath, token);
        }
        catch (OperationCanceledException)
        {
            // 取消时忽略
        }

        if (token.IsCancellationRequested)
        {
            task.State = TaskState.Cancelled;
            return false;
        }

        try
        {
            var exitCode = await _runner.RunAsync(
                profile.BuildArguments(avsPath),
                total,
                line => AppendLog(line),
                p => PushProgress(p, task),
                token);

            if (token.IsCancellationRequested)
            {
                task.State = TaskState.Cancelled;
                AppendLog(Localization.T("log.cancelled"));
                return false;
            }

            if (exitCode == 0)
            {
                task.Progress = 100;
                task.State = TaskState.Completed;

                _lastOutputPath = profile.OutputPath;
                _lastOutputLimit = BitrateAnalyzer.ParseRateKbps(profile.PeakLimit);

                var size = File.Exists(profile.OutputPath)
                    ? new FileInfo(profile.OutputPath).Length / 1024d / 1024d
                    : 0;

                AppendLog(Localization.F("log.done", profile.OutputPath, size.ToString("0.0")));

                if (VerifyCheck.IsChecked == true && !token.IsCancellationRequested)
                    await VerifyOutputAsync(profile, token);

                return true;
            }

            task.State = TaskState.Failed;
            AppendLog(Localization.F("log.failed", exitCode));
            return false;
        }
        catch (Exception ex)
        {
            task.State = TaskState.Failed;
            AppendLog(ex.ToString());
            return false;
        }
    }

    /// <summary>转码结束后跑一次 ffprobe，统计平均/峰值码率并与上限比对。</summary>
    private async Task VerifyOutputAsync(EncodeProfile profile, CancellationToken token)
    {
        AppendLog(Localization.T("log.verifyStart"));

        var limit = BitrateAnalyzer.ParseRateKbps(profile.PeakLimit);
        var analyze = await BitrateAnalyzer.AnalyzeAsync(_runner.FfprobePath, profile.OutputPath, limit, token);

        if (analyze is not { } report)
        {
            AppendLog(Localization.T("log.verifySkip"));
            return;
        }

        var limitText = limit is { } l ? $"{l:0} kbps" : Localization.T("log.noCap");

        AppendLog(Localization.F(
            "log.verifyLine",
            report.AverageKbps.ToString("0"),
            report.PeakKbps.ToString("0"),
            report.PeakAt.ToString(@"mm\:ss"),
            report.Duration.ToString(@"mm\:ss"),
            limitText,
            report.PacketCount));

        if (limit is { } limitValue && report.PeakKbps > limitValue)
        {
            AppendLog(Localization.F("log.peakOver", (report.PeakKbps - limitValue).ToString("0"), report.SecondsAboveLimit));

            ShowInfo(InfoBarSeverity.Warning, Localization.T("msg.peakOver.title"),
                Localization.F("msg.peakOver.body",
                    report.PeakKbps.ToString("0"),
                    report.PeakAt.ToString(@"mm\:ss"),
                    limitValue.ToString("0")));
        }
        else if (limit is not null)
        {
            AppendLog(Localization.T("log.peakOk"));
        }
    }

    private void PushProgress(FfmpegProgress p, TranscodeTask task)
    {
        var now = DateTime.UtcNow;

        if ((now - _lastProgressPush).TotalMilliseconds < 200 && p.Percent < 99.9)
            return;

        _lastProgressPush = now;

        _dispatcher.TryEnqueue(() =>
        {
            task.Progress = p.Percent;
            Progress.Value = p.Percent;

            var eta = p.Eta is { } e ? Localization.F("status.eta", e.ToString(@"hh\:mm\:ss")) : Localization.T("status.etaUnknown");
            StatusText.Text = Localization.F("status.progressLine", task.Title, p.Percent.ToString("0.0"), p.Frame, p.Speed.ToString("0.00"), eta);
        });
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (_cts is null)
            return;

        StopButton.IsEnabled = false;
        StatusText.Text = Localization.T("status.stopping");
        _cts.Cancel();
    }

    private void SetRunning(bool running)
    {
        StartButton.IsEnabled = !running;
        StartQueueButton.IsEnabled = !running;
        StopButton.IsEnabled = running;
    }

    // ---------- 日志与提示 ----------

    private void AppendLog(string line)
    {
        _dispatcher.TryEnqueue(() =>
        {
            var text = LogBox.Text + line + "\r\n";

            if (text.Length > MaxLogChars)
                text = text[^MaxLogChars..];

            LogBox.Text = text;
            LogBox.Select(LogBox.Text.Length, 0);
        });
    }

    private void ShowInfo(InfoBarSeverity severity, string title, string message)
    {
        _dispatcher.TryEnqueue(() =>
        {
            Info.Severity = severity;
            Info.Title = title;
            Info.Message = message;
            Info.IsOpen = true;
        });
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e) => LogBox.Text = string.Empty;

    private void OpenOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        var path = OutputBox.Text.Trim();
        var dir = string.IsNullOrWhiteSpace(path) ? null : Path.GetDirectoryName(path);

        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
        {
            ShowInfo(InfoBarSeverity.Warning, Localization.T("msg.dirMissing.title"), Localization.T("msg.dirMissing.body"));
            return;
        }

        Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
    }

    private async void ShowChart_Click(object sender, RoutedEventArgs e)
    {
        var path = OutputBox.Text.Trim();
        var cbrNow = RateModeCombo.SelectedIndex == 1;
        var limit = BitrateAnalyzer.ParseRateKbps(cbrNow ? TargetRateBox.Text.Trim() : MaxRateBox.Text.Trim());

        // 输出框可能已被清空（加入队列后自动清）或指向还没生成的文件，
        // 依次退回：最近一次成功的成品 → 队列里最后一条已完成的成品
        if (!File.Exists(path))
        {
            if (!string.IsNullOrWhiteSpace(_lastOutputPath) && File.Exists(_lastOutputPath))
            {
                path = _lastOutputPath;
                limit = _lastOutputLimit;
            }
            else
            {
                var done = _tasks.LastOrDefault(t => t.State == TaskState.Completed && File.Exists(t.Profile.OutputPath));
                if (done is not null)
                {
                    path = done.Profile.OutputPath;
                    limit = BitrateAnalyzer.ParseRateKbps(done.Profile.PeakLimit);
                }
                else
                {
                    ShowInfo(InfoBarSeverity.Warning, Localization.T("msg.noFile.title"), Localization.T("msg.noFile.body"));
                    return;
                }
            }
        }
        var report = await BitrateAnalyzer.AnalyzeAsync(_runner.FfprobePath, path, limit, CancellationToken.None);

        if (report is null)
        {
            ShowInfo(InfoBarSeverity.Error, Localization.T("msg.analyzeFail.title"), Localization.T("msg.analyzeFail.body"));
            return;
        }

        _chartWindow = new BitrateChartWindow(path, report, limit);
        _chartWindow.Activate();
    }

    private void CopyCommand_Click(object sender, RoutedEventArgs e)
    {
        var profile = ReadProfile();

        string? avsPath = null;
        try
        {
            avsPath = AviSynthScript.Build(profile);
        }
        catch
        {
            // 复制命令行不该因为脚本生成失败就报错，退回用原脚本
        }

        var cmd = profile.ToDisplayCommand(_runner.FfmpegPath, avsPath);

        var package = new DataPackage();
        package.SetText(cmd);
        Clipboard.SetContent(package);

        ShowInfo(InfoBarSeverity.Informational, Localization.T("msg.copied.title"), Localization.T("msg.copied.body"));
    }
}
