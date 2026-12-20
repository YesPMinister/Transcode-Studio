using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using TranscodeStudio.Services;

namespace TranscodeStudio.Models;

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

    public TranscodeTask(EncodeProfile profile)
    {
        Profile = profile;
        Title = Path.GetFileName(profile.InputPath);
        Summary = BuildSummary(profile);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public EncodeProfile Profile { get; }

    public string Title { get; }

    public string Summary { get; }

    public TaskState State
    {
        get => _state;
        set
        {
            if (_state == value)
                return;

            _state = value;
            Raise(nameof(State));
            Raise(nameof(StateText));
        }
    }

    public string StateText => State switch
    {
        TaskState.Pending => Localization.T("state.pending"),
        TaskState.Running => Localization.T("state.running"),
        TaskState.Completed => Localization.T("state.completed"),
        TaskState.Failed => Localization.T("state.failed"),
        TaskState.Cancelled => Localization.T("state.cancelled"),
        _ => string.Empty
    };

    public double Progress
    {
        get => _progress;
        set
        {
            if (Math.Abs(_progress - value) < 0.01)
                return;

            _progress = value;
            Raise(nameof(Progress));
        }
    }

    private static string BuildSummary(EncodeProfile p)
    {
        var rate = string.IsNullOrWhiteSpace(p.MaxRate) ? Localization.T("summary.noCap") : p.MaxRate;
        var audio = p.AudioMode switch
        {
            AudioMode.Copy => Localization.T("summary.audioCopy"),
            AudioMode.Mp3 => Localization.F("summary.mp3", p.AudioBitrate),
            _ => Localization.F("summary.aac", p.AudioBitrate)
        };
        var container = p.EffectiveContainer switch
        {
            ContainerKind.Avi => "AVI",
            ContainerKind.Mkv => "MKV",
            _ => "MP4"
        };
        var quality = p.Codec == VideoCodecKind.Xvid
            ? Localization.F("summary.qv", p.Crf.ToString("0.##"))
            : Localization.F("summary.crf", p.Crf.ToString("0.##"));
        var video = p.Codec == VideoCodecKind.Xvid ? "XviD" : $"{p.Preset} · {p.Profile} {p.Level}";

        var geometry = new List<string>();
        if (p.HasScale)
        {
            var w = p.ScaleWidth > 0 ? p.ScaleWidth.ToString() : Localization.T("summary.auto");
            var h = p.ScaleHeight > 0 ? p.ScaleHeight.ToString() : Localization.T("summary.auto");
            geometry.Add(Localization.F("summary.scale", $"{w}×{h}"));
        }

        if (p.HasCrop)
            geometry.Add(Localization.F("summary.crop", $"{p.CropWidth}×{p.CropHeight}"));

        var head = $"{container} · {video} · {quality} · {rate} · {audio}";
        return geometry.Count == 0 ? head : head + " · " + string.Join(" · ", geometry);
    }

    private void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
