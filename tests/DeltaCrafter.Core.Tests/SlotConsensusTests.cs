using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using DeltaCrafter.Core.L2;
using DeltaCrafter.Core.L3;
using Xunit;

namespace DeltaCrafter.Core.Tests;

/// <summary>
/// 用真实运行日志里的五遍序列验证归约规则：今天（2026-11-10 16:40）制药台五遍全部
/// "读到时间形文本却解析不出"，旧实现报成"始终读空"并整轮作废；新实现必须把它
/// 标成 TimeLikeUnparsed，并且不因为只有一个有效票就采信。
/// </summary>
public class SlotConsensusTests
{
    [Fact]
    public void Today_pharmacy_sequence_is_reported_as_time_like_not_empty()
    {
        var votes = Enumerable.Range(0, 5)
            .Select(i => Unknown($"0J58：0{i}\nM2肌肉注射剂．0058：0{i}", i * 800))
            .ToArray();
        var resolution = CollectFlow.ResolveSlot(votes);
        Assert.Null(resolution.Agreed);
        Assert.Equal(SlotUnresolvedReason.TimeLikeUnparsed, resolution.Reason);
        Assert.Equal(0, resolution.Votes);
        Assert.Contains("0J58：0", resolution.LastRaw);
    }

    [Fact]
    public void All_blank_sequence_is_reported_as_no_reads()
    {
        var votes = Enumerable.Range(0, 5).Select(i => Unknown(" \n", i * 800)).ToArray();
        var resolution = CollectFlow.ResolveSlot(votes);
        Assert.Null(resolution.Agreed);
        Assert.Equal(SlotUnresolvedReason.NoReads, resolution.Reason);
    }

    [Fact]
    public void Text_without_any_phase_evidence_is_reported_separately()
    {
        var votes = Enumerable.Range(0, 5).Select(i => Unknown("·\n", i * 800)).ToArray();
        var resolution = CollectFlow.ResolveSlot(votes);
        Assert.Equal(SlotUnresolvedReason.TextWithoutPhase, resolution.Reason);
    }

    [Fact]
    public void Single_crafting_vote_is_not_enough()
    {
        var votes = new[]
        {
            Crafting(58, 9, 0),
            Unknown("0J58：08\nM2肌肉注射剂", 800),
            Unknown("", 1600),
            Unknown("", 2400),
            Unknown("", 3200),
        };
        var resolution = CollectFlow.ResolveSlot(votes);
        Assert.Null(resolution.Agreed);
        Assert.Equal(SlotUnresolvedReason.NoConsensus, resolution.Reason);
        Assert.Equal(1, resolution.Votes);
    }

    [Fact]
    public void Two_monotonic_crafting_votes_agree()
    {
        var resolution = CollectFlow.ResolveSlot([Crafting(58, 9, 0), Crafting(58, 7, 800)]);
        Assert.NotNull(resolution.Agreed);
        Assert.Equal(FacilityPhase.Crafting, resolution.Agreed!.Phase);
        Assert.Equal(new TimeSpan(0, 58, 7), resolution.Agreed.Remaining);
    }

    [Fact]
    public void Two_crafting_votes_that_do_not_decrease_do_not_agree()
    {
        var resolution = CollectFlow.ResolveSlot([Crafting(58, 9, 0), Crafting(58, 30, 800)]);
        Assert.Null(resolution.Agreed);
        Assert.Equal(SlotUnresolvedReason.NoConsensus, resolution.Reason);
    }

    [Fact]
    public void Ready_negative_evidence_never_overrides_a_crafting_vote()
    {
        var votes = new[]
        {
            Crafting(58, 9, 0),
            new SlotVote(new FacilityObservation(FacilityPhase.ReadyToCollect, null, "M2肌肉注射剂", "M2肌肉注射剂"),
                800, "M2肌肉注射剂", "M2肌肉注射剂"),
        };
        var resolution = CollectFlow.ResolveSlot(votes);
        Assert.Null(resolution.Agreed);
        Assert.Equal(1, resolution.Votes);
    }

    [Fact]
    public void Crafting_survives_a_ready_vote_and_agrees_with_a_later_crafting_vote()
    {
        var ready = new SlotVote(new FacilityObservation(FacilityPhase.ReadyToCollect, null, "M2肌肉注射剂", "M2肌肉注射剂"),
            800, "M2肌肉注射剂", "M2肌肉注射剂");
        var resolution = CollectFlow.ResolveSlot([Crafting(58, 9, 0), ready, Crafting(58, 7, 1600)]);
        Assert.NotNull(resolution.Agreed);
        Assert.Equal(FacilityPhase.Crafting, resolution.Agreed!.Phase);
        Assert.Equal(new TimeSpan(0, 58, 7), resolution.Agreed.Remaining);
    }

    [Fact]
    public void Two_ready_votes_agree_without_a_countdown()
    {
        var readyA = new SlotVote(new FacilityObservation(FacilityPhase.ReadyToCollect, null, "轻语战术消音器", "轻语战术消音器"),
            0, "轻语战术消音器", "轻语战术消音器");
        var readyB = readyA with { CapturedAtMs = 800 };
        var resolution = CollectFlow.ResolveSlot([readyA, readyB]);
        Assert.NotNull(resolution.Agreed);
        Assert.Equal(FacilityPhase.ReadyToCollect, resolution.Agreed!.Phase);
        Assert.Equal("轻语战术消音器", resolution.Agreed.ItemName);
    }

    [Fact]
    public void Merge_keeps_clean_two_x_or_consensus_item_name_over_garbled_one_x_second_pass()
    {
        var pass1 = new SlotVote(
            new FacilityObservation(FacilityPhase.Crafting, new TimeSpan(3, 6, 19), "4 ． 6 × 30 mm A P SX", "03:06:19\n4 ． 6 × 30 mm A P SX"),
            0, "", "03:06:19\n4 ． 6 × 30 mm A P SX", 2.0);
        var pass2 = new SlotVote(
            new FacilityObservation(FacilityPhase.Crafting, new TimeSpan(3, 6, 18), "4 ． 6 × 3 囗 mm A P SX", "03:06:18\n4 ． 6 × 3 囗 mm A P SX"),
            800, "", "03:06:18\n4 ． 6 × 3 囗 mm A P SX", 1.0);
        var settled = CollectFlow.ResolveSlot([pass1, pass2]);
        Assert.NotNull(settled.Agreed);
        Assert.Equal(new TimeSpan(3, 6, 18), settled.Agreed!.Remaining);
        Assert.Equal("4 ． 6 × 30 mm A P SX", settled.Agreed.ItemName);

        var scope1 = new SlotVote(
            new FacilityObservation(FacilityPhase.ReadyToCollect, null, "视 点 3 倍 瞄 准 镜", "视 点 3 倍 瞄 准 镜"),
            0, "", "视 点 3 倍 瞄 准 镜", 2.0);
        var scope2 = new SlotVote(
            new FacilityObservation(FacilityPhase.ReadyToCollect, null, "视 点 3 倍 瞄 准 锯", "视 点 3 倍 瞄 准 锯"),
            800, "", "视 点 3 倍 瞄 准 锯", 1.0);
        Assert.Equal("视 点 3 倍 瞄 准 镜", CollectFlow.ResolveSlot([scope1, scope2]).Agreed!.ItemName);

        var ammo1 = new SlotVote(
            new FacilityObservation(FacilityPhase.ReadyToCollect, null, "． 3 0 0 BLK TAC-TX", "． 3 0 0 BLK TAC-TX"),
            0, "", "． 3 0 0 BLK TAC-TX", 2.0);
        var ammo2 = new SlotVote(
            new FacilityObservation(FacilityPhase.ReadyToCollect, null, "． 3 囗 日 BLK TAC-TX", "． 3 囗 日 BLK TAC-TX"),
            800, "", "． 3 囗 日 BLK TAC-TX", 1.0);
        Assert.Equal("． 3 0 0 BLK TAC-TX", CollectFlow.ResolveSlot([ammo1, ammo2]).Agreed!.ItemName);

        var med1 = new SlotVote(
            new FacilityObservation(FacilityPhase.Crafting, new TimeSpan(1, 0, 10), "战地医疗箱", "01:00:10\n战地医疗箱"),
            0, "战地医疗箱", "01:00:10\n战地医疗箱", 2.0);
        var med2 = new SlotVote(
            new FacilityObservation(FacilityPhase.Crafting, new TimeSpan(1, 0, 9), "战 地 医 疗 箱 AID", "01:00:09\n战 地 医 疗 箱 AID"),
            800, "", "01:00:09\n战 地 医 疗 箱 AID", 1.0);
        Assert.Equal("战地医疗箱", CollectFlow.ResolveSlot([med1, med2]).Agreed!.ItemName);
    }

    [Fact]
    public void Batch_message_distinguishes_time_like_failure_from_empty_slots()
    {
        var batch = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>(),
            new Dictionary<FacilityKey, SlotUnresolved>
            {
                [FacilityKey.PharmacyLab] = new(SlotUnresolvedReason.TimeLikeUnparsed, 0, "0J58：09\nM2肌肉注射剂"),
            }, "C:\\shots\\x.png", "");
        string message = batch.Message;
        Assert.Contains("读到时间形文本但无法解析", message);
        Assert.Contains("制药台", message);
        Assert.DoesNotContain("连续读空", message);
        Assert.False(batch.IsComplete);
    }

    [Fact]
    public void Expiring_crafting_countdown_transitions_to_ready_after_two_confirming_votes()
    {
        // 2026-11-30 17:59 防具台真实 5 遍序列：第 1 遍剩余 00:00:01，2.1s 后自然完工，
        // 第 2–5 遍在 1x/2x 交替倍率下均稳定读出可领取；第 2 遍只切换基准，第 3 遍两票确认。
        var pass1 = new SlotVote(
            new FacilityObservation(FacilityPhase.Crafting, TimeSpan.FromSeconds(1), "GN重型头盔", "00:00:01\nGN重型头盔00:00:01"),
            0, "GN重型头盔", "00:00:01\nGN重型头盔00:00:01", 2.0);
        var pass2 = Ready("GN重型头盔", 2102, 1.0);
        var pass3 = Ready("GN重型头盔", 4546, 2.0);

        var afterTwo = CollectFlow.ResolveSlot([pass1, pass2]);
        Assert.Null(afterTwo.Agreed);
        Assert.Equal(SlotUnresolvedReason.NoConsensus, afterTwo.Reason);
        Assert.Equal(1, afterTwo.Votes);

        var afterThree = CollectFlow.ResolveSlot([pass1, pass2, pass3]);
        Assert.NotNull(afterThree.Agreed);
        Assert.Equal(FacilityPhase.ReadyToCollect, afterThree.Agreed!.Phase);
        Assert.Null(afterThree.Agreed.Remaining);
        Assert.Equal("GN重型头盔", afterThree.Agreed.ItemName);
        Assert.Equal(4546, afterThree.CapturedAtMs);
    }

    [Fact]
    public void Zero_remaining_crafting_vote_transitions_to_ready_with_two_ready_votes()
    {
        var pass1 = Crafting(0, 0, 0);
        var pass2 = Ready("M2肌肉注射剂", 800, 1.0);
        var pass3 = Ready("M2肌肉注射剂", 1600, 2.0);

        var resolution = CollectFlow.ResolveSlot([pass1, pass2, pass3]);
        Assert.NotNull(resolution.Agreed);
        Assert.Equal(FacilityPhase.ReadyToCollect, resolution.Agreed!.Phase);
        Assert.Equal(1600, resolution.CapturedAtMs);
    }

    [Fact]
    public void Crafting_with_remaining_beyond_elapsed_plus_grace_rejects_early_ready_then_transitions_once_expired()
    {
        var pass1 = Crafting(0, 5, 0);
        var earlyReady = Ready("M2肌肉注射剂", 2000, 1.0); // 5s > 2.0s + 2.0s 宽限，必须丢弃

        var afterEarly = CollectFlow.ResolveSlot([pass1, earlyReady]);
        Assert.Null(afterEarly.Agreed);
        Assert.Equal(1, afterEarly.Votes);

        // 若第 3 遍继续读到有效倒计时，保留下来的首票能直接与之达成制造中一致。
        var stillCrafting = CollectFlow.ResolveSlot([pass1, earlyReady, Crafting(0, 1, 4200)]);
        Assert.NotNull(stillCrafting.Agreed);
        Assert.Equal(FacilityPhase.Crafting, stillCrafting.Agreed!.Phase);
        Assert.Equal(TimeSpan.FromSeconds(1), stillCrafting.Agreed.Remaining);

        // 若第 3 遍时已过完工窗口（5s <= 4.2s + 2.0s），第 3 遍切基准、第 4 遍达成可领取一致。
        var expiredReady1 = Ready("M2肌肉注射剂", 4200, 2.0);
        var expiredReady2 = Ready("M2肌肉注射剂", 6400, 1.0);
        var settledReady = CollectFlow.ResolveSlot([pass1, earlyReady, expiredReady1, expiredReady2]);
        Assert.NotNull(settledReady.Agreed);
        Assert.Equal(FacilityPhase.ReadyToCollect, settledReady.Agreed!.Phase);
        Assert.Equal(6400, settledReady.CapturedAtMs);

        // 若第 2 遍早到票被丢弃、第 3 遍切基准后第 4–5 遍读空，只存在 1 张有效 ReadyToCollect 票，
        // 必须报为“仅一票(Votes=1)”而非把已丢弃的第 2 遍算进去误报“多票冲突(Votes=2)”。
        var unresolvedAfterSingleAcceptedReady = CollectFlow.ResolveSlot([
            pass1, earlyReady, expiredReady1, Unknown("", 6400), Unknown("", 8600),
        ]);
        Assert.Null(unresolvedAfterSingleAcceptedReady.Agreed);
        Assert.Equal(SlotUnresolvedReason.NoConsensus, unresolvedAfterSingleAcceptedReady.Reason);
        Assert.Equal(1, unresolvedAfterSingleAcceptedReady.Votes);
    }

    [Fact]
    public void Long_crafting_timer_never_yields_to_four_consecutive_ready_votes()
    {
        var votes = new[]
        {
            Crafting(58, 9, 0),
            Ready("M2肌肉注射剂", 2100, 1.0),
            Ready("M2肌肉注射剂", 4500, 2.0),
            Ready("M2肌肉注射剂", 6700, 1.0),
            Ready("M2肌肉注射剂", 9300, 2.0),
        };
        var resolution = CollectFlow.ResolveSlot(votes);
        Assert.Null(resolution.Agreed);
        Assert.Equal(SlotUnresolvedReason.NoConsensus, resolution.Reason);
        Assert.Equal(1, resolution.Votes);
    }

    [Fact]
    public void Expiring_transition_survives_unknown_and_recovers_if_crafting_reappears()
    {
        var throughUnknown = CollectFlow.ResolveSlot([
            Crafting(0, 1, 0),
            Ready("GN重型头盔", 2100, 1.0),
            Unknown("", 4500),
            Ready("GN重型头盔", 6700, 1.0),
        ]);
        Assert.NotNull(throughUnknown.Agreed);
        Assert.Equal(FacilityPhase.ReadyToCollect, throughUnknown.Agreed!.Phase);
        Assert.Equal(6700, throughUnknown.CapturedAtMs);

        var bouncedThenReady = CollectFlow.ResolveSlot([
            Crafting(0, 1, 0),
            Ready("GN重型头盔", 2100, 1.0),
            Crafting(0, 0, 4500),
            Ready("GN重型头盔", 6700, 1.0),
            Ready("GN重型头盔", 9300, 2.0),
        ]);
        Assert.NotNull(bouncedThenReady.Agreed);
        Assert.Equal(FacilityPhase.ReadyToCollect, bouncedThenReady.Agreed!.Phase);
        Assert.Equal(9300, bouncedThenReady.CapturedAtMs);
    }

    [Fact]
    public void CanHaveCompletedCrafting_rejects_negative_elapsed_or_non_crafting_claim()
    {
        var crafting = Crafting(0, 1, 5000);
        var earlierReady = Ready("M2肌肉注射剂", 4000, 1.0);
        Assert.False(CollectFlow.CanHaveCompletedCrafting(crafting, earlierReady));

        var readyClaim = Ready("M2肌肉注射剂", 0, 2.0);
        Assert.False(CollectFlow.CanHaveCompletedCrafting(readyClaim, Ready("M2肌肉注射剂", 5000, 1.0)));

        var noRemainingClaim = new SlotVote(
            new FacilityObservation(FacilityPhase.Crafting, null, "M2肌肉注射剂", "M2肌肉注射剂"),
            0, "M2肌肉注射剂", "M2肌肉注射剂", 2.0);
        Assert.False(CollectFlow.CanHaveCompletedCrafting(noRemainingClaim, Ready("M2肌肉注射剂", 5000, 1.0)));
    }

    [Fact]
    public void CatchUp_selection_handles_recovered_unresolved_and_newly_completed_only()
    {
        var plan = CraftPlanConfig.CreateDefault();
        foreach (var fp in plan.Facilities) fp.Enabled = true;

        var initial = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>
            {
                [FacilityKey.Workbench] = new(FacilityPhase.ReadyToCollect, null, "4.6x30mm AP SX", ""),
                [FacilityKey.PharmacyLab] = new(FacilityPhase.Crafting, TimeSpan.FromSeconds(15), "战地医疗箱", ""),
                [FacilityKey.TechCenter] = new(FacilityPhase.Crafting, TimeSpan.FromHours(4), "视点3倍瞄准镜", ""),
            },
            new Dictionary<FacilityKey, SlotUnresolved>
            {
                [FacilityKey.ArmorStation] = new(SlotUnresolvedReason.NoConsensus, 1, "GN重型头盔"),
            }, "", "");

        var final = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>
            {
                // 工作台初读已可领取（主循环已处理），即使末尾仍是 ReadyToCollect 也绝不重复补位。
                [FacilityKey.Workbench] = new(FacilityPhase.ReadyToCollect, null, "4.6x30mm AP SX", ""),
                // 制药台初读剩 15s，经过 35s 后末尾确认为可领取 -> 补位。
                [FacilityKey.PharmacyLab] = new(FacilityPhase.ReadyToCollect, null, "战地医疗箱", ""),
                // 防具台初读未定，末尾恢复为可领取 -> 补位。
                [FacilityKey.ArmorStation] = new(FacilityPhase.ReadyToCollect, null, "GN重型头盔", ""),
                // 技术中心初读剩 4 小时，经过 35s 绝不可能自然完工 -> 拒绝误触发。
                [FacilityKey.TechCenter] = new(FacilityPhase.ReadyToCollect, null, "视点3倍瞄准镜", ""),
            },
            new Dictionary<FacilityKey, SlotUnresolved>(), "", "");

        var selected = AutomationCoordinator.SelectCatchUpFacilities(
            plan, initial, final, new HashSet<FacilityKey>(), TimeSpan.FromSeconds(35));
        Assert.Equal([FacilityKey.PharmacyLab, FacilityKey.ArmorStation], selected.Select(s => s.Plan.Key).ToArray());

        // 禁用或已受阻工位绝不进入补位。
        plan.For(FacilityKey.ArmorStation).Enabled = false;
        var filtered = AutomationCoordinator.SelectCatchUpFacilities(
            plan, initial, final, new HashSet<FacilityKey> { FacilityKey.PharmacyLab }, TimeSpan.FromSeconds(35));
        Assert.Empty(filtered);

        // 负流逝时长拒绝触发制造中→可领取补位，与 CanHaveCompletedCrafting 保持一致。
        plan.For(FacilityKey.ArmorStation).Enabled = true;
        var negativeElapsedInitial = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>
            {
                [FacilityKey.PharmacyLab] = new(FacilityPhase.Crafting, TimeSpan.FromSeconds(1), "战地医疗箱", ""),
            },
            new Dictionary<FacilityKey, SlotUnresolved>(), "", "");
        Assert.Empty(AutomationCoordinator.SelectCatchUpFacilities(
            plan, negativeElapsedInitial, final, new HashSet<FacilityKey>(), TimeSpan.FromSeconds(-5)));
    }

    [Fact]
    public void CatchUp_selection_accepts_recovered_idle_and_skips_recovered_crafting()
    {
        var plan = CraftPlanConfig.CreateDefault();
        foreach (var fp in plan.Facilities) fp.Enabled = true;

        var initial = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>(),
            new Dictionary<FacilityKey, SlotUnresolved>
            {
                [FacilityKey.ArmorStation] = new(SlotUnresolvedReason.NoConsensus, 1, "空闲中"),
                [FacilityKey.TechCenter] = new(SlotUnresolvedReason.NoConsensus, 1, "视点3倍瞄准镜"),
            }, "", "");

        var final = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>
            {
                [FacilityKey.ArmorStation] = new(FacilityPhase.Idle, null, "", "空闲中"),
                [FacilityKey.TechCenter] = new(FacilityPhase.Crafting, TimeSpan.FromHours(4), "视点3倍瞄准镜", ""),
            },
            new Dictionary<FacilityKey, SlotUnresolved>(), "", "");

        var selected = AutomationCoordinator.SelectCatchUpFacilities(
            plan, initial, final, new HashSet<FacilityKey>(), TimeSpan.FromSeconds(10));
        var only = Assert.Single(selected);
        Assert.Equal(FacilityKey.ArmorStation, only.Plan.Key);
        Assert.Equal(FacilityPhase.Idle, only.Observation.Phase);
    }

    [Fact]
    public void ComputeElapsedBetweenObservations_prefers_observation_anchors_over_post_dump_fallback()
    {
        var initial = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>(),
            new Dictionary<FacilityKey, SlotUnresolved>(), "initial.png", "", ObservedAtMs: 10_000);
        var final = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>(),
            new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 45_000);

        // 即使初读后 DumpAsync 额外消耗了 2 秒，流逝时长仍精确按两次观察内部补偿基准计算（35s）。
        Assert.Equal(TimeSpan.FromSeconds(35),
            AutomationCoordinator.ComputeElapsedBetweenObservations(initial, 12_000, final, 45_500));

        // 任一批次未携带内部时间戳时，统一回退到外部单调时钟差值，绝不混减不同基准。
        var synthetic = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>(),
            new Dictionary<FacilityKey, SlotUnresolved>(), "", "");
        Assert.Equal(TimeSpan.FromSeconds(33),
            AutomationCoordinator.ComputeElapsedBetweenObservations(synthetic, 12_000, final, 45_000));
    }

    [Fact]
    public void SelectIncompleteObservation_evaluates_authoritative_final_and_enabled_facilities_only()
    {
        var plan = CraftPlanConfig.CreateDefault();
        foreach (var fp in plan.Facilities) fp.Enabled = true;

        var complete = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>(),
            new Dictionary<FacilityKey, SlotUnresolved>(), "", "");
        var finalArmorBad = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>(),
            new Dictionary<FacilityKey, SlotUnresolved>
            {
                [FacilityKey.ArmorStation] = new(SlotUnresolvedReason.NoConsensus, 1, "GN重型头盔"),
            }, "final-armor.png", "");
        var finalMixedBad = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>(),
            new Dictionary<FacilityKey, SlotUnresolved>
            {
                [FacilityKey.ArmorStation] = new(SlotUnresolvedReason.NoConsensus, 1, "GN重型头盔"),
                [FacilityKey.TechCenter] = new(SlotUnresolvedReason.NoReads, 0, ""),
            }, "final-mixed.png", "ocr");

        Assert.Null(AutomationCoordinator.SelectIncompleteObservation(plan, complete));
        Assert.Same(finalArmorBad, AutomationCoordinator.SelectIncompleteObservation(plan, finalArmorBad));

        // 未启用工位的未判定不拖累已启用工位进入失败退避。
        plan.For(FacilityKey.ArmorStation).Enabled = false;
        Assert.Null(AutomationCoordinator.SelectIncompleteObservation(plan, finalArmorBad));

        // 同时存在已启用与未启用未判定工位时，仅上报已启用工位并保留末尾权威截图证据。
        var filtered = AutomationCoordinator.SelectIncompleteObservation(plan, finalMixedBad);
        Assert.NotNull(filtered);
        Assert.Equal([FacilityKey.TechCenter], filtered!.Unresolved.Keys.ToArray());
        Assert.Equal("final-mixed.png", filtered.DiagnosticPng);
        Assert.Contains("技术中心", filtered.Message);
        Assert.DoesNotContain("防具台", filtered.Message);
    }

    [Fact]
    public void ShouldKeepGameOpenForImminentRun_disables_chaining_when_round_will_enter_failure_backoff()
    {
        var now = new DateTimeOffset(2026, 11, 30, 18, 0, 23, TimeSpan.FromHours(8));
        Assert.True(AutomationCoordinator.ShouldKeepGameOpenForImminentRun(true, now, now, willEnterFailureBackoff: false));
        Assert.True(AutomationCoordinator.ShouldKeepGameOpenForImminentRun(true, now.AddSeconds(90), now, willEnterFailureBackoff: false));
        Assert.False(AutomationCoordinator.ShouldKeepGameOpenForImminentRun(true, now.AddSeconds(91), now, willEnterFailureBackoff: false));
        Assert.False(AutomationCoordinator.ShouldKeepGameOpenForImminentRun(true, now, now, willEnterFailureBackoff: true));
        Assert.False(AutomationCoordinator.ShouldKeepGameOpenForImminentRun(false, now, now, willEnterFailureBackoff: false));
        Assert.False(AutomationCoordinator.ShouldKeepGameOpenForImminentRun(true, null, now, willEnterFailureBackoff: false));
    }

    private static SlotVote Unknown(string raw, long capturedAt) =>
        new(new FacilityObservation(FacilityPhase.Unknown, null, "", raw), capturedAt, "", raw);

    private static SlotVote Ready(string itemName, long capturedAt, double upscale = 2.0) =>
        new(new FacilityObservation(FacilityPhase.ReadyToCollect, null, itemName, "\n" + itemName),
            capturedAt, itemName, "\n" + itemName, upscale);

    private static SlotVote Crafting(int minutes, int seconds, long capturedAt)
    {
        var remaining = new TimeSpan(0, minutes, seconds);
        return new SlotVote(new FacilityObservation(FacilityPhase.Crafting, remaining, "M2肌肉注射剂",
            "M2肌肉注射剂"), capturedAt, "M2肌肉注射剂", "M2肌肉注射剂");
    }
}
