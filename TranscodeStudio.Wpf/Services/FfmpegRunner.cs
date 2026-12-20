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
    public struct FfmpegProgress
    {
        public FfmpegProgress(double percent, long frame, double fps, double speed, TimeSpan outTime, TimeSpan? eta)
        {
            Percent = percent;
            Frame = frame;
            Fps = fps;
            Speed = speed;
            OutTime = outTime;
            Eta = eta;
        }

        public double Percent { get; private set; }

        public long Frame { get; private set; }

        public double Fps { get; private set; }

        public double Speed { get; private set; }

        public TimeSpan OutTime { get; private set; }

        public TimeSpan? Eta { get; private set; }
    }

    /// <summary>封装 ffmpeg / ffprobe 的进程调用与进度解析，不依赖任何 UI 类型。</summary>
    public sealed class FfmpegRunner
    {
        public FfmpegRunner(string ffmpegPath, string ffprobePath)
        {
            FfmpegPath = ffmpegPath;
            FfprobePath = ffprobePath;
        }

        public string FfmpegPath { get; private set; }

        public string FfprobePath { get; private set; }

        /// <summary>在程序自带目录、常见位置和 PATH 中定位 ffmpeg / ffprobe。</summary>
        public static void Locate(out string ffmpeg, out string ffprobe)
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;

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
                var candidateFfmpeg = Path.Combine(dir, "ffmpeg.exe");
                var candidateFfprobe = Path.Combine(dir, "ffprobe.exe");

                if (File.Exists(candidateFfmpeg) && File.Exists(candidateFfprobe))
                {
                    ffmpeg = candidateFfmpeg;
                    ffprobe = candidateFfprobe;
                    return;
                }
            }

            ffmpeg = "ffmpeg";
            ffprobe = "ffprobe";
        }

        public TimeSpan? GetDuration(string filePath)
        {
            try
            {
                var psi = CreateInfo(FfprobePath, new[]
                {
                    "-v", "error",
                    "-show_entries", "format=duration",
                    "-of", "default=noprint_wrappers=1:nokey=1",
                    filePath
                });

                using (var proc = Process.Start(psi))
                {
                    if (proc == null)
                        return null;

                    var text = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit();

                    double seconds;
                    return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out seconds)
                        ? TimeSpan.FromSeconds(seconds)
                        : (TimeSpan?)null;
                }
            }
            catch
            {
                return null;
            }
        }

        public int Run(
            IReadOnlyList<string> arguments,
            TimeSpan? totalDuration,
            Action<string> onLog,
            Action<FfmpegProgress> onProgress,
            CancellationToken token)
        {
            var psi = CreateInfo(FfmpegPath, arguments);
            psi.RedirectStandardOutput = true;

            using (var proc = new Process { StartInfo = psi, EnableRaisingEvents = true })
            {
                proc.ErrorDataReceived += (sender, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                        onLog(e.Data);
                };

                proc.Start();
                proc.BeginErrorReadLine();

                var readOutput = Task.Run(() => ReadProgress(proc, totalDuration, onProgress));

                using (token.Register(() => KillTree(proc)))
                {
                    proc.WaitForExit();
                }

                try
                {
                    readOutput.Wait(3000);
                }
                catch
                {
                    // 读取线程收尾失败不影响退出码
                }

                return proc.ExitCode;
            }
        }

        private static void ReadProgress(Process proc, TimeSpan? totalDuration, Action<FfmpegProgress> onProgress)
        {
            long frame = 0;
            double fps = 0;
            double speed = 0;
            var outTime = TimeSpan.Zero;

            try
            {
                string line;
                while ((line = proc.StandardOutput.ReadLine()) != null)
                {
                    var idx = line.IndexOf('=');
                    if (idx <= 0)
                        continue;

                    var key = line.Substring(0, idx).Trim();
                    var value = line.Substring(idx + 1).Trim();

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
                            long us;
                            if (long.TryParse(value, out us))
                                outTime = TimeSpan.FromTicks(us * 10);
                            break;
                        case "out_time_ms":
                            long ms;
                            if (long.TryParse(value, out ms))
                                outTime = TimeSpan.FromMilliseconds(ms);
                            break;
                        case "progress":
                            var percent = 0d;
                            TimeSpan? eta = null;

                            if (totalDuration.HasValue && totalDuration.Value.TotalSeconds > 0)
                            {
                                percent = outTime.TotalSeconds / totalDuration.Value.TotalSeconds * 100;

                                if (percent < 0)
                                    percent = 0;
                                else if (percent > 100)
                                    percent = 100;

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
            }
            catch
            {
                // 进程被杀时管道会断，属于正常取消
            }
        }

        private static ProcessStartInfo CreateInfo(string exe, IEnumerable<string> arguments)
        {
            return new ProcessStartInfo(exe)
            {
                Arguments = ProcArgs.Join(arguments),
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardErrorEncoding = Encoding.UTF8
            };
        }

        /// <summary>.NET Framework 没有 Kill(entireProcessTree)，用 taskkill 连子进程一起收。</summary>
        public static void KillTree(Process proc)
        {
            try
            {
                if (proc == null || proc.HasExited)
                    return;

                try
                {
                    var kill = new ProcessStartInfo("taskkill", "/PID " + proc.Id.ToString(CultureInfo.InvariantCulture) + " /T /F")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };

                    using (var killer = Process.Start(kill))
                    {
                        if (killer != null)
                        {
                            killer.StandardOutput.ReadToEnd();
                            killer.WaitForExit(3000);
                        }
                    }
                }
                catch
                {
                    // taskkill 不可用就直接杀本体
                }

                if (!proc.HasExited)
                    proc.Kill();
            }
            catch
            {
                // 进程已经退出
            }
        }
    }
}
