# Transcode Studio

An FFmpeg front-end for old phones. It takes modern video and turns it into 320×240 clips that a Nokia N81, N95, E63 or Asha 108 can actually play, with the bitrate peak kept under whatever the player can swallow.

Author: **Kaveri** — License: **MIT**

## Download

Don't want to build it? Grab a binary from [Releases](https://github.com/YesPMinister/Transcode-Studio/releases/latest) — both builds ship there:

| Build | Installer | Portable | OS |
|---|---|---|---|
| Main (WinUI 3) | `TranscodeStudio-1.0.0-setup-x64.exe` | `TranscodeStudio-1.0.0-win-x64-portable.zip` | Win10 1809+ |
| Classic (WPF) | `TranscodeStudio-Classic-1.0.0-setup-win64.exe` | `TranscodeStudio-Classic-1.0.0-win64-portable.zip` | Win7 SP1+ |

The portable zips are extract-and-run, nothing written to the registry; the installers bundle ffmpeg and work right after install.

## AI-generated content disclosure

The source code, UI strings, i18n files, documentation and release notes in this repository were for the most part generated and iterated by an AI (Doubao) under **Kaveri**'s direction, review and real-device testing. Kaveri defined the requirements, made the parameter trade-offs, verified every change on real hardware (including actual Nokia phones) and decided what stayed. The AI wrote the code, assembled the ffmpeg command lines, reworked the UI and maintained the docs. Expect accordingly AI-flavoured code and reasoning if you fork it.

## Two builds

Both share the same parameter model (`Models/EncodeProfile.cs`).

| | Transcode Studio | Transcode Studio Classic |
|---|---|---|
| Folder | `TranscodeStudio/` | `TranscodeStudio.Wpf/` |
| Stack | WinUI 3 + .NET 11 (Windows App SDK 1.8) | WPF + .NET Framework 4.8 |
| OS | Windows 10 1809 or later | Windows 7 SP1 / 8.1 / 10 / 11 (x64) |
| Look | Fluent 2, acrylic, custom title bar | Same square, dark layout, no acrylic |

## Features

- H.264 (libx264) and XviD (MPEG-4 Part 2)
- CRF, constant bitrate (CBR), or `maxrate` + `bufsize` peak limiting
- x264 details: preset, tune, profile, level, refs, B-frames, keyframe interval (`-g`, set 1 for true all-intra), weighted prediction, in-loop deblocking toggle, raw x264 params
- Scaling, cropping, deinterlacing, frame interpolation (`minterpolate`)
- AviSynth script input with its own resize / interpolate / denoise options
- Audio: AAC, MP3 or stream copy, plus an optional external audio file
- Job queue with concurrency, drag-and-drop import, presets stored as JSON
- Automatic ffprobe verification of average and peak bitrate after each run
- Per-second bitrate chart with the peak marked
- All UI text lives in `i18n/*.json` (Simplified Chinese and English)

## Build

```
cd TranscodeStudio
dotnet build -c Release
```

```
cd TranscodeStudio.Wpf
dotnet build -c Release
```

Packaging scripts (`package.ps1`) need Inno Setup 6 and 7-Zip.

## Docs

- [WinUI 3 manual](docs/使用说明-WinUI3.txt) (Chinese)
- [WPF manual](docs/使用说明-WPF.txt) (Chinese)

## Third-party

ffmpeg and AviSynth+ carry their own licenses — see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## License

[MIT](LICENSE) © 2026 Kaveri
