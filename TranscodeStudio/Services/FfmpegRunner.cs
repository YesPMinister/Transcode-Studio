using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace TranscodeStudio.Services;

public readonly record struct FfmpegProgress(
    double Percent,
    long Frame,
    double Fps,
    double Speed,
    TimeSpan OutTime,
    TimeSpan? Eta);

/// <summary>封装 ffmpeg / ffprobe 的进程调用与进度解析，不依赖任何 UI 类型。</summary>
public sealed class FfmpegRunner
{
    public FfmpegRunner(string ffmpegPath, string ffprobePath)
    {
        FfmpegPath = ffmpegPath;
        FfprobePath = ffprobePath;
    }

    public string FfmpegPath { get; }

    public string FfprobePath { get; }

    /// <summary>在程序自带目录、常见位置和 PATH 中定位 ffmpeg / ffprobe。</summary>
    public static (string ffmpeg, string ffprobe) Locate()
    {
        var baseDir = AppContext.BaseDirectory;

        var candidates = new[]
        {
            // 绿色版 / 安装版自带的那份优先
            Path.Combine(baseDir, "ffmpeg", "bin"),
            Path.Combine(baseDir, "ffmpeg"),
            baseDir,
            @"D:\ffmpeg\bin",
            @"C:\ffmpeg\bin",
            @"D:\Program Files\ffmpeg\bin",
            @"C:\Program Files\ffmpeg\bin"
        };

        foreach (var dir in candidates)
        {
            var ffmpeg = Path.Combine(dir, "ffmpeg.exe");
            var ffprobe = Path.Combine(dir, "ffprobe.exe");
            if (File.Exists(ffmpeg) && File.Exists(ffprobe))
                return (ffmpeg, ffprobe);
        }

        return ("ffmpeg", "ffprobe");
    }

    public async Task<TimeSpan?> GetDurationAsync(string filePath, CancellationToken token = default)
    {
        var psi = new ProcessStartInfo(FfprobePath)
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
                     "-show_entries", "format=duration",
                     "-of", "default=noprint_wrappers=1:nokey=1",
                     filePath
                 })
        {
            psi.ArgumentList.Add(arg);
        }

        try
        {
            using var proc = Process.Start(psi);
            if (proc is null)
                return null;

            var text = await proc.StandardOutput.ReadToEndAsync(token);
            await proc.WaitForExitAsync(token);

            return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
                ? TimeSpan.FromSeconds(seconds)
                : null;
        }
        catch
        {
            return null;
        }
    }

    public async Task<int> RunAsync(
        IReadOnlyList<string> arguments,
        TimeSpan? totalDuration,
        Action<string> onLog,
        Action<FfmpegProgress> onProgress,
        CancellationToken token)
    {
        var psi = new ProcessStartInfo(FfmpegPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var arg in arguments)
            psi.ArgumentList.Add(arg);

        using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };

        var exitTcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        proc.Exited += (_, _) => exitTcs.TrySetResult(proc.ExitCode);

        proc.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
                onLog(e.Data);
        };

        proc.Start();
        proc.BeginErrorReadLine();

        using var registration = token.Register(() =>
        {
            try
            {
                if (!proc.HasExited)
                    proc.Kill(entireProcessTree: true);
            }
            catch
            {
                // 进程已经退出
            }
        });

        var readTask = Task.Run(async () =>
        {
            long frame = 0;
            double fps = 0;
            double speed = 0;
            var outTime = TimeSpan.Zero;

            while (true)
            {
                var line = await proc.StandardOutput.ReadLineAsync(CancellationToken.None);
                if (line is null)
                    break;

                var idx = line.IndexOf('=');
                if (idx <= 0)
                    continue;

                var key = line[..idx].Trim();
                var value = line[(idx + 1)..].Trim();

                switch (key)
                {
                    case "frame":
                        long.TryParse(value, out frame);
                        break;
                    case "fps":
                        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out fps);
                        break;
                    case "speed":
                        double.TryParse(value.TrimEnd('x'), NumberStyles.Float, CultureInfo.InvariantCulture, out speed);
                        break;
                    case "out_time_us":
                        if (long.TryParse(value, out var us))
                            outTime = TimeSpan.FromTicks(us * 10);
                        break;
                    case "out_time_ms":
                        if (long.TryParse(value, out var ms))
                            outTime = TimeSpan.FromMilliseconds(ms);
                        break;
                    case "progress":
                        var percent = 0d;
                        TimeSpan? eta = null;

                        if (totalDuration is { TotalSeconds: > 0 })
                        {
                            percent = Math.Clamp(outTime.TotalSeconds / totalDuration.Value.TotalSeconds * 100, 0, 100);

                            if (speed > 0.01)
                            {
                                var remain = totalDuration.Value - outTime;
                                if (remain > TimeSpan.Zero)
                                    eta = TimeSpan.FromSeconds(remain.TotalSeconds / speed);
                            }
                        }

                        onProgress(new FfmpegProgress(percent, frame, fps, speed, outTime, eta));
                        break;
                }
            }
        });

        var exitCode = await exitTcs.Task;
        await readTask;

        return exitCode;
    }
}
