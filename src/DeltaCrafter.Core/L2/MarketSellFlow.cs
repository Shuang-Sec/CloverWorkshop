using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using Serilog;

namespace DeltaCrafter.Core.L2;

/// <summary>单件待上架请求（来自本轮刚领取的设施产物或 state.json 断点续卖队列）。
/// 当 ExpectedPresetName 非空时，L2 流程会在搜索前与上架弹窗确认前双重强制核验其与当前制造计划预设完全一致，
/// 防止用户手动制造的贵重物品被自动上架。</summary>
public sealed record MarketSellRequest(
    FacilityKey Facility,
    string DisplayName,
    string MatchName,
    string? ExpectedPresetName = null,
    string? ExpectedPresetMatchName = null,
    int? DesiredQuantity = null,
    string? PendingSaleId = null);

public enum MarketSellStatus
{
    /// <summary>已安全上架 1 份/1 组。</summary>
    Listed,
    /// <summary>只读验收模式：已定位并打开「△ 上架物品」核对全名与收益，未点击上架并已 ESC 退出。</summary>
    DryRunVerified,
    /// <summary>刚领取物品与当前制造计划预设不一致（可能为手动制造贵重物品），已保护留仓拒卖。</summary>
    SkippedPresetMismatch,
    /// <summary>交易行上架栏位已满，自动跳过。</summary>
    SkippedSlotsFull,
    /// <summary>仅命中带左下角绑定角标的格子，拒点并跳过。</summary>
    SkippedBound,
    /// <summary>遍历主仓库与全部已装备扩容箱后未找到匹配的可上架非绑定物品。</summary>
    SkippedNotFound,
    /// <summary>命中安全闸门（如弹窗校验异常、出现禁售关键词或切页失败），已安全跳过。</summary>
    SkippedSafetyGuard,
}

public sealed record MarketSellItemOutcome(
    MarketSellRequest Request,
    MarketSellStatus Status,
    string Detail,
    int SlotsConsumed = 0,
    bool RetainForRetry = false);

public sealed record MarketSellBatchResult(
    IReadOnlyList<MarketSellItemOutcome> Outcomes,
    (int Used, int Max)? InitialSlotUsage = null)
{
    public int ListedCount => Outcomes.Count(o => o.Status == MarketSellStatus.Listed);
    public int VerifiedCount => Outcomes.Count(o => o.Status == MarketSellStatus.DryRunVerified);
}

/// <summary>
/// 交易行自动上架流程（L2）。
/// 严格从顶栏「交易行 → 出售（请选择要上架的道具）」进入：
/// 1) 彻底绕开仓库「军需处回收」弹窗，零误卖军需处风险；
/// 2) 引擎级高亮过滤 + 左下角白色斜线绑定角标像素检测双保险；
/// 3) 选中后在「△ 上架物品」核验完整物品名（TextMatch.MatchesRecipeName）、售位与预期收入；
/// 4) 按配置点击价格「-」按钮 0..3 次后，执行单次不可重复的「上架」点击；
/// 5) 每件刚领取的物品最多上架 1 份（装备/医疗/配件 1 件、子弹默认 1 组 60 发），绝不连卖自用库存；
/// 6) 栏位满/未找到/绑定等受阻均优雅跳过并记录，绝不拖垮已完成的制造续造调度。
/// </summary>
public sealed class MarketSellFlow
{
    private const int MaxNavAttempts = 3;
    /// <summary>主仓库行数多（可达 60+ 行），必须滚到真正见底才停；每页滚 10 档留足重叠防漏行。</summary>
    internal const int MaxScrollPagesMainWarehouse = 25;
    internal const int MaxScrollPagesExpansionBox = 12;
    internal const int ScrollNotchesPerPage = -10;
    /// <summary>「△ 上架物品」弹窗刚打开后等待动画、价格加载与防误触冷却就绪的稳定时长（毫秒）。</summary>
    internal const int ListingModalSettleMs = 850;
    /// <summary>弹窗底部空白背景中转点（位于弹窗下沿 0.745 下方、Esc 返回 0.873 上方），仅移入不点击，用于强制触发「上架」按钮的新悬停态。</summary>
    internal static readonly NPoint ListingHoverNeutralPoint = new() { X = 0.684, Y = 0.785 };
    private const int MaxCandidatesPerPage = 8;
    private readonly ScreenProbe _probe;
    private readonly InputBrick _input;
    private readonly ILogger _log;

    public MarketSellFlow(ScreenProbe probe, InputBrick input, ILogger log)
    {
        _probe = probe;
        _input = input;
        _log = log.ForContext<MarketSellFlow>();
    }

    /// <summary>
    /// 判定单件交易行处理结果是否应将其从持久化待售队列中移除：
    /// 仅当交易行已实际处理完毕（上架成功，或明确判定为绑定/未找到/预设不符/栏位已满/弹窗安全闸门跳过）时移除；
    /// 只读核验（DryRunVerified）或未能进入交易行出售页（RetainForRetry=true）时保留待下一轮补卖。
    /// </summary>
    internal static bool ShouldRemovePendingSale(MarketSellItemOutcome outcome) =>
        !outcome.RetainForRetry && outcome.Status != MarketSellStatus.DryRunVerified;

    /// <summary>
    /// 批量处理本轮刚领取的待上架物品。
    /// priceAdjustSteps 会被夹取到 [0, 3]；dryRun=true 时仅验证定位与弹窗核验，绝不点击降价或上架。
    /// </summary>
    public Task<MarketSellBatchResult> SellBatchAsync(
        nint hwnd,
        IReadOnlyList<MarketSellRequest> items,
        int priceAdjustSteps,
        bool dryRun,
        CancellationToken ct) =>
        SellBatchAsync(hwnd, items, priceAdjustSteps, dryRun, onItemResolved: null, ct);

    /// <summary>
    /// 批量处理待上架物品，并在每件物品得出明确结论后立即回调 <paramref name="onItemResolved"/>，
    /// 使持久化待售队列逐项即时核销（避免批次中途取消/断网/崩溃后重复上架已卖出的前序物品）。
    /// </summary>
    internal async Task<MarketSellBatchResult> SellBatchAsync(
        nint hwnd,
        IReadOnlyList<MarketSellRequest> items,
        int priceAdjustSteps,
        bool dryRun,
        Action<MarketSellItemOutcome>? onItemResolved,
        CancellationToken ct)
    {
        if (items.Count == 0)
            return new MarketSellBatchResult([]);

        // L2 纵深防御：在进入交易行之前先过滤任何与预设不一致的请求，绝不把手动制造的贵重物品带入上架流程。
        var preOutcomes = new List<MarketSellItemOutcome>();
        var allowedItems = new List<MarketSellRequest>(items.Count);
        foreach (var req in items)
        {
            if (IsRequestAllowedByPreset(req, out string mismatchReason))
                allowedItems.Add(req);
            else
            {
                _log.Warning("{Facility}「{Item}」未通过预设一致校验:{Reason}，已保护留仓、绝不上架。",
                    FacilityKeys.DisplayName(req.Facility), req.DisplayName, mismatchReason);
                RecordOutcome(preOutcomes,
                    new MarketSellItemOutcome(req, MarketSellStatus.SkippedPresetMismatch, mismatchReason),
                    onItemResolved);
            }
        }
        if (allowedItems.Count == 0)
            return new MarketSellBatchResult(preOutcomes);

        int adjustSteps = Math.Clamp(priceAdjustSteps, 0, 3);
        if (!await EnsureOnMarketSellAsync(hwnd, ct))
        {
            foreach (var req in allowedItems)
            {
                RecordOutcome(preOutcomes, new MarketSellItemOutcome(
                    req, MarketSellStatus.SkippedSafetyGuard,
                    "未能确认进入交易行「出售」页面，已跳过自动上架（已保留待下轮补卖）",
                    RetainForRetry: true), onItemResolved);
            }
            return new MarketSellBatchResult(preOutcomes);
        }

        var initialFrame = _probe.Capture(hwnd);
        var initialSlots = await _probe.ReadMarketSlotUsageFromFrameAsync(initialFrame, ct);
        if (initialSlots is null)
        {
            // 刚切到「出售」页时左侧上架列表数字可能延迟半秒渲染，停顿复读一次。
            await Task.Delay(500, ct);
            initialFrame = _probe.Capture(hwnd);
            initialSlots = await _probe.ReadMarketSlotUsageFromFrameAsync(initialFrame, ct);
        }
        if (initialSlots is { } slots)
        {
            _log.Information("交易行当前上架栏位:{Used}/{Max}。", slots.Used, slots.Max);
            if (!dryRun && slots.Used >= slots.Max)
            {
                string reason = $"交易行上架栏位已满({slots.Used}/{slots.Max})";
                _log.Information("{Reason}，本轮跳过自动上架。", reason);
                foreach (var req in allowedItems)
                {
                    RecordOutcome(preOutcomes,
                        new MarketSellItemOutcome(req, MarketSellStatus.SkippedSlotsFull, reason),
                        onItemResolved);
                }
                return new MarketSellBatchResult(preOutcomes, initialSlots);
            }
        }

        var outcomes = new List<MarketSellItemOutcome>(preOutcomes);
        int remainingSlots = initialSlots is { } s ? Math.Max(0, s.Max - s.Used) : int.MaxValue;

        // 单遍多目标跨箱扫描：主仓库 + 扩容箱每个页面只做一次窄行 OCR，同时匹配全部待上架物品，
        // 避免为多件物品把 7 个容器重复扫 3–4 遍，大幅提速并第一时间命中当前页已有物品。
        await ScanAndProcessBatchSinglePassAsync(
            hwnd, initialFrame, allowedItems, adjustSteps, dryRun, remainingSlots, outcomes, onItemResolved, ct);

        return new MarketSellBatchResult(outcomes, initialSlots);
    }

    private static void RecordOutcome(
        List<MarketSellItemOutcome> outcomes,
        MarketSellItemOutcome outcome,
        Action<MarketSellItemOutcome>? onItemResolved)
    {
        outcomes.Add(outcome);
        onItemResolved?.Invoke(outcome);
    }

    /// <summary>
    /// L2 预设一致性校验（纯函数）：若请求携带 ExpectedPresetName，要求待售物与预设严格全名一致，
    /// 彻底杜绝手动制造的贵重物品或目录外未知物品被误卖。
    /// </summary>
    internal static bool IsRequestAllowedByPreset(MarketSellRequest req, out string reason)
    {
        reason = "";
        if (string.IsNullOrWhiteSpace(req.DisplayName) && string.IsNullOrWhiteSpace(req.MatchName))
        {
            reason = "待上架物品名称为空，拒绝上架";
            return false;
        }
        if (string.IsNullOrWhiteSpace(req.ExpectedPresetName) && string.IsNullOrWhiteSpace(req.ExpectedPresetMatchName))
            return true;

        string presetDisplay = req.ExpectedPresetName ?? "";
        string presetMatch = req.ExpectedPresetMatchName ?? "";
        bool displayOk = req.DisplayName.Length > 0 &&
            ScreenProbe.MatchesTargetItemName(req.DisplayName, presetDisplay, presetMatch);
        bool rawOk = req.MatchName.Length > 0 &&
            ScreenProbe.MatchesTargetItemName(req.MatchName, presetDisplay, presetMatch);
        if (displayOk || rawOk)
            return true;

        reason = $"物品「{req.DisplayName}」与计划预设「{presetDisplay}」不一致，已保护留仓";
        return false;
    }

    private async Task<bool> IsModalTitleAllowedForRequestAsync(CapturedFrame frame, MarketSellRequest req, CancellationToken ct) =>
        (await MatchModalTitleForRequestAsync(frame, req, ct)).Matched;

    private async Task<(bool Matched, string ConfirmedTitle)> MatchModalTitleForRequestAsync(
        CapturedFrame frame, MarketSellRequest req, CancellationToken ct)
    {
        var (itemOk, confirmedTitle) = await _probe.MatchListingTitleWithTextAsync(frame, req.DisplayName, req.MatchName, ct);
        if (!itemOk)
            return (false, "");
        if (!string.IsNullOrWhiteSpace(req.ExpectedPresetName) || !string.IsNullOrWhiteSpace(req.ExpectedPresetMatchName))
        {
            string presetDisplay = req.ExpectedPresetName ?? "";
            string presetMatch = req.ExpectedPresetMatchName ?? "";
            if (ScreenProbe.MatchesListingModalItemName(confirmedTitle, presetDisplay, presetMatch))
                return (true, confirmedTitle);
            bool presetOk = await _probe.IsListingTitleMatchAsync(frame, presetDisplay, presetMatch, ct);
            return (presetOk, presetOk ? confirmedTitle : "");
        }
        return (true, confirmedTitle);
    }

    private async Task<bool> EnsureOnMarketSellAsync(nint hwnd, CancellationToken ct)
    {
        bool entered = await EnsureOnMarketSellCoreAsync(
            token => _probe.IsOnMarketSellAsync(hwnd, token),
            token => _probe.ClickMarketEntryAsync(hwnd, token),
            token => _probe.ClickMarketSellSubTabAsync(hwnd, token),
            (ms, token) => Task.Delay(ms, token),
            () => Environment.TickCount64,
            ct);
        if (entered)
            return true;

        var (png, _) = await _probe.DumpAsync(hwnd, "fail-进入交易行出售页");
        _log.Warning("未能确认进入交易行「出售」页，已安全跳过自动上架（待售队列已保留）。诊断截图:{Png}", png);
        return false;
    }

    /// <summary>
    /// 导航至交易行「出售」页的纯控制流边界（可确定性单测）：
    /// 若 TryEnterMarketWithRetryAsync 返回 false（可能是中途已在出售页，也可能是连续 3 次未找到顶栏「交易行」），
    /// 必须再次显式核验当前确已处于出售页，绝不把「入口点击全失败」误判为已在出售页而误扫特勤处并误删持久化待售队列。
    /// </summary>
    internal static async Task<bool> EnsureOnMarketSellCoreAsync(
        Func<CancellationToken, Task<bool>> isOnMarketSellAsync,
        Func<CancellationToken, Task<bool>> tryClickMarketEntryAsync,
        Func<CancellationToken, Task<bool>> tryClickMarketSellSubTabAsync,
        Func<int, CancellationToken, Task> delayAsync,
        Func<long> tickMs,
        CancellationToken ct)
    {
        if (await isOnMarketSellAsync(ct))
            return true;

        bool clickedMarket = await TryEnterMarketWithRetryAsync(
            () => isOnMarketSellAsync(ct),
            () => tryClickMarketEntryAsync(ct),
            delayAsync,
            ct);

        if (!clickedMarket)
            return await isOnMarketSellAsync(ct);

        // 等待进入交易行页面（可能停留在默认「购买」页，也可能是「出售」页）。
        long deadline = tickMs() + 12_000;
        bool sellTabClicked = false;
        while (tickMs() < deadline)
        {
            ct.ThrowIfCancellationRequested();
            if (await isOnMarketSellAsync(ct))
                return true;

            if (!sellTabClicked && await tryClickMarketSellSubTabAsync(ct))
            {
                sellTabClicked = true;
                await delayAsync(700, ct);
                continue;
            }
            await delayAsync(450, ct);
        }

        return false;
    }

    internal static async Task<bool> TryEnterMarketWithRetryAsync(
        Func<Task<bool>> isAlreadyMarketSell,
        Func<Task<bool>> tryClickMarketEntry,
        Func<int, CancellationToken, Task> delay,
        CancellationToken ct)
    {
        for (int attempt = 1; attempt <= MaxNavAttempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            if (await isAlreadyMarketSell()) return false;
            if (await tryClickMarketEntry()) return true;
            if (attempt < MaxNavAttempts)
                await delay(400, ct);
        }
        return false;
    }

    private async Task ScanAndProcessBatchSinglePassAsync(
        nint hwnd,
        CapturedFrame initialFrame,
        List<MarketSellRequest> allowedItems,
        int adjustSteps,
        bool dryRun,
        int remainingSlots,
        List<MarketSellItemOutcome> outcomes,
        Action<MarketSellItemOutcome>? onItemResolved,
        CancellationToken ct)
    {
        var tabs = ItemBindingBadgeDetector.DetectEquippedBoxTabs(initialFrame);
        if (tabs.Count == 0)
            tabs = [new MarketBoxTab(0, ItemBindingBadgeDetector.BoxStripCenterXNorm, ItemBindingBadgeDetector.BoxSlot0CenterYNorm, true)];

        var orderedTabs = tabs.OrderBy(t => t.Index).ToList();
        var pending = new List<MarketSellRequest>(allowedItems);
        var sawBound = new HashSet<MarketSellRequest>();
        var gridArea = _probe.Screen(AnchorKeys.MarketSell).Roi(AnchorKeys.RoiMarketGridArea);
        bool slotsExhausted = false;

        foreach (var tab in orderedTabs)
        {
            if (pending.Count == 0 || (!dryRun && (slotsExhausted || remainingSlots <= 0)))
                break;

            ct.ThrowIfCancellationRequested();
            if (!tab.IsHighlighted || tab.Index == 0)
            {
                _probe.ClickNormalizedPoint(hwnd, new NPoint { X = tab.CenterX, Y = tab.CenterY });
                _probe.ParkCursorAtNormalizedPoint(hwnd, ScreenProbe.MarketNeutralParkPoint);
                await Task.Delay(450, ct);
            }
            else
            {
                _probe.ParkCursorAtNormalizedPoint(hwnd, ScreenProbe.MarketNeutralParkPoint);
                await Task.Delay(150, ct);
            }
            // 游戏会记住玩家之前在主仓库停留的滚动位置（如 10:08 实机进入时停在主仓库中部导致漏掉顶部弹药）；
            // 扫描主仓库前先向上滚动复位至真正顶部（若已在顶部，1 次上滚无变化立即退出，仅耗时 <0.8s）。
            if (tab.Index == 0)
            {
                await ResetGridScrollToTopAsync(hwnd, gridArea, ct);
            }

            int maxPages = MaxScrollPagesForContainer(tab.Index);
            // 主仓库要求连续 2 次下滚无变化（中间补拉 -12 档复核）才判真正见底，确保大仓库扫全；
            // 扩容箱单次网格/滚动条停滞即判见底，减少闪光大红箱无效空翻。
            int requiredStagnantScrolls = tab.Index == 0 ? 2 : 1;
            int stagnantScrolls = 0;
            CapturedFrame? previousFrame = null;
            string previousSig = "";

            for (int page = 0; page < maxPages; page++)
            {
                if (pending.Count == 0 || (!dryRun && (slotsExhausted || remainingSlots <= 0)))
                    break;

                ct.ThrowIfCancellationRequested();
                var scanFrame = _probe.Capture(hwnd);
                if (previousFrame is not null && ScreenProbe.IsGridRegionUnchanged(previousFrame, scanFrame, gridArea))
                {
                    stagnantScrolls++;
                    if (stagnantScrolls >= requiredStagnantScrolls)
                    {
                        _log.Debug("容器#{Box} 第{Page}页前连续 {Stagnant} 次下滚画面未变化，确认已到达底部。",
                            tab.Index, page + 1, stagnantScrolls);
                        break;
                    }
                    _log.Debug("容器#{Box} 第{Page}页下滚未见变化，再补拉一次确认是否真正见底({Stagnant}/{Req})。",
                        tab.Index, page + 1, stagnantScrolls, requiredStagnantScrolls);
                    _probe.ScrollRoi(hwnd, gridArea, ScrollNotchesPerPage - 2);
                    _probe.ParkCursorAtNormalizedPoint(hwnd, ScreenProbe.MarketNeutralParkPoint);
                    await Task.Delay(500, ct);
                    continue;
                }

                var (clusters, pageSig, sampleLabels) = await _probe.ExtractMarketGridClustersFromFrameAsync(
                    scanFrame, ct, scrolled: page > 0);
                // Windows OCR 回退模式下，首页固定行条带若因容器半行偏移导致词簇异常偏少，自动改用半重叠紧致条带复扫同一帧。
                // PP-OCRv5 神经网络模式首遍已走 4 段重叠整带，无需重复扫。
                if (page == 0 && clusters.Count < 16 && !_probe.IsNeuralOcrActive)
                {
                    var (overlapClusters, overlapSig, overlapSamples) = await _probe.ExtractMarketGridClustersFromFrameAsync(
                        scanFrame, ct, scrolled: true);
                    if (overlapClusters.Count > clusters.Count)
                    {
                        clusters = overlapClusters;
                        pageSig = overlapSig;
                        sampleLabels = overlapSamples;
                    }
                }

                // 闪光收藏品箱（纯金打火机/大红等）动画可能超过 5% 像素变化，或点击右侧暗格轻微扰动滚动条边缘：
                // 结合滚动条未动 + 高文本重合度(>=0.85)，以及扩容箱连续两页极高文本重合度(>=0.92)兜底停翻。
                double sigOverlap = previousFrame is not null
                    ? ScreenProbe.ComputePageSignatureOverlap(previousSig, pageSig)
                    : 0;
                bool stagnantByText = previousFrame is not null &&
                    ((ScreenProbe.IsGridScrollbarUnchanged(previousFrame, scanFrame, gridArea) && sigOverlap >= 0.85) ||
                     (tab.Index > 0 && page >= 2 && sigOverlap >= 0.92));
                if (stagnantByText)
                {
                    stagnantScrolls++;
                    if (stagnantScrolls >= requiredStagnantScrolls)
                    {
                        _log.Debug("容器#{Box} 第{Page}页文本重合度({Overlap:P0})且滚动停滞，确认已到达底部。",
                            tab.Index, page + 1, sigOverlap);
                        break;
                    }
                    _probe.ScrollRoi(hwnd, gridArea, ScrollNotchesPerPage - 2);
                    _probe.ParkCursorAtNormalizedPoint(hwnd, ScreenProbe.MarketNeutralParkPoint);
                    await Task.Delay(500, ct);
                    continue;
                }

                stagnantScrolls = 0;
                previousFrame = scanFrame;
                previousSig = pageSig;

                _log.Debug("容器#{Box} 第{Page}/{Max}页单遍扫描(待寻 {Pending} 件): 词簇={Clusters}, 样例=[{Samples}]",
                    tab.Index, page + 1, maxPages, pending.Count, clusters.Count, sampleLabels);

                // 同页逐一匹配所有尚未完成的待上架物品；
                // PP-OCRv5 神经网络主引擎首遍已覆盖中英口径与全品质彩底，仅在词簇异常偏少(<8)时按需补扫，
                // 避免在 7 个无目标扩容箱上空耗冗余二值化与 Windows 英文 OCR（将整轮扫描提速约 2.5 倍）；
                // Windows OCR 回退模式下保留完整二值化 + en-US 按需补扫。
                IReadOnlyList<MarketGridCluster>? enhancedClusters = null;
                IReadOnlyList<MarketGridCluster>? asciiClusters = null;
                for (int i = 0; i < pending.Count; )
                {
                    if (!dryRun && (slotsExhausted || remainingSlots <= 0)) break;

                    var req = pending[i];
                    var candidates = ScreenProbe.MatchCandidatesFromClusters(
                        clusters, scanFrame.Width, scanFrame.Height, req.DisplayName, req.MatchName);
                    if (candidates.Count == 0 && (!_probe.IsNeuralOcrActive || clusters.Count < 8))
                    {
                        if (enhancedClusters is null)
                        {
                            enhancedClusters = await _probe.ExtractMarketGridEnhancedClustersFromFrameAsync(
                                scanFrame, ct, scrolled: page > 0);
                            if (enhancedClusters.Count > 0)
                            {
                                string enhSamples = string.Join("/", enhancedClusters
                                    .Select(c => ScreenProbe.Normalize(c.Text))
                                    .Where(t => t.Length >= 2)
                                    .Distinct()
                                    .Take(20));
                                _log.Debug("容器#{Box} 第{Page}页按需亮字二值化补扫: 词簇={Count}, 样例=[{Samples}]",
                                    tab.Index, page + 1, enhancedClusters.Count, enhSamples);
                            }
                        }
                        if (enhancedClusters.Count > 0)
                        {
                            candidates = ScreenProbe.MatchCandidatesFromClusters(
                                enhancedClusters, scanFrame.Width, scanFrame.Height, req.DisplayName, req.MatchName);
                        }
                    }
                    if (candidates.Count == 0 && !_probe.IsNeuralOcrActive && _probe.HasEnglishOcr &&
                        ScreenProbe.HasAsciiTargetPrefix(req.DisplayName, req.MatchName))
                    {
                        if (asciiClusters is null)
                        {
                            asciiClusters = await _probe.ExtractMarketGridAsciiClustersFromFrameAsync(
                                scanFrame, ct, scrolled: page > 0);
                            if (asciiClusters.Count > 0)
                            {
                                string enSamples = string.Join("/", asciiClusters
                                    .Select(c => ScreenProbe.Normalize(c.Text))
                                    .Where(t => t.Length >= 2)
                                    .Distinct()
                                    .Take(20));
                                _log.Debug("容器#{Box} 第{Page}页按需英文OCR补扫: 词簇={Count}, 样例=[{Samples}]",
                                    tab.Index, page + 1, asciiClusters.Count, enSamples);
                            }
                        }
                        if (asciiClusters.Count > 0)
                        {
                            candidates = ScreenProbe.MatchCandidatesFromClusters(
                                asciiClusters, scanFrame.Width, scanFrame.Height, req.DisplayName, req.MatchName);
                        }
                    }
                    if (candidates.Count == 0)
                    {
                        i++;
                        continue;
                    }

                    MarketSellItemOutcome? resolved = null;
                    int triedOnPage = 0;
                    string facilityName = FacilityKeys.DisplayName(req.Facility);

                    foreach (var candidate in candidates)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (candidate.HasBoundBadge || candidate.IsDimmed)
                        {
                            sawBound.Add(req);
                            _log.Debug("{Facility}「{Item}」跳过{Reason}候选格({Label},relL={RelL:0.00},亮={Bright:0.0})。",
                                facilityName, req.DisplayName,
                                candidate.HasBoundBadge ? "带左下角绑定标志的" : "交易行压暗不可售的",
                                candidate.LabelText, candidate.RelLabelLum, candidate.TileHighlightScore);
                            continue;
                        }
                        if (triedOnPage >= MaxCandidatesPerPage) break;
                        triedOnPage++;

                        _log.Debug("{Facility}「{Item}」命中容器#{Box} 第{Page}页候选「{Label}」(分={Score},relL={RelL:0.00},亮={Bright:0.0})。",
                            facilityName, req.DisplayName, tab.Index, page + 1, candidate.LabelText,
                            candidate.MatchScore, candidate.RelLabelLum, candidate.TileHighlightScore);

                        _probe.ClickFramePoint(hwnd, candidate.ClickFrameX, candidate.ClickFrameY);

                        var listingFrame = await WaitForListingModalAsync(hwnd, 1200, ct);
                        if (listingFrame is null)
                        {
                            // 点击亮格却未弹出上架弹窗（如未测出压暗的特殊不可售状态）：移开光标避免残余浮窗，计入不可售证据。
                            _probe.ParkCursorAtNormalizedPoint(hwnd, ScreenProbe.MarketNeutralParkPoint);
                            continue;
                        }

                        var modalOutcome = await HandleOpenedListingModalAsync(
                            hwnd, listingFrame, req, adjustSteps, dryRun, tab.Index, ct);
                        if (modalOutcome is not null)
                        {
                            resolved = modalOutcome;
                            break;
                        }
                    }

                    if (resolved is not null)
                    {
                        RecordOutcome(outcomes, resolved, onItemResolved);
                        pending.RemoveAt(i);
                        if (resolved.Status == MarketSellStatus.Listed && remainingSlots < int.MaxValue)
                            remainingSlots = Math.Max(0, remainingSlots - Math.Max(1, resolved.SlotsConsumed));
                        else if (resolved.Status == MarketSellStatus.SkippedSlotsFull)
                            slotsExhausted = true;
                        // 成功上架后网格元素会减少/前移，先移开光标消去残余浮窗，再重新截帧更新当前页（不跳过同页其它待上架物品）。
                        if (resolved.Status == MarketSellStatus.Listed && pending.Count > 0)
                        {
                            _probe.ParkCursorAtNormalizedPoint(hwnd, ScreenProbe.MarketNeutralParkPoint);
                            await Task.Delay(260, ct);
                            var refreshed = _probe.Capture(hwnd);
                            (clusters, previousSig, _) = await _probe.ExtractMarketGridClustersFromFrameAsync(
                                refreshed, ct, scrolled: page > 0);
                            enhancedClusters = null;
                            asciiClusters = null;
                            scanFrame = refreshed;
                            previousFrame = refreshed;
                        }
                    }
                    else
                    {
                        i++;
                    }
                }

                if (pending.Count > 0 && page + 1 < maxPages && (dryRun || (!slotsExhausted && remainingSlots > 0)))
                {
                    _probe.ScrollRoi(hwnd, gridArea, ScrollNotchesPerPage);
                    _probe.ParkCursorAtNormalizedPoint(hwnd, ScreenProbe.MarketNeutralParkPoint);
                    await Task.Delay(500, ct);
                }
            }
        }

        // 收尾尚未命中的剩余请求
        foreach (var req in pending)
        {
            string facilityName = FacilityKeys.DisplayName(req.Facility);
            if (!dryRun && (slotsExhausted || remainingSlots <= 0))
            {
                RecordOutcome(outcomes,
                    new MarketSellItemOutcome(req, MarketSellStatus.SkippedSlotsFull, "交易行剩余上架栏位已满"),
                    onItemResolved);
            }
            else if (sawBound.Contains(req))
            {
                _log.Information("{Facility}「{Item}」仅检测到绑定不可售物品，已跳过上架。", facilityName, req.DisplayName);
                RecordOutcome(outcomes,
                    new MarketSellItemOutcome(req, MarketSellStatus.SkippedBound, "仅检测到绑定不可售物品，已跳过"),
                    onItemResolved);
            }
            else
            {
                _log.Information("{Facility}「{Item}」在主仓库及 {Count} 个扩容箱中未找到可上架的非绑定物品，已跳过。",
                    facilityName, req.DisplayName, Math.Max(0, orderedTabs.Count - 1));
                RecordOutcome(outcomes,
                    new MarketSellItemOutcome(req, MarketSellStatus.SkippedNotFound, "未找到可上架的非绑定物品，已跳过"),
                    onItemResolved);
            }
        }
    }

    internal static int MaxScrollPagesForContainer(int containerIndex) =>
        containerIndex == 0 ? MaxScrollPagesMainWarehouse : MaxScrollPagesExpansionBox;

    private async Task ResetGridScrollToTopAsync(nint hwnd, NRect gridArea, CancellationToken ct)
    {
        var before = _probe.Capture(hwnd);
        for (int attempt = 0; attempt < 6; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            _probe.ScrollRoi(hwnd, gridArea, +14);
            _probe.ParkCursorAtNormalizedPoint(hwnd, ScreenProbe.MarketNeutralParkPoint);
            await Task.Delay(350, ct);
            var after = _probe.Capture(hwnd);
            if (ScreenProbe.IsGridRegionUnchanged(before, after, gridArea))
            {
                if (attempt > 0)
                    _log.Debug("主仓库已向上回滚 {Count} 次并复位至顶部。", attempt);
                return;
            }
            before = after;
        }
    }

    private async Task<CapturedFrame?> WaitForListingModalAsync(nint hwnd, int timeoutMs, CancellationToken ct)
    {
        long deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            ct.ThrowIfCancellationRequested();
            var frame = _probe.Capture(hwnd);
            var probe = _probe.Screen(AnchorKeys.MarketListing).Probe;
            string title = (await _probe.ReadAreaLinesFromFrameAsync(frame, probe.Roi, 2.0))
                .Aggregate("", (acc, line) => acc + line.Text);
            if (ScreenProbe.Normalize(title).Contains("上架", StringComparison.Ordinal))
                return frame;
            await Task.Delay(150, ct);
        }
        return null;
    }

    /// <summary>
    /// 校验已打开的「△ 上架物品」弹窗：
    /// - 若不是目标物品（网格截断重名候选），ESC 关窗并返回 null 继续寻找下一个候选；
    /// - 若命中售位满/安全红线，ESC 关窗并返回显式跳过结果；
    /// - 若全名与安全检查通过，dryRun 则 ESC 汇报，正式模式则按配置降价并单次点击上架。
    /// </summary>
    internal enum ListingAttemptOutcome
    {
        Confirmed,
        PreCheckFailed,
        ClickedButNotClosed,
    }

    private async Task<MarketSellItemOutcome?> HandleOpenedListingModalAsync(
        nint hwnd,
        CapturedFrame openedFrame,
        MarketSellRequest req,
        int adjustSteps,
        bool dryRun,
        int containerIndex,
        CancellationToken ct)
    {
        // 先将光标移至弹窗外安全中转点再等待入场动画、实时行情与防误触冷却就绪：
        // 避免刚点击的仓库格子（如第 5–6 行）恰好与弹窗内的「+」按钮或「上架」按钮重叠，导致 UMG 吞掉悬停事件。
        _probe.ParkCursorAtNormalizedPoint(hwnd, ListingHoverNeutralPoint);
        await Task.Delay(dryRun ? 300 : ListingModalSettleMs, ct);
        var settledFrame = _probe.Capture(hwnd);
        var snapshot = await _probe.ReadListingModalFromFrameAsync(settledFrame, ct);
        var (titleMatched, confirmedTitle) = await MatchModalTitleForRequestAsync(settledFrame, req, ct);
        string displayTitle = confirmedTitle.Length > 0
            ? ScreenProbe.Normalize(confirmedTitle)
            : ScreenProbe.Normalize(snapshot.ItemTitle);
        _log.Debug("已打开「△ 上架物品」核验: 标题=「{Title}」, 匹配={Match}, 安全={Safe}, 数量={Qty}/{Total}, 目标批量={Desired}, 售位={WillUse}/{Avail}, 价格={Price}, 收入={Income}, 按钮=「{Btn}」, 拒绝={Reject}",
            displayTitle, titleMatched, snapshot.IsSafe,
            snapshot.SellQuantity, snapshot.TotalQuantity, req.DesiredQuantity, snapshot.SlotsWillUse, snapshot.SlotsAvailable,
            ScreenProbe.Normalize(snapshot.PriceText), snapshot.ExpectedIncome,
            ScreenProbe.Normalize(snapshot.ActionButtonText), snapshot.RejectReason);

        if (!titleMatched)
        {
            _log.Debug("上架弹窗完整名称「{Actual}」与目标「{Expected}」不符，按 ESC 关闭并继续查找。",
                displayTitle, req.DisplayName);
            await DismissListingModalAsync(hwnd, ct);
            return null;
        }

        if (!snapshot.IsSafe)
        {
            _log.Warning("「{Item}」上架弹窗安全校验未通过:{Reason}，已按 ESC 取消。",
                req.DisplayName, snapshot.RejectReason);
            await DismissListingModalAsync(hwnd, ct);
            var status = snapshot.RejectReason.Contains("售位", StringComparison.Ordinal) ||
                         snapshot.RejectReason.Contains("栏位", StringComparison.Ordinal)
                ? MarketSellStatus.SkippedSlotsFull
                : MarketSellStatus.SkippedSafetyGuard;
            return new MarketSellItemOutcome(req, status, snapshot.RejectReason);
        }

        string qtyLabel = snapshot.SellQuantity is { } sq
            ? (snapshot.TotalQuantity is { } tq ? $"{sq}/{tq}" : $"{sq}")
            : "默认数量";
        string incomeLabel = snapshot.ExpectedIncome is { } inc ? $"{inc:N0}" : ScreenProbe.Normalize(snapshot.IncomeText);

        if (dryRun)
        {
            await DismissListingModalAsync(hwnd, ct);
            string qtyHint = req.DesiredQuantity is > 1 ? $",目标批量:{req.DesiredQuantity}" : "";
            string detail = $"容器#{containerIndex} 核验通过(名称:{displayTitle},数量:{qtyLabel}{qtyHint},预期收入:{incomeLabel},未上架)";
            _log.Information("[只看不卖]「{Item}」{Detail}", req.DisplayName, detail);
            return new MarketSellItemOutcome(req, MarketSellStatus.DryRunVerified, detail);
        }

        // 若已知本轮单次制造产量（如 4.6x30mm AP SX * 150、LA-3C * 4），闭环调节「出售数量」使其贴合本轮产出
        // （绝不超过仓库库存、游戏单笔上限或可用售位，绝不误卖额外自用库存）。
        int? effectiveTargetQty = null;
        if (req.DesiredQuantity is { } desired && desired > 0 &&
            snapshot.SellQuantity is { } curQty && snapshot.TotalQuantity is { } totQty && totQty > 1)
        {
            effectiveTargetQty = Math.Min(desired, totQty);
            if (curQty != effectiveTargetQty.Value)
            {
                var listingSpec = _probe.Screen(AnchorKeys.MarketListing);
                var sliderLeft = listingSpec.Point(AnchorKeys.PointQtySliderLeft);
                var sliderRight = listingSpec.Point(AnchorKeys.PointQtySliderRight);
                var adjusted = await AdjustListingQuantityAsync(
                    effectiveTargetQty.Value,
                    curQty,
                    totQty,
                    snapshot.SlotsWillUse,
                    snapshot.SlotsAvailable,
                    () => _probe.ClickPoint(hwnd, AnchorKeys.MarketListing, AnchorKeys.PointQtyPlus),
                    () => _probe.ClickPoint(hwnd, AnchorKeys.MarketListing, AnchorKeys.PointQtyMinus),
                    ratio => _probe.ClickNormalizedPoint(hwnd, ComputeQuantitySliderPoint(sliderLeft, sliderRight, ratio)),
                    (fromRatio, toRatio) => _probe.DragNormalizedPoints(
                        hwnd,
                        ComputeQuantitySliderPoint(sliderLeft, sliderRight, fromRatio),
                        ComputeQuantitySliderPoint(sliderLeft, sliderRight, toRatio)),
                    () => _probe.ReadListingMetaFromFrameAsync(_probe.Capture(hwnd), ct),
                    (ms, token) => Task.Delay(ms, token),
                    ct);
                _log.Information("「{Item}」已调节上架数量:{Init}/{Total} → {Actual}/{Total}(本轮制造目标:{Target},售位:{WillUse}/{Avail})。",
                    req.DisplayName, curQty, totQty, adjusted.SellQty, adjusted.TotalQty,
                    effectiveTargetQty.Value, adjusted.WillUse, adjusted.Avail);
            }
        }

        // 按配置点击价格「-」按钮 0..3 次（默认 0 次即保持系统推荐在售最低价）。
        for (int step = 0; step < adjustSteps; step++)
        {
            ct.ThrowIfCancellationRequested();
            _probe.ClickPoint(hwnd, AnchorKeys.MarketListing, AnchorKeys.PointPriceMinus);
            await Task.Delay(200, ct);
        }

        // 上架前最后一次同帧安全复核 + 移出再悬停的单次不可重复点击事务。
        MarketListingSnapshot? finalPreSnap = null;
        var attempt = await ExecuteSingleListAttemptAsync(
            async () =>
            {
                var preClickFrame = _probe.Capture(hwnd);
                var preSnap = await _probe.ReadListingModalFromFrameAsync(preClickFrame, ct);
                finalPreSnap = preSnap;
                bool preTitleOk = await IsModalTitleAllowedForRequestAsync(preClickFrame, req, ct);
                if (effectiveTargetQty is { } maxAllowed && preSnap.SellQuantity is { } actualSell && actualSell > maxAllowed)
                {
                    _log.Warning("「{Item}」上架前数量复核超限(当前:{Actual} > 本轮制造上限:{Cap})，已拒绝上架防止误卖库存。",
                        req.DisplayName, actualSell, maxAllowed);
                    return false;
                }
                return preSnap.IsSafe && preTitleOk;
            },
            () => _probe.ClickPointWithFreshHover(
                hwnd, AnchorKeys.MarketListing, AnchorKeys.PointConfirmList, ListingHoverNeutralPoint),
            () => WaitForListingModalClosedAsync(hwnd, 6_000, ct),
            ct);

        if (finalPreSnap is not null)
        {
            qtyLabel = finalPreSnap.SellQuantity is { } fsq
                ? (finalPreSnap.TotalQuantity is { } ftq ? $"{fsq}/{ftq}" : $"{fsq}")
                : qtyLabel;
            incomeLabel = finalPreSnap.ExpectedIncome is { } finc
                ? $"{finc:N0}"
                : (ScreenProbe.Normalize(finalPreSnap.IncomeText).Length > 0
                    ? ScreenProbe.Normalize(finalPreSnap.IncomeText)
                    : incomeLabel);
        }

        if (attempt == ListingAttemptOutcome.PreCheckFailed)
        {
            await DismissListingModalAsync(hwnd, ct);
            return new MarketSellItemOutcome(req, MarketSellStatus.SkippedSafetyGuard,
                "上架前二次校验未通过，已取消且未点击上架");
        }

        if (attempt == ListingAttemptOutcome.ClickedButNotClosed)
        {
            // 按 ESC 之前先保存现场截图与弹窗快照，杜绝盲排查。
            var timeoutFrame = _probe.Capture(hwnd);
            var postSnap = await _probe.ReadListingModalFromFrameAsync(timeoutFrame, ct);
            _log.Warning("「{Item}」已点击「上架」但 6s 内弹窗未关闭，现场读数: 标题=「{Title}」, 数量={Qty}/{Total}, 售位={WillUse}/{Avail}, 价格={Price}, 收入={Income}, 按钮=「{Btn}」。",
                req.DisplayName, ScreenProbe.Normalize(postSnap.ItemTitle),
                postSnap.SellQuantity, postSnap.TotalQuantity, postSnap.SlotsWillUse, postSnap.SlotsAvailable,
                ScreenProbe.Normalize(postSnap.PriceText), postSnap.ExpectedIncome,
                ScreenProbe.Normalize(postSnap.ActionButtonText));
            await _probe.DumpFrameAsync(timeoutFrame, "market-list-timeout");
            await DismissListingModalAsync(hwnd, ct);
            return new MarketSellItemOutcome(req, MarketSellStatus.SkippedSafetyGuard,
                "已点击「上架」但 6s 内弹窗未关闭(已保存诊断截图)，已按 ESC 取消且未重复点击");
        }

        string listedDetail = adjustSteps > 0
            ? $"已上架(数量:{qtyLabel},降价{adjustSteps}档,预期收入:{incomeLabel})"
            : $"已上架(数量:{qtyLabel},推荐最低价,预期收入:{incomeLabel})";
        _log.Information("「{Item}」{Detail}。", req.DisplayName, listedDetail);
        int slotsConsumed = Math.Max(1, finalPreSnap?.SlotsWillUse ?? 1);
        return new MarketSellItemOutcome(req, MarketSellStatus.Listed, listedDetail, slotsConsumed);
    }

    /// <summary>
    /// 不可重复单次上架事务（纯逻辑边界，供单元测试直接验证）：
    /// 仅当点击前复核通过且未取消时发送一次点击，绝不重试二次上架，并显式区分「点击前拦截」与「点击后未关闭」。
    /// </summary>
    internal static NPoint ComputeQuantitySliderPoint(NPoint sliderLeft, NPoint sliderRight, double ratio)
    {
        double clamped = Math.Clamp(ratio, 0.0, 1.0);
        return new NPoint
        {
            X = sliderLeft.X + (sliderRight.X - sliderLeft.X) * clamped,
            Y = (sliderLeft.Y + sliderRight.Y) / 2.0,
        };
    }

    /// <summary>
    /// 「△ 上架物品」出售数量闭环调节器（纯逻辑，供单元测试全路径验证）：
    /// 1) 先点一次「+」或「-」探测实际步长（适配单件 +1、子弹 +1/+10/+60 等任意游戏步长）；
    /// 2) 若剩余差值较大（如 60 → 150 且步长仅 1），点击滑条快速跳至目标附近（若点击轨道未生效自动回退拖拽滑块），
    ///    再点「+」/「-」精准微调；
    /// 3) 遇游戏单笔上限导致数量停滞、或售位超限（WillUse &gt; Avail）立即退回至安全上限；
    ///    若因大步长跨过目标值则立即退回至 &lt;= targetQty，绝不超卖库存或触发售位不足拒单。
    /// </summary>
    internal static Task<(int SellQty, int TotalQty, int? WillUse, int? Avail)> AdjustListingQuantityAsync(
        int targetQty,
        int initialSellQty,
        int totalQty,
        int? initialWillUse,
        int? initialAvail,
        Action clickPlus,
        Action clickMinus,
        Action<double> clickSliderAtRatio,
        Func<Task<(int? SellQty, int? TotalQty, int? WillUse, int? Avail)>> readMetaAsync,
        Func<int, CancellationToken, Task> delayAsync,
        CancellationToken ct) =>
        AdjustListingQuantityAsync(
            targetQty, initialSellQty, totalQty, initialWillUse, initialAvail,
            clickPlus, clickMinus, clickSliderAtRatio, dragSliderBetweenRatios: null,
            readMetaAsync, delayAsync, ct);

    internal static async Task<(int SellQty, int TotalQty, int? WillUse, int? Avail)> AdjustListingQuantityAsync(
        int targetQty,
        int initialSellQty,
        int totalQty,
        int? initialWillUse,
        int? initialAvail,
        Action clickPlus,
        Action clickMinus,
        Action<double> clickSliderAtRatio,
        Action<double, double>? dragSliderBetweenRatios,
        Func<Task<(int? SellQty, int? TotalQty, int? WillUse, int? Avail)>> readMetaAsync,
        Func<int, CancellationToken, Task> delayAsync,
        CancellationToken ct)
    {
        static bool IsSlotOvershot(int? wu, int? av) => wu is > 0 && av is > 0 && wu.Value > av.Value;

        int cur = initialSellQty;
        int total = totalQty;
        int? willUse = initialWillUse;
        int? avail = initialAvail;
        if (targetQty <= 0 || cur == targetQty)
            return (cur, total, willUse, avail);

        const int maxActions = 35;
        int effectiveTarget = targetQty;
        int lastSafeQty = initialSellQty;
        int actions = 0;
        int sliderAttempts = 0;
        bool sliderDragTried = false;
        int stagnant = 0;
        int detectedStep = 1;

        while (actions < maxActions && cur != effectiveTarget)
        {
            ct.ThrowIfCancellationRequested();
            bool needIncrease = cur < effectiveTarget;

            // 大跨度滑条直跳（先经首步探测确认步长较小后再跳，避免大步长无谓滑条误差；最多允许 2 次粗调）
            if (actions >= 1 && sliderAttempts < 2 && total > 1 &&
                Math.Abs(effectiveTarget - cur) > Math.Max(8, detectedStep * 6))
            {
                sliderAttempts++;
                double curRatio = Math.Clamp((double)(cur - 1) / Math.Max(1, total - 1), 0.0, 1.0);
                double targetRatio = Math.Clamp((double)(effectiveTarget - 1) / Math.Max(1, total - 1), 0.0, 1.0);
                clickSliderAtRatio(targetRatio);
                actions++;
                await delayAsync(200, ct);
                var snap = await readMetaAsync();
                if (snap.TotalQty is > 0) total = snap.TotalQty.Value;
                if (snap.WillUse is not null) willUse = snap.WillUse;
                if (snap.Avail is not null) avail = snap.Avail;

                int? jumped = snap.SellQty;
                // 若 UMG 滑条不响应单点轨道而停在原地，自动回退按住当前滑块拖动至目标比例。
                if (jumped == cur && dragSliderBetweenRatios is not null && !sliderDragTried && actions < maxActions)
                {
                    sliderDragTried = true;
                    dragSliderBetweenRatios(curRatio, targetRatio);
                    actions++;
                    await delayAsync(220, ct);
                    var dragSnap = await readMetaAsync();
                    if (dragSnap.TotalQty is > 0) total = dragSnap.TotalQty.Value;
                    if (dragSnap.WillUse is not null) willUse = dragSnap.WillUse;
                    if (dragSnap.Avail is not null) avail = dragSnap.Avail;
                    if (dragSnap.SellQty is not null) jumped = dragSnap.SellQty;
                }

                if (jumped is { } newQty)
                {
                    if (IsSlotOvershot(willUse, avail))
                    {
                        // 滑条跳过了可用售位上限（如 150 发需要 3 槽但仅剩 2 槽）：立刻按售位比例回拉至安全区内，
                        // 并停止后续粗调跳回超限区，由「+」逐格逼近可用售位下的最大可上架数量。
                        sliderAttempts = 2;
                        effectiveTarget = Math.Max(lastSafeQty, Math.Min(effectiveTarget, newQty - 1));
                        cur = newQty;
                        if (cur - lastSafeQty > 6 && actions < maxActions && willUse is > 0 && avail is > 0)
                        {
                            int scaledSafe = (int)Math.Floor(cur * ((double)avail.Value / willUse.Value) * 0.96);
                            int safeTarget = Math.Clamp(scaledSafe, lastSafeQty, cur - 1);
                            double backFrom = Math.Clamp((double)(cur - 1) / Math.Max(1, total - 1), 0.0, 1.0);
                            double backTo = Math.Clamp((double)(safeTarget - 1) / Math.Max(1, total - 1), 0.0, 1.0);
                            if (sliderDragTried && dragSliderBetweenRatios is not null)
                                dragSliderBetweenRatios(backFrom, backTo);
                            else
                                clickSliderAtRatio(backTo);
                            actions++;
                            await delayAsync(200, ct);
                            var backSnap = await readMetaAsync();
                            if (backSnap.TotalQty is > 0) total = backSnap.TotalQty.Value;
                            if (backSnap.WillUse is not null) willUse = backSnap.WillUse;
                            if (backSnap.Avail is not null) avail = backSnap.Avail;
                            if (backSnap.SellQty is { } bq) cur = bq;
                            if (!IsSlotOvershot(willUse, avail)) lastSafeQty = cur;
                        }
                        stagnant = 0;
                        if (IsSlotOvershot(willUse, avail)) break; // 交给循环末尾硬退回守卫安全收敛
                        continue;
                    }

                    stagnant = newQty == cur ? stagnant + 1 : 0;
                    cur = newQty;
                    lastSafeQty = cur;
                }
                else
                {
                    stagnant++;
                }
                if (stagnant >= 2 || cur == effectiveTarget) break;
                continue;
            }

            if (needIncrease) clickPlus();
            else clickMinus();
            actions++;
            await delayAsync(200, ct);

            var next = await readMetaAsync();
            if (next.TotalQty is > 0) total = next.TotalQty.Value;
            if (next.WillUse is not null) willUse = next.WillUse;
            if (next.Avail is not null) avail = next.Avail;
            if (next.SellQty is not { } nextQty)
            {
                stagnant++;
                if (stagnant >= 2) break;
                continue;
            }

            if (nextQty == cur)
            {
                // 数量不再变化：已触及游戏单笔最大堆叠或可用售位上限，立即停手。
                stagnant++;
                if (stagnant >= 2 || actions == 1) break;
                continue;
            }

            int delta = Math.Abs(nextQty - cur);
            if (actions == 1 && delta > 0)
                detectedStep = delta;

            // 若加量导致使用售位超过剩余售位，立即退回一步并停在可用售位对应的最大安全数量，防止被上架前安全闸门拒单。
            if (needIncrease && IsSlotOvershot(willUse, avail))
            {
                cur = nextQty;
                if (actions < maxActions)
                {
                    clickMinus();
                    actions++;
                    await delayAsync(200, ct);
                    var back = await readMetaAsync();
                    if (back.SellQty is { } backQty) cur = backQty;
                    if (back.WillUse is not null) willUse = back.WillUse;
                    if (back.Avail is not null) avail = back.Avail;
                }
                break;
            }

            // 防止大步长（如一次 +60）直接越过目标上限导致超卖：若跨过 effectiveTarget 则立刻回调一次。
            if (needIncrease && nextQty > effectiveTarget && delta > 1)
            {
                cur = nextQty;
                if (actions < maxActions)
                {
                    clickMinus();
                    actions++;
                    await delayAsync(200, ct);
                    var back = await readMetaAsync();
                    if (back.SellQty is { } backQty) cur = backQty;
                    if (back.WillUse is not null) willUse = back.WillUse;
                    if (back.Avail is not null) avail = back.Avail;
                }
                break;
            }

            cur = nextQty;
            if (!IsSlotOvershot(willUse, avail)) lastSafeQty = cur;
            stagnant = 0;
        }

        // 兜底安全守卫：确保绝不以「使用售位 > 可用售位」的非法态离开数量调节器。
        int guardSteps = 0;
        while (IsSlotOvershot(willUse, avail) && guardSteps < 8)
        {
            ct.ThrowIfCancellationRequested();
            clickMinus();
            guardSteps++;
            await delayAsync(200, ct);
            var back = await readMetaAsync();
            if (back.WillUse is not null) willUse = back.WillUse;
            if (back.Avail is not null) avail = back.Avail;
            if (back.SellQty is not { } bq || bq == cur) break;
            cur = bq;
        }

        return (cur, total, willUse, avail);
    }

    internal static async Task<ListingAttemptOutcome> ExecuteSingleListAttemptAsync(
        Func<Task<bool>> verifyBeforeClick,
        Action clickConfirmList,
        Func<Task<bool>> waitClosed,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!await verifyBeforeClick())
            return ListingAttemptOutcome.PreCheckFailed;
        ct.ThrowIfCancellationRequested();
        clickConfirmList();
        return await waitClosed()
            ? ListingAttemptOutcome.Confirmed
            : ListingAttemptOutcome.ClickedButNotClosed;
    }

    internal static async Task<bool> ConfirmListingOnceAsync(
        Func<Task<bool>> verifyBeforeClick,
        Action clickConfirmList,
        Func<Task<bool>> waitClosed,
        CancellationToken ct) =>
        await ExecuteSingleListAttemptAsync(verifyBeforeClick, clickConfirmList, waitClosed, ct)
            == ListingAttemptOutcome.Confirmed;

    private async Task<bool> WaitForListingModalClosedAsync(nint hwnd, int timeoutMs, CancellationToken ct)
    {
        long deadline = Environment.TickCount64 + timeoutMs;
        var probe = _probe.Screen(AnchorKeys.MarketListing).Probe;
        while (Environment.TickCount64 < deadline)
        {
            ct.ThrowIfCancellationRequested();
            var frame = _probe.Capture(hwnd);
            if (await _probe.IsOnMarketSellFromFrameAsync(frame, ct))
            {
                // 同帧确认「上架物品」弹窗标题已消失（背景可能部分透出出售页文字）。
                string title = (await _probe.ReadAreaLinesFromFrameAsync(frame, probe.Roi, 2.0))
                    .Aggregate("", (acc, line) => acc + line.Text);
                if (!ScreenProbe.Normalize(title).Contains("上架物品", StringComparison.Ordinal))
                    return true;
            }
            await Task.Delay(350, ct);
        }
        return false;
    }

    private async Task DismissListingModalAsync(nint hwnd, CancellationToken ct)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            _input.PressEscape();
            if (await WaitForListingModalClosedAsync(hwnd, 2_500, ct))
                return;
        }
    }
}
