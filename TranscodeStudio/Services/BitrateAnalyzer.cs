using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace TranscodeStudio.Services;

public sealed class BitrateReport
{
    public double AverageKbps { get; init; }
    public double PeakKbps { get; init; }
    public TimeSpan PeakAt { get; init; }
    public TimeSpan Duration { get; init; }
    public int PacketCount { get; init; }
    public int SecondsAboveLimit { get; init; }

    /// <summary>逐秒码率（kbps），索引即秒序号。</summary>
    public IReadOnlyList<double> PerSecondKbps { get; init; } = Array.Empty<double>();
}

/// <summary>用 ffprobe 逐包统计码率：按秒分桶，给出平均值、峰值和完整曲线。</summary>
public static class BitrateAnalyzer
{
    public static async Task<BitrateReport?> AnalyzeAsync(
        string ffprobePath,
        string filePath,
        double? limitKbps,
        CancellationToken token)
    {
        try
        {
            var psi = new ProcessStartInfo(ffprobePath)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            foreach (var arg in new[]
                     {
                         "-v", "error",
                         "-select_streams", "v:0",
                         // AVI 里的 H.264 包只有 dts、没有 pts（实测 pts_time 是空串），
                         // 两个都取回来，缺 pts 时退回 dts，否则整段统计会是空的
                         "-show_entries", "packet=pts_time,dts_time,size",
                         "-of", "json",
                         filePath
                     })
            {
                psi.ArgumentList.Add(arg);
            }

            using var proc = Process.Start(psi);
            if (proc is null)
                return null;

            var json = await proc.StandardOutput.ReadToEndAsync(token);
            await proc.WaitForExitAsync(token);

            if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(json))
                return null;

            using var doc = JsonDocument.Parse(json);

            if (!doc.RootElement.TryGetProperty("packets", out var packets) ||
                packets.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var buckets = new Dictionary<long, double>();
            double totalBits = 0;
            double maxTime = 0;
            long maxSecond = 0;
            var count = 0;

            foreach (var packet in packets.EnumerateArray())
            {
                if (!packet.TryGetProperty("size", out var s))
                {
                    continue;
                }

                // pts 优先；容器不给 pts 时用 dts（AVI + H.264 就属于这种，
                // ffprobe 会把缺失的 pts_time 写成 "N/A"，所以解析失败也要退回 dts）
                if (!TryTime(packet, "pts_time", out var time) &&
                    !TryTime(packet, "dts_time", out time))
                    continue;

                if (!long.TryParse(s.GetString(), out var size))
                    continue;

                var bits = size * 8d;
                totalBits += bits;

                var second = (long)Math.Floor(time);
                buckets[second] = buckets.TryGetValue(second, out var current) ? current + bits : bits;

                if (time > maxTime)
                    maxTime = time;

                if (second > maxSecond)
                    maxSecond = second;

                count++;
            }

            if (count == 0)
                return null;

            double peak = 0;
            long peakSecond = 0;

            foreach (var (sec, bits) in buckets)
            {
                if (bits > peak)
                {
                    peak = bits;
                    peakSecond = sec;
                }
            }

            var series = new double[maxSecond + 1];
            foreach (var (sec, bits) in buckets)
                series[sec] = bits / 1000d;

            // 结尾那一秒通常不满，避免把平均值算得过低
            var durationSeconds = Math.Max(maxTime + 0.04, 1);

            var above = 0;
            if (limitKbps is { } limit)
                above = series.Count(v => v > limit);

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
        catch
        {
            return null;
        }
    }

    /// <summary>读包的时间戳。ffprobe 对缺失的 pts/dts 会写 "N/A"，这种也算没有。</summary>
    private static bool TryTime(JsonElement packet, string name, out double value)
    {
        value = 0;
        if (!packet.TryGetProperty(name, out var prop))
            return false;

        var text = prop.GetString();
        return !string.IsNullOrWhiteSpace(text) &&
               !text.Equals("N/A", StringComparison.OrdinalIgnoreCase) &&
               double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>把 "2200k" / "2M" / "2200000" 统一换算成 kbps。</summary>
    public static double? ParseRateKbps(string rate)
    {
        if (string.IsNullOrWhiteSpace(rate))
            return null;

        var text = rate.Trim().ToLowerInvariant();
        var multiplier = 0.001; // 裸数字按 bps 处理

        if (text.EndsWith('k'))
        {
            multiplier = 1;
            text = text[..^1];
        }
        else if (text.EndsWith('m'))
        {
            multiplier = 1000;
            text = text[..^1];
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value * multiplier
            : null;
    }
}
