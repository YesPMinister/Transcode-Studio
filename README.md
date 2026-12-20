# Transcode Studio

给老机器用的 FFmpeg 转码前端。目标很单纯：把现代视频压成诺基亚 N81、N95、E63、Asha 108 这类设备能流畅播放的 320×240 小片子，顺便把码率峰值卡在播放器能接受的范围内。

作者：**Kaveri**　许可：**MIT**

![界面](docs/screenshot-wpf.png)

## 下载

不想自己编译就去 [Releases](https://github.com/YesPMinister/Transcode-Studio/releases/latest)，两个版本都有成品：

| 版本 | 安装版 | 绿色版 | 系统 |
|---|---|---|---|
| 主力（WinUI 3） | `TranscodeStudio-1.0.0-setup-x64.exe` | `TranscodeStudio-1.0.0-win-x64-portable.zip` | Win10 1809+ |
| Classic（WPF） | `TranscodeStudio-Classic-1.0.0-setup-win64.exe` | `TranscodeStudio-Classic-1.0.0-win64-portable.zip` | Win7 SP1+ |

绿色版解压即用，不写注册表；安装版自带 ffmpeg，装完直接能跑。

## AI 生成声明

本仓库的源码、界面文案、i18n 文本、文档和发布说明，主体由 AI（豆包 / Doubao）在 **Kaveri** 的指令、评审和实机验证下生成并迭代。分工是：Kaveri 定需求、定参数取舍、在真机和诺基亚上验证结果并决定每一处改动的去留；AI 负责写代码、拼 ffmpeg 命令行、改界面和补文档。因此代码风格和判断依据会带有明显的 AI 痕迹，二次开发时请按需自行复核。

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
