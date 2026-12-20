using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace TranscodeStudio.Services;

/// <summary>
/// 界面文案的单一入口。所有对用户可见的文字都在这里按 key 取，源码里不写死中文。
/// 语言由 %LOCALAPPDATA%\TranscodeStudio\settings.json 的 language 决定，
/// 对应 exe 目录下 i18n\&lt;语言&gt;.json；文件不存在时自动落一份（内容 = 内置默认文本），改完重启生效。
/// XAML 那边用 Tag="key" 声明，加载后由 ApplyTo 统一填文字。
/// </summary>
public static class Localization
{
    /// <summary>内置默认文本（zh-CN）。既是兜底，也是生成语言文件的模板。</summary>
    private static readonly Dictionary<string, string> Defaults = new(StringComparer.OrdinalIgnoreCase)
    {
        // ── 顶层与分组 ──
        ["tip.bar"] = "鼠标停在 ⓘ 上可以看参数说明",
        ["group.input"] = "输入",
        ["group.video"] = "视频",
        ["group.picture"] = "画面",
        ["group.avs"] = "AviSynth 处理",
        ["group.audio"] = "音频",
        ["group.advanced"] = "高级",

        // ── 预设 ──
        ["preset.placeholder"] = "选择预设",
        ["preset.custom"] = "自定义",
        ["preset.n81.anim"] = "诺基亚 N81 · 动画",
        ["preset.n81.real"] = "诺基亚 N81 · 真人",
        ["preset.n81.xvid.anim"] = "诺基亚 N81 · XviD 动画",
        ["preset.n81.xvid.real"] = "诺基亚 N81 · XviD 真人",
        ["preset.generic.h264"] = "通用 H.264 高质量",
        ["preset.small720p"] = "小体积 720p",
        ["hint.preset"] = "一套打包好的参数。选内置预设或你自己保存过的，下面的参数会自动填好。",
        ["btn.savePreset"] = "保存预设",
        ["hint.savePreset"] = "把当前面板上的所有参数存成一个预设。只存参数，不存输入输出路径。",
        ["btn.deletePreset"] = "删除预设",
        ["hint.deletePreset"] = "删除你自己保存的预设。内置的四条删不掉。",

        // ── 输入组 ──
        ["label.sourceType"] = "源类型",
        ["hint.sourceType"] = "普通视频：直接读视频文件。AviSynth 脚本：读 .avs 文件，脚本里可以先裁剪、缩放、去噪，使用比较先进的降采样算法，再把画面交给 ffmpeg。",
        ["item.source.video"] = "普通视频",
        ["item.source.avs"] = "AviSynth 脚本",
        ["label.input"] = "输入文件",
        ["hint.input"] = "填输入视频的完整文件路径（带盘符和扩展名）。可以直接粘贴、点“浏览”，或把文件拖进窗口。",
        ["ph.input"] = "完整路径，如 D:\\video\\a.mp4",
        ["label.audioSource"] = "音频源",
        ["hint.audioSource"] = "填音频文件的完整路径，用来顶掉原视频的声音。留空就用原视频自带音轨。",
        ["ph.audioSource"] = "音频文件路径，可留空",
        ["label.output"] = "输出文件",
        ["hint.output"] = "填输出文件的完整路径，不是文件夹。选好输入或拖进文件时会自动填成 同目录\\原名_out.<扩展名>，要改名或换目录就在这儿改；不写扩展名会按上面选的容器自动补。",
        ["ph.output"] = "完整输出路径，选好输入会自动填",
        ["btn.browse"] = "浏览",
        ["btn.saveAs"] = "另存为",

        // ── 视频组 ──
        ["label.codec"] = "编码器",
        ["hint.codec"] = "H.264 (x264) 压缩效率高，同码率下一般画质更高，但要播放器支持，推荐使用Coreplayer播放（Coreplayer不支持有GPU的诺基亚设备硬件加速解码H.264）；XviD 即 MPEG-4 Part 2，在有硬件加速解码（GPU）的诺基亚机型上表现一般更好，一般封成 AVI + MP3的封装。",
        ["item.codec.h264"] = "H.264 (x264)",
        ["item.codec.xvid"] = "XviD (MPEG-4)",
        ["label.container"] = "容器",
        ["hint.container"] = "MP4：H.264 的正经户口，老设备也认；AVI：XviD 的经典组合，解复用最简单、最省 CPU；MKV：什么都装得下，但老机器基本不认。换编码器时会自动拨到推荐组合，之后你自己改的不会被覆盖。",
        ["item.container.mp4"] = "MP4（.mp4）",
        ["item.container.avi"] = "AVI（.avi）",
        ["item.container.mkv"] = "MKV（.mkv）",
        ["label.x264preset"] = "preset",
        ["hint.x264preset"] = "编码速度档位：ultrafast 处理视频最快，视频体积比较大，veryslow 处理视频慢，视频体积比较小。越慢只是电脑花的时间更多，视频画质不会有太大变化（一般来说）。选placebo的点完转码之后可以去睡觉了。",
        ["label.tune"] = "tune",
        ["hint.tune"] = "按画面内容微调。animation 适合动画（线条、平涂色块），film 适合真人影片，grain 保留颗粒，none 不加特调。",
        ["label.profile"] = "profile",
        ["hint.profile"] = "H.264 规范档位。baseline 最兼容（没有 B 帧和 CABAC），绝大多数诺基亚的推荐选项；main / high 压缩效率高，但对诺基亚是酷刑，绝对不建议选这两个",
        ["label.level"] = "level",
        ["hint.level"] = "H.264 等级，限制分辨率和帧率的组合。3.1支持320*240@60fps，大约可以到 720×576，这是推荐的值。规格太高一部分播放器可能提示不支持的文件！！！1080p 需要 4.0（放这东西的诺基亚也是遭老罪了）。选 auto 让 ffmpeg 自己判断。",
        ["label.crf"] = "CRF",
        ["hint.crf"] = "恒定质量，范围 0–51，数字越小画质越好、码率越大、文件越大。18 接近视觉无损，23 是常见默认，28 以上明显发糊。",
        ["label.qv"] = "q:v",
        ["hint.qv"] = "XviD 的量化档位，1–31，数字越小画质越好、文件越大。3–4 画质优先，6 左右体积明显变小，8 以上开始糊。",
        ["label.threads"] = "线程",
        ["hint.threads"] = "给 ffmpeg 和 x264 分配的线程数。填 0 让它自己决定；要手动输入就填 CPU 逻辑线程数，比如 16。",
        ["label.maxrate"] = "maxrate",
        ["hint.maxrate"] = "码率上限，限制瞬时码率。当视频整体流畅，播放到某一个部分卡顿时可以尝试调整此项。具体怎么调还是去问AI吧；留空就只按 CRF 走，不限制峰值。",
        ["ph.maxrate"] = "2200k 或留空",
        ["label.rate"] = "码率控制",
        ["hint.rate"] = "恒定质量：只给一个质量档位，编码器自己决定每段用多少码率——画面简单就省、复杂就多给，平均码率不可预测。固定码率：把码率压在目标值附近，文件体积可算、老设备播放更稳，代价是简单画面浪费码率、复杂画面画质被压。诺基亚上卡顿又不想一遍遍调 maxrate，直接换 CBR 更省事。",
        ["item.rate.quality"] = "恒定质量（CRF / q:v）",
        ["item.rate.cbr"] = "固定码率（CBR）",
        ["label.targetRate"] = "目标码率",
        ["hint.targetRate"] = "只在固定码率模式下生效：整段视频的平均码率，写 800k / 1200k 这种格式。数字越大越清楚、文件越大。N81 峰值红线约 2600 kbps，目标码率建议别超过 2200k；动画 800k～1200k 已经很够。留空就按 800k 走。",
        ["ph.targetRate"] = "800k",
        ["label.bufsize"] = "bufsize",
        ["hint.bufsize"] = "VBV 缓冲区，决定允许码率高峰持续多久。一般取 maxrate 的 0.5–1 倍。越小码率限制越紧、复杂画面越容易掉画质；越大码率限制越宽松。",
        ["ph.bufsize"] = "1300k 或留空",
        ["label.refs"] = "refs",
        ["hint.refs"] = "参考帧数量。越多压缩越省体积，但解码占用更多内存，诺基亚一般用 1。填 0 就是全 I 帧（每个帧都是关键帧，能随便跳转但体积会明显变大）。改到0要做好视频体积爆炸的准备",
        ["label.bframes"] = "bframes",
        ["hint.bframes"] = "B 帧数量。越多压缩越好，文件体积越小，但增加编码和解码负担。诺基亚强烈建议填0。baseline 必须填 0。",
        ["label.color"] = "色彩",
        ["hint.color"] = "给输出的视频打色彩空间标记，不重新采样颜色。标错可能会让播放器显示偏色。极其古老的动画才使用 BT.601，几乎绝大多数的视频使用 BT.709。",
        ["item.color.bt709"] = "BT.709",
        ["item.color.bt601"] = "BT.601",
        ["item.color.none"] = "不标记",
        ["label.x264"] = "x264",
        ["hint.x264"] = "直接透传给 x264 的高级参数。aq-mode=3 让平涂区域更干净，psy-rd 保留线条细节，deblock 负值减弱磨皮。不懂就默认或者询问AI大人。",
        ["ph.x264"] = "aq-mode=3:psy-rd=1.0,0.15:deblock=-3,-3",

        // ── 画面组（缩放 / 裁剪，走 ffmpeg 自带滤镜）──
        ["label.scaleW"] = "缩放宽",
        ["label.scaleH"] = "缩放高",
        ["hint.scale"] = "输出分辨率。填 0 表示这一边按原比例自动算（相当于 -2），所以只想定宽度就把高度留 0。两边都填 0 就不缩放。",
        ["ph.scaleW"] = "320 或 0",
        ["ph.scaleH"] = "240 或 0",
        ["label.scaleFlags"] = "缩放算法",
        ["hint.scaleFlags"] = "缩放的采样算法。lanczos 最锐利（默认，适合线条动画）；bicubic 柔和一点、速度适中；bilinear 最容易算；neighbor 是最近邻，像素块硬边，适合整数倍放大；area 适合缩小。",
        ["label.cropW"] = "裁剪宽",
        ["hint.crop"] = "从画面中间裁一块出来再编码，用来切掉黑边或台标。宽高必须同时填（都是像素，建议填偶数）。都填 0 就是不裁剪。注意裁剪发生在缩放之前，坐标按原画面算。",
        ["label.cropH"] = "裁剪高",
        ["ph.crop"] = "像素，0 = 不裁",
        ["label.cropX"] = "裁剪 X",
        ["label.cropY"] = "裁剪 Y",
        ["ph.cropXY"] = "左上角起点",
        ["item.scaleflags.lanczos"] = "lanczos（最锐利）",
        ["item.scaleflags.bicubic"] = "bicubic（均衡）",
        ["item.scaleflags.bilinear"] = "bilinear（最快）",
        ["item.scaleflags.neighbor"] = "neighbor（硬像素）",
        ["item.scaleflags.area"] = "area（适合缩小）",
        ["label.interp"] = "目标帧率",
        ["hint.interp"] = "把画面补到指定帧率，比如 24 → 30。0 是不补。帧率越高动作越顺，但码率和解码压力跟着涨；320×240 在 level 3.1 下最高 60fps，再高老播放器直接不认。",
        ["ph.interp"] = "0 = 不补，如 30",
        ["label.interpMode"] = "补帧算法",
        ["hint.interpMode"] = "运动补偿（mci）：真的算出中间帧，动作顺滑，但慢得离谱，补一次可能比转码本身还久；混合（blend）：相邻帧叠一起，快得多，快速运动会有重影。补帧后的画面对诺基亚解码更吃力，谨慎用。",
        ["item.interp.mci"] = "运动补偿（慢、顺滑）",
        ["item.interp.blend"] = "混合（快、有重影）",

        // ── AviSynth 处理组 ──
        ["tip.avsOnly"] = "只对 AviSynth 脚本源生效",
        ["hint.avsGroup"] = "这几项是往你的 .avs 后面追加滤镜实现的，只在源类型选“AviSynth 脚本”时可用。需要用到的滤镜都是 AviSynth 自带的，不用装插件。",
        ["label.deinterlace"] = "去隔行",
        ["hint.deinterlace"] = "老动画常见隔行扫描，直接编码会留下横向细梳。丢场：每帧扔掉一半行，高度减半，速度最快，画面会变矮一半（一般后面配缩放拉回来）。Bob：先插值成双倍帧率再取一半，保留完整高度，画面更平滑，但更容易让老机器吃力。",
        ["item.deint.none"] = "不处理",
        ["item.deint.discard"] = "丢场（高度减半）",
        ["item.deint.bob"] = "Bob（保留高度）",
        ["label.denoise"] = "降噪",
        ["hint.denoise"] = "按时间轴方向比较相邻帧去掉随机噪点，共 1–3 档，越大越狠。噪点少了码率能省一大截，但太高会拖影、动作发糊。0 是关。",
        ["label.sharpen"] = "锐化",
        ["hint.sharpen"] = "0–1 之间的小数，0 是关。轻微锐化能让被压缩糊掉的线条回来一点，开太大边缘会出现白边和噪点，动画一般 0.2–0.5 就够。",
        ["label.avsResize"] = "降采样",
        ["hint.avsResize"] = "用 AviSynth 自带的缩放滤镜缩小画面，在 16bit 精度里算，比 ffmpeg 的 swscale 干净，缩得很小（如 176×144）时差别最明显。目标宽高必须都填，都填 0 就是不启用；启用后 ffmpeg 那边的“缩放宽高”会被跳过，不会缩放两遍。",
        ["item.avsResize.off"] = "不处理（交给 ffmpeg）",
        ["label.avsResizeW"] = "目标宽",
        ["label.avsResizeH"] = "目标高",
        ["ph.avsResize"] = "像素，0 = 不启用",

        // ── 音频组 ──
        ["label.audioMode"] = "方式",
        ["hint.audioMode"] = "复制：音轨直接复制，最快、不改变质量，但部分视频的格式可能不被老播放器支持（如部分含杜比全景声的视频）；AAC：重新编码，能改码率但会有二次损失，H.264 + MP4 的常规选择；MP3：AVI 里的老搭档，ARM11 那代解起来最省 CPU。",
        ["item.audio.aac"] = "AAC 重编码",
        ["item.audio.copy"] = "直接复制音轨",
        ["item.audio.mp3"] = "重编码为MP3",
        ["label.audioBitrate"] = "码率",
        ["hint.audioBitrate"] = "重编码时的音频码率，AAC 和 MP3 共用。128k 是推荐的选择，音质和解码压力兼顾，96k 音质稍差，64k 只适合语音。选“复制”时这一项不生效。",
        ["ph.audioBitrate"] = "128k",

        // ── 高级组 ──
        ["label.extraArgs"] = "附加参数（按空格拆分，可加引号）",
        ["hint.extraArgs"] = "追加到 ffmpeg 命令里的参数，原样生效，例如 -vf scale=720:-2。写错会让转码直接失败。",
        ["ph.extraArgs"] = "-x264opts ... / -vf ...",
        ["check.verify"] = "转码完成后用 ffprobe 校验码率峰值",
        ["hint.verify"] = "转完自动分析一遍视频，报告平均码率和峰值码率，并跟 maxrate 比较，超出峰值码率标准会提示。",
        ["label.concurrency"] = "并发数",
        ["hint.concurrency"] = "最大同时进行的任务数。设为1就是排队一个个来。建议当视频分辨率都很小、preset 很快，电脑的CPU占用不高时才调高。",
        ["ph.concurrency"] = "1 = 串行",
        ["btn.copyCmd"] = "复制完整命令",
        ["hint.copyCmd"] = "把当前参数拼成的 ffmpeg 命令行复制到剪贴板，方便自己调试。",
        ["btn.chart"] = "查看码率曲线",
        ["hint.chart"] = "画出输出文件每秒码率曲线，红色虚线是上限，红点是峰值位置。只对已存在的文件有效。",

        // ── 队列与底部按钮 ──
        ["label.queue"] = "任务队列",
        ["btn.addQueue"] = "加入队列",
        ["hint.addQueue"] = "把当前面板参数存成一条任务，不立刻开始。多个文件拖进来时会自动全部加入。",
        ["btn.startQueue"] = "开始队列",
        ["hint.startQueue"] = "按队列顺序把还没跑的任务全部跑完。",
        ["btn.removeSelected"] = "移除选中",
        ["hint.removeSelected"] = "从队列里删掉选中的那一条，不影响已生成的文件。",
        ["btn.clearQueue"] = "清空队列",
        ["hint.clearQueue"] = "清空整个队列。正在运行时不能清空。",
        ["btn.start"] = "单次转码",
        ["hint.start"] = "立刻用当前面板参数转当前这一个文件，不进队列。",
        ["btn.stop"] = "停止",
        ["hint.stop"] = "终止正在跑的 ffmpeg 进程，未开始的任务会保留。",
        ["btn.openFolder"] = "打开输出目录",
        ["hint.openFolder"] = "在资源管理器里打开输出文件所在文件夹。",
        ["btn.clearLog"] = "清空日志",
        ["hint.clearLog"] = "只清界面上的日志，不影响文件。",
        ["status.ready"] = "就绪",
        ["drop.hint"] = "松手导入视频 / AVS 脚本 / 音频",
        ["drag.caption"] = "导入",

        // ── 任务状态与摘要 ──
        ["state.pending"] = "排队中",
        ["state.running"] = "运行中",
        ["state.completed"] = "已完成",
        ["state.failed"] = "失败",
        ["state.cancelled"] = "已取消",
        ["summary.noCap"] = "无封顶",
        ["summary.audioCopy"] = "音轨复制",
        ["summary.aac"] = "AAC {0}",
        ["summary.mp3"] = "MP3 {0}",
        ["summary.crf"] = "CRF {0}",
        ["summary.qv"] = "q:v {0}",
        ["summary.scale"] = "缩放 {0}",
        ["summary.crop"] = "裁剪 {0}",
        ["summary.auto"] = "自动",

        // ── 启动与日志 ──
        ["msg.ffmpegMissing"] = "未找到 ffmpeg（请确认 PATH 或 D:\\ffmpeg\\bin）",
        ["log.hello"] = "就绪。选择输入后点“单次转码”，或先“加入队列”再批量跑。",
        ["log.batchStart"] = "───── 开始，共 {0} 条任务，并发 {1} ─────",
        ["log.cancelled"] = "已取消。",
        ["log.done"] = "───── 完成：{0}（{1} MB）─────",
        ["log.failed"] = "───── 失败：ffmpeg 退出码 {0} ─────",
        ["log.importFail"] = "导入失败：{0}",
        ["log.verifyStart"] = "───── 校验码率 ─────",
        ["log.verifySkip"] = "ffprobe 读取失败，跳过校验。",
        ["log.verifyLine"] = "平均 {0} kbps · 峰值 {1} kbps（第 {2} 秒）· 时长 {3} · 上限 {4} · 包数 {5}",
        ["log.peakOver"] = "⚠ 峰值超出上限 {0} kbps，有 {1} 个整秒超标。",
        ["log.peakOk"] = "✔ 峰值未超上限。",
        ["log.noCap"] = "未设上限",

        // ── 状态栏 ──
        ["status.progressDone"] = "已完成 {0}/{1} · 成功 {2} · 失败 {3} · 取消 {4}",
        ["status.ok"] = "成功 {0}",
        ["status.failed"] = "失败 {0}",
        ["status.cancelled"] = "取消 {0}",
        ["status.progressLine"] = "{0} · {1}% · 帧 {2} · {3}x · {4}",
        ["status.eta"] = "剩余 {0}",
        ["status.etaUnknown"] = "剩余 --:--:--",
        ["status.stopping"] = "正在停止…",
        ["status.importedVideos"] = "已导入 {0} 个视频到队列",
        ["status.importedOne"] = "已导入 {0}",
        ["status.queued"] = "已加入队列，共 {0} 条",

        // ── 对话框与提示（InfoBar 的标题 / 正文）──
        ["dlg.name.ph"] = "预设名称",
        ["btn.save"] = "保存",
        ["btn.cancel"] = "取消",
        ["btn.delete"] = "删除",
        ["dlg.deletePreset.body"] = "确定删除“{0}”？",
        ["msg.nameEmpty.title"] = "名称不能为空",
        ["msg.nameEmpty.body"] = "给预设起个名字。",
        ["msg.nameTaken.title"] = "名称被占用",
        ["msg.nameTaken.body"] = "内置预设名不能用，换个名字。",
        ["msg.saved.title"] = "已保存",
        ["msg.saved.body"] = "预设“{0}”已写入 {1}",
        ["msg.cannotDelete.title"] = "无法删除",
        ["msg.cannotDelete.body"] = "只能删除自己保存的预设。",
        ["msg.deleted.title"] = "已删除",
        ["msg.deleted.body"] = "预设“{0}”已移除。",
        ["msg.badParams.title"] = "参数不完整",
        ["msg.busy.title"] = "正在运行",
        ["msg.busy.modify"] = "先停止再修改队列。",
        ["msg.busy.clear"] = "先停止再清空队列。",
        ["msg.nothingPending.title"] = "没有待执行任务",
        ["msg.nothingPending.body"] = "先点“加入队列”。",
        ["msg.noFfmpeg.title"] = "找不到 ffmpeg",
        ["msg.noFfmpeg.body"] = "请检查 ffmpeg 路径：{0}",
        ["msg.queueDone.title"] = "队列结束",
        ["msg.mkdirFail.title"] = "无法创建输出目录",
        ["msg.peakOver.title"] = "峰值超过上限",
        ["msg.peakOver.body"] = "峰值 {0} kbps（第 {1} 秒），上限 {2} kbps。老设备上可能仍会丢帧。",
        ["msg.dirMissing.title"] = "目录不存在",
        ["msg.dirMissing.body"] = "先选择一个有效的输出位置。",
        ["msg.noFile.title"] = "没有可分析的文件",
        ["msg.noFile.body"] = "先完成一次转码，或在输出框里指定已有的视频文件。",
        ["msg.analyzeFail.title"] = "分析失败",
        ["msg.analyzeFail.body"] = "ffprobe 读不出视频流，确认文件完整。",
        ["msg.copied.title"] = "已复制",
        ["msg.copied.body"] = "完整命令已复制到剪贴板。",
        ["msg.importedQueue.title"] = "已加入队列",
        ["msg.importedQueue.body"] = "{0} 个视频已用当前参数加入队列，点“开始队列”即可。",

        // ── 文件选择器 ──
        ["picker.mp4"] = "MP4 视频",
        ["picker.mkv"] = "MKV 视频",
        ["picker.avi"] = "AVI 视频（XviD）",

        // ── 参数校验 ──
        ["validate.inputMissing"] = "请选择输入文件。",
        ["validate.inputNotExist"] = "输入文件不存在：{0}",
        ["validate.audioNotExist"] = "音频来源不存在：{0}",
        ["validate.outputMissing"] = "请选择输出文件。",
        ["validate.crfRange"] = "CRF 取值范围是 0 – 51。",
        ["validate.cbrTarget"] = "固定码率模式下目标码率要填一个数字，例如 800k。",
        ["validate.qvRange"] = "XviD 的 q:v 取值范围是 1 – 31（数字越小画质越好）。",
        ["validate.scaleRange"] = "缩放宽高取值 0 – 8192，0 表示按比例自动。",
        ["validate.cropRange"] = "裁剪参数不能是负数。",
        ["validate.cropBoth"] = "裁剪的宽和高要么都填，要么都填 0。",
        ["validate.denoiseRange"] = "降噪档位是 0 – 3。",
        ["validate.interpRange"] = "目标帧率范围是 0 – 240，0 表示不补帧。",
        ["validate.avsResizeBoth"] = "AviSynth 降采样的目标宽和高要么都填，要么都留 0。",
        ["validate.avsResizeRange"] = "AviSynth 降采样的目标分辨率范围是 0 – 8192。",

        // ── 码率曲线窗口 ──
        ["chart.title"] = "码率曲线 · {0}",
        ["chart.hint"] = "横轴：秒　纵轴：kbps　蓝色曲线：逐秒码率　红色虚线：上限　红点：峰值位置",
        ["chart.empty"] = "没有可绘制的数据",
        ["chart.limit"] = "上限 {0}",
        ["chart.summary"] = "平均 {0} kbps · 峰值 {1} kbps（第 {2} 秒）· 时长 {3} · {4} · 包数 {5}"
    };

    private static readonly Dictionary<string, string> Strings = new(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>当前语言，缺省 zh-CN。</summary>
    public static string Language { get; private set; } = "zh-CN";

    /// <summary>最近一次加载的摘要，诊断用。</summary>
    public static string Summary { get; private set; } = "未初始化";

    public static string LocaleDir => Path.Combine(AppContext.BaseDirectory, "i18n");

    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TranscodeStudio", "settings.json");

    public static string FileFor(string language) => Path.Combine(LocaleDir, language + ".json");

    /// <summary>只维护简体中文和英语两套文案，别的一律回落中文。</summary>
    private static string Normalize(string language)
    {
        var tag = language.Trim().Replace('_', '-').ToLowerInvariant();

        if (tag.StartsWith("zh", StringComparison.Ordinal))
            return "zh-CN";

        if (tag.StartsWith("en", StringComparison.Ordinal))
            return "en-US";

        return "zh-CN";
    }

    /// <summary>取文案。找不到 key 时原样返回 key，方便一眼看出漏翻。</summary>
    public static string T(string key) => Strings.TryGetValue(key, out var value) ? value : key;

    /// <summary>取带占位符的文案并格式化，例如 status.queued（"已加入队列，共 {0} 条"）。</summary>
    public static string F(string key, params object?[] args)
    {
        var template = T(key);

        try
        {
            return string.Format(CultureInfo.CurrentCulture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    /// <summary>启动时调一次：读 settings.json 里的语言，装默认文本，再用语言文件覆盖。</summary>
    public static void Initialize()
    {
        Language = Normalize(ReadLanguage());

        Strings.Clear();
        foreach (var pair in Defaults)
            Strings[pair.Key] = pair.Value;

        try
        {
            var file = FileFor(Language);

            if (!File.Exists(file))
            {
                WriteTemplate(file);
                Summary = $"generated {Language}.json（{Strings.Count} 条）";
                return;
            }

            var overrides = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file));
            var applied = 0;

            if (overrides is not null)
            {
                foreach (var pair in overrides)
                {
                    if (pair.Key.StartsWith('_') || string.IsNullOrWhiteSpace(pair.Value))
                        continue;

                    Strings[pair.Key] = pair.Value;
                    applied++;
                }
            }

            Summary = $"{Language}.json 覆盖 {applied} 条";
        }
        catch (Exception ex)
        {
            Summary = "加载失败：" + ex.GetType().Name;
        }
    }

    /// <summary>
    /// 把 XAML 里 Tag="key" 的元素按类型填上文字，返回填了几处。
    /// 折叠面板里的内容在展开前不在视觉树上，展开时要再调一次。
    /// </summary>
    public static int ApplyTo(DependencyObject root)
    {
        var queue = new Queue<DependencyObject>();
        queue.Enqueue(root);
        var filled = 0;

        while (queue.Count > 0)
        {
            var node = queue.Dequeue();

            if (node is FrameworkElement element &&
                element.Tag is string key &&
                !string.IsNullOrWhiteSpace(key) &&
                Fill(element, key))
            {
                filled++;
            }

            var count = VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count; i++)
                queue.Enqueue(VisualTreeHelper.GetChild(node, i));
        }

        Summary += $"；树内填充 {filled} 处";
        return filled;
    }

    /// <summary>
    /// 按 Tag 填文字。Tag 写法：<c>"主文本键"</c> 或 <c>"主文本键|提示键"</c>；
    /// 类型决定主文本落在哪：TextBlock.Text、Button.Content、ComboBox.PlaceholderText，
    /// FontIcon 则直接把主文本当 ToolTip。
    /// </summary>
    private static bool Fill(FrameworkElement element, string key)
    {
        var parts = key.Split('|');
        var text = T(parts[0]);
        var tipKey = parts.Length > 1 ? parts[1] : null;
        var handled = false;

        switch (element)
        {
            case TextBlock textBlock:
                textBlock.Text = text;
                handled = true;
                break;
            case FontIcon icon:
                ToolTipService.SetToolTip(icon, text);
                handled = true;
                break;
            case CheckBox checkBox:
                checkBox.Content = text;
                handled = true;
                break;
            case Button button:
                button.Content = text;
                handled = true;
                break;
            case ComboBox comboBox:
                comboBox.PlaceholderText = text;
                handled = true;
                break;
            case TextBox textBox:
                textBox.PlaceholderText = text;
                handled = true;
                break;
            case NumberBox numberBox:
                numberBox.PlaceholderText = text;
                handled = true;
                break;
            case Controls.SmoothExpander expander:
                expander.Header = text;
                handled = true;
                break;
        }

        if (tipKey is not null)
            ToolTipService.SetToolTip(element, T(tipKey));

        return handled;
    }

    private static void WriteTemplate(string file)
    {
        System.IO.Directory.CreateDirectory(LocaleDir);

        var map = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["_说明"] = "这里是界面文案。改右边引号里的文字、重启程序即可生效。程序只认简体中文（zh-CN）和英语（en-US），" +
                        "settings.json 里写别的语言会回落到 zh-CN。键名不要动，缺的键会退回程序内置的默认文本。"
        };

        foreach (var pair in Defaults)
            map[pair.Key] = Strings.TryGetValue(pair.Key, out var value) ? value : pair.Value;

        File.WriteAllText(file, JsonSerializer.Serialize(map, JsonOptions));
    }

    private static string ReadLanguage()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(SettingsPath));

                if (doc.RootElement.TryGetProperty("language", out var value) &&
                    value.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(value.GetString()))
                {
                    return value.GetString()!.Trim();
                }
            }

            var dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir))
                System.IO.Directory.CreateDirectory(dir);

            File.WriteAllText(SettingsPath, "{\n  \"language\": \"zh-CN\"\n}\n");
        }
        catch
        {
            // 设置文件坏了就用中文，不影响启动
        }

        return "zh-CN";
    }
}
