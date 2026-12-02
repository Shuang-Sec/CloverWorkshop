using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using Serilog;

namespace DeltaCrafter.Core.L2;

/// <summary>
/// 调度计算与状态持久化(state.json)。时间依据只有一条:游戏内倒计时的 OCR 读数。
/// NeedsManual 的设施不参与触发计算(避免反复空跑),但每轮执行仍会重新观察它,
/// 用户补齐材料后下一轮自动恢复。失败退避闸门由成功一轮清除。
/// </summary>
public sealed class ScheduleEngine
{
    private readonly JsonStoreBrick _store;
    private readonly string _statePath;
    private readonly IClock _clock;
    private readonly ILogger _log;
    // 串行化 State 读写与落盘：UI 定时刷新、10 秒调度线程与执行线程会并发访问同一状态对象。
    private readonly object _gate = new();

    public ScheduleState State { get; }

    public ScheduleEngine(JsonStoreBrick store, string statePath, IClock clock, ILogger log)
    {
        _store = store;
        _statePath = statePath;
        _clock = clock;
        _log = log.ForContext<ScheduleEngine>();
        State = store.LoadOrCreate(statePath, ScheduleState.CreateDefault);
    }

    public void RecordObservation(FacilityKey key, FacilityPhase phase, string itemName,
        DateTimeOffset? readyAt, string? manualReason)
    {
        lock (_gate)
        {
            var rt = State.For(key);
            rt.Phase = phase;
            rt.ItemName = itemName;
            rt.ReadyAt = readyAt;
            rt.ManualReason = manualReason;
            rt.ObservedAt = _clock.Now;
            Save();
        }
    }

    /// <summary>线程安全地复制四个设施运行态快照，避免 UI 枚举与执行线程写盘竞争。</summary>
    internal IReadOnlyList<FacilityRuntime> SnapshotFacilities()
    {
        lock (_gate)
        {
            return State.Facilities.Select(f => new FacilityRuntime
            {
                Key = f.Key,
                Phase = f.Phase,
                ItemName = f.ItemName,
                ReadyAt = f.ReadyAt,
                ManualReason = f.ManualReason,
                ObservedAt = f.ObservedAt,
                LastAssistantCraftedItem = f.LastAssistantCraftedItem,
                LastAssistantCraftedQuantity = f.LastAssistantCraftedQuantity,
            }).ToList();
        }
    }

    /// <summary>
    /// 基于实机游戏截图与运行日志直接核验的多产出配方默认单次产量表（仅在本地尚未从实机学习到该配方产量时兜底；
    /// 一旦生产界面实机读出新产量并写入 KnownRecipeBatchQuantities，实机读数始终优先于本表）。
    /// </summary>
    private static readonly IReadOnlyDictionary<string, int> VerifiedDefaultBatchQuantities =
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [TextMatch.RecipeCanonical("4.6x30mm AP SX")] = 150,
            [TextMatch.RecipeCanonical(".300 BLK TAC-TX")] = 120,
            [TextMatch.RecipeCanonical(".50 BMG M903 SLAP")] = 10,
            [TextMatch.RecipeCanonical(".50 BMG M3 K-0")] = 15,
            [TextMatch.RecipeCanonical(".50 BMG M10 RAZOR")] = 15,
            [TextMatch.RecipeCanonical("7.62x54R SNB")] = 60,
            [TextMatch.RecipeCanonical("7.62x51mm M61")] = 60,
            [TextMatch.RecipeCanonical("6.8x51mm AP")] = 60,
            [TextMatch.RecipeCanonical("LA-3C绿色激光镭指")] = 4,
        };

    internal void RecordAssistantCraftStarted(FacilityKey key, string itemName, int? batchQuantity = null)
    {
        if (string.IsNullOrWhiteSpace(itemName)) return;
        lock (_gate)
        {
            var rt = State.For(key);
            rt.LastAssistantCraftedItem = itemName.Trim();
            if (batchQuantity is >= 1 and <= 999)
            {
                rt.LastAssistantCraftedQuantity = batchQuantity;
                State.KnownRecipeBatchQuantities ??= new(StringComparer.Ordinal);
                string canonical = TextMatch.RecipeCanonical(itemName);
                if (canonical.Length > 0)
                    State.KnownRecipeBatchQuantities[canonical] = batchQuantity.Value;
            }
            Save();
        }
    }

    /// <summary>将生产详情页实机读出的配方单次产出数量（如 *4 / *150）持久化到 state.json，供后续同轮及跨轮上架复用。</summary>
    internal void RecordKnownRecipeBatchQuantity(string itemName, int batchQuantity)
    {
        if (string.IsNullOrWhiteSpace(itemName) || batchQuantity is < 1 or > 999) return;
        string canonical = TextMatch.RecipeCanonical(itemName);
        if (canonical.Length == 0) return;
        lock (_gate)
        {
            State.KnownRecipeBatchQuantities ??= new(StringComparer.Ordinal);
            if (State.KnownRecipeBatchQuantities.TryGetValue(canonical, out int existing) && existing == batchQuantity)
                return;
            State.KnownRecipeBatchQuantities[canonical] = batchQuantity;
            Save();
        }
    }

    /// <summary>
    /// 按「实机已学习缓存 → 实机截图标定默认表」顺序查询配方单次制造产出数量；
    /// 未知配方返回 null（保持交易行弹窗默认单件/单组数量，绝不猜测）。
    /// </summary>
    internal int? ResolveKnownRecipeBatchQuantity(string displayName, string? matchName = null)
    {
        lock (_gate)
            return ResolveKnownRecipeBatchQuantityLocked(displayName, matchName);
    }

    private int? ResolveKnownRecipeBatchQuantityLocked(string displayName, string? matchName = null)
    {
        var learned = State.KnownRecipeBatchQuantities;
        if (learned is not null && learned.Count > 0)
        {
            foreach (string? candidate in new[] { displayName, matchName })
            {
                if (string.IsNullOrWhiteSpace(candidate)) continue;
                string key = TextMatch.RecipeCanonical(candidate);
                if (key.Length > 0 && learned.TryGetValue(key, out int qty) && qty is >= 1 and <= 999)
                    return qty;
            }
        }
        return TryGetVerifiedDefaultBatchQuantity(displayName, matchName);
    }

    internal static int? TryGetVerifiedDefaultBatchQuantity(string displayName, string? matchName = null)
    {
        foreach (string? candidate in new[] { displayName, matchName })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            string key = TextMatch.RecipeCanonical(candidate);
            if (key.Length > 0 && VerifiedDefaultBatchQuantities.TryGetValue(key, out int qty))
                return qty;
        }
        return null;
    }

    /// <summary>
    /// 原子落盘领取检查点：在单次持锁与单次写盘内同步将设施置为空闲、清空上次助手开工标记，
    /// 并将通过白名单核验的待上架项持久化写入 state.json（附带已知单次批量数量），
    /// 杜绝领取后尚未写待售队列即崩溃或取消导致产物滞留仓库。
    /// </summary>
    internal PendingMarketSale? RecordCollectionCheckpoint(FacilityKey key, MarketSellRequest? pendingSale = null)
    {
        lock (_gate)
        {
            var rt = State.For(key);
            rt.Phase = FacilityPhase.Idle;
            rt.ItemName = "";
            rt.ReadyAt = null;
            rt.ManualReason = null;
            rt.ObservedAt = _clock.Now;
            rt.LastAssistantCraftedItem = null;
            rt.LastAssistantCraftedQuantity = null;

            PendingMarketSale? enqueued = null;
            if (pendingSale is not null &&
                (!string.IsNullOrWhiteSpace(pendingSale.DisplayName) || !string.IsNullOrWhiteSpace(pendingSale.MatchName)))
            {
                enqueued = AppendPendingSaleLocked(pendingSale);
            }

            Save();
            return enqueued is null ? null : ClonePendingSale(enqueued);
        }
    }

    /// <summary>将单件通过核验的待上架请求立即持久化到 state.json（断点续卖队列）。</summary>
    internal PendingMarketSale EnqueuePendingSale(MarketSellRequest request)
    {
        lock (_gate)
        {
            var entry = AppendPendingSaleLocked(request);
            Save();
            return ClonePendingSale(entry);
        }
    }

    private PendingMarketSale AppendPendingSaleLocked(MarketSellRequest request)
    {
        State.PendingSales ??= [];
        int? qty = request.DesiredQuantity is >= 1 and <= 999
            ? request.DesiredQuantity
            : ResolveKnownRecipeBatchQuantityLocked(request.DisplayName, request.MatchName);
        var entry = new PendingMarketSale
        {
            Id = string.IsNullOrWhiteSpace(request.PendingSaleId)
                ? Guid.NewGuid().ToString("N")
                : request.PendingSaleId.Trim(),
            Facility = request.Facility,
            DisplayName = request.DisplayName,
            MatchName = request.MatchName,
            ExpectedPresetName = request.ExpectedPresetName,
            ExpectedPresetMatchName = request.ExpectedPresetMatchName,
            DesiredQuantity = qty,
            EnqueuedAt = _clock.Now,
        };
        State.PendingSales.Add(entry);
        return entry;
    }

    /// <summary>线程安全地复制持久化待上架队列快照；自动剔除损坏空条目，并为手工编辑缺少 Id 的条目补齐 Id 并落盘。</summary>
    internal IReadOnlyList<PendingMarketSale> SnapshotPendingSales()
    {
        lock (_gate)
        {
            var list = State.PendingSales;
            if (list is null || list.Count == 0)
                return [];

            bool patched = list.RemoveAll(item => item is null) > 0;
            foreach (var item in list)
            {
                if (string.IsNullOrWhiteSpace(item.Id))
                {
                    item.Id = Guid.NewGuid().ToString("N");
                    patched = true;
                }
            }
            if (patched) Save();
            return list.Select(ClonePendingSale).ToList();
        }
    }

    /// <summary>若同轮重造新学到了某配方的单次产量，同步回填到已持久化的待售条目。</summary>
    internal bool UpdatePendingSaleQuantity(string id, int quantity)
    {
        if (string.IsNullOrWhiteSpace(id) || quantity is < 1 or > 999)
            return false;
        lock (_gate)
        {
            var list = State.PendingSales;
            if (list is null) return false;
            var found = list.FirstOrDefault(s => s is not null && string.Equals(s.Id, id, StringComparison.Ordinal));
            if (found is null || found.DesiredQuantity == quantity)
                return false;
            found.DesiredQuantity = quantity;
            Save();
            return true;
        }
    }

    /// <summary>按唯一 Id 幂等核销已由交易行处理完毕的待售条目并落盘。</summary>
    internal bool RemovePendingSale(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;
        lock (_gate)
        {
            var list = State.PendingSales;
            if (list is null || list.Count == 0)
                return false;
            int removed = list.RemoveAll(s => s is null || string.Equals(s.Id, id, StringComparison.Ordinal));
            if (removed == 0) return false;
            Save();
            return true;
        }
    }

    /// <summary>
    /// 在进入交易行前清理无效、对应设施不存在或已关闭自动上架、或超过留存上限的陈旧待售条目，
    /// 保证用户关闭某工位自动上架、状态文件损坏或长期停机重启后不会崩溃或意外卖出陈旧库存。
    /// </summary>
    internal IReadOnlyList<(PendingMarketSale Sale, string Reason)> PrunePendingSales(
        CraftPlanConfig plan, TimeSpan maxAge)
    {
        lock (_gate)
        {
            var list = State.PendingSales;
            if (list is null || list.Count == 0)
                return [];

            var pruned = new List<(PendingMarketSale Sale, string Reason)>();
            var kept = new List<PendingMarketSale>(list.Count);
            bool droppedNull = false;
            var now = _clock.Now;
            foreach (var item in list)
            {
                if (item is null)
                {
                    droppedNull = true;
                    continue;
                }
                if (string.IsNullOrWhiteSpace(item.DisplayName) && string.IsNullOrWhiteSpace(item.MatchName))
                {
                    pruned.Add((ClonePendingSale(item), "待售条目名称为空"));
                    continue;
                }
                var facilityPlan = plan.Facilities.FirstOrDefault(f => f.Key == item.Facility);
                if (facilityPlan is null)
                {
                    pruned.Add((ClonePendingSale(item), "待售条目所属设施无效"));
                    continue;
                }
                if (!facilityPlan.AutoSell)
                {
                    pruned.Add((ClonePendingSale(item), "该设施已关闭自动上架"));
                    continue;
                }
                if (maxAge > TimeSpan.Zero && item.EnqueuedAt != default && now - item.EnqueuedAt > maxAge)
                {
                    pruned.Add((ClonePendingSale(item), $"已超过 {(int)maxAge.TotalHours} 小时留存上限"));
                    continue;
                }
                kept.Add(item);
            }
            if (pruned.Count > 0 || droppedNull)
            {
                State.PendingSales = kept;
                Save();
            }
            return pruned;
        }
    }

    private static PendingMarketSale ClonePendingSale(PendingMarketSale src) => new()
    {
        Id = src.Id,
        Facility = src.Facility,
        DisplayName = src.DisplayName,
        MatchName = src.MatchName,
        ExpectedPresetName = src.ExpectedPresetName,
        ExpectedPresetMatchName = src.ExpectedPresetMatchName,
        DesiredQuantity = src.DesiredQuantity,
        EnqueuedAt = src.EnqueuedAt,
    };

    internal string? GetLastAssistantCraftedItem(FacilityKey key)
    {
        lock (_gate)
            return State.For(key).LastAssistantCraftedItem;
    }

    internal int? GetLastAssistantCraftedQuantity(FacilityKey key)
    {
        lock (_gate)
            return State.For(key).LastAssistantCraftedQuantity;
    }

    internal void ClearLastAssistantCraftedItem(FacilityKey key)
    {
        lock (_gate)
        {
            var rt = State.For(key);
            if (rt.LastAssistantCraftedItem is null && rt.LastAssistantCraftedQuantity is null) return;
            rt.LastAssistantCraftedItem = null;
            rt.LastAssistantCraftedQuantity = null;
            Save();
        }
    }

    /// <summary>线程安全地读取最近一次执行摘要，避免时间与摘要字段撕裂。</summary>
    internal (DateTimeOffset? LastRunAt, string? Summary, bool Failed) SnapshotLastRunInfo()
    {
        lock (_gate)
            return (State.LastRunAt, State.LastRunSummary, State.LastRunFailed);
    }

    /// <summary>
    /// 下次执行时刻。取启用设施中最早的需求点:
    /// 制造中 → 完成时刻 + 随机收取延迟;可领取/空闲/从未观察 → 现在;NeedsManual → 不触发。
    /// 失败退避期内不早于退避截止。没有任何启用设施需要动作时返回 null。
    /// </summary>
    public DateTimeOffset? ComputeNextRunAt(CraftPlanConfig plan, AppSettings settings)
    {
        lock (_gate)
        {
            var now = _clock.Now;
            DateTimeOffset? next = null;
            foreach (var fp in plan.Facilities.Where(f => f.Enabled))
            {
                var rt = State.For(fp.Key);
                DateTimeOffset? candidate = rt.Phase switch
                {
                    FacilityPhase.Crafting when rt.ReadyAt is { } ready =>
                        ready + ResolveCollectDelay(fp.Key, ready, settings),
                    FacilityPhase.Crafting => now, // 制造中但没有读数,重新观察
                    FacilityPhase.ReadyToCollect or FacilityPhase.Idle or FacilityPhase.Unknown => now,
                    FacilityPhase.NeedsManual => null,
                    _ => null,
                };
                if (candidate is { } c && (next is null || c < next)) next = c;
            }

            if (next is { } n && State.FailureBackoffUntil is { } backoff && backoff > n)
                next = backoff;
            return next;
        }
    }

    /// <summary>倒计时结束后至少等待的秒数：默认 60 秒。</summary>
    internal const int MinCollectDelaySeconds = 60;

    /// <summary>在最小等待之上追加的随机跨度（秒）：默认 240，也就是 1–5 分钟窗口。</summary>
    internal const int CollectDelayRandomSpanSeconds = 240;

    /// <summary>
    /// 倒计时结束后的随机收取延迟。用户要的是“倒计时结束后 1–5 分钟再去特勤处领取”，
    /// 既不要卡在完成瞬间，也不要每天同一时刻；但调度器每 10 秒就要算一次下次执行，
    /// 所以延迟必须由“设施 + 完成时刻所在分钟”稳定推导，不能每次调用重新掷骰子。
    /// 下限取设置里的执行缓冲（不低于 60 秒），上限为下限 + 240 秒。
    /// </summary>
    internal static TimeSpan ResolveCollectDelay(FacilityKey key, DateTimeOffset readyAt, AppSettings settings)
    {
        int floor = Math.Max(MinCollectDelaySeconds, settings.RunBufferSeconds);
        return TimeSpan.FromSeconds(floor + StableOffsetSeconds(key, readyAt));
    }

    /// <summary>FNV-1a 稳定散列，取 0–240 秒偏移；同一单制造重复计算得到同一结果。</summary>
    internal static int StableOffsetSeconds(FacilityKey key, DateTimeOffset readyAt)
    {
        unchecked
        {
            string token = $"{key}|{readyAt.ToUnixTimeSeconds() / 60}";
            uint hash = 2166136261;
            foreach (char character in token)
            {
                hash ^= character;
                hash *= 16777619;
            }
            return (int)(hash % (uint)(CollectDelayRandomSpanSeconds + 1));
        }
    }

    /// <summary>
    /// 启用设施中最早的制造完成时刻；没有可读完成时刻时返回 null。
    /// 调度器用它把“预启动游戏”压到倒计时结束之后，避免还没到点就把游戏拉起来。
    /// </summary>
    internal DateTimeOffset? EarliestCraftCompletionAt(CraftPlanConfig plan)
    {
        lock (_gate)
        {
            DateTimeOffset? earliest = null;
            foreach (var fp in plan.Facilities.Where(f => f.Enabled))
            {
                var rt = State.For(fp.Key);
                if (rt.Phase != FacilityPhase.Crafting || rt.ReadyAt is not { } ready) continue;
                if (earliest is null || ready < earliest) earliest = ready;
            }
            return earliest;
        }
    }

    public void MarkRunStarted()
    {
        lock (_gate)
        {
            State.LastRunAt = _clock.Now;
            Save();
        }
    }

    public void MarkRunFinished(string summary, bool failed, int failureRetryMinutes)
    {
        lock (_gate)
        {
            State.LastRunSummary = summary;
            State.LastRunFailed = failed;
            State.FailureBackoffUntil = failed ? _clock.Now.AddMinutes(failureRetryMinutes) : null;
            if (failed)
                _log.Warning("本轮失败,{Minutes} 分钟后才会再次自动尝试。", failureRetryMinutes);
            Save();
        }
    }

    public void Save()
    {
        lock (_gate)
            _store.Save(_statePath, State);
    }
}
