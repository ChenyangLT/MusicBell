using System.Text.Json.Serialization;

namespace MusicBell.Core.Models;

/// <summary>软件设置。</summary>
public sealed class AppConfig
{
    public int Version { get; set; } = 2;

    /// <summary>开机自动启动。</summary>
    public bool AutoStart { get; set; }

    /// <summary>启动后静默驻留托盘（不弹出主界面）。</summary>
    public bool SilentStart { get; set; } = true;

    /// <summary>到点时弹出提醒气泡。</summary>
    public bool ShowNotification { get; set; } = true;

    /// <summary>右下角提示气泡总开关。</summary>
    public bool ShowToast { get; set; } = true;

    /// <summary>播放前把网易云切到前台。</summary>
    public bool BringNetEaseToFront { get; set; } = true;

    /// <summary>操作完成后还原剪贴板。</summary>
    public bool RestoreClipboard { get; set; } = true;

    /// <summary>网易云主程序路径，空则自动探测。</summary>
    public string? NetEasePath { get; set; }

    /// <summary>搜索框横向位置（占客户区宽度的比例）。</summary>
    public double SearchBoxX { get; set; } = 0.304;

    /// <summary>搜索框纵向位置（占客户区高度的比例）。</summary>
    public double SearchBoxY { get; set; } = 0.042;

    /// <summary>点击位置微调像素。</summary>
    public int ClickOffsetX { get; set; }

    public int ClickOffsetY { get; set; }

    /// <summary>按键之间的等待毫秒。</summary>
    public int KeyDelayMs { get; set; } = 140;

    /// <summary>true = 打开搜索框输入歌名搜索；false = 直接用 orpheus 协议播放。</summary>
    public bool PlayViaSearch { get; set; } = true;

    /// <summary>插件文件释放目录（上次使用）。</summary>
    public string? PluginExportDir { get; set; }

    /// <summary>允许 ClassIsland 行动调用（协议 musicbell://）。</summary>
    public bool EnableProtocol { get; set; } = true;

    /// <summary>提前多少秒开始播放。</summary>
    public int AdvanceSeconds { get; set; }

    /// <summary>一天里排歌默认时刻（用于新建时预填）。</summary>
    public string DefaultTime { get; set; } = "07:50";

    /// <summary>窗口关闭时最小化到托盘而不是退出。</summary>
    public bool MinimizeToTray { get; set; } = true;

    // ------- 外观 -------
    /// <summary>主题：dark / light / system。</summary>
    public string Theme { get; set; } = "dark";

    // ------- 播放行为 -------
    /// <summary>搜索完自动双击第一首播放。</summary>
    public bool AutoPlayFirst { get; set; } = true;

    /// <summary>播放后打开歌曲详情（歌词）页。</summary>
    public bool OpenNowPlaying { get; set; } = true;

    /// <summary>一首歌放完后关闭网易云（旧字段，等价于 AutoCloseAfterPlay）。</summary>
    public bool CloseNetEaseAfterPlay { get; set; }

    /// <summary>播放结束（内置播放器 / 网易云客户端 / B 站视频）后自动关掉正在放的东西。</summary>
    public bool AutoCloseAfterPlay { get; set; } = true;

    /// <summary>结束后再等几秒才关（默认 5 秒，0 = 立刻关）。</summary>
    public int AutoCloseDelaySeconds { get; set; } = 5;

    /// <summary>上课期间不点歌（即使排歌时间冲突）。</summary>
    public bool BlockDuringClass { get; set; }

    /// <summary>上课铃响时自动关掉网易云。</summary>
    public bool KillNetEaseOnClass { get; set; }

    /// <summary>搜索结果第一条标题的位置（占客户区比例）。</summary>
    public double PlayRowX { get; set; } = 0.297;

    public double PlayRowY { get; set; } = 0.458;

    /// <summary>底部播放条封面位置（占客户区比例），点它进详情页。</summary>
    public double NowPlayingX { get; set; } = 0.070;

    public double NowPlayingY { get; set; } = 0.940;

    // ------- 播放方式（第三批） -------
    /// <summary>播放方式：auto = 内置播放器优先，放不了再模拟点击；builtin = 只用内置播放器；client = 只用网易云客户端模拟点击。</summary>
    public string PlaybackMethod { get; set; } = PlaybackMethods.Auto;

    /// <summary>网易云登录 Cookie（如 MUSIC_U=...），内置播放器用它放会员歌。</summary>
    public string? MusicCookie { get; set; }

    /// <summary>内置播放器音量 0~1。</summary>
    public double PlayerVolume { get; set; } = 0.8;

    /// <summary>自定义的点歌流程（空 = 用默认流程）。</summary>
    public List<PlayStep>? ClientSteps { get; set; }

    /// <summary>上课前多少秒关闭播放；0 = 到点（上课开始）再关。</summary>
    public int CloseLeadSeconds { get; set; }

    /// <summary>上课前关闭正在放的东西（总开关）。</summary>
    public bool CloseOnClass { get; set; }

    /// <summary>上课时关闭网易云客户端。</summary>
    public bool CloseClientOnClass { get; set; }

    /// <summary>上课时关闭 B 站标签页（只关那一页，不动浏览器）。</summary>
    public bool CloseBiliTabOnClass { get; set; }

    /// <summary>上课时停下内置播放器。</summary>
    public bool StopBuiltinOnClass { get; set; } = true;

    /// <summary>上次选中的音乐源：netease / bili。</summary>
    public string LastSource { get; set; } = "netease";

    /// <summary>浏览器插件释放目录（上次使用）。</summary>

    // ------- 课表联动 -------
    /// <summary>ClassIsland 程序目录（空则自动探测桌面上的 ClassIsland 文件夹）。</summary>
    public string? ClassIslandDir { get; set; }

    // ------- 更新与作者 -------
    /// <summary>GitHub 仓库（owner/repo），用于检测更新。</summary>
    public string GitHubRepo { get; set; } = "ChenyangLT/MusicBell";

    /// <summary>启动后检查一次更新。</summary>
    public bool CheckUpdateOnStart { get; set; } = true;

    /// <summary>B 站点歌时把浏览器窗口最大化（系统调用，不模拟点击）。</summary>
    public bool BiliMaximize { get; set; }

    /// <summary>B 站点歌时再按一下 F11 让页面全屏（仍然不是点击，只是快捷键）。</summary>
    public bool BiliPageFullscreen { get; set; }

    // ------- 第五批：关闭策略 / 内置播放器 -------
    /// <summary>只关本软件自己打开的东西（用户自己开的网易云 / B 站页面不动）。</summary>
    public bool CloseOwnedOnly { get; set; } = true;

    /// <summary>退出软件时顺手关掉本软件打开的网易云。</summary>
    public bool CloseClientOnExit { get; set; }

    /// <summary>退出软件时顺手关掉本软件打开的 B 站标签页。</summary>
    public bool CloseBiliOnExit { get; set; }

    // ------- B 站 -------
    /// <summary>B 站的登录 Cookie（从客户端或浏览器自动提取来的）。</summary>
    public string? BiliCookie { get; set; }

    /// <summary>这个 Cookie 是从哪来的（B 站客户端 / Edge / Chrome），只用于显示。</summary>
    public string? BiliCookieSource { get; set; }

    /// <summary>B 站页面的缩放比例（内置播放器里那个网页，1 = 100%）。</summary>
    public double BiliZoom { get; set; } = 1.0;

    /// <summary>内置播放器歌词字号倍数（1.65 ≈ 小二字号）。</summary>
    public double LyricScale { get; set; } = 1.65;

    /// <summary>内置播放器当前是否静音。</summary>
    public bool PlayerMuted { get; set; }

    // ------- 第六批：必填姓名 / 设置密码 / 关闭最小化 -------
    /// <summary>点歌时必须填写点歌人姓名。</summary>
    public bool RequesterRequired { get; set; } = true;

    /// <summary>设置页密码的 PBKDF2 哈希（空 = 未开启密码保护）。</summary>
    public string? SettingsPasswordHash { get; set; }

    /// <summary>点击右上角 X 时最小化（不停止播放），播放到结束由「播完自动关闭」处理。</summary>
    public bool MinimizeOnClose { get; set; } = true;

    // ------- 第七批：本地文件 / 排歌日期范围 -------
    /// <summary>从今天起最多能排到 N 天后（每天随今天滚动；0 = 不限制）。</summary>
    public int MaxScheduleDaysAhead { get; set; } = 7;

    [JsonIgnore]
    public string NetEasePathResolved => string.IsNullOrWhiteSpace(NetEasePath) ? NetEaseLocator.GuessPath() : NetEasePath!;
}
