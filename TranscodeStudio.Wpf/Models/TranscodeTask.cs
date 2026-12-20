using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using TranscodeStudio.Services;

namespace TranscodeStudio.Models
{
    public enum TaskState
    {
        Pending,
        Running,
        Completed,
        Failed,
        Cancelled
    }

    /// <summary>队列中的一条转码任务。属性变更会通知 UI。</summary>
    public sealed class TranscodeTask : INotifyPropertyChanged
    {
        private TaskState _state = TaskState.Pending;
        private double _progress;
        private string _statusLine = string.Empty;

        public TranscodeTask(EncodeProfile profile)
        {
            Profile = profile;
            Title = Path.GetFileName(profile.InputPath);
            Summary = BuildSummary(profile);
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public EncodeProfile Profile { get; private set; }

        public string Title { get; private set; }

        public string Summary { get; private set; }

        public TaskState State
        {
            get { return _state; }
            set
            {
                if (_state == value)
                    return;

                _state = value;
                Raise("State");
                Raise("StateText");
            }
        }

        public string StateText
        {
            get
            {
                switch (State)
                {
                    case TaskState.Pending: return Localization.T("state.pending");
                    case TaskState.Running: return Localization.T("state.running");
                    case TaskState.Completed: return Localization.T("state.completed");
                    case TaskState.Failed: return Localization.T("state.failed");
                    case TaskState.Cancelled: return Localization.T("state.cancelled");
                    default: return string.Empty;
                }
            }
        }

        public double Progress
        {
            get { return _progress; }
            set
            {
                if (Math.Abs(_progress - value) < 0.01)
                    return;

                _progress = value;
                Raise("Progress");
            }
        }

        /// <summary>队列里那一行的进度文字，例如 "45.2% · 12.3x · 剩 00:12"。</summary>
        public string StatusLine
        {
            get { return _statusLine; }
            set
            {
                if (_statusLine == value)
                    return;

                _statusLine = value ?? string.Empty;
                Raise("StatusLine");
            }
        }

        private static string BuildSummary(EncodeProfile p)
        {
            var rate = string.IsNullOrWhiteSpace(p.MaxRate) ? Localization.T("summary.noCap") : p.MaxRate;
            var audio = AudioSummary(p);
            var container = ContainerText(p.EffectiveContainer);

            string quality;

            if (p.Rate == RateMode.Cbr)
                quality = Localization.F("summary.cbr", p.TargetRate);
            else
                quality = p.Codec == VideoCodecKind.Xvid
                    ? Localization.F("summary.qv", p.Crf.ToString("0.##"))
                    : Localization.F("summary.crf", p.Crf.ToString("0.##"));

            var video = p.Codec == VideoCodecKind.Xvid
                ? "XviD"
                : p.Preset + " · " + p.Profile + " " + p.Level;

            var geometry = new List<string>();

            if (p.HasScale)
            {
                var w = p.ScaleWidth > 0 ? p.ScaleWidth.ToString() : Localization.T("summary.auto");
                var h = p.ScaleHeight > 0 ? p.ScaleHeight.ToString() : Localization.T("summary.auto");
                geometry.Add(Localization.F("summary.scale", w + "×" + h));
            }

            if (p.HasCrop)
                geometry.Add(Localization.F("summary.crop", p.CropWidth + "×" + p.CropHeight));

            var head = container + " · " + video + " · " + quality + " · " + rate + " · " + audio;

            return geometry.Count == 0 ? head : head + " · " + string.Join(" · ", geometry);
        }

        private static string AudioSummary(EncodeProfile p)
        {
            switch (p.AudioMode)
            {
                case AudioMode.Copy: return Localization.T("summary.audioCopy");
                case AudioMode.Mp3: return Localization.F("summary.mp3", p.AudioBitrate);
                default: return Localization.F("summary.aac", p.AudioBitrate);
            }
        }

        private static string ContainerText(ContainerKind kind)
        {
            switch (kind)
            {
                case ContainerKind.Avi: return "AVI";
                case ContainerKind.Mkv: return "MKV";
                default: return "MP4";
            }
        }

        private void Raise(string name)
        {
            var handler = PropertyChanged;

            if (handler != null)
                handler(this, new PropertyChangedEventArgs(name));
        }
    }
}
