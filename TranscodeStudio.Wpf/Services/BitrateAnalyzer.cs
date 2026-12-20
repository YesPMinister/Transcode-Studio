using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TranscodeStudio.Services
{
    public sealed class BitrateReport
    {
        public double AverageKbps { get; set; }

        public double PeakKbps { get; set; }

        public TimeSpan PeakAt { get; set; }

        public TimeSpan Duration { get; set; }

        public int PacketCount { get; set; }

        public int SecondsAboveLimit { get; set; }

        /// <summary>逐秒码率（kbps），索引即秒序号。</summary>
        public IList<double> PerSecondKbps { get; set; } = new List<double>();
    }

    /// <summary>用 ffprobe 逐包统计码率：按秒分桶，给出平均值、峰值和完整曲线。</summary>
    public static class BitrateAnalyzer
    {
        public static BitrateReport Analyze(string ffprobePath, string filePath, double? limitKbps, CancellationToken token)
        {
            try
            {
                var psi = new ProcessStartInfo(ffprobePath)
                {
                    Arguments = ProcArgs.Join(new[]
                    {
                        "-v", "error",
                        "-select_streams", "v:0",
                        "-show_entries", "packet=pts_time,dts_time,size",
                        "-of", "json",
                        filePath
                    }),
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using (var proc = new Process { StartInfo = psi })
                {
                    proc.Start();

                    var errorTask = Task.Run(() => proc.StandardError.ReadToEnd());
                    var json = proc.StandardOutput.ReadToEnd();

                    using (token.Register(() => FfmpegRunner.KillTree(proc)))
                    {
                        proc.WaitForExit();
                    }

                    try
                    {
                        errorTask.Wait(2000);
                    }
                    catch
                    {
                        // 忽略
                    }

                    if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(json))
                        return null;

                    return ParseReport(json, limitKbps);
                }
            }
            catch
            {
                return null;
            }
        }

        private static BitrateReport ParseReport(string json, double? limitKbps)
        {
            Dictionary<string, object> root;

            try
            {
                root = Json.ParseObject(json);
            }
            catch
            {
                return null;
            }

            object rawPackets;
            var packets = root.TryGetValue("packets", out rawPackets) ? rawPackets as List<object> : null;

            if (packets == null)
                return null;

            var buckets = new Dictionary<long, double>();
            double totalBits = 0;
            double maxTime = 0;
            long maxSecond = 0;
            var count = 0;

            foreach (var item in packets)
            {
                var packet = item as Dictionary<string, object>;
                if (packet == null)
                    continue;

                object rawTime = null;
                object rawSize;

                if (!packet.TryGetValue("size", out rawSize))
                    continue;

                // pts 优先；AVI 里的 H.264 包只有 dts（pts_time 输出 "N/A"），这时退回 dts
                double? time = null;
                if (packet.TryGetValue("pts_time", out rawTime))
                    time = ToDouble(rawTime);
                if (time == null && packet.TryGetValue("dts_time", out rawTime))
                    time = ToDouble(rawTime);

                var size = ToDouble(rawSize);

                if (time == null || size == null)
                    continue;

                var t = time.Value;
                var bits = size.Value * 8d;
                totalBits += bits;

                var second = (long)Math.Floor(t);
                double current;
                buckets[second] = buckets.TryGetValue(second, out current) ? current + bits : bits;

                if (t > maxTime)
                    maxTime = t;

                if (second > maxSecond)
                    maxSecond = second;

                count++;
            }

            if (count == 0)
                return null;

            double peak = 0;
            long peakSecond = 0;

            foreach (var pair in buckets)
            {
                if (pair.Value > peak)
                {
                    peak = pair.Value;
                    peakSecond = pair.Key;
                }
            }

            var series = new double[maxSecond + 1];

            foreach (var pair in buckets)
            {
                if (pair.Key >= 0 && pair.Key < series.Length)
                    series[pair.Key] = pair.Value / 1000d;
            }

            // 结尾那一秒通常不满，避免把平均值算得过低
            var durationSeconds = Math.Max(maxTime + 0.04, 1);

            var above = 0;

            if (limitKbps.HasValue)
            {
                foreach (var value in series)
                {
                    if (value > limitKbps.Value)
                        above++;
                }
            }

            return new BitrateReport
            {
                AverageKbps = totalBits / durationSeconds / 1000d,
                PeakKbps = peak / 1000d,
                PeakAt = TimeSpan.FromSeconds(peakSecond),
                Duration = TimeSpan.FromSeconds(durationSeconds),
                PacketCount = count,
                SecondsAboveLimit = above,
                PerSecondKbps = series
            };
        }

        private static double? ToDouble(object raw)
        {
            if (raw == null)
                return null;

            if (raw is double)
                return (double)raw;

            var text = raw as string;

            if (text != null)
            {
                double parsed;
                return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                    ? parsed
                    : (double?)null;
            }

            try
            {
                return Convert.ToDouble(raw, CultureInfo.InvariantCulture);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>把 "2200k" / "2M" / "2200000" 统一换算成 kbps。</summary>
        public static double? ParseRateKbps(string rate)
        {
            if (string.IsNullOrWhiteSpace(rate))
                return null;

            var text = rate.Trim().ToLowerInvariant();
            var multiplier = 0.001; // 裸数字按 bps 处理

            if (text.EndsWith("k", StringComparison.Ordinal))
            {
                multiplier = 1;
                text = text.Substring(0, text.Length - 1);
            }
            else if (text.EndsWith("m", StringComparison.Ordinal))
            {
                multiplier = 1000;
                text = text.Substring(0, text.Length - 1);
            }

            double value;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                ? value * multiplier
                : (double?)null;
        }
    }
}
