Transcode Studio Classic 1.0.0  (Windows x64 / .NET Framework 4.8)
==============================================================

绿色版（免安装）：整个文件夹拷到哪都能跑，双击 TranscodeStudio.exe。

系统要求
--------
- Windows 7 SP1 / 8.1 / 10 / 11，x64。
- .NET Framework 4.8。Windows 10 1903 及以后自带；Win7 SP1 和 Win8.1 需要自己装一次：
  https://dotnet.microsoft.com/download/dotnet-framework/net48
  没装的话双击会提示缺少 Framework，装完重启就能开。

和 WinUI 版的区别
-----------------
功能一样，界面一样是直角深色 Fluent 风格，只是外壳换成 WPF + .NET Framework 4.8，
所以能跑在 Win7 SP1 这种老系统上。窗口标题栏、折叠动画、码率曲线都是自己画的。

自带的组件
----------
- ffmpeg / ffprobe：ffmpeg 9.1 full build（GPLv3，shared 构建），在 ffmpeg\bin 下，
  除了两个 exe 还有一组 av*.dll / sw*.dll，必须整目录保留，缺 dll 打不开。
  程序启动时优先使用这一份，你系统里装没装 ffmpeg 都不影响。
- AviSynth+ 3.7.6 运行时（GPLv2）：avisynth.dll 和 plugins64+ 放在 ffmpeg\bin 旁边，
  用来读取 .avs 脚本。
- 语言文件：i18n\zh-CN.json、i18n\en-US.json。改文案改这里，重启生效。
  删掉这两个文件程序也能开（内置了一份同样的文案）。
- 许可：licenses\ 目录（GPLv3 / GPLv2 / LGPL-2.1 全文）、LICENSE（本项目 MIT）、
  THIRD-PARTY-NOTICES.md、FFMPEG-SOURCE.md（源码获取方式）。

快速上手
--------
1. 输入文件：填源视频的完整路径，或点“浏览”、直接把文件拖进窗口。
2. 输出文件：成品存哪；不写扩展名程序会按编码器自动补。
3. 选预设（例如“诺基亚 N81 · 动画”），点“单次转码”；
   或者“加入队列”攒一批再“开始队列”。
4. 转完会自动校验码率峰值，也可以点“查看码率曲线”看图。
5. 每个参数旁边的 ⓘ 鼠标停一下就有说明。

.avs 打不开怎么办
-----------------
本目录自带的 avisynth.dll 是兜底用；如果还是报错，装一次 AviSynth+ 官方安装包
（https://github.com/AviSynth/AviSynthPlus），它会把 AviSynth 注册到系统，之后一定可用。

卸载
----
安装版：设置 → 应用 → Transcode Studio Classic → 卸载。
绿色版：直接删掉整个文件夹。

源码
----
<在这里填你的 GitHub 仓库地址>

作者 / 许可
-----------
Kaveri ｜ MIT License（Copyright (c) 2026 Kaveri）。
第三方组件的许可见 licenses\ 与 THIRD-PARTY-NOTICES.md。
