using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TranscodeStudio.Models;

namespace TranscodeStudio.Services
{
    /// <summary>
    /// 把"AviSynth 处理"那组选项落成一份包装脚本：原脚本内容按原字节保留，
    /// 后面追加几行滤镜，再交给 ffmpeg 当 -f avisynth 的输入。
    ///
    /// 为什么不直接 Import 原脚本：AviSynth 解析字符串时按字节算长度，
    /// 路径里有中文（UTF-8 三字节 / GBK 两字节）就会把路径截断，
    /// 干脆把内容拼进来，一个路径字符串都不用写。
    /// </summary>
    public static class AviSynthScript
    {
        /// <summary>AviSynth 核内自带的缩放滤镜，白名单外的名字一律退回 LanczosResize。</summary>
        private static readonly HashSet<string> AllowedResizeFilters = new HashSet<string>(StringComparer.Ordinal)
        {
            "LanczosResize", "Lanczos4Resize", "Spline36Resize", "Spline64Resize",
            "BicubicResize", "BilinearResize", "PointResize", "GaussResize", "BlackmanResize"
        };

        /// <summary>包装脚本的落地目录。</summary>
        public static string Dir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TranscodeStudio", "avs");
            }
        }

        /// <summary>
        /// 需要叠加滤镜时返回包装脚本路径；没开任何选项就返回 null（直接用原脚本，不落下多余文件）。
        /// </summary>
        public static string Build(EncodeProfile profile)
        {
            if (!profile.HasAviSynthFilters)
                return null;

            if (!File.Exists(profile.InputPath))
                return null;

            Directory.CreateDirectory(Dir);

            var lines = new List<string>
            {
                "",
                "# ---- appended by Transcode Studio, regenerated on every run ----"
            };

            switch (profile.Deinterlace)
            {
                case AviSynthDeinterlace.DiscardField:
                    lines.Add("SeparateFields().SelectEven()");
                    break;
                case AviSynthDeinterlace.Bob:
                    lines.Add("Bob().SelectEven()");
                    break;
            }

            // 降采样交给 AviSynth：核内的 LanczosResize / Spline36Resize 等在 16bit 里算，比 swscale 干净
            if (profile.HasAvsResize)
            {
                var filter = AllowedResizeFilters.Contains(profile.AvsResizeFilter)
                    ? profile.AvsResizeFilter
                    : "LanczosResize";

                lines.Add(string.Format("{0}({1},{2})", filter, profile.AvsResizeWidth, profile.AvsResizeHeight));
            }

            // 0–3 档，用时间轴上的平均来压噪点，平涂动画最吃这一口
            switch (profile.Denoise)
            {
                case 1:
                    lines.Add("TemporalSoften(1,4,4,16,2)");
                    break;
                case 2:
                    lines.Add("TemporalSoften(2,8,8,20,2)");
                    break;
                case 3:
                    lines.Add("TemporalSoften(3,12,12,24,2)");
                    break;
            }

            if (profile.Sharpen > 0)
                lines.Add("Sharpen(" + profile.Sharpen.ToString("0.##", CultureInfo.InvariantCulture) + ")");

            var tail = Encoding.ASCII.GetBytes(string.Join("\r\n", lines) + "\r\n");

            var name = SafeName(Path.GetFileNameWithoutExtension(profile.InputPath)) + "_ts.avs";
            var path = Path.Combine(Dir, name);

            var original = File.ReadAllBytes(profile.InputPath);

            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
            {
                stream.Write(original, 0, original.Length);
                stream.Write(tail, 0, tail.Length);
            }

            return path;
        }

        private static string SafeName(string raw)
        {
            var builder = new StringBuilder(raw.Length);

            foreach (var ch in raw)
                builder.Append(Array.IndexOf(Path.GetInvalidFileNameChars(), ch) >= 0 ? '_' : ch);

            return builder.Length == 0 ? "script" : builder.ToString();
        }
    }
}
