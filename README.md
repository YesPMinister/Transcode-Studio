# Transcode Studio

给老机器用的 FFmpeg 转码前端。目标很单纯：把现代视频压成诺基亚 N81、N95、E63、Asha 108 这类设备能流畅播放的 320×240 小片子，顺便把码率峰值卡在播放器能接受的范围内。

作者：**Kaveri**　许可：**MIT**

![界面](docs/screenshot-wpf.png)

## 下载

不想自己编译就去 [Releases](https://github.com/YesPMinister/Transcode-Studio/releases/latest)：

- **安装版** `TranscodeStudio-Classic-1.0.0-setup-win64.exe`：自带 ffmpeg，装完即用
- **绿色版** `...portable-part1of2.zip` + `...part2of2.zip`：两个分卷必须放同一目录，解压 part1

## 两个版本

仓库里有两份独立实现，参数模型（`Models/EncodeProfile.cs`）是共用的同一份文件。

| | Transcode Studio（原版） | Transcode Studio Classic（兼容版） |
|---|---|---|
| 目录 | `TranscodeStudio/` | `TranscodeStudio.Wpf/` |
| 框架 | WinUI 3 + .NET 11（Windows App SDK 1.8） | WPF + .NET Framework 4.8 |
| 系统 | Windows 10 1809 及以上 | Windows 7 SP1 / 8.1 / 10 / 11（x64） |
| 界面 | Fluent 2、亚克力背景、自绘发际线 | 同样是直角 + 深色，但没有亚克力 |
| 状态 | 主力开发版 | 功能对齐，供老系统使用 |

两版都能真实调用 ffmpeg 转码，命令行拼装逻辑完全一致，唯一区别是 UI 技术栈。

## 功能

- 编码器：H.264（libx264）/ XviD（MPEG-4 Part 2）
- 码率控制：CRF / 固定码率 CBR / `maxrate` + `bufsize` 峰值限制
- x264 细节：preset、tune、profile、level、refs、B 帧、关键帧间隔（`-g`，填 1 就是全 I 帧）、加权预测、环路去块滤波开关、x264 高级参数透传
- 缩放、裁剪、去隔行、补帧（`minterpolate`）
- AviSynth 脚本源，附带上采样/降采样、补帧、去噪这类专用选项
- 音轨：AAC / MP3 / 直接复制，可外挂独立音频文件替换原声
- 任务队列 + 并发数、拖拽导入、预设保存为 JSON
- 转完自动用 ffprobe 核对平均/峰值码率，超限会报警
- 逐秒码率曲线图，红点标出峰值位置
- 全部界面文案外置到 `i18n/*.json`，目前有简体中文和 English

## 构建

原版：

```
cd TranscodeStudio
dotnet build -c Release
```

兼容版：

```
cd TranscodeStudio.Wpf
dotnet build -c Release
```

打包（生成安装程序和分卷绿色包，需要 Inno Setup 6 与 7-Zip）：

```
cd TranscodeStudio.Wpf
pwsh -File package.ps1
```

程序运行时会去找 ffmpeg：先看自身目录、再看 `D:\ffmpeg\bin` 之类的常见位置，最后看 PATH。安装包已经把 ffmpeg 一起打进去了。

## 使用说明

- [原版使用说明](docs/使用说明-WinUI3.txt)
- [兼容版使用说明](docs/使用说明-WPF.txt)

两个 txt 与程序里每个问号气泡的内容是同源的，遇到参数不知道填什么先翻这两个文件。

## 第三方组件

本项目本体是 MIT，但调用和分发的 ffmpeg、AviSynth+ 各有自己的许可，详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。发布二进制包时请一并保留那份声明。

## 许可

[MIT](LICENSE) © 2026 Kaveri
