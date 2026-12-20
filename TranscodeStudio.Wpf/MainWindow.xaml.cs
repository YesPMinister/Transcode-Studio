using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using TranscodeStudio.Models;
using TranscodeStudio.Services;
using Localization = TranscodeStudio.Services.Localization;

namespace TranscodeStudio
{
    /// <summary>提示条的类型，颜色对应 Fluent 的 Informational / Success / Caution / Critical。</summary>
    public enum InfoKind
    {
        Info,
        Success,
        Warning,
        Error
    }

    public partial class MainWindow : Window
    {
        private readonly FfmpegRunner _runner;
        private readonly ObservableCollection<TranscodeTask> _tasks = new ObservableCollection<TranscodeTask>();

        private BitrateChartWindow _chartWindow;

        // 最近一次转码成功的成品，供"查看码率曲线"在输出框已被清空时兜底
        private string _lastOutputPath = string.Empty;
        private double? _lastOutputLimit;

        private CancellationTokenSource _cts;
        private volatile bool _busy;
        private bool _loadingPreset;
        private DateTime _lastProgressPush = DateTime.MinValue;
        private string _autoOutput = string.Empty;
        private const int MaxLogChars = 400000;

        private static readonly string[] VideoExtensions =
        {
            ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".ts", ".m2ts", ".flv", ".webm", ".mpg", ".mpeg", ".m4v", ".rmvb"
        };

        private static readonly string[] AudioExtensions =
        {
            ".m4a", ".aac", ".mp3", ".wav", ".flac", ".ac3", ".ogg", ".opus", ".dts", ".wma"
        };

        private const string CustomPresetKey = "preset.custom";

        private readonly System.Collections.Generic.List<SavedPreset> _customPresets =
            new System.Collections.Generic.List<SavedPreset>();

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

            public PresetKind Kind { get; private set; }

            public string Key { get; private set; }

            public override string ToString()
            {
                return Kind == PresetKind.Custom ? Key : Localization.T(Key);
            }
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

        /// <summary>swscale 的算法名，顺序和界面下拉一致。</summary>
        private static readonly string[] ScaleFlags = { "lanczos", "bicubic", "bilinear", "neighbor", "area" };

        /// <summary>AviSynth 核内缩放滤镜，界面顺序与之一致（第 0 项是"不处理"）。</summary>
        private static readonly string[] AvsResizeFilters =
        {
            "LanczosResize", "Lanczos4Resize", "Spline36Resize", "Spline64Resize",
            "BicubicResize", "BilinearResize", "PointResize", "GaussResize", "BlackmanResize"
        };

        public MainWindow()
        {
            InitializeComponent();

            string ffmpeg;
            string ffprobe;
            FfmpegRunner.Locate(out ffmpeg, out ffprobe);
            _runner = new FfmpegRunner(ffmpeg, ffprobe);

            QueueList.ItemsSource = _tasks;

            FillCombos();
            FillLanguageCombo();

            _customPresets.AddRange(PresetStore.Load());
            RefreshPresetCombo(Presets[0]);

            EnvText.Text = File.Exists(ffmpeg) ? ffmpeg : Localization.T("msg.ffmpegMissing");
            EnvText.ToolTip = ffmpeg;

            ApplyPreset(Presets[0]);
            LogBox.Text = Localization.T("log.hello") + "\r\n";

            ApplyTexts(this);

            // 折叠面板里的控件在首次展开前可能还没进视觉树，展开时补一次文案
            foreach (var group in new[] { InputGroup, VideoGroup, PictureGroup, AviSynthGroup, AudioGroup, AdvancedGroup })
            {
                group.IsExpandedChanged += (sender, expanded) =>
                {
                    if (expanded)
                        ApplyTexts((DependencyObject)sender);
                };
            }

            // 默认展开的那几组在构造阶段还没生成视觉树，等窗口真正加载完再刷一遍
            Loaded += (sender, e) => ApplyTexts(this);

            StateChanged += (sender, e) =>
            {
                var path = MaxButton.Content as System.Windows.Shapes.Path;

                if (path != null)
                {
                    path.Data = System.Windows.Media.Geometry.Parse(
                        WindowState == WindowState.Maximized
                            ? "M 0,2 L 7,2 L 7,9 M 2,0 L 9,0 L 9,7"
                            : "M 0,0 L 9,0 L 9,9 L 0,9 Z");
                }
            };

            Localization.LanguageChanged += (sender, e) => RebuildForLanguage();

            UpdateRateUi();
        }

        // ---------- 本地化 ----------

        private void RebuildForLanguage()
        {
            var presetKey = (PresetCombo.SelectedItem as PresetItem) != null
                ? ((PresetItem)PresetCombo.SelectedItem).Key
                : Presets[0];

            var source = SourceTypeCombo.SelectedIndex;
            var codec = CodecCombo.SelectedIndex;
            var color = ColorCombo.SelectedIndex;
            var container = ContainerCombo.SelectedIndex;
            var audio = AudioModeCombo.SelectedIndex;
            var scaleFlags = ScaleFlagsCombo.SelectedIndex;
            var rate = RateModeCombo.SelectedIndex;
            var interp = InterpModeCombo.SelectedIndex;
            var avsResize = AvsResizeCombo.SelectedIndex;
            var deint = DeinterlaceCombo.SelectedIndex;

            FillCombos();

            PresetCombo.SelectedItem = null;
            RefreshPresetCombo(presetKey);

            SourceTypeCombo.SelectedIndex = source;
            CodecCombo.SelectedIndex = codec;
            ColorCombo.SelectedIndex = color;
            ContainerCombo.SelectedIndex = container;
            AudioModeCombo.SelectedIndex = audio;
            ScaleFlagsCombo.SelectedIndex = scaleFlags;
            RateModeCombo.SelectedIndex = rate;
            InterpModeCombo.SelectedIndex = interp;
            AvsResizeCombo.SelectedIndex = avsResize;
            DeinterlaceCombo.SelectedIndex = deint;

            ApplyTexts(this);
            UpdateCodecUi();
            UpdateAudioUi();
            UpdateRateUi();
            FillLanguageCombo();
        }

        private void FillLanguageCombo()
        {
            _languageReady = false;

            LangCombo.Items.Clear();
            LangCombo.Items.Add("简体中文");
            LangCombo.Items.Add("English");

            LangCombo.SelectedIndex = Localization.Language == "en-US" ? 1 : 0;
            _languageReady = true;
        }

        private bool _languageReady;

        private void LangCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (!_languageReady || LangCombo.SelectedIndex < 0)
                return;

            Localization.SetLanguage(LangCombo.SelectedIndex == 1 ? "en-US" : "zh-CN");
        }

        /// <summary>
        /// 按 Tag 把界面文案刷一遍。Tag 的写法沿用 WinUI 版：
        /// "label.xxx" / "hint.xxx" / "ph.xxx" / "group.xxx" / "btn.xxx|hint.xxx"。
        /// </summary>
        private void ApplyTexts(DependencyObject root)
        {
            if (root == null)
                return;

            var element = root as FrameworkElement;

            if (element != null && element.Tag is string)
                ApplyTag(element, (string)element.Tag);

            var count = VisualTreeHelper.GetChildrenCount(root);

            for (var i = 0; i < count; i++)
                ApplyTexts(VisualTreeHelper.GetChild(root, i));
        }

        private static void ApplyTag(FrameworkElement element, string tag)
        {
            if (string.IsNullOrEmpty(tag))
                return;

            // "btn.savePreset|hint.savePreset"：前半是文本，后半是气泡
            var bar = tag.IndexOf('|');

            if (bar > 0)
            {
                var textKey = tag.Substring(0, bar);
                var hintKey = tag.Substring(bar + 1);

                var button = element as System.Windows.Controls.Button;
                if (button != null)
                    button.Content = Localization.T(textKey);

                var check = element as System.Windows.Controls.CheckBox;
                if (check != null)
                    check.Content = Localization.T(textKey);

                element.ToolTip = Localization.T(hintKey);
                return;
            }

            if (tag.StartsWith("hint.", StringComparison.Ordinal))
            {
                element.ToolTip = Localization.T(tag);
                return;
            }

            if (tag.StartsWith("preset.placeholder", StringComparison.Ordinal))
                return; // WPF 的 ComboBox 没有占位文字

            var folder = element as Controls.FoldPanel;
            if (folder != null)
            {
                folder.Header = Localization.T(tag);
                return;
            }

            var hintBox = element as Controls.HintTextBox;
            if (hintBox != null)
            {
                hintBox.Placeholder = Localization.T(tag);
                return;
            }

            var button2 = element as System.Windows.Controls.Button;
            if (button2 != null)
            {
                button2.Content = Localization.T(tag);
                return;
            }

            var check2 = element as System.Windows.Controls.CheckBox;
            if (check2 != null)
            {
                check2.Content = Localization.T(tag);
                return;
            }

            var text = element as System.Windows.Controls.TextBlock;
            if (text != null)
            {
                text.Text = Localization.T(tag);
                return;
            }
        }

        // ---------- 下拉框填充 ----------

        private void FillCombos()
        {
            SourceTypeCombo.Items.Clear();
            SourceTypeCombo.Items.Add(Localization.T("item.source.video"));
            SourceTypeCombo.Items.Add(Localization.T("item.source.avs"));
            SourceTypeCombo.SelectedIndex = 0;

            CodecCombo.Items.Clear();
            CodecCombo.Items.Add(Localization.T("item.codec.h264"));
            CodecCombo.Items.Add(Localization.T("item.codec.xvid"));
            CodecCombo.SelectedIndex = 0;

            X264PresetCombo.Items.Clear();
            foreach (var s in new[] { "ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow", "placebo" })
                X264PresetCombo.Items.Add(s);
            X264PresetCombo.SelectedItem = "veryslow";

            TuneCombo.Items.Clear();
            foreach (var s in new[] { "none", "animation", "film", "grain", "stillimage", "fastdecode", "zerolatency" })
                TuneCombo.Items.Add(s);
            TuneCombo.SelectedItem = "animation";

            ProfileCombo.Items.Clear();
            foreach (var s in new[] { "auto", "baseline", "main", "high" })
                ProfileCombo.Items.Add(s);
            ProfileCombo.SelectedItem = "baseline";

            LevelCombo.Items.Clear();
            foreach (var s in new[] { "auto", "3.0", "3.1", "4.0", "4.1" })
                LevelCombo.Items.Add(s);
            LevelCombo.SelectedItem = "3.1";

            ColorCombo.Items.Clear();
            ColorCombo.Items.Add(Localization.T("item.color.bt709"));
            ColorCombo.Items.Add(Localization.T("item.color.bt601"));
            ColorCombo.Items.Add(Localization.T("item.color.none"));
            ColorCombo.SelectedIndex = 0;

            ContainerCombo.Items.Clear();
            ContainerCombo.Items.Add(Localization.T("item.container.mp4"));
            ContainerCombo.Items.Add(Localization.T("item.container.avi"));
            ContainerCombo.Items.Add(Localization.T("item.container.mkv"));
            ContainerCombo.SelectedIndex = 0;

            var weightPIndex = WeightPCombo.SelectedIndex;
            WeightPCombo.Items.Clear();
            WeightPCombo.Items.Add(Localization.T("item.weightp.none"));
            WeightPCombo.Items.Add(Localization.T("item.weightp.simple"));
            WeightPCombo.Items.Add(Localization.T("item.weightp.smart"));
            WeightPCombo.SelectedIndex = weightPIndex >= 0 ? weightPIndex : 0;

            AudioModeCombo.Items.Clear();
            AudioModeCombo.Items.Add(Localization.T("item.audio.aac"));
            AudioModeCombo.Items.Add(Localization.T("item.audio.mp3"));
            AudioModeCombo.Items.Add(Localization.T("item.audio.copy"));
            AudioModeCombo.SelectedIndex = 0;

            ScaleFlagsCombo.Items.Clear();
            foreach (var s in ScaleFlags)
                ScaleFlagsCombo.Items.Add(Localization.T("item.scaleflags." + s));
            ScaleFlagsCombo.SelectedIndex = 0;

            RateModeCombo.Items.Clear();
            RateModeCombo.Items.Add(Localization.T("item.rate.quality"));
            RateModeCombo.Items.Add(Localization.T("item.rate.cbr"));
            RateModeCombo.SelectedIndex = 0;

            if (string.IsNullOrEmpty(TargetRateBox.Text))
                TargetRateBox.Text = "800k";

            InterpModeCombo.Items.Clear();
            InterpModeCombo.Items.Add(Localization.T("item.interp.mci"));
            InterpModeCombo.Items.Add(Localization.T("item.interp.blend"));
            InterpModeCombo.SelectedIndex = 0;

            // 第一项是"不处理"，其余是 AviSynth 核内自带的缩放滤镜名
            AvsResizeCombo.Items.Clear();
            AvsResizeCombo.Items.Add(Localization.T("item.avsResize.off"));
            foreach (var f in AvsResizeFilters)
                AvsResizeCombo.Items.Add(f);
            AvsResizeCombo.SelectedIndex = 0;

            // 顺序必须和 AviSynthDeinterlace 的枚举值对齐：None / DiscardField / Bob
            DeinterlaceCombo.Items.Clear();
            DeinterlaceCombo.Items.Add(Localization.T("item.deint.none"));
            DeinterlaceCombo.Items.Add(Localization.T("item.deint.discard"));
            DeinterlaceCombo.Items.Add(Localization.T("item.deint.bob"));
            DeinterlaceCombo.SelectedIndex = 0;

            UpdateCodecUi();
        }

        private void CodecCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            UpdateCodecUi();
        }

        private void RateModeCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            UpdateRateUi();
        }

        /// <summary>切编码器时，把 x264 专属的控件关掉，顺便换掉质量档位的语义和输出容器提示。</summary>
        private void UpdateCodecUi()
        {
            if (CrfBox == null || CodecCombo == null || AudioModeCombo == null)
                return;

            if (X264PresetCombo == null || TuneCombo == null || ProfileCombo == null || LevelCombo == null ||
                RefsBox == null || BfBox == null || X264ParamsBox == null ||
                KeyIntBox == null || WeightPCombo == null || DeblockCheck == null ||
                QualityLabel == null || QualityHint == null || ContainerCombo == null)
                return;

            var xvid = CodecCombo.SelectedIndex == 1;

            X264PresetCombo.IsEnabled = !xvid;
            TuneCombo.IsEnabled = !xvid;
            ProfileCombo.IsEnabled = !xvid;
            LevelCombo.IsEnabled = !xvid;
            RefsBox.IsEnabled = !xvid;
            BfBox.IsEnabled = !xvid;
            KeyIntBox.IsEnabled = !xvid;
            WeightPCombo.IsEnabled = !xvid;
            DeblockCheck.IsEnabled = !xvid;
            X264ParamsBox.IsEnabled = !xvid;

            QualityLabel.Text = Localization.T(xvid ? "label.qv" : "label.crf");
            QualityHint.ToolTip = Localization.T(xvid ? "hint.qv" : "hint.crf");

            CrfBox.Minimum = xvid ? 1 : 0;
            CrfBox.Maximum = xvid ? 31 : 51;

            // CRF 和 qv 是两套完全不同的语义：CRF 18 换到 XviD 就是 qv 18，糊成马赛克。
            // 所以只在“数值落在目标编码器的合理档位内”时才沿用，否则给回推荐档。
            if (xvid)
            {
                if (CrfBox.Value < 1 || CrfBox.Value > 8)
                    CrfBox.Value = 3;
            }
            else
            {
                if (CrfBox.Value < 9 || CrfBox.Value > 51)
                    CrfBox.Value = 18;
            }

            // 换编码器就把容器和音轨拨到这款编码器的推荐组合，之后用户自己改
            if (ContainerCombo.Items.Count == 3)
                ContainerCombo.SelectedIndex = xvid ? 1 : 0;

            if (AudioModeCombo.Items.Count == 3)
                AudioModeCombo.SelectedIndex = xvid ? 1 : 0;

            // 码率那块的可编辑状态也跟编码器有关（XviD 质量模式不吃 maxrate/bufsize）
            UpdateRateUi();
        }

        /// <summary>切码率模式时，质量档位和 maxrate 跟目标码率互斥，别让人以为改了有用。</summary>
        private void UpdateRateUi()
        {
            if (RateModeCombo == null || CrfBox == null || MaxRateBox == null || TargetRateBox == null)
                return;

            var cbr = RateModeCombo.SelectedIndex == 1;
            var xvid = CodecCombo?.SelectedIndex == 1;

            CrfBox.IsEnabled = !cbr;
            TargetRateBox.IsEnabled = cbr;

            // XviD 的质量模式是纯 qscale，mpeg4 一看到 maxrate/bufsize 就会把 qscale
            // 顶掉（实测 q3 跑成 q13），所以这两项只在 x264，或 XviD 的固定码率下才有意义
            MaxRateBox.IsEnabled = !cbr && !xvid;
            if (BufSizeBox != null)
                BufSizeBox.IsEnabled = !xvid || cbr;
        }

        private void SourceTypeCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            // AviSynth 那组只在脚本源时才有意义，切成普通视频就收起来
            if (AviSynthGroup == null)
                return;

            AviSynthGroup.Visibility = SourceTypeCombo.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void AudioModeCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            UpdateAudioUi();
        }

        private void UpdateAudioUi()
        {
            if (AudioBitrateBox == null)
                return;

            AudioBitrateBox.IsEnabled = AudioModeCombo.SelectedIndex != 2;
        }

        // ---------- 预设 ----------

        private void RefreshPresetCombo(string select)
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

                if (select != null)
                {
                    for (var i = 0; i < PresetCombo.Items.Count; i++)
                    {
                        var item = PresetCombo.Items[i] as PresetItem;

                        if (item != null && item.Key == select)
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

            var settings = FindPreset(key) ?? BuiltInSettings(key);

            if (settings == null)
                return;

            ApplySettings(settings);

            _loadingPreset = true;

            foreach (var item in PresetCombo.Items)
            {
                var preset = item as PresetItem;

                if (preset != null && preset.Key == key)
                {
                    PresetCombo.SelectedItem = preset;
                    break;
                }
            }

            _loadingPreset = false;
        }

        private EncodeProfile FindPreset(string name)
        {
            foreach (var p in _customPresets)
            {
                if (p.Name == name)
                    return p.Settings;
            }

            return null;
        }

        private static EncodeProfile BuiltInSettings(string name)
        {
            switch (name)
            {
                case "preset.n81.anim":
                    return new EncodeProfile
                    {
                        Preset = "veryslow", Profile = "baseline", Level = "3.1", Crf = 18,
                        MaxRate = "2200k", BufSize = "1300k", Refs = 1, BFrames = 0, Tune = "animation",
                        X264Params = "aq-mode=3:psy-rd=1.0,0.15:deblock=-3,-3",
                        Color = ColorTag.Bt709, AudioMode = AudioMode.Aac, AudioBitrate = "128k", Threads = 24,
                        Container = ContainerKind.Mp4,
                        ScaleWidth = 320, ScaleHeight = 240, ScaleFlags = "lanczos"
                    };
                case "preset.n81.real":
                    return new EncodeProfile
                    {
                        Preset = "veryslow", Profile = "baseline", Level = "3.1", Crf = 20,
                        MaxRate = "2200k", BufSize = "1300k", Refs = 1, BFrames = 0, Tune = "none",
                        X264Params = "aq-mode=2:psy-rd=1.0,0.15:deblock=-2,-2",
                        Color = ColorTag.Bt709, AudioMode = AudioMode.Aac, AudioBitrate = "128k", Threads = 24,
                        Container = ContainerKind.Mp4,
                        ScaleWidth = 320, ScaleHeight = 240, ScaleFlags = "lanczos"
                    };
                case "preset.n81.xvid.anim":
                    return new EncodeProfile
                    {
                        Codec = VideoCodecKind.Xvid, Crf = 3,
                        MaxRate = "2200k", BufSize = "1300k",
                        Color = ColorTag.Bt709, AudioMode = AudioMode.Mp3, AudioBitrate = "128k", Threads = 24,
                        Container = ContainerKind.Avi,
                        ScaleWidth = 320, ScaleHeight = 240, ScaleFlags = "lanczos"
                    };
                case "preset.n81.xvid.real":
                    return new EncodeProfile
                    {
                        Codec = VideoCodecKind.Xvid, Crf = 4,
                        MaxRate = "2200k", BufSize = "1300k",
                        Color = ColorTag.Bt709, AudioMode = AudioMode.Mp3, AudioBitrate = "128k", Threads = 24,
                        Container = ContainerKind.Avi,
                        ScaleWidth = 320, ScaleHeight = 240, ScaleFlags = "lanczos"
                    };
                case "preset.generic.h264":
                    return new EncodeProfile
                    {
                        Preset = "slow", Profile = "high", Level = "4.1", Crf = 18,
                        MaxRate = "", BufSize = "", Refs = 4, BFrames = 3, Tune = "none",
                        X264Params = "aq-mode=3:psy-rd=1.0,0.15",
                        Color = ColorTag.Bt709, AudioMode = AudioMode.Copy, AudioBitrate = "128k", Threads = 0,
                        Container = ContainerKind.Mp4,
                        ScaleFlags = "lanczos"
                    };
                case "preset.small720p":
                    return new EncodeProfile
                    {
                        Preset = "slower", Profile = "high", Level = "3.1", Crf = 26,
                        MaxRate = "1500k", BufSize = "3000k", Refs = 3, BFrames = 3, Tune = "none",
                        X264Params = "aq-mode=3",
                        Color = ColorTag.Bt709, AudioMode = AudioMode.Aac, AudioBitrate = "96k", Threads = 0,
                        Container = ContainerKind.Mp4,
                        ScaleWidth = 1280, ScaleHeight = 0, ScaleFlags = "lanczos"
                    };
                default:
                    return null;
            }
        }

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

                switch (s.Color)
                {
                    case ColorTag.Bt601: ColorCombo.SelectedIndex = 1; break;
                    case ColorTag.None: ColorCombo.SelectedIndex = 2; break;
                    default: ColorCombo.SelectedIndex = 0; break;
                }

                switch (s.EffectiveContainer)
                {
                    case ContainerKind.Avi: ContainerCombo.SelectedIndex = 1; break;
                    case ContainerKind.Mkv: ContainerCombo.SelectedIndex = 2; break;
                    default: ContainerCombo.SelectedIndex = 0; break;
                }

                // 老预设没有容器字段：音轨按编码器推荐走，但明确写了"复制"的保留
                int audioIndex;

                if (!s.Container.HasValue)
                {
                    audioIndex = s.AudioMode == AudioMode.Copy ? 2 : (s.Codec == VideoCodecKind.Xvid ? 1 : 0);
                }
                else
                {
                    switch (s.AudioMode)
                    {
                        case AudioMode.Mp3: audioIndex = 1; break;
                        case AudioMode.Copy: audioIndex = 2; break;
                        default: audioIndex = 0; break;
                    }
                }

                AudioModeCombo.SelectedIndex = audioIndex;
                AudioBitrateBox.Text = s.AudioBitrate;
                UpdateAudioUi();
                UpdateRateUi();

                ScaleWBox.Value = s.ScaleWidth;
                ScaleHBox.Value = s.ScaleHeight;

                var flags = string.IsNullOrWhiteSpace(s.ScaleFlags) ? "lanczos" : s.ScaleFlags;
                var flagIndex = Array.IndexOf(ScaleFlags, flags);
                ScaleFlagsCombo.SelectedIndex = flagIndex < 0 ? 0 : flagIndex;

                CropWBox.Value = s.CropWidth;
                CropHBox.Value = s.CropHeight;
                CropXBox.Value = s.CropX;
                CropYBox.Value = s.CropY;

                switch (s.Deinterlace)
                {
                    case AviSynthDeinterlace.DiscardField: DeinterlaceCombo.SelectedIndex = 1; break;
                    case AviSynthDeinterlace.Bob: DeinterlaceCombo.SelectedIndex = 2; break;
                    default: DeinterlaceCombo.SelectedIndex = 0; break;
                }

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

        private static void SelectOrAdd(System.Windows.Controls.ComboBox combo, string value)
        {
            if (string.IsNullOrEmpty(value))
                return;

            if (!combo.Items.Contains(value))
                combo.Items.Add(value);

            combo.SelectedItem = value;
        }

        private void SavePreset_Click(object sender, RoutedEventArgs e)
        {
            var name = Dialogs.Prompt(this, Localization.T("btn.savePreset"), Localization.T("dlg.name.ph"));

            if (name == null)
                return;

            name = name.Trim();

            if (name.Length == 0)
            {
                ShowInfo(InfoKind.Warning, Localization.T("msg.nameEmpty.title"), Localization.T("msg.nameEmpty.body"));
                return;
            }

            if (name == CustomPresetKey || IsBuiltInName(name))
            {
                ShowInfo(InfoKind.Warning, Localization.T("msg.nameTaken.title"), Localization.T("msg.nameTaken.body"));
                return;
            }

            var settings = ReadProfile();
            settings.InputPath = string.Empty;
            settings.AudioSourcePath = string.Empty;
            settings.OutputPath = string.Empty;

            var existing = FindPreset(name);

            if (existing == null)
            {
                _customPresets.Add(new SavedPreset { Name = name, Settings = settings });
            }
            else
            {
                var index = _customPresets.FindIndex(p => p.Name == name);

                if (index >= 0)
                    _customPresets[index].Settings = settings;
            }

            PresetStore.Save(_customPresets);
            RefreshPresetCombo(name);

            ShowInfo(InfoKind.Success, Localization.T("msg.saved.title"),
                Localization.F("msg.saved.body", name, PresetStore.FilePath));
        }

        private static bool IsBuiltInName(string name)
        {
            foreach (var key in Presets)
            {
                if (Localization.T(key) == name)
                    return true;
            }

            return false;
        }

        private void DeletePreset_Click(object sender, RoutedEventArgs e)
        {
            var item = PresetCombo.SelectedItem as PresetItem;

            if (item == null || item.Kind != PresetKind.Custom || FindPreset(item.Key) == null)
            {
                ShowInfo(InfoKind.Warning, Localization.T("msg.cannotDelete.title"),
                    Localization.T("msg.cannotDelete.body"));
                return;
            }

            var name = item.Key;

            if (!Dialogs.Confirm(this, Localization.T("btn.deletePreset"),
                    Localization.F("dlg.deletePreset.body", name), Localization.T("btn.delete"), true))
                return;

            _customPresets.RemoveAll(p => p.Name == name);
            PresetStore.Save(_customPresets);
            RefreshPresetCombo(Presets[0]);
            ApplyPreset(Presets[0]);

            ShowInfo(InfoKind.Info, Localization.T("msg.deleted.title"), Localization.F("msg.deleted.body", name));
        }

        private void PresetCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_loadingPreset)
                return;

            var item = PresetCombo.SelectedItem as PresetItem;

            if (item == null || item.Kind == PresetKind.CustomSlot)
                return;

            ApplyPreset(item.Key);
        }

        // ---------- 读取参数 ----------

        private EncodeProfile ReadProfile()
        {
            var profile = new EncodeProfile();

            profile.InputPath = InputBox.Text.Trim();
            profile.InputIsAviSynth = SourceTypeCombo.SelectedIndex == 1;
            profile.AudioSourcePath = AudioSourceBox.Text.Trim();
            profile.OutputPath = EnsureOutputExtension(OutputBox.Text.Trim());

            profile.Codec = CodecCombo.SelectedIndex == 1 ? VideoCodecKind.Xvid : VideoCodecKind.X264;
            profile.Preset = X264PresetCombo.SelectedItem as string ?? "medium";
            profile.Profile = ProfileCombo.SelectedItem as string ?? "auto";
            profile.Level = LevelCombo.SelectedItem as string ?? "auto";
            profile.Crf = CrfBox.Value;
            profile.Rate = RateModeCombo.SelectedIndex == 1 ? RateMode.Cbr : RateMode.Quality;
            profile.TargetRate = string.IsNullOrWhiteSpace(TargetRateBox.Text) ? "800k" : TargetRateBox.Text.Trim();
            profile.MaxRate = MaxRateBox.Text.Trim();
            profile.BufSize = BufSizeBox.Text.Trim();
            profile.Refs = RefsBox.Value;
            profile.BFrames = BfBox.Value;
            profile.KeyInterval = KeyIntBox.Value;
            profile.Deblock = DeblockCheck.IsChecked == true;
            profile.WeightP = WeightPCombo.SelectedIndex switch
            {
                1 => "simple",
                2 => "smart",
                _ => "none"
            };
            profile.Tune = TuneCombo.SelectedItem as string ?? "none";
            profile.X264Params = X264ParamsBox.Text.Trim();

            switch (ColorCombo.SelectedIndex)
            {
                case 1: profile.Color = ColorTag.Bt601; break;
                case 2: profile.Color = ColorTag.None; break;
                default: profile.Color = ColorTag.Bt709; break;
            }

            profile.Threads = ThreadsBox.Value;
            profile.ExtraArgs = ExtraArgsBox.Text.Trim();

            profile.ScaleWidth = ToInt(ScaleWBox);
            profile.ScaleHeight = ToInt(ScaleHBox);
            profile.ScaleFlags = ScaleFlagsCombo.SelectedIndex >= 0 && ScaleFlagsCombo.SelectedIndex < ScaleFlags.Length
                ? ScaleFlags[ScaleFlagsCombo.SelectedIndex]
                : "lanczos";

            profile.CropWidth = ToInt(CropWBox);
            profile.CropHeight = ToInt(CropHBox);
            profile.CropX = ToInt(CropXBox);
            profile.CropY = ToInt(CropYBox);

            switch (DeinterlaceCombo.SelectedIndex)
            {
                case 1: profile.Deinterlace = AviSynthDeinterlace.DiscardField; break;
                case 2: profile.Deinterlace = AviSynthDeinterlace.Bob; break;
                default: profile.Deinterlace = AviSynthDeinterlace.None; break;
            }

            profile.Denoise = ToInt(DenoiseBox);
            profile.Sharpen = SharpenBox.Value;

            profile.InterpFps = ToInt(InterpFpsBox);
            profile.InterpMode = InterpModeCombo.SelectedIndex == 1 ? InterpMode.Blend : InterpMode.Mci;

            var resizeIndex = AvsResizeCombo.SelectedIndex;

            profile.AvsResizeFilter = resizeIndex > 0 && resizeIndex - 1 < AvsResizeFilters.Length
                ? AvsResizeFilters[resizeIndex - 1]
                : string.Empty;

            profile.AvsResizeWidth = ToInt(AvsResizeWBox);
            profile.AvsResizeHeight = ToInt(AvsResizeHBox);

            switch (AudioModeCombo.SelectedIndex)
            {
                case 1: profile.AudioMode = AudioMode.Mp3; break;
                case 2: profile.AudioMode = AudioMode.Copy; break;
                default: profile.AudioMode = AudioMode.Aac; break;
            }

            switch (ContainerCombo.SelectedIndex)
            {
                case 1: profile.Container = ContainerKind.Avi; break;
                case 2: profile.Container = ContainerKind.Mkv; break;
                default: profile.Container = ContainerKind.Mp4; break;
            }

            profile.AudioBitrate = AudioBitrateBox.Text.Trim();

            return profile;
        }

        /// <summary>NumberBox 清空时按 0 处理（对这些字段 0 就是"不启用"）。</summary>
        private static int ToInt(Controls.NumberBox box)
        {
            return double.IsNaN(box.Value) ? 0 : (int)box.Value;
        }

        private string OutputExtension
        {
            get
            {
                switch (ContainerCombo.SelectedIndex)
                {
                    case 1: return ".avi";
                    case 2: return ".mkv";
                    default: return ".mp4";
                }
            }
        }

        private string EnsureOutputExtension(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return path;

            return Path.HasExtension(path) ? path : path + OutputExtension;
        }

        // ---------- 文件选择 ----------

        private string PickFile(string filter)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = filter,
                CheckFileExists = true
            };

            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        private void BrowseInput_Click(object sender, RoutedEventArgs e)
        {
            var path = PickFile(string.Join("|",
                "视频文件|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.ts;*.m2ts;*.flv;*.webm;*.mpg;*.mpeg;*.m4v;*.rmvb",
                "AviSynth 脚本|*.avs",
                "所有文件|*.*"));

            if (path == null)
                return;

            ImportFiles(new[] { path });
        }

        private void BrowseAudio_Click(object sender, RoutedEventArgs e)
        {
            var path = PickFile(string.Join("|",
                "音频文件|*.m4a;*.aac;*.mp3;*.wav;*.flac;*.ac3;*.ogg;*.opus;*.dts;*.wma",
                "视频（取其音轨）|*.mp4;*.mkv;*.avi;*.mov",
                "所有文件|*.*"));

            if (path != null)
                AudioSourceBox.Text = path;
        }

        private void BrowseOutput_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                FileName = "output",
                Filter = "MP4 视频|*.mp4|MKV 视频|*.mkv|AVI 视频|*.avi|所有文件|*.*",
                AddExtension = true
            };

            if (dialog.ShowDialog(this) == true)
                OutputBox.Text = dialog.FileName;
        }

        // ---------- 拖拽导入 ----------

        private void Root_DragEnter(object sender, DragEventArgs e)
        {
            UpdateDropOverlay(e);
        }

        private void Root_DragOver(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.None;
                e.Handled = true;
                return;
            }

            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
            UpdateDropOverlay(e);
        }

        private void Root_DragLeave(object sender, DragEventArgs e)
        {
            DropOverlay.Visibility = Visibility.Collapsed;
        }

        private void UpdateDropOverlay(DragEventArgs e)
        {
            DropOverlay.Visibility = e.Data.GetDataPresent(DataFormats.FileDrop)
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void Root_Drop(object sender, DragEventArgs e)
        {
            DropOverlay.Visibility = Visibility.Collapsed;

            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                return;

            try
            {
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];

                if (paths != null && paths.Length > 0)
                    ImportFiles(paths);
            }
            catch (Exception ex)
            {
                AppendLog(Localization.F("log.importFail", ex.Message));
            }
        }

        /// <summary>统一处理导入：单个填面板，多个视频全部入队。</summary>
        private void ImportFiles(string[] paths)
        {
            var videos = new System.Collections.Generic.List<string>();
            string avs = null;
            string audio = null;

            foreach (var p in paths)
            {
                var ext = Path.GetExtension(p);

                if (string.Equals(ext, ".avs", StringComparison.OrdinalIgnoreCase))
                {
                    if (avs == null)
                        avs = p;
                }
                else if (Array.IndexOf(VideoExtensions, ext.ToLowerInvariant()) >= 0)
                {
                    videos.Add(p);
                }
                else if (Array.IndexOf(AudioExtensions, ext.ToLowerInvariant()) >= 0)
                {
                    if (audio == null)
                        audio = p;
                }
            }

            if (avs != null)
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

            if (audio != null)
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
                ShowInfo(InfoKind.Info, Localization.T("msg.importedQueue.title"),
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

            if (error != null)
            {
                ShowInfo(InfoKind.Warning, Localization.T("msg.badParams.title"), error);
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
                ShowInfo(InfoKind.Warning, Localization.T("msg.busy.title"), Localization.T("msg.busy.modify"));
                return;
            }

            var task = QueueList.SelectedItem as TranscodeTask;

            if (task != null)
                _tasks.Remove(task);
        }

        private void ClearQueue_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                ShowInfo(InfoKind.Warning, Localization.T("msg.busy.title"), Localization.T("msg.busy.clear"));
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

            if (error != null)
            {
                ShowInfo(InfoKind.Warning, Localization.T("msg.badParams.title"), error);
                return;
            }

            await ExecuteAsync(new[] { new TranscodeTask(profile) });
        }

        private async void StartQueue_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
                return;

            var pending = new System.Collections.Generic.List<TranscodeTask>();

            foreach (var t in _tasks)
            {
                if (t.State == TaskState.Pending || t.State == TaskState.Cancelled || t.State == TaskState.Failed)
                    pending.Add(t);
            }

            if (pending.Count == 0)
            {
                ShowInfo(InfoKind.Info, Localization.T("msg.nothingPending.title"),
                    Localization.T("msg.nothingPending.body"));
                return;
            }

            foreach (var t in pending)
            {
                t.State = TaskState.Pending;
                t.Progress = 0;
            }

            await ExecuteAsync(pending);
        }

        private async Task ExecuteAsync(System.Collections.Generic.IList<TranscodeTask> tasks)
        {
            if (!File.Exists(_runner.FfmpegPath))
            {
                ShowInfo(InfoKind.Error, Localization.T("msg.noFfmpeg.title"),
                    Localization.F("msg.noFfmpeg.body", _runner.FfmpegPath));
                return;
            }

            var degree = Math.Max(1, Math.Min(4, ToInt(ConcurrencyBox)));
            degree = Math.Min(degree, Math.Max(tasks.Count, 1));

            // 复选框是 UI 对象，只能在这条（UI）线程上读，再带进后台任务
            var verifyAfterRun = VerifyCheck.IsChecked == true;

            _busy = true;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            SetRunning(true);
            HideInfo();
            Progress.Value = 0;
            AppendLog(Localization.F("log.batchStart", tasks.Count, degree));

            var ok = 0;
            var failed = 0;
            var cancelled = 0;
            var done = 0;
            var total = tasks.Count;
            var pending = new System.Collections.Concurrent.ConcurrentQueue<TranscodeTask>(tasks);

            var workers = new System.Collections.Generic.List<Task>();

            for (var i = 0; i < degree; i++)
            {
                workers.Add(Task.Run(async () =>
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

                        bool success;

                        try
                        {
                            success = await RunSingleTaskAsync(task, token, verifyAfterRun);
                        }
                        catch
                        {
                            success = false;
                        }

                        if (success)
                            Interlocked.Increment(ref ok);
                        else if (task.State == TaskState.Failed)
                            Interlocked.Increment(ref failed);
                        else
                            Interlocked.Increment(ref cancelled);

                        var finished = Interlocked.Increment(ref done);
                        var text = Localization.F("status.progressDone", finished, total, ok, failed, cancelled);
                        RunOnUi(() => StatusText.Text = text);
                    }
                }));
            }

            try
            {
                await Task.WhenAll(workers);
            }
            finally
            {
                _cts.Dispose();
                _cts = null;
                _busy = false;
                SetRunning(false);
            }

            var parts = new System.Collections.Generic.List<string> { Localization.F("status.ok", ok) };

            if (failed > 0)
                parts.Add(Localization.F("status.failed", failed));

            if (cancelled > 0)
                parts.Add(Localization.F("status.cancelled", cancelled));

            var summary = string.Join(" · ", parts);

            StatusText.Text = summary;

            var kind = failed > 0 || cancelled > 0 ? InfoKind.Warning : InfoKind.Success;
            ShowInfo(kind, Localization.T("msg.queueDone.title"), summary);
        }

        private async Task<bool> RunSingleTaskAsync(TranscodeTask task, CancellationToken token, bool verifyAfterRun)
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
                    ShowInfo(InfoKind.Error, Localization.T("msg.mkdirFail.title"), ex.Message);
                    task.State = TaskState.Failed;
                    return false;
                }
            }

            task.Progress = 0;
            task.State = TaskState.Running;

            AppendLog("───── " + task.Title + " ─────");

            // AviSynth 处理项要落成一份包装脚本，ffmpeg 读它而不是原脚本
            string avsPath = null;

            if (profile.HasAviSynthFilters)
            {
                try
                {
                    avsPath = AviSynthScript.Build(profile);
                }
                catch (Exception ex)
                {
                    AppendLog("[AviSynth] 包装脚本生成失败：" + ex.Message);
                }

                if (avsPath == null)
                    AppendLog("[AviSynth] 本次跳过去隔行/降噪/锐化，直接使用原脚本");
            }

            AppendLog(profile.ToDisplayCommand(_runner.FfmpegPath, avsPath));

            var total = await Task.Run(() => _runner.GetDuration(profile.InputPath));

            if (token.IsCancellationRequested)
            {
                task.State = TaskState.Cancelled;
                return false;
            }

            try
            {
                var arguments = profile.BuildArguments(avsPath);

                var exitCode = await Task.Run(() => _runner.Run(
                    arguments,
                    total,
                    line => AppendLog(line),
                    p => PushProgress(p, task),
                    token));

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

                    if (verifyAfterRun && !token.IsCancellationRequested)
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
            var report = await Task.Run(() => BitrateAnalyzer.Analyze(_runner.FfprobePath, profile.OutputPath, limit, token));

            if (report == null)
            {
                AppendLog(Localization.T("log.verifySkip"));
                return;
            }

            var limitText = limit.HasValue ? limit.Value.ToString("0") + " kbps" : Localization.T("log.noCap");

            AppendLog(Localization.F(
                "log.verifyLine",
                report.AverageKbps.ToString("0"),
                report.PeakKbps.ToString("0"),
                report.PeakAt.ToString(@"mm\:ss"),
                report.Duration.ToString(@"mm\:ss"),
                limitText,
                report.PacketCount));

            if (limit.HasValue && report.PeakKbps > limit.Value)
            {
                AppendLog(Localization.F("log.peakOver",
                    (report.PeakKbps - limit.Value).ToString("0"), report.SecondsAboveLimit));

                ShowInfo(InfoKind.Warning, Localization.T("msg.peakOver.title"),
                    Localization.F("msg.peakOver.body",
                        report.PeakKbps.ToString("0"),
                        report.PeakAt.ToString(@"mm\:ss"),
                        limit.Value.ToString("0")));
            }
            else if (limit.HasValue)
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

            var eta = p.Eta.HasValue
                ? Localization.F("status.eta", p.Eta.Value.ToString(@"hh\:mm\:ss"))
                : Localization.T("status.etaUnknown");

            var line = Localization.F("status.progressLine", task.Title,
                p.Percent.ToString("0.0"), p.Frame, p.Speed.ToString("0.00"), eta);

            RunOnUi(() =>
            {
                task.Progress = p.Percent;
                Progress.Value = p.Percent;
                StatusText.Text = line;
            });
        }

        private void Stop_Click(object sender, RoutedEventArgs e)
        {
            var cts = _cts;

            if (cts == null)
                return;

            StopButton.IsEnabled = false;
            StatusText.Text = Localization.T("status.stopping");
            cts.Cancel();
        }

        private void SetRunning(bool running)
        {
            StartButton.IsEnabled = !running;
            StartQueueButton.IsEnabled = !running;
            StopButton.IsEnabled = running;
        }

        // ---------- 日志与提示 ----------

        private void RunOnUi(Action action)
        {
            if (Dispatcher.CheckAccess())
            {
                action();
                return;
            }

            Dispatcher.BeginInvoke(action);
        }

        private void AppendLog(string line)
        {
            RunOnUi(() =>
            {
                var text = LogBox.Text + line + "\r\n";

                if (text.Length > MaxLogChars)
                    text = text.Substring(text.Length - MaxLogChars);

                LogBox.Text = text;
                LogBox.CaretIndex = text.Length;
                Dispatcher.BeginInvoke(
                    new Action(() => LogBox.ScrollToEnd()),
                    System.Windows.Threading.DispatcherPriority.Background);
            });
        }

        private void ShowInfo(InfoKind kind, string title, string message)
        {
            RunOnUi(() =>
            {
                Brush brush = (Brush)FindResource("AccentBrush");
                Brush foreground = (Brush)FindResource("TextBrush");

                switch (kind)
                {
                    case InfoKind.Success:
                        brush = (Brush)FindResource("OkBrush");
                        break;
                    case InfoKind.Warning:
                        brush = (Brush)FindResource("WarnBrush");
                        break;
                    case InfoKind.Error:
                        brush = (Brush)FindResource("ErrorBrush");
                        break;
                }

                Info.BorderBrush = brush;
                InfoTitle.Foreground = brush;
                InfoTitle.Text = title;
                InfoMessage.Text = message;
                Info.Visibility = Visibility.Visible;
                InfoTitle.Foreground = kind == InfoKind.Info ? foreground : brush;
            });
        }

        private void HideInfo()
        {
            RunOnUi(() => Info.Visibility = Visibility.Collapsed);
        }

        private void CloseInfo_Click(object sender, RoutedEventArgs e)
        {
            Info.Visibility = Visibility.Collapsed;
        }

        private void ClearLog_Click(object sender, RoutedEventArgs e)
        {
            LogBox.Text = string.Empty;
        }

        private void OpenOutputFolder_Click(object sender, RoutedEventArgs e)
        {
            var path = OutputBox.Text.Trim();
            var dir = string.IsNullOrWhiteSpace(path) ? null : Path.GetDirectoryName(path);

            if (string.IsNullOrEmpty(dir) && !string.IsNullOrWhiteSpace(_lastOutputPath))
                dir = Path.GetDirectoryName(_lastOutputPath);

            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                ShowInfo(InfoKind.Warning, Localization.T("msg.dirMissing.title"),
                    Localization.T("msg.dirMissing.body"));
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
                    TranscodeTask doneTask = null;

                    for (var i = _tasks.Count - 1; i >= 0; i--)
                    {
                        var t = _tasks[i];

                        if (t.State == TaskState.Completed && File.Exists(t.Profile.OutputPath))
                        {
                            doneTask = t;
                            break;
                        }
                    }

                    if (doneTask == null)
                    {
                        ShowInfo(InfoKind.Warning, Localization.T("msg.noFile.title"),
                            Localization.T("msg.noFile.body"));
                        return;
                    }

                    path = doneTask.Profile.OutputPath;
                    limit = BitrateAnalyzer.ParseRateKbps(doneTask.Profile.PeakLimit);
                }
            }

            try
            {
                var report = await Task.Run(() => BitrateAnalyzer.Analyze(_runner.FfprobePath, path, limit, CancellationToken.None));

                if (report == null)
                {
                    ShowInfo(InfoKind.Error, Localization.T("msg.analyzeFail.title"),
                        Localization.T("msg.analyzeFail.body"));
                    return;
                }

                if (_chartWindow != null)
                {
                    try
                    {
                        _chartWindow.Close();
                    }
                    catch
                    {
                        // 已经关掉了
                    }
                }

                _chartWindow = new BitrateChartWindow(path, report, limit);
                _chartWindow.Owner = this;
                _chartWindow.Show();
                _chartWindow.Activate();
            }
            catch (Exception ex)
            {
                AppendLog("图表错误：" + ex);
                ShowInfo(InfoKind.Error, Localization.T("msg.analyzeFail.title"), ex.Message);
            }
        }

        private void CopyCommand_Click(object sender, RoutedEventArgs e)
        {
            var profile = ReadProfile();

            string avsPath = null;

            try
            {
                avsPath = AviSynthScript.Build(profile);
            }
            catch
            {
                // 复制命令行不该因为脚本生成失败就报错，退回用原脚本
            }

            var cmd = profile.ToDisplayCommand(_runner.FfmpegPath, avsPath);

            try
            {
                Clipboard.SetText(cmd);
            }
            catch
            {
                // 剪贴板被别的程序占着
            }

            ShowInfo(InfoKind.Info, Localization.T("msg.copied.title"), Localization.T("msg.copied.body"));
        }

        // ---------- 标题栏 ----------

        private void Minimize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void Maximize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
