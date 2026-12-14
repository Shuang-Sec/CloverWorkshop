using System.Text.Json.Serialization;

namespace DeltaCrafter.Core.L0;

/// <summary>一轮收取+续造完成后,对游戏客户端的处置方式。</summary>
public enum AfterRunAction
{
    /// <summary>关闭游戏进程,到点再自动启动(默认,省资源)。</summary>
    CloseGame,
    /// <summary>游戏保持运行,把窗口最小化到后台。(枚举名保持不变以兼容既有配置)</summary>
    KeepRunning,
    /// <summary>游戏保持运行,返回大厅并把窗口留在前台——适合想在大厅挂机的玩家。</summary>
    KeepAtLobby,
}

/// <summary>UI 主题选择。System = 跟随系统。</summary>
public enum ThemeChoice { System, Light, Dark }

/// <summary>总览页伴宠与状态文案风格。默认 RatRadio（四叶萌宠口吻，枚举名保持不变以兼容既有配置），可切为精简直述。</summary>
public enum CopyTone { RatRadio, ConciseTactical }

/// <summary>利润行情数据源选择策略。</summary>
public enum ProfitSourceMode
{
    /// <summary>自动：优先自定义镜像与 DFMInfo。网络故障时无 Token 用鼠鼠工具三级公开榜，有 Token 用三角洲数据帝。</summary>
    Auto,
    /// <summary>仅使用 DFMInfo 公开接口（及可选自定义兼容镜像）。</summary>
    DfmInfoOnly,
    /// <summary>仅使用三角洲数据帝开放平台（需用户配置有效 API Token）。</summary>
    OrziceOnly,
}

/// <summary>
/// 游戏窗口匹配规则。ExactTitle 优先于 TitleContains;ClassName 为可选附加条件。
/// 由设置页"定位游戏窗口"工具一次性写入,避免猜测窗口类名。
/// </summary>
public sealed class WindowMatchRule
{
    public string TitleContains { get; set; } = "三角洲行动";
    public string? ExactTitle { get; set; }
    public string? ClassName { get; set; }
}

/// <summary>
/// 应用设置(持久化于 %LocalAppData%\DeltaCrafterFixed\settings.json)。
/// 约束:仅 UI 线程写入;自动化线程只读,允许读到毫秒级旧值。
/// </summary>
public sealed class AppSettings
{
    /// <summary>游戏或启动器可执行文件完整路径。为空视为未配置,拒绝执行并明确报错。</summary>
    public string GamePath { get; set; } = "";

    /// <summary>启动后等待游戏窗口出现的上限(秒)。超时即判失败,不做无限等待。</summary>
    public int LaunchTimeoutSeconds { get; set; } = 240;

    /// <summary>窗口出现后等待大厅界面就绪的上限(秒),覆盖登录/加载/公告弹窗时间。</summary>
    public int LobbyTimeoutSeconds { get; set; } = 240;

    public AfterRunAction AfterRun { get; set; } = AfterRunAction.CloseGame;

    /// <summary>
    /// 仅用于把 v0.3.x 的 settings.json 全局模式迁移到 v0.4.0 的各设施计划。
    /// 迁移完成即清空且不再写回;运行逻辑不得读取此属性。
    /// </summary>
    [JsonPropertyName("craftMode")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CraftMode? LegacyGlobalCraftMode { get; set; }

    /// <summary>定时循环总开关。关闭时仅手动"立即执行"生效。</summary>
    public bool AutoLoopEnabled { get; set; }

    /// <summary>
    /// 制造完成时刻之后追加的最小缓冲(秒)，吸收 OCR 读数与游戏结算的小误差。
    /// 实际收取时刻在 [缓冲, 缓冲+240 秒] 之间按“设施+完成时刻”稳定随机；
    /// 默认 60 秒即“倒计时结束后 1–5 分钟”的窗口。
    /// </summary>
    public int RunBufferSeconds { get; set; } = 60;

    /// <summary>一轮失败后的重试间隔(分钟)。失败会通知,不静默;间隔防止连环失败刷屏。</summary>
    public int FailureRetryMinutes { get; set; } = 30;

    /// <summary>
    /// 材料不足时自动点「一键补齐」购买缺料(消耗游戏内货币,金额随交易行波动,日志留痕)。
    /// 关闭时材料不足的设施标记「需人工」。兑换类材料买不到时同样标记需人工,不会反复烧钱。
    /// </summary>
    public bool AutoReplenishMaterials { get; set; } = true;

    /// <summary>
    /// 领取产物后自动前往交易行「出售」页上架刚领取的非绑定产物(默认关闭,绝不未经确认私自上架)。
    /// 仅当本总开关开启且对应设施计划中的「自动上架」也勾选时才执行;绝不卖给军需处。
    /// </summary>
    public bool AutoSellCraftedItems { get; set; }

    /// <summary>
    /// 自动上架时的降价档位(0..3):从系统默认填入的「在售最低价」开始点击价格「-」按钮的次数。
    /// 0 表示直接按系统推荐最低价挂出。
    /// </summary>
    public int AutoSellPriceAdjustSteps { get; set; }

    /// <summary>断线确认连续失败且确认不在对局时，是否允许自动关闭并重新拉起一次游戏。</summary>
    public bool AutoRestartOnNetworkReconnect { get; set; } = true;

    /// <summary>等待期间阻止系统睡眠(不阻止熄屏)。关闭则由用户自行保证到点时电脑醒着。</summary>
    public bool PreventSleepWhileWaiting { get; set; } = true;

    /// <summary>点窗口关闭按钮时最小化到托盘而非退出。</summary>
    public bool CloseToTray { get; set; } = true;

    public ThemeChoice Theme { get; set; } = ThemeChoice.System;

    /// <summary>界面电台文案风格。兼容旧版 settings.json（缺省默认为 RatRadio）。</summary>
    public CopyTone CopyTone { get; set; } = CopyTone.RatRadio;

    /// <summary>开发者模式:显示总览页「单步调试」等排障工具。普通用户默认隐藏。</summary>
    public bool DeveloperMode { get; set; }

    /// <summary>利润行情数据源策略。默认 Auto（自动容灾），兼容旧版 settings.json。</summary>
    public ProfitSourceMode ProfitSourceMode { get; set; } = ProfitSourceMode.Auto;

    /// <summary>可选自定义的 DFMInfo 兼容 HTTPS 镜像基地址（留空则使用内置默认节点）。</summary>
    public string ProfitCustomMirrorUrl { get; set; } = "";

    /// <summary>可选三角洲数据帝开放平台个人 API Token（仅保存在本机 settings.json，绝不写入日志）。</summary>
    public string OrziceApiToken { get; set; } = "";

    /// <summary>三角洲数据帝特勤处部门等级（1..3，对应 manufacturePro 接口的 l 参数）。</summary>
    public int OrziceFacilityLevel { get; set; } = 3;

    public WindowMatchRule WindowMatch { get; set; } = new();
}
