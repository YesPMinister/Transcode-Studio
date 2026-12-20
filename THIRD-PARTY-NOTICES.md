# 第三方组件与许可声明

Transcode Studio 本体以 **MIT License** 发布（见 `LICENSE`），作者 Kaveri，Copyright (c) 2026 Kaveri。下面列出它用到的外部组件，以及各自的许可。

## 一、编译期依赖（随程序一起编译/构建）

| 组件 | 版本 | 许可 | 说明 |
|---|---|---|---|
| .NET 运行时 / SDK | 11 | MIT | © .NET Foundation and Contributors，self-contained 发布已内含 |
| Windows App SDK | 1.8 | MIT | © Microsoft Corporation，self-contained 发布已内含 |
| Microsoft.Windows.SDK.BuildTools | 10.0.28000.1721 | Microsoft Windows SDK 许可条款（构建期工具，不随成品再分发） | 仅编译时使用 |

## 二、运行期使用的外部程序

程序本身**不链接、不打包**下列二进制到代码里（仓库里没有它们），只是用命令行启动独立进程，因此它们的许可不会传染到本项目的 MIT 上。

但**官方发行的安装包 / 绿色版 zip 里附带**了这些二进制，以便开箱即用。附带分发属于“随包分发 GPL 程序”，必须一起满足 GPL：

| 程序 | 随包版本 | 许可 | 用途 |
|---|---|---|---|
| FFmpeg / ffprobe | gyan.dev `9.1-full_build-shared`（`--enable-gpl --enable-version3`） | **GPLv3** | 转码、码率分析 |
| x264（libx264，编入 FFmpeg 二进制） | 同上 | GPLv2 | H.264 编码 |
| Xvid（libxvid / mpeg4，编入 FFmpeg 二进制） | 同上 | GPLv2 | MPEG-4 Part 2 编码 |
| LAME（libmp3lame，编入 FFmpeg 二进制） | 同上 | LGPL-2.1 | MP3 编码 |
| AviSynth+ | 3.7.6（`avisynth.dll` + `plugins64+`） | GPLv2 | 读取 `.avs` 脚本（可选） |
| Microsoft Visual C++ 运行库 | 与系统一致的 app-local 副本 | 微软可再分发组件条款 | WinUI 运行所需 |

随包的合规文件（在发行包内）：

- `licenses\gpl-3.0.txt`、`licenses\gpl-2.0.txt`、`licenses\lgpl-2.1.txt`：许可全文
- `FFMPEG-SOURCE.md`：ffmpeg / x264 / Xvid / LAME 的对应源码地址，以及三年有效的书面源码提供承诺

### 分发时的注意

- 从源码自行构建、只发自己编的 `TranscodeStudio.exe`：不承担 GPL 义务（除非你也附带了上面的二进制）。
- 分发附带 ffmpeg 的安装包：保持 `licenses\` 与 `FFMPEG-SOURCE.md` 完整，不要删除，也不要在发行条款里给接收者加额外限制。
- gyan 的 full build 是 **GPLv3**（不是 LGPL），别误当成 LGPL 版本分发。


## 三、界面素材

- 字体与图标字形来自系统自带的 Segoe UI / Segoe Fluent Icons，未随项目打包字体文件。
- 界面配色遵循 Fluent 2 设计语言，未使用需授权的第三方素材。

## 四、说明

以上信息按当前代码状态整理（2026-12）。若之后新增 NuGet 包或外部工具，请在此文件补一行。

