using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using Serilog;

namespace DeltaCrafter.Core.L2;

/// <summary>开工结果。Blocked(材料不足/需兑换/售罄)是显式业务结果,与步骤失败(异常)分开。</summary>
public sealed record CraftStartResult(bool Started, TimeSpan? Remaining, string? BlockReason);

/// <summary>一键补齐等待结果：ActionLabel 为生产页右下角按钮文字；BlockReason 非空表示需显式退回并标单设施受阻。</summary>
internal sealed record ReplenishOutcome(string ActionLabel, string? BlockReason = null);

/// <summary>
/// 「选择配方并开始生产」流程。生产界面右下角为同位置三态按钮,其文字即状态:
/// 「一键补齐」=缺料 →(可选)自动购买;「生产」=可开工;「中止」=已在生产(异常)。
/// 开工成功的判据 = 按钮变为「中止」;随后读「剩余时间」作为唯一调度依据。
/// 配方列表因玩家置顶而顺序各异,按完整名称 OCR 定位(已知同形误读单独折叠,
/// 保留型号后缀);滚到列表不再变化为止,并设安全页数上限。
/// </summary>
public sealed class CraftStartFlow
{
    private const int MaxScrollPages = 20; // 安全上限;正常在此之前就会因「见底」停止
    private readonly ScreenProbe _probe;
    private readonly StepRunner _runner;
    private readonly InputBrick _input;
    private readonly ILogger _log;

    public CraftStartFlow(ScreenProbe probe, StepRunner runner, InputBrick input, ILogger log)
    {
        _probe = probe;
        _runner = runner;
        _input = input;
        _log = log.ForContext<CraftStartFlow>();
    }

    /// <param name="searchName">运行期匹配名(通常为 OCR 原文),用于列表定位与选中校验。</param>
    /// <param name="displayName">显示名,用于日志/报告/失败信息。</param>
    public Task<CraftStartResult> StartAsync(nint hwnd, FacilityKey key, string searchName,
        string displayName, bool autoReplenish, CancellationToken ct) =>
        StartAsync(hwnd, key, searchName, displayName, autoReplenish, ct, (Action<TimeSpan?, int?>?)null);

    internal async Task<CraftStartResult> StartAsync(nint hwnd, FacilityKey key, string searchName,
        string displayName, bool autoReplenish, CancellationToken ct, Action<TimeSpan?>? startedCheckpoint) =>
        await StartAsync(hwnd, key, searchName, displayName, autoReplenish, ct,
            startedCheckpoint is null ? null : (remaining, _) => startedCheckpoint(remaining));

    internal async Task<CraftStartResult> StartAsync(nint hwnd, FacilityKey key, string searchName,
        string displayName, bool autoReplenish, CancellationToken ct,
        Action<TimeSpan?, int?>? startedCheckpoint,
        Action<int>? onBatchQuantityObserved = null)
    {
        string facility = FacilityKeys.DisplayName(key);
        var prodSpec = _probe.Screen(AnchorKeys.Production);
        var kw = _probe.Anchors.Keywords;

        await CollectFlow.EnsureOnSpecOpsHomeBeforeSlotClickAsync(
            () => _probe.IsOnAsync(hwnd, AnchorKeys.SpecOpsHome),
            async () =>
            {
                var (png, dumpText) = await _probe.DumpAsync(hwnd, "fail-开工前不在特勤处");
                return new StepFailedException($"打开{facility}生产界面",
                    $"当前画面已不在特勤处总览页，未点击槽位。诊断截图:{png}", png, dumpText);
            }, ct);

        await _runner.RunAsync(hwnd, new Step(
            $"打开{facility}生产界面",
            () => _probe.ClickPoint(hwnd, AnchorKeys.SpecOpsHome, AnchorKeys.FacilitySlot(key)),
            () => _probe.IsOnAsync(hwnd, AnchorKeys.Production),
            TimeSpan.FromSeconds(12)), ct);

        int batchQuantity = await FindAndSelectItemAsync(hwnd, facility, searchName, displayName, prodSpec, ct);
        if (batchQuantity is >= 1 and <= 999)
            onBatchQuantityObserved?.Invoke(batchQuantity);

        string label = await ReadActionLabelAsync(hwnd, prodSpec, ct);
        if (LabelHits(label, kw.ButtonAbort))
            throw new StepFailedException($"{facility}开工前检查",
                "生产界面显示「中止」,槽位并非空闲——与总览观察不一致,中止本轮待人工确认。");

        if (IsReplenishLabel(label, kw.ButtonReplenish))
        {
            if (!autoReplenish)
            {
                await EscBackToHomeAsync(hwnd, ct);
                return new CraftStartResult(false, null, "材料不足(自动补齐已关闭)");
            }
            // 购买是有副作用的动作，只允许点击一次；打开补齐清单后短暂稳定 450ms，
            // 等待弹窗渐入与交易行实时报价加载完毕再点击总价按钮，并重新检查停止请求。
            await BuyMaterialsOnceAsync(
                async () =>
                {
                    await _runner.RunAsync(hwnd, new Step(
                        "打开一键补齐清单",
                        () => _probe.ClickPoint(hwnd, AnchorKeys.Production, AnchorKeys.PointActionButton),
                        () => _probe.IsOnAsync(hwnd, AnchorKeys.ReplenishPopup),
                        TimeSpan.FromSeconds(10)), ct);
                    await Task.Delay(450, ct);
                },
                () =>
                {
                    _log.Information("{Facility}「{Item}」缺料,自动购买(金额随交易行波动,见游戏账单)。", facility, displayName);
                    _probe.ClickPoint(hwnd, AnchorKeys.ReplenishPopup, AnchorKeys.PointBuy);
                }, ct);
            var replenish = await WaitForReplenishOutcomeAsync(hwnd, facility, displayName, prodSpec, ct);
            label = replenish.ActionLabel;
            if (replenish.BlockReason is { Length: > 0 } || !LabelHits(label, kw.ButtonProduce))
            {
                // 售罄、价格变动确认未完成或兑换类材料交易行买不到:显式受阻,绝不循环烧钱重试。
                if (!await _probe.IsOnAsync(hwnd, AnchorKeys.SpecOpsHome))
                    await EscBackToHomeAsync(hwnd, ct);
                return new CraftStartResult(false, null,
                    string.IsNullOrWhiteSpace(replenish.BlockReason)
                        ? "一键补齐后材料仍不足(可能含需兑换材料)"
                        : replenish.BlockReason);
            }
        }

        if (IsLockedRecipeLabel(label))
        {
            // 实测低等级工位选中高等级配方时按钮显示「等级3解锁」等；单设施标需人工，不中断其余设施。
            _log.Warning("{Facility}「{Item}」当前设施等级未解锁({Label})，退出生产页并标记需人工。", facility, displayName, label);
            await EscBackToHomeAsync(hwnd, ct);
            return new CraftStartResult(false, null, $"设施等级未解锁该配方({label})");
        }

        if (!LabelHits(label, kw.ButtonProduce))
        {
            var (png, dumpText) = await _probe.DumpAsync(hwnd, "fail-识别操作按钮");
            throw new StepFailedException($"{facility}识别操作按钮",
                $"按钮文字「{label}」无法归类为 生产/一键补齐/中止。诊断截图:{png}", png, dumpText);
        }

        // 开工点击不可用通用步骤重试；按钮若已变成中止，再点会取消真实制造。
        await ClickStartOnceAsync(
            () => _probe.ClickPoint(hwnd, AnchorKeys.Production, AnchorKeys.PointActionButton),
            () => WaitForStartedAsync(hwnd, facility, prodSpec, ct), ct);
        var result = await CompleteConfirmedStartAsync(
            () => ReadRemainingTimeAsync(hwnd, facility, prodSpec, ct),
            () => ReturnHomeAfterConfirmedStartAsync(hwnd, facility, prodSpec, ct),
            startedCheckpoint is null ? null : remaining => startedCheckpoint(remaining, batchQuantity));
        if (result.Remaining is { } remaining)
            _log.Information("{Facility}「{Item}」已开工,剩余 {Remaining}。", facility, displayName, remaining);
        else
            _log.Warning("{Facility}「{Item}」已确认开工，详情计时未读到，交由总览校正。{Reason}", facility, displayName, result.BlockReason);
        return result;
    }

    internal static async Task ClickStartOnceAsync(Action click, Func<Task> confirm, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        click();
        await confirm();
    }

    /// <summary>打开补齐页与购买之间明确检查取消；购买点击失败也不自动重复。</summary>
    internal static async Task BuyMaterialsOnceAsync(Func<Task> openReplenish, Action buy, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await openReplenish();
        ct.ThrowIfCancellationRequested();
        buy();
    }

    /// <summary>确认开工后的事务缝：每个已知事实先保存，再执行可能失败的下一步。</summary>
    internal static async Task<CraftStartResult> CompleteConfirmedStartAsync(Func<Task<TimeSpan>> readRemaining,
        Func<Task> backToHome, Action<TimeSpan?>? checkpoint)
    {
        checkpoint?.Invoke(null);
        TimeSpan? remaining;
        string? reason = null;
        try { remaining = await readRemaining(); }
        catch (StepFailedException ex) { remaining = null; reason = ex.Message; }
        if (remaining is { } known) checkpoint?.Invoke(known);
        // 返页异常不能被误当成读时异常，否则可能重复发送ESC。
        await backToHome();
        return new CraftStartResult(true, remaining, reason);
    }

    private async Task WaitForStartedAsync(nint hwnd, string facility, ScreenSpec prodSpec, CancellationToken ct)
    {
        long deadline = Environment.TickCount64 + 15_000;
        while (Environment.TickCount64 < deadline)
        {
            ct.ThrowIfCancellationRequested();
            if (LabelHits(await ReadLabelOnceAsync(hwnd, prodSpec), _probe.Anchors.Keywords.ButtonAbort)) return;
            await Task.Delay(700, ct);
        }
        var (png, dump) = await _probe.DumpAsync(hwnd, "fail-确认开工");
        throw new StepFailedException($"确认{facility}开工", "仅点击了一次生产，但尚未确认中止按钮；未重复点击。诊断截图:" + png, png, dump);
    }

    private async Task ReturnHomeAfterConfirmedStartAsync(nint hwnd, string facility, ScreenSpec prodSpec, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!await _probe.IsOnAsync(hwnd, AnchorKeys.Production) ||
            !LabelHits(await ReadLabelOnceAsync(hwnd, prodSpec), _probe.Anchors.Keywords.ButtonAbort))
            throw new StepFailedException($"{facility}开工后返页检查", "已保存开工事实，但当前不是已确认中止态的生产页；未向未知页面发送ESC。");
        await EscBackToHomeAsync(hwnd, ct, retryOnce: false);
    }

    private async Task<int> FindAndSelectItemAsync(nint hwnd, string facility, string searchName,
        string displayName, ScreenSpec prodSpec, CancellationToken ct)
    {
        var listArea = prodSpec.Roi(AnchorKeys.RoiListArea);
        OcrLine? line = null;
        string previousView = "";
        bool reachedBottom = false;
        // 滚动直到找到 / 列表内容不再变化(到底或滚动无效) / 安全上限。每页单次截帧，2x 未命中时同帧 1.5x 回退防漏行。
        int scrolledPages = 0;
        for (int page = 0; page < MaxScrollPages; page++)
        {
            ct.ThrowIfCancellationRequested();
            var (hit, currentView) = await ScanListPageAsync(hwnd, listArea, searchName, page, ct);
            if (hit is null && page == 0)
            {
                // 刚切入生产页时「全部类型」常先于下方配方卡片渐入；首页未命中前停顿复读一次，避免直接滚过置顶配方。
                await Task.Delay(350, ct);
                (hit, currentView) = await ScanListPageAsync(hwnd, listArea, searchName, page, ct);
            }
            if (hit is not null) { line = hit; break; }

            if (currentView.Length > 0 && currentView == previousView)
            {
                reachedBottom = true;
                break;
            }
            previousView = currentView;
            scrolledPages++;
            _probe.ScrollRoi(hwnd, listArea, -5);
            await Task.Delay(700, ct);
        }

        // 若列表初始处于下方位置或下滑过快漏过顶部项，触底后向上回扫一次直至回到顶部。
        if (line is null && reachedBottom && scrolledPages > 0)
        {
            string prevUpView = previousView;
            for (int upPage = 0; upPage < MaxScrollPages; upPage++)
            {
                ct.ThrowIfCancellationRequested();
                _probe.ScrollRoi(hwnd, listArea, +8);
                await Task.Delay(650, ct);
                var (hit, currentView) = await ScanListPageAsync(hwnd, listArea, searchName, upPage, ct);
                if (hit is not null) { line = hit; break; }
                if (currentView.Length > 0 && currentView == prevUpView) break;
                prevUpView = currentView;
            }
        }
        if (line is null)
        {
            var (png, dumpText) = await _probe.DumpAsync(hwnd, "fail-查找物品");
            throw new StepFailedException($"查找物品「{displayName}」",
                (reachedBottom
                    ? $"{facility}列表已滚到底仍未找到(匹配键「{searchName}」)。可用「扫描配方目录」重建候选。"
                    : $"{facility}列表滚动 {MaxScrollPages} 页未找到(或滚轮未生效)。") +
                $"诊断截图:{png}", png, dumpText);
        }

        _probe.ClickFramePoint(hwnd, line.CenterX, line.CenterY);
        long deadline = Environment.TickCount64 + 8000;
        CapturedFrame? lastTitleFrame = null;
        string lastTitle = "";
        // 列表定位与详情标题必须使用相同的完整配方身份规则，不能把短型号
        // 包含在长型号中的现象当成匹配(如 BS / BS ST+、DVC12 / DVC12+P)。
        while (Environment.TickCount64 < deadline)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(800, ct);
            try { lastTitleFrame = _probe.Capture(hwnd); }
            catch (StepFailedException ex)
            {
                throw new StepFailedException($"核对物品「{displayName}」",
                    ex.Message + (lastTitle.Length > 0 ? $" 上次标题读数「{ScreenProbe.Normalize(lastTitle)}」。" : ""), inner: ex);
            }
            var title = await _probe.ReadRecipeTitleFromFrameAsync(lastTitleFrame,
                prodSpec.Roi(AnchorKeys.RoiDetailTitle), searchName, ct);
            lastTitle = title.Text;
            if (title.Matched)
            {
                int batchQty = ScreenProbe.ParseRecipeBatchQuantity(title.Text);
                _log.Debug("详情标题已确认:{Item}，读到:{Text}，单次产量:*{Qty}",
                    displayName, ScreenProbe.Normalize(title.Text), batchQty);
                return batchQty;
            }
            _log.Debug("详情标题校验未通过:期望 {Expected},读到 {Actual}", searchName, ScreenProbe.Normalize(title.Text));
        }
        var (png2, dump2) = lastTitleFrame is not null
            ? await _probe.DumpFrameAsync(lastTitleFrame, "fail-选中物品")
            : await _probe.DumpAsync(hwnd, "fail-选中物品");
        throw new StepFailedException($"选中物品「{displayName}」",
            $"点击后详情标题未出现该物品。诊断截图:{png2}", png2, dump2);
    }

    private async Task<(OcrLine? Hit, string NormalizedView)> ScanListPageAsync(
        nint hwnd, NRect listArea, string searchName, int page, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var frame = _probe.Capture(hwnd);
        var lines = await _probe.ReadAreaLinesFromFrameAsync(frame, listArea, 2.0);
        var hit = PickLine(lines, searchName, page);
        if (hit is null)
        {
            var fallbackLines = await _probe.ReadAreaLinesFromFrameAsync(frame, listArea, 1.5);
            hit = PickLine(fallbackLines, searchName, page);
        }
        if (hit is null && frame.Width >= 1920)
        {
            var nativeLines = await _probe.ReadAreaLinesFromFrameAsync(frame, listArea, 1.0);
            hit = PickLine(nativeLines, searchName, page);
        }
        string view = ScreenProbe.Normalize(string.Concat(lines.Select(l => l.Text)));
        return (hit, view);
    }

    /// <summary>页内只选择完整配方身份匹配的行；型号字符和后缀不使用编辑距离猜测。</summary>
    private OcrLine? PickLine(IReadOnlyList<OcrLine> lines, string searchName, int page)
    {
        var selected = lines.FirstOrDefault(l => TextMatch.MatchesRecipeName(l.Text, searchName));
        if (selected is not null)
        {
            _log.Debug("查找第{Page}页:{Count} 行,完整配方匹配:{Text}", page + 1, lines.Count,
                ScreenProbe.Normalize(selected.Text));
        }
        else
        {
            string sample = string.Join("/", lines.Select(l => ScreenProbe.Normalize(l.Text)).Where(t => t.Length > 0).Take(10));
            _log.Debug("查找第{Page}页:{Count} 行,完整配方匹配:无(读到:[{Sample}])", page + 1, lines.Count, sample);
        }
        return selected;
    }

    private async Task<string> ReadActionLabelAsync(nint hwnd, ScreenSpec prodSpec, CancellationToken ct)
    {
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            string label = await ReadLabelOnceAsync(hwnd, prodSpec);
            if (label.Length > 0) return label;
            await Task.Delay(1200, ct);
        }
        return "";
    }

    internal const int ReplenishOutcomeTimeoutMs = 15_000;
    /// <summary>点击「价格变动提醒」确认按钮后等待弹窗关闭的宽限时长；超时仍滞留则按 ESC 优雅退回。</summary>
    internal const int PriceChangePostConfirmGraceMs = 2_500;
    /// <summary>「价格变动提醒」弹窗出现却无唯一可点按钮的等待宽限；超时后按 ESC 优雅退回。</summary>
    internal const int PriceChangeWithoutButtonGraceMs = 4_000;

    /// <summary>
    /// 补齐后的明确结果:按钮变为「生产」即成功；仍为「一键补齐」/含需兑换材料/价格变动弹窗(已售罄)或确认后未关闭
    /// 均退回生产页并按单设施受阻返回，不再干等 15 秒卡死抛异常。
    /// </summary>
    private Task<ReplenishOutcome> WaitForReplenishOutcomeAsync(nint hwnd, string facility,
        string displayName, ScreenSpec prodSpec, CancellationToken ct) =>
        WaitForReplenishOutcomeCoreAsync(
            facility,
            displayName,
            _probe.Anchors.Keywords,
            (allowClick, token) => _probe.InspectOrConfirmPurchaseDialogAsync(hwnd, token, allowClick),
            token => DismissPriceChangeDialogToProductionAsync(hwnd, token),
            _ => _probe.IsOnAsync(hwnd, AnchorKeys.WarehouseFull),
            token => _probe.IsSoldOutToastVisibleAsync(hwnd, token),
            async token =>
            {
                if (await _probe.IsOnAsync(hwnd, AnchorKeys.ReplenishPopup))
                {
                    await _runner.RunAsync(hwnd, new Step(
                        "关闭售罄补齐清单",
                        () => _input.PressEscape(),
                        async () => await _probe.DetectCraftOverlayScreenAsync(hwnd, token)
                            is AnchorKeys.Production or AnchorKeys.SpecOpsHome,
                        TimeSpan.FromSeconds(6), RetryOnce: false), token);
                }
            },
            _ => _probe.IsOnAsync(hwnd, AnchorKeys.Production),
            _ => ReadLabelOnceAsync(hwnd, prodSpec),
            token => _probe.IsExchangeRequiredReplenishVisibleAsync(hwnd, token),
            token => _runner.RunAsync(hwnd, new Step(
                "关闭需兑换补齐清单",
                () => _input.PressEscape(),
                async () => await _probe.DetectCraftOverlayScreenAsync(hwnd, token)
                    is AnchorKeys.Production or AnchorKeys.SpecOpsHome,
                TimeSpan.FromSeconds(8), RetryOnce: false), token),
            async token =>
            {
                var (png, dumpText) = await _probe.DumpAsync(hwnd, "fail-确认购买缺料");
                return new StepFailedException("确认购买缺料",
                    $"15s 内未识别到购买结果。诊断截图:{png}", png, dumpText);
            },
            () => Environment.TickCount64,
            (ms, token) => Task.Delay(ms, token),
            _log,
            ct);

    /// <summary>
    /// 补齐结果等待纯状态机（可离线确定性单测）：覆盖价格变动提醒正常单次确认、弹窗含「(已售罄)」、
    /// 确认点击后弹窗仍滞留、弹窗无按钮滞留、仓库满、售罄 Toast、需兑换与 15s 超时全路径。
    /// </summary>
    internal static async Task<ReplenishOutcome> WaitForReplenishOutcomeCoreAsync(
        string facility,
        string displayName,
        StateKeywords keywords,
        Func<bool, CancellationToken, Task<PurchaseDialogStatus>> inspectOrConfirmPurchaseDialogAsync,
        Func<CancellationToken, Task> dismissPriceChangeDialogAsync,
        Func<CancellationToken, Task<bool>> isWarehouseFullAsync,
        Func<CancellationToken, Task<bool>> isSoldOutToastVisibleAsync,
        Func<CancellationToken, Task> dismissSoldOutReplenishPopupAsync,
        Func<CancellationToken, Task<bool>> isProductionAsync,
        Func<CancellationToken, Task<string>> readActionLabelOnceAsync,
        Func<CancellationToken, Task<bool>> isExchangeRequiredReplenishVisibleAsync,
        Func<CancellationToken, Task> dismissExchangeReplenishPopupAsync,
        Func<CancellationToken, Task<StepFailedException>> createTimeoutFailureAsync,
        Func<long> tickMs,
        Func<int, CancellationToken, Task> delayAsync,
        ILogger log,
        CancellationToken ct)
    {
        long started = tickMs();
        long deadline = started + ReplenishOutcomeTimeoutMs;
        bool purchaseConfirmationClicked = false;
        long? confirmedClickedAt = null;
        long? dialogWithoutButtonSince = null;
        PurchaseDialogStatus lastDialogStatus = PurchaseDialogStatus.None;

        while (tickMs() < deadline)
        {
            ct.ThrowIfCancellationRequested();
            var dialogStatus = await inspectOrConfirmPurchaseDialogAsync(!purchaseConfirmationClicked, ct);
            ct.ThrowIfCancellationRequested();
            lastDialogStatus = dialogStatus;

            switch (dialogStatus)
            {
                case PurchaseDialogStatus.SoldOut:
                    log.Warning("{Facility}「{Item}」价格变动提醒弹窗显示缺料已售罄，按 ESC 退回生产界面并标记受阻。",
                        facility, displayName);
                    await dismissPriceChangeDialogAsync(ct);
                    return new ReplenishOutcome("", "一键补齐时交易行部分材料已售罄");

                case PurchaseDialogStatus.ConfirmedClicked:
                    purchaseConfirmationClicked = true;
                    confirmedClickedAt = tickMs();
                    // 若弹窗在接近 15s 截止时刻才出现并刚完成首次确认，最多延展一次宽限窗让其自然收盘或优雅 ESC，
                    // 避免既不等满宽限又直接抛 15s 超时把弹窗留在画面上。
                    deadline = Math.Max(deadline, confirmedClickedAt.Value + PriceChangePostConfirmGraceMs + 1_000);
                    dialogWithoutButtonSince = null;
                    log.Information("检测到价格变动购买确认页，已点击一次确认金额按钮。");
                    await delayAsync(900, ct);
                    continue;

                case PurchaseDialogStatus.StillOpenAfterConfirm:
                    // 确认购买后仓库满 Toast 可能在弹窗仍开启期间短暂弹出，必须优先检测，绝不吞掉 WarehouseFullException。
                    if (await isWarehouseFullAsync(ct))
                        throw new WarehouseFullException($"{facility}补齐「{displayName}」材料");
                    if (confirmedClickedAt is { } clickedAt &&
                        tickMs() - clickedAt >= PriceChangePostConfirmGraceMs)
                    {
                        log.Warning("{Facility}「{Item}」价格变动提醒点击确认后仍未关闭，按 ESC 退回生产界面并标记受阻。",
                            facility, displayName);
                        await dismissPriceChangeDialogAsync(ct);
                        return new ReplenishOutcome("", "价格变动提醒确认后未完成购买(可能已售罄或再次涨价)");
                    }
                    await delayAsync(500, ct);
                    continue;

                case PurchaseDialogStatus.StillOpenWithoutButton:
                    if (await isWarehouseFullAsync(ct))
                        throw new WarehouseFullException($"{facility}补齐「{displayName}」材料");
                    dialogWithoutButtonSince ??= tickMs();
                    if (tickMs() - dialogWithoutButtonSince.Value >= PriceChangeWithoutButtonGraceMs)
                    {
                        log.Warning("{Facility}「{Item}」价格变动提醒弹窗未出现可点击确认按钮，按 ESC 退回生产界面并标记受阻。",
                            facility, displayName);
                        await dismissPriceChangeDialogAsync(ct);
                        return new ReplenishOutcome("", "价格变动提醒弹窗无法确认购买(可能已售罄或无勾选项)");
                    }
                    await delayAsync(500, ct);
                    continue;

                case PurchaseDialogStatus.None:
                default:
                    dialogWithoutButtonSince = null;
                    break;
            }

            if (await isWarehouseFullAsync(ct))
                throw new WarehouseFullException($"{facility}补齐「{displayName}」材料");

            if (await isSoldOutToastVisibleAsync(ct))
            {
                log.Warning("{Facility}「{Item}」补齐购买时交易行商品已售罄，尝试退出补齐弹窗。", facility, displayName);
                await dismissSoldOutReplenishPopupAsync(ct);
                throw new StepFailedException("确认购买缺料",
                    $"{facility}补齐「{displayName}」时部分商品已售罄、购买失败，已退出补齐弹窗等待重试。");
            }

            if (await isProductionAsync(ct))
            {
                string label = await readActionLabelOnceAsync(ct);
                if (LabelHits(label, keywords.ButtonProduce))
                    return new ReplenishOutcome(label);
                if (LabelHits(label, keywords.ButtonAbort))
                    throw new StepFailedException("确认购买缺料",
                        $"{facility}购买后按钮处于「中止」态（该槽位可能已在制造中），已中止本轮待确认。");
                // 等足 Toast 的主要显示窗口后，仍为补齐态才判定普通缺料。
                if (tickMs() - started >= 3_000 && IsReplenishLabel(label, keywords.ButtonReplenish))
                    return new ReplenishOutcome(label, "一键补齐后材料仍不足(可能含需兑换材料)");
            }
            else if (tickMs() - started >= 4_000 &&
                     await isExchangeRequiredReplenishVisibleAsync(ct))
            {
                // 实测补齐清单含「前去兑换」材料时弹窗不会自动关闭；按一次 ESC 退回生产页并显式标记受阻。
                log.Information("{Facility}「{Item}」补齐清单包含需兑换材料，退出弹窗并标记需人工。", facility, displayName);
                await dismissExchangeReplenishPopupAsync(ct);
                return new ReplenishOutcome("", "一键补齐后材料仍不足(含需兑换材料)");
            }

            await delayAsync(400, ct);
        }

        // 若等待截止时刚观察到弹窗无按钮滞留，再复核一次确认其仍在画面上后优雅按 ESC 退回，绝不抛 15s 超时遗留弹窗。
        if (lastDialogStatus == PurchaseDialogStatus.StillOpenWithoutButton)
        {
            var finalCheck = await inspectOrConfirmPurchaseDialogAsync(false, ct);
            if (finalCheck is PurchaseDialogStatus.SoldOut
                or PurchaseDialogStatus.StillOpenAfterConfirm
                or PurchaseDialogStatus.StillOpenWithoutButton)
            {
                log.Warning("{Facility}「{Item}」价格变动提醒弹窗在等待截止时仍未关闭，按 ESC 退回生产界面并标记受阻。",
                    facility, displayName);
                await dismissPriceChangeDialogAsync(ct);
                return new ReplenishOutcome("", finalCheck == PurchaseDialogStatus.SoldOut
                    ? "一键补齐时交易行部分材料已售罄"
                    : "价格变动提醒弹窗无法确认购买(可能已售罄或无勾选项)");
            }
        }

        throw await createTimeoutFailureAsync(ct);
    }

    private Task DismissPriceChangeDialogToProductionAsync(nint hwnd, CancellationToken ct) =>
        DismissPriceChangeDialogToProductionCoreAsync(
            token => _probe.DetectCraftOverlayScreenAsync(hwnd, token),
            (stepName, expectedScreens, token) => _runner.RunAsync(hwnd, new Step(
                stepName,
                () => _input.PressEscape(),
                async () => await _probe.DetectCraftOverlayScreenAsync(hwnd, token) is { } landed
                    && expectedScreens.Contains(landed),
                TimeSpan.FromSeconds(6), RetryOnce: false), token),
            ct);

    internal static async Task DismissPriceChangeDialogToProductionCoreAsync(
        Func<CancellationToken, Task<string?>> detectOverlayScreenAsync,
        Func<string, string[], CancellationToken, Task> pressEscStepAsync,
        CancellationToken ct)
    {
        // 实机 2026-12-02 04:05 日志证实：在「价格变动提醒」页按 1 次 ESC 直接退回生产页；
        // 若某版本先退回「一键补齐清单」，再补按 1 次 ESC 退回生产页；
        // 使用单帧从深到浅的模态层级分类（price-change-dialog → replenish-popup → production → specops-home），
        // 防止半透明遮罩下露出的顶栏「全部类型」让弹窗尚未关闭就提前通过校验。
        await pressEscStepAsync(
            "关闭价格变动提醒弹窗",
            [AnchorKeys.ReplenishPopup, AnchorKeys.Production, AnchorKeys.SpecOpsHome],
            ct);

        if (await detectOverlayScreenAsync(ct) == AnchorKeys.ReplenishPopup)
        {
            await pressEscStepAsync(
                "关闭一键补齐清单",
                [AnchorKeys.Production, AnchorKeys.SpecOpsHome],
                ct);
        }
    }

    private Task<string> ReadLabelOnceAsync(nint hwnd, ScreenSpec prodSpec)
    {
        var keywords = _probe.Anchors.Keywords;
        return _probe.ReadActionButtonLabelAsync(hwnd, prodSpec.Roi(AnchorKeys.RoiActionButton), label =>
            LabelHits(label, keywords.ButtonProduce) ||
            IsReplenishLabel(label, keywords.ButtonReplenish) ||
            LabelHits(label, keywords.ButtonAbort) ||
            IsLockedRecipeLabel(label));
    }

    /// <summary>一键补齐按钮判定：除配置关键词外，兼容实测 2x 高频 OCR 误读「一卜齐」「一健补齐」「一补齐」。</summary>
    internal static bool IsReplenishLabel(string normalizedLabel, IEnumerable<string> keywords) =>
        normalizedLabel.Length > 0 &&
        !normalizedLabel.Contains("中止", StringComparison.Ordinal) &&
        !normalizedLabel.Contains("生产", StringComparison.Ordinal) &&
        (LabelHits(normalizedLabel, keywords) ||
         normalizedLabel.Contains("一卜齐", StringComparison.Ordinal) ||
         normalizedLabel.Contains("一健补齐", StringComparison.Ordinal) ||
         normalizedLabel.Contains("一补齐", StringComparison.Ordinal));

    /// <summary>未解锁配方按钮判定（实测「等级3解锁」「立等级彐解锁」「Lv.3解锁」）：单设施标记需人工，不中断整轮。</summary>
    internal static bool IsLockedRecipeLabel(string normalizedLabel) =>
        normalizedLabel.Length > 0 &&
        !normalizedLabel.Contains("生产", StringComparison.Ordinal) &&
        !normalizedLabel.Contains("中止", StringComparison.Ordinal) &&
        !normalizedLabel.Contains("补齐", StringComparison.Ordinal) &&
        normalizedLabel.Contains("解锁", StringComparison.Ordinal) &&
        (normalizedLabel.Contains("等级", StringComparison.Ordinal) ||
         normalizedLabel.Contains("LV", StringComparison.OrdinalIgnoreCase));

    private static bool LabelHits(string normalizedLabel, IEnumerable<string> keywords) =>
        keywords.Any(k => k.Length > 0 &&
            normalizedLabel.Contains(ScreenProbe.Normalize(k), StringComparison.Ordinal));

    private async Task<TimeSpan> ReadRemainingTimeAsync(nint hwnd, string facility,
        ScreenSpec prodSpec, CancellationToken ct)
    {
        long deadline = Environment.TickCount64 + 12_000;
        (TimeSpan Remaining, long CapturedAt)? previous = null;
        while (Environment.TickCount64 < deadline)
        {
            ct.ThrowIfCancellationRequested();
            long capturedAt = Environment.TickCount64;
            var frame = _probe.Capture(hwnd);
            var readout = await _probe.ReadCountdownFromFrameAsync(frame,
                prodSpec.Roi(AnchorKeys.RoiRemainingTime), labelledDetail: true);
            _log.Debug("{Facility}详情计时读数:{Text}", facility, ScreenProbe.Normalize(readout.Text));
            if (readout.Remaining is { } remaining)
            {
                if (previous is { } prev && ScreenProbe.CountdownReadingsConsistent(prev.Remaining, prev.CapturedAt, remaining, capturedAt))
                {
                    var adjusted = remaining - TimeSpan.FromMilliseconds(Environment.TickCount64 - capturedAt);
                    return adjusted > TimeSpan.Zero ? adjusted : TimeSpan.Zero;
                }
                previous = (remaining, capturedAt);
            }
            await Task.Delay(700, ct);
        }
        var (png, dumpText) = await _probe.DumpAsync(hwnd, "fail-读取剩余时间");
        throw new StepFailedException($"读取{facility}剩余时间",
            $"开工后读不到剩余时间,无法调度下一轮。诊断截图:{png}", png, dumpText);
    }

    private Task EscBackToHomeAsync(nint hwnd, CancellationToken ct, bool retryOnce = true) =>
        _runner.RunAsync(hwnd, new Step(
            "返回特勤处总览",
            () => _input.PressEscape(),
            () => _probe.IsOnAsync(hwnd, AnchorKeys.SpecOpsHome),
            TimeSpan.FromSeconds(8), RetryOnce: retryOnce), ct);

    /// <summary>
    /// 判定单设施开工抛出的异常是否属于「可局部隔离的业务步骤失败」：
    /// 仅对普通 StepFailedException 放行隔离（如找不到配方、操作按钮识别失败、确认购买超时、读时超时等）；
    /// 凡属用户取消、仓库空间不足、未知画面卡死、窗口失焦/关闭、网络断线或未知确认弹窗（含 InnerException 链），
    /// 均视为全局中断，立即中止整轮绝不继续操作后续工位或交易行。
    /// </summary>
    internal static bool IsIsolatableCraftFailure(Exception ex)
    {
        if (ex is not StepFailedException || ex is WarehouseFullException || ex is UnknownScreenStuckException)
            return false;

        for (Exception? cur = ex; cur is not null; cur = cur.InnerException)
        {
            if (cur is OperationCanceledException or WarehouseFullException or UnknownScreenStuckException)
                return false;
            if (cur is StepFailedException sfe && IsGlobalAbortStep(sfe.StepName))
                return false;
        }
        return true;
    }

    private static bool IsGlobalAbortStep(string stepName) =>
        stepName is "窗口状态" or "读取游戏画面" or "窗口前台化"
            or "业务中断" or "流程中网络断开" or "确认网络重连" or "断线重启"
            or "未知确认弹窗";

    internal const string PriceChangeDialogScreen = "price-change-dialog";

    /// <summary>
    /// 单设施开工抛出可隔离步骤失败后的安全返页恢复：
    /// 按严格递减层级 DAG（price-change-dialog → replenish-popup → production → specops-home）发送有界 ESC，
    /// 每步必须正确认出当前已知界面且退入更浅层级，绝不对未知画面盲按 ESC。
    /// </summary>
    internal Task<bool> RecoverToSpecOpsHomeAsync(nint hwnd, CancellationToken ct) =>
        RecoverToSpecOpsHomeCoreAsync(
            _ => _probe.IsOnAsync(hwnd, AnchorKeys.SpecOpsHome),
            async token =>
            {
                string? overlay = await _probe.DetectCraftOverlayScreenAsync(hwnd, token);
                return overlay is PriceChangeDialogScreen or AnchorKeys.ReplenishPopup or AnchorKeys.Production
                    ? overlay
                    : null;
            },
            (stepName, targets, token) => _runner.RunAsync(hwnd, new Step(
                stepName,
                () => _input.PressEscape(),
                async () => await _probe.DetectCraftOverlayScreenAsync(hwnd, token) is { } landed
                    && targets.Contains(landed),
                TimeSpan.FromSeconds(6), RetryOnce: false), token),
            _log,
            ct);

    internal static async Task<bool> RecoverToSpecOpsHomeCoreAsync(
        Func<CancellationToken, Task<bool>> isSpecOpsHomeAsync,
        Func<CancellationToken, Task<string?>> detectRecoverableCraftScreenAsync,
        Func<string, string[], CancellationToken, Task> pressEscStepAsync,
        ILogger log,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (await isSpecOpsHomeAsync(ct))
            return true;

        int lastDepth = int.MaxValue;
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            string? screen = await detectRecoverableCraftScreenAsync(ct);
            if (screen is null)
                return false;

            int depth = screen switch
            {
                AnchorKeys.Production => 1,
                AnchorKeys.ReplenishPopup => 2,
                PriceChangeDialogScreen => 3,
                _ => 0,
            };
            if (depth == 0 || depth >= lastDepth)
                return false;
            lastDepth = depth;

            string[] targets = screen switch
            {
                AnchorKeys.Production => [AnchorKeys.SpecOpsHome],
                AnchorKeys.ReplenishPopup => [AnchorKeys.SpecOpsHome, AnchorKeys.Production],
                PriceChangeDialogScreen => [AnchorKeys.SpecOpsHome, AnchorKeys.Production, AnchorKeys.ReplenishPopup],
                _ => [],
            };
            string stepName = screen == AnchorKeys.Production ? "异常后返回特勤处总览" : "异常后关闭补齐弹窗";
            log.Information("单设施开工异常后检测到安全可退界面({Screen})，按 ESC 退回特勤处总览。", screen);
            try
            {
                await pressEscStepAsync(stepName, targets, ct);
            }
            catch (StepFailedException ex) when (IsIsolatableCraftFailure(ex))
            {
                log.Warning("异常后退回特勤处总览未完成:{Reason}", ex.Message);
                return false;
            }
            if (await isSpecOpsHomeAsync(ct))
                return true;
        }
        return false;
    }
}
