# FFmpeg / ffprobe 源码获取说明（GPLv3 合规）

本发行包内的 `ffmpeg\bin\ffmpeg.exe`、`ffmpeg\bin\ffprobe.exe` 及同目录的
`avcodec-63.dll`、`avformat-63.dll`、`avutil-61.dll`、`avfilter-12.dll`、
`avdevice-63.dll`、`swscale-10.dll`、`swresample-7.dll` 为第三方构建：

- 版本：**ffmpeg 9.1-full_build-shared**（shared 构建：exe 本体只有几百 KB，
  实际功能代码在上述同目录动态库中，缺一不可，请不要单独拷走 exe）
- 来源：gyan.dev 的 Windows 构建（`--enable-gpl --enable-version3`，即 **GPLv3**）
- 构建说明与脚本：https://www.gyan.dev/ffmpeg/builds/ ，https://github.com/GyanD/codexffmpeg

## 对应源码

- FFmpeg 9.1：https://ffmpeg.org/releases/ffmpeg-9.1.tar.xz
  （镜像：https://github.com/FFmpeg/FFmpeg 的 `n9.1` 标签）
- 其中编入的第三方库同样开源，主要几个：
  - x264 — GPLv2 — https://code.videolan.org/videolan/x264
  - Xvid — GPLv2 — https://labs.xvid.com/source/
  - LAME — LGPL-2.1 — https://lame.sourceforge.io/
- 完整编译开关可以运行 `ffmpeg -buildconf` 查看。

## 书面承诺

依据 GPLv3 第 6 条，本项目对上述二进制的**对应源码**提供书面承诺：
自本版本发布之日起三年内，任何收到本程序的自然人或组织，都可以通过
**<填你的邮箱或仓库 issue 地址>** 索取完整源码副本，
我们只收取介质与邮寄的成本费用；你也可以直接使用上面列出的官方链接自行下载。

## 许可全文

见同目录：
- `gpl-3.0.txt` — GNU GPL v3，适用于 ffmpeg/ffprobe 及本包的该部分
- `gpl-2.0.txt` — GNU GPL v2，适用于 x264、Xvid、AviSynth+
- `lgpl-2.1.txt` — GNU LGPL v2.1，适用于 LAME
