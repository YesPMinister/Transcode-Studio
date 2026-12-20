Transcode Studio 1.0.0  (Windows x64)
=====================================

绿色版（免安装）：整个文件夹拷到哪都能跑，双击 TranscodeStudio.exe。
系统要求：Windows 10 1809（build 17763）或更高，x64。
已自带 .NET 运行时和 Windows App SDK，不用另外装任何运行库。

自带的组件
----------
- ffmpeg / ffprobe：ffmpeg 9.1 full build（GPLv3，shared 构建），在 ffmpeg\bin 下，
  除了两个 exe 还有一组 av*.dll / sw*.dll，必须整目录保留，缺 dll 打不开。
  程序启动时优先使用这一份，你系统里装没装 ffmpeg 都不影响。
- AviSynth+ 3.7.6 运行时（GPLv2）：avisynth.dll 和 plugins64+ 放在
  ffmpeg\bin 旁边，用来读取 .avs 脚本。
- 语言文件：i18n\zh-CN.json、i18n\en-US.json。改文案改这里，重启生效。
- 许可：licenses\ 目录（GPLv3 / GPLv2 / LGPL-2.1 全文）、
  LICENSE（本项目 MIT）、THIRD-PARTY-NOTICES.md、FFMPEG-SOURCE.md（源码获取方式）。

快速上手
--------
1. 输入文件：填源视频的完整路径，或点“浏览”、直接把文件拖进窗口。
2. 输出文件：选好输入后会自动填成 <原文件名>_out.mp4，可手动改。
3. 选预设（例如“诺基亚 N81 · 动画”），点“单次转码”；
   或者“加入队列”攒一批再“开始队列”。
4. 转完会自动校验码率峰值，也可以点“查看码率曲线”看图。

.avs 打不开怎么办
-----------------
本目录自带的 avisynth.dll 是兜底用；如果还是报错，装一次 AviSynth+ 官方安装包
（https://github.com/AviSynth/AviSynthPlus），它会把 AviSynth 注册到系统，之后一定可用。

卸载
----
安装版：设置 → 应用 → Transcode Studio → 卸载。
绿色版：直接删掉整个文件夹。

源码
----
<在这里填你的 GitHub 仓库地址>

作者 / 许可
-----------
Kaveri ｜ MIT License（Copyright (c) 2026 Kaveri）。
第三方组件的许可见 licenses\ 与 THIRD-PARTY-NOTICES.md。
