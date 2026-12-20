using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using TranscodeStudio.Services;

namespace TranscodeStudio.Models;

public enum AudioMode
{
    Aac,
    Mp3,
    Copy
}

/// <summary>输出容器。null 表示按编码器推荐（x264 → MP4，XviD → AVI）。</summary>
public enum ContainerKind
{
    Mp4,
    Avi,
    Mkv
}

public enum VideoCodecKind
{
    X264,
    Xvid
}

public enum ColorTag
{
    None,
    Bt709,
    Bt601
}

/// <summary>AviSynth 预处理。只在源类型是 .avs 时生效。</summary>
public enum AviSynthDeinterlace
{
    None,
    DiscardField,
    Bob
}

/// <summary>补帧算法。Mci 是运动补偿插帧，Blend 是简单混合（快，但快速运动有重影）。</summary>
public enum InterpMode
{
    Mci,
    Blend
}

/// <summary>码率控制方式：恒定质量（x264 → CRF，XviD → qscale）；固定码率（CBR，上下限夹死）。</summary>
public enum RateMode
{
    Quality,
    Cbr
}

/// <summary>一次转码任务的全部参数。与 UI 无关，可直接被命令行、队列或其他前端复用。</summary>
public sealed class EncodeProfile
{
    // 输入输出
    public string InputPath { get; set; } = string.Empty;
    public bool InputIsAviSynth { get; set; }
    public string AudioSourcePath { get; set; } = string.Empty;
    public string OutputPath { get; set; } = string.Empty;

    // 视频
    public VideoCodecKind Codec { get; set; } = VideoCodecKind.X264;
    public string VideoCodec { get; set; } = "libx264";
    public string Preset { get; set; } = "veryslow";
    public string Profile { get; set; } = "baseline";   // auto / baseline / main / high
    public string Level { get; set; } = "3.1";          // auto / 3.0 / 3.1 / 4.0 / 4.1
    public double Crf { get; set; } = 18;               // XviD 模式下这一项是 -qscale:v（1–31）
    public RateMode Rate { get; set; } = RateMode.Quality;
    public string TargetRate { get; set; } = "800k";    // 只在固定码率模式下用
    public string MaxRate { get; set; } = "2200k";
    public string BufSize { get; set; } = "1300k";
    public double Refs { get; set; } = 1;
    public double BFrames { get; set; } = 0;

    /// <summary>关键帧间隔（-g）。0 = 不写，交给 x264 自己定；1 = 每帧都是 I 帧（真全 I 帧，体积会暴涨）。</summary>
    public double KeyInterval { get; set; }

    /// <summary>环路去块滤波。关掉会往 x264 参数里塞 no-deblock=1，块效应一眼可见，只在你清楚后果时关。</summary>
    public bool Deblock { get; set; } = true;

    /// <summary>加权预测：none / simple / smart。Baseline 规范只允许 none。</summary>
    public string WeightP { get; set; } = "none";
    public string Tune { get; set; } = "animation";
    public string X264Params { get; set; } = "aq-mode=3:psy-rd=1.0,0.15:deblock=-3,-3";
    public ColorTag Color { get; set; } = ColorTag.Bt709;
    public double Threads { get; set; } = 0;            // 0 = 交给 ffmpeg / x264 自动
    public string ExtraArgs { get; set; } = string.Empty;

    // 画面：缩放 / 裁剪，走 ffmpeg 的 -vf，普通视频和 .avs 源都生效
    public int ScaleWidth { get; set; }                 // 0 = 按比例自动（-2）
    public int ScaleHeight { get; set; }                // 0 = 按比例自动（-2）
    public string ScaleFlags { get; set; } = "lanczos"; // swscale 的算法名
    public int CropWidth { get; set; }                  // 宽高都为 0 表示不裁剪
    public int CropHeight { get; set; }
    public int CropX { get; set; }
    public int CropY { get; set; }

    // 补帧：ffmpeg minterpolate，任何源都能用。0 = 不补。
    public int InterpFps { get; set; }
    public InterpMode InterpMode { get; set; } = InterpMode.Mci;

    // AviSynth 专用降采样：宽高都填才生效，开了就顶掉 ffmpeg 那边的 scale
    public int AvsResizeWidth { get; set; }
    public int AvsResizeHeight { get; set; }
    public string AvsResizeFilter { get; set; } = "LanczosResize";

    // AviSynth 预处理：只在 .avs 源上生效，会额外生成一份包装脚本
    public AviSynthDeinterlace Deinterlace { get; set; } = AviSynthDeinterlace.None;
    public int Denoise { get; set; }                    // 0–3，0 = 关
    public double Sharpen { get; set; }                 // 0–1，0 = 关

    // 音频
    public AudioMode AudioMode { get; set; } = AudioMode.Aac;
    public string AudioBitrate { get; set; } = "128k";

    /// <summary>容器。留空（null）时按编码器推荐走，方便老预设和新预设都能用。</summary>
    public ContainerKind? Container { get; set; }

    /// <summary>实际使用的容器：没指定就按编码器推荐。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ContainerKind EffectiveContainer =>
        Container ?? (Codec == VideoCodecKind.Xvid ? ContainerKind.Avi : ContainerKind.Mp4);

    /// <summary>输出扩展名，跟容器走。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Extension => EffectiveContainer switch
    {
        ContainerKind.Avi => ".avi",
        ContainerKind.Mkv => ".mkv",
        _ => ".mp4"
    };

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasScale => ScaleWidth > 0 || ScaleHeight > 0;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasCrop => CropWidth > 0 && CropHeight > 0;

    /// <summary>校验、看曲线时对照的码率红线：CBR 就看目标码率，否则看 maxrate。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string PeakLimit => Rate == RateMode.Cbr ? TargetRate : MaxRate;

    /// <summary>CBR 没填 bufsize 时的默认缓冲：目标码率的 2 倍，1 秒左右的滑动窗口。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    private string CbrBufSize => string.IsNullOrWhiteSpace(BufSize) ? DoubleRate(TargetRate) : BufSize.Trim();

    /// <summary>把 "800k" 这类码率翻倍，"1500" 当 kbps 处理。</summary>
    private static string DoubleRate(string rate)
    {
        var raw = (rate ?? string.Empty).Trim();
        if (raw.Length == 0) return "1600k";

        var digits = new string(raw.TakeWhile(c => char.IsDigit(c) || c == '.').ToArray());
        var suffix = raw.Substring(digits.Length).Trim();
        if (!double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || value <= 0)
            return "1600k";
        if (suffix.Length == 0) suffix = "k";

        return (value * 2).ToString("0.###", CultureInfo.InvariantCulture) + suffix;
    }

    /// <summary>有没有需要写进 AviSynth 包装脚本的处理。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasAviSynthFilters =>
        InputIsAviSynth && (Deinterlace != AviSynthDeinterlace.None || Denoise > 0 || Sharpen > 0 || HasAvsResize);

    /// <summary>AviSynth 那边接管降采样（选了滤镜、宽高也都填了才算）。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasAvsResize =>
        InputIsAviSynth && !string.IsNullOrWhiteSpace(AvsResizeFilter) && AvsResizeWidth > 0 && AvsResizeHeight > 0;

    /// <summary>拼 -vf 的滤镜链；什么都没开就返回 null。</summary>
    public string? BuildVideoFilter()
    {
        var parts = new List<string>();

        if (HasCrop)
            parts.Add($"crop={CropWidth}:{CropHeight}:{CropX}:{CropY}");

        // AviSynth 已经降过采样就别再让 swscale 缩一遍
        if (HasScale && !HasAvsResize)
        {
            var flags = string.IsNullOrWhiteSpace(ScaleFlags) ? "lanczos" : ScaleFlags.Trim();
            parts.Add($"scale={Dim(ScaleWidth)}:{Dim(ScaleHeight)}:flags={flags}");
        }

        // 补帧放在缩放之后：像素少一半，minterpolate 快一倍
        if (InterpFps > 0)
        {
            parts.Add(InterpMode == InterpMode.Blend
                ? $"minterpolate=fps={InterpFps}:mi_mode=blend"
                : $"minterpolate=fps={InterpFps}:mi_mode=mci:mc_mode=aobmc:me_mode=bidir:vsbmc=1");
        }

        return parts.Count == 0 ? null : string.Join(",", parts);

        // 0 表示"这一边按比例自动"，ffmpeg 里就是 -2
        static string Dim(int value) => value > 0 ? value.ToString(CultureInfo.InvariantCulture) : "-2";
    }

    /// <summary>从 x264 参数串里去掉指定名字的一项，比如关掉去块滤波时剥掉 deblock=-3,-3。</summary>
    private static string StripX264Param(string paramsText, string name)
    {
        if (string.IsNullOrWhiteSpace(paramsText))
            return string.Empty;

        var kept = new List<string>();
        var prefix = name + "=";

        foreach (var piece in paramsText.Split(':'))
        {
            var item = piece.Trim();

            if (item.Length == 0 || item.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            kept.Add(item);
        }

        return string.Join(":", kept);
    }

    /// <summary>setparams 滤镜用的色彩标记；选“不标记”时返回 null。</summary>
    private string? ColorParams() => Color switch
    {
        ColorTag.Bt709 => "colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv",
        ColorTag.Bt601 => "colorspace=bt470bg:color_primaries=bt470bg:color_trc=bt709:range=tv",
        _ => null
    };

    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(InputPath))
            return Localization.T("validate.inputMissing");
        if (!File.Exists(InputPath))
            return Localization.F("validate.inputNotExist", InputPath);
        if (!string.IsNullOrWhiteSpace(AudioSourcePath) && !File.Exists(AudioSourcePath))
            return Localization.F("validate.audioNotExist", AudioSourcePath);
        if (string.IsNullOrWhiteSpace(OutputPath))
            return Localization.T("validate.outputMissing");
        if (Crf is < 0 or > 51)
            return Localization.T("validate.crfRange");
        if (Codec == VideoCodecKind.Xvid && (Crf < 1 || Crf > 31))
            return Localization.T("validate.qvRange");
        if (Rate == RateMode.Cbr && BitrateAnalyzer.ParseRateKbps(TargetRate) is null or <= 0)
            return Localization.T("validate.cbrTarget");
        if (ScaleWidth is < 0 or > 8192 || ScaleHeight is < 0 or > 8192)
            return Localization.T("validate.scaleRange");
        if (CropWidth < 0 || CropHeight < 0 || CropX < 0 || CropY < 0)
            return Localization.T("validate.cropRange");
        if ((CropWidth > 0) != (CropHeight > 0))
            return Localization.T("validate.cropBoth");
        if (Denoise is < 0 or > 3)
            return Localization.T("validate.denoiseRange");
        if (InterpFps is < 0 or > 240)
            return Localization.T("validate.interpRange");
        if ((AvsResizeWidth > 0) != (AvsResizeHeight > 0))
            return Localization.T("validate.avsResizeBoth");
        if (AvsResizeWidth is < 0 or > 8192 || AvsResizeHeight is < 0 or > 8192)
            return Localization.T("validate.avsResizeRange");
        return null;
    }

    public List<string> BuildArguments(string? inputPathOverride = null)
    {
        var a = new List<string>();

        if (Threads > 0)
        {
            a.Add("-threads");
            a.Add(((int)Threads).ToString(CultureInfo.InvariantCulture));
        }

        if (InputIsAviSynth)
        {
            a.Add("-f");
            a.Add("avisynth");
        }

        a.Add("-i");
        a.Add(string.IsNullOrWhiteSpace(inputPathOverride) ? InputPath : inputPathOverride);

        var hasExternalAudio = !string.IsNullOrWhiteSpace(AudioSourcePath);
        if (hasExternalAudio)
        {
            a.Add("-i");
            a.Add(AudioSourcePath);
        }

        if (hasExternalAudio)
        {
            a.Add("-map");
            a.Add("0:v:0");
            a.Add("-map");
            a.Add("1:a:0");
        }

        a.Add("-c:v");
        a.Add(Codec == VideoCodecKind.Xvid ? "mpeg4" : VideoCodec);

        if (Threads > 0)
        {
            a.Add("-threads");
            a.Add(((int)Threads).ToString(CultureInfo.InvariantCulture));
        }

        if (Codec == VideoCodecKind.Xvid)
        {
            // XviD = FFmpeg 自带的 mpeg4 编码器 + XVID fourcc，Nokia 那代硬件解码器认这个
            // MP4 容器里不允许塞 XVID fourcc，那边用默认的 mp4v
            if (EffectiveContainer != ContainerKind.Mp4)
            {
                a.Add("-vtag");
                a.Add("XVID");
            }

            var q = Crf < 1 ? 1 : (Crf > 31 ? 31 : Crf);

            // 老解码器对 B 帧、多参考帧支持很飘，固定成最简单的结构
            a.Add("-bf");
            a.Add("0");
            a.Add("-g");
            a.Add("300");

            if (Rate == RateMode.Cbr)
            {
                // mpeg4 的 CBR：目标码率和上下限给同一个数，qscale 让位给码率控制
                var target = string.IsNullOrWhiteSpace(TargetRate) ? "800k" : TargetRate.Trim();
                a.Add("-b:v");
                a.Add(target);
                a.Add("-minrate");
                a.Add(target);
                a.Add("-maxrate");
                a.Add(target);
                a.Add("-bufsize");
                a.Add(CbrBufSize);
            }
            else
            {
                a.Add("-qscale:v");
                a.Add(q.ToString("0.##", CultureInfo.InvariantCulture));

                if (!string.IsNullOrWhiteSpace(MaxRate))
                {
                    a.Add("-maxrate");
                    a.Add(MaxRate.Trim());
                }

                if (!string.IsNullOrWhiteSpace(BufSize))
                {
                    a.Add("-bufsize");
                    a.Add(BufSize.Trim());
                }
            }
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(Preset))
            {
                a.Add("-preset");
                a.Add(Preset);
            }

            if (Profile != "auto")
            {
                a.Add("-profile:v");
                a.Add(Profile);
            }

            if (Level != "auto")
            {
                a.Add("-level");
                a.Add(Level);
            }

            if (Rate == RateMode.Cbr)
            {
                // 固定码率：CRF 让位，改成 ABR + VBV 上下限夹死
                // （同时给 -crf 和 -b:v，libx264 会走 CRF，码率就不受控了）
                var target = string.IsNullOrWhiteSpace(TargetRate) ? "800k" : TargetRate.Trim();
                a.Add("-b:v");
                a.Add(target);
                a.Add("-minrate");
                a.Add(target);
                a.Add("-maxrate");
                a.Add(target);
                a.Add("-bufsize");
                a.Add(CbrBufSize);
            }
            else
            {
                a.Add("-crf");
                a.Add(Crf.ToString("0.##", CultureInfo.InvariantCulture));
            }

            if (!string.IsNullOrWhiteSpace(Tune) && Tune != "none")
            {
                a.Add("-tune");
                a.Add(Tune);
            }

            if (BFrames >= 0)
            {
                a.Add("-bf");
                a.Add(((int)BFrames).ToString(CultureInfo.InvariantCulture));
            }

            if (Refs >= 0)
            {
                a.Add("-refs");
                a.Add(((int)Refs).ToString(CultureInfo.InvariantCulture));
            }

            // -g：0 交给 x264，1 就是字面意义上的全 I 帧（每个帧都是 IDR，画面不依赖前后帧）
            if (KeyInterval >= 1)
            {
                a.Add("-g");
                a.Add(((int)KeyInterval).ToString(CultureInfo.InvariantCulture));
            }

            // 关掉去块滤波只能走 x264 自己的参数：ffmpeg 没有 -no-deblock 这个开关（实测直接报
            // Unrecognized option）。同时要剥掉手写的 deblock=，否则强度参数会留个尾巴。
            var extraParams = string.IsNullOrWhiteSpace(X264Params) ? string.Empty : X264Params.Trim();

            if (!Deblock)
            {
                extraParams = StripX264Param(extraParams, "deblock");
                extraParams = extraParams.Length == 0 ? "no-deblock=1" : extraParams + ":no-deblock=1";
            }

            // 加权预测：Baseline 规范里根本没有它，Main 只允许 P 帧（simple），
            // 带 B 帧加权的 smart 只有 High 才认，所以按档位逐级压回去，别让 x264 自己打架。
            var weightp = string.IsNullOrWhiteSpace(WeightP) ? "none" : WeightP.Trim();

            if (Profile == "baseline")
                weightp = "none";
            else if (Profile == "main" && weightp == "smart")
                weightp = "simple";

            a.Add("-weightp");
            a.Add(weightp);

            // Baseline 规范还要求 CAVLC，显式写出来避免调参时踩坑
            if (Profile == "baseline")
            {
                a.Add("-coder");
                a.Add("vlc");
            }

            // 关掉去块滤波时，把 x264-params 里手写的 deblock= 也剥掉，
            // 否则后面的 -x264-params 会把 no-deblock 顶回去
            if (Rate == RateMode.Cbr)
            {
                // CBR 要真的"固定"，得让 x264 用填充数据把简单画面撑到目标码率，
                // 否则静态画面一路欠码（实测色条能掉到 7 kbps）。
                // 用户自己的参数排在后面，写 nal-hrd=none 就能覆盖掉。
                a.Add("-x264-params");
                a.Add(extraParams.Length == 0 ? "nal-hrd=cbr" : "nal-hrd=cbr:" + extraParams);
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(MaxRate))
                {
                    a.Add("-maxrate");
                    a.Add(MaxRate.Trim());
                }

                if (!string.IsNullOrWhiteSpace(BufSize))
                {
                    a.Add("-bufsize");
                    a.Add(BufSize.Trim());
                }

                if (extraParams.Length > 0)
                {
                    a.Add("-x264-params");
                    a.Add(extraParams);
                }
            }
        }

        // 缩放 / 裁剪 / 补帧，必要时再挂一个 setparams 把色彩标记压进帧属性
        var videoFilter = BuildVideoFilter();

        // 光靠 -color_primaries / -color_trc 这种命令行开关，libx264 的 SPS 里
        // primaries / transfer 会丢（实测只剩 matrix），而且 .avs 源还会把源脚本
        // 自带的 601 属性带出来。setparams 直接改帧属性，编码器才会老实用。
        if (ColorParams() is { } colorParams)
            videoFilter = string.IsNullOrEmpty(videoFilter) ? $"setparams={colorParams}" : $"{videoFilter},setparams={colorParams}";

        if (!string.IsNullOrEmpty(videoFilter))
        {
            a.Add("-vf");
            a.Add(videoFilter);
        }

        a.Add("-pix_fmt");
        a.Add("yuv420p");

        switch (Color)
        {
            case ColorTag.Bt709:
                a.Add("-colorspace"); a.Add("bt709");
                a.Add("-color_primaries"); a.Add("bt709");
                a.Add("-color_trc"); a.Add("bt709");
                a.Add("-color_range"); a.Add("tv");
                break;
            case ColorTag.Bt601:
                a.Add("-colorspace"); a.Add("bt470bg");
                a.Add("-color_primaries"); a.Add("bt470bg");
                a.Add("-color_trc"); a.Add("bt709");
                a.Add("-color_range"); a.Add("tv");
                break;
        }

        switch (AudioMode)
        {
            case AudioMode.Copy:
                a.Add("-c:a");
                a.Add("copy");
                break;

            case AudioMode.Mp3:
                a.Add("-c:a");
                a.Add("libmp3lame");
                a.Add("-b:a");
                a.Add(string.IsNullOrWhiteSpace(AudioBitrate) ? "128k" : AudioBitrate.Trim());
                break;

            default:
                a.Add("-c:a");
                a.Add("aac");
                a.Add("-b:a");
                a.Add(string.IsNullOrWhiteSpace(AudioBitrate) ? "128k" : AudioBitrate.Trim());
                break;
        }

        if (!string.IsNullOrWhiteSpace(ExtraArgs))
        {
            a.AddRange(SplitArguments(ExtraArgs));
        }

        a.Add("-progress");
        a.Add("pipe:1");
        a.Add("-nostats");
        a.Add("-y");
        a.Add(OutputPath);

        return a;
    }

    /// <summary>按空格拆分附加参数，支持双引号包裹带空格的值。</summary>
    private static IEnumerable<string> SplitArguments(string raw)
    {
        var buffer = new System.Text.StringBuilder();
        var inQuotes = false;

        foreach (var ch in raw)
        {
            if (ch == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (char.IsWhiteSpace(ch) && !inQuotes)
            {
                if (buffer.Length > 0)
                {
                    yield return buffer.ToString();
                    buffer.Clear();
                }
                continue;
            }

            buffer.Append(ch);
        }

        if (buffer.Length > 0)
            yield return buffer.ToString();
    }

    public string ToDisplayCommand(string ffmpegPath, string? inputPathOverride = null)
    {
        var parts = new List<string> { Quote(ffmpegPath) };
        parts.AddRange(BuildArguments(inputPathOverride).Select(Quote));
        return string.Join(" ", parts);

        static string Quote(string s) =>
            s.Contains(' ') || s.Contains('&') || s.Contains('(') ? $"\"{s}\"" : s;
    }
}
