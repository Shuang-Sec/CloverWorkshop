using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using DeltaCrafter.Core.L2;
using DeltaCrafter.Core.L3;
using Serilog;
using Xunit;

namespace DeltaCrafter.Core.Tests;

public class MarketSellFlowTests
{
    private static CapturedFrame CreateSolidFrame(int width, int height, byte r, byte g, byte b)
    {
        var bgra = new byte[width * height * 4];
        for (int i = 0; i < bgra.Length; i += 4)
        {
            bgra[i] = b;
            bgra[i + 1] = g;
            bgra[i + 2] = r;
            bgra[i + 3] = 255;
        }
        return new CapturedFrame(width, height, bgra);
    }

    private static void SetPixel(CapturedFrame frame, int x, int y, byte r, byte g, byte b)
    {
        if (x < 0 || y < 0 || x >= frame.Width || y >= frame.Height) return;
        int o = (y * frame.Width + x) * 4;
        frame.Bgra[o] = b;
        frame.Bgra[o + 1] = g;
        frame.Bgra[o + 2] = r;
        frame.Bgra[o + 3] = 255;
    }

    private static void DrawBoundBadgeInBottomLeft(CapturedFrame frame, int tileLeft, int tileTop, int tileW, int tileH)
    {
        int x0 = tileLeft + (int)(tileW * 0.06);
        int y0 = tileTop + (int)(tileH * 0.78);
        int size = Math.Max(8, (int)(Math.Min(tileW, tileH) * 0.16));
        // 白色方框 + 左上到右下斜线（模拟游戏实机绑定禁售图标）
        for (int d = 0; d < size; d++)
        {
            SetPixel(frame, x0 + d, y0, 235, 235, 235);
            SetPixel(frame, x0 + d, y0 + size - 1, 235, 235, 235);
            SetPixel(frame, x0, y0 + d, 235, 235, 235);
            SetPixel(frame, x0 + size - 1, y0 + d, 235, 235, 235);
            SetPixel(frame, x0 + d, y0 + d, 240, 240, 240);
            SetPixel(frame, x0 + d, y0 + Math.Min(size - 1, d + 1), 230, 230, 230);
        }
    }

    [Fact]
    public void BindingBadgeDetector_detects_bottom_left_white_slashed_box_on_dark_tile()
    {
        var frame = CreateSolidFrame(200, 200, 38, 42, 52);
        DrawBoundBadgeInBottomLeft(frame, 40, 40, 86, 86);

        Assert.True(ItemBindingBadgeDetector.HasBoundBadge(frame, 40, 40, 86, 86));
    }

    [Fact]
    public void BindingBadgeDetector_returns_false_for_clean_unbound_tile()
    {
        var frame = CreateSolidFrame(200, 200, 38, 42, 52);

        Assert.False(ItemBindingBadgeDetector.HasBoundBadge(frame, 40, 40, 86, 86));
    }

    [Fact]
    public void BindingBadgeDetector_does_not_false_positive_on_uniformly_bright_white_tile()
    {
        var frame = CreateSolidFrame(200, 200, 235, 235, 235);

        Assert.False(ItemBindingBadgeDetector.HasBoundBadge(frame, 40, 40, 86, 86));
    }

    [Fact]
    public void BindingBadgeDetector_does_not_false_positive_on_saturated_colored_corner()
    {
        var frame = CreateSolidFrame(200, 200, 38, 42, 52);
        for (int y = 105; y < 120; y++)
            for (int x = 44; x < 60; x++)
                SetPixel(frame, x, y, 240, 120, 40); // 高饱和橙色，非白色绑定标志

        Assert.False(ItemBindingBadgeDetector.HasBoundBadge(frame, 40, 40, 86, 86));
    }

    [Fact]
    public void MeasureTileHighlightScore_ranks_bright_sellable_tile_above_dimmed_tile()
    {
        var dimmed = CreateSolidFrame(120, 120, 45, 48, 55);
        var bright = CreateSolidFrame(120, 120, 52, 58, 68);
        for (int y = 20; y < 80; y++)
            for (int x = 20; x < 80; x++)
                SetPixel(bright, x, y, 165, 175, 190);

        double dimmedScore = ItemBindingBadgeDetector.MeasureTileHighlightScore(dimmed, 10, 10, 90, 90);
        double brightScore = ItemBindingBadgeDetector.MeasureTileHighlightScore(bright, 10, 10, 90, 90);

        Assert.True(brightScore > dimmedScore + 30.0);
    }

    [Fact]
    public void DetectEquippedBoxTabs_discovers_main_plus_equipped_boxes_and_active_highlight()
    {
        var frame = CreateSolidFrame(1024, 576, 74, 76, 80); // 平滑空槽背景
        // 绘制槽位 0(主仓库)、1、2、3(当前白色高亮)
        for (int slot = 0; slot <= 3; slot++)
        {
            int cy = (int)Math.Round(576 * (ItemBindingBadgeDetector.BoxSlot0CenterYNorm + slot * ItemBindingBadgeDetector.BoxSlotPitchYNorm));
            int cx = (int)Math.Round(1024 * ItemBindingBadgeDetector.BoxStripCenterXNorm);
            for (int y = cy - 6; y <= cy + 6; y++)
            for (int x = cx - 6; x <= cx + 6; x++)
            {
                if (slot == 3)
                    SetPixel(frame, x, y, 220, 220, 220); // 当前高亮选中
                else if ((x + y) % 2 == 0)
                    SetPixel(frame, x, y, 140, 145, 150); // 未选中但有图标细节
                else
                    SetPixel(frame, x, y, 45, 48, 52);
            }
        }

        var tabs = ItemBindingBadgeDetector.DetectEquippedBoxTabs(frame);
        Assert.Equal(4, tabs.Count);
        Assert.Equal([0, 1, 2, 3], tabs.Select(t => t.Index).ToArray());
        Assert.False(tabs[0].IsHighlighted);
        Assert.True(tabs[3].IsHighlighted);
        Assert.True(ItemBindingBadgeDetector.IsBoxTabHighlighted(frame, tabs[3].CenterX, tabs[3].CenterY));
    }

    [Theory]
    [InlineData("交易行", true)]
    [InlineData("交 男 行", true)]
    [InlineData("特勤处", false)]
    public void SelectMarketEntry_matches_exact_or_known_ocr_typo(string text, bool shouldMatch)
    {
        var hit = ScreenProbe.SelectMarketEntry([new OcrLine(text, 400, 40)]);
        Assert.Equal(shouldMatch, hit is not null);
    }

    [Fact]
    public void SelectMarketEntryFromWords_extracts_market_tab_from_merged_topbar_line()
    {
        IReadOnlyList<OcrWordBox> words =
        [
            new("开始", 120, 20, 160, 40),
            new("游戏", 165, 20, 205, 40),
            new("仓库", 240, 20, 285, 40),
            new("交易", 520, 20, 560, 40),
            new("行", 562, 20, 580, 40),
            new("特勤处", 640, 20, 700, 40),
        ];

        var hit = ScreenProbe.SelectMarketEntryFromWords([words]);
        Assert.NotNull(hit);
        Assert.Equal(550, hit.CenterX, precision: 1);
        Assert.Equal(30, hit.CenterY, precision: 1);
    }

    [Fact]
    public void SelectMarketSellSubTabFromWords_extracts_sell_tab_from_merged_subbar()
    {
        IReadOnlyList<OcrWordBox> words =
        [
            new("购买", 90, 52, 130, 68),
            new("出售", 160, 52, 200, 68),
            new("交易记录", 230, 52, 290, 68),
        ];

        var hit = ScreenProbe.SelectMarketSellSubTabFromWords([words]);
        Assert.NotNull(hit);
        Assert.Equal(180, hit.CenterX, precision: 1);
    }

    [Theory]
    [InlineData("请选择要上架的道具", "上架数量 7/15", true)]
    [InlineData("请 选 要 上 架 的 0 目", "", true)]
    [InlineData("上架", "上架数量 0/15", true)]
    [InlineData("军需处回收", "上架数量 7/15", false)]
    [InlineData("仓库", "装备价值 0", false)]
    public void IsMarketSellPageText_validates_sell_page_and_blocks_vendor_text(string right, string left, bool expected)
    {
        Assert.Equal(expected, ScreenProbe.IsMarketSellPageText(right, left));
    }

    [Theory]
    [InlineData("上架数量 7/15", true, 7, 15)]
    [InlineData("上架数量 15 / 15", true, 15, 15)]
    [InlineData("0/8", true, 0, 8)]
    [InlineData("18/15", false, 0, 0)]
    [InlineData("0/0", false, 0, 0)]
    [InlineData("上架数量", false, 0, 0)]
    public void TryParseMarketSlotUsage_parses_valid_fractions_only(string text, bool ok, int used, int max)
    {
        Assert.Equal(ok, ScreenProbe.TryParseMarketSlotUsage(text, out int u, out int m));
        if (ok)
        {
            Assert.Equal(used, u);
            Assert.Equal(max, m);
        }
    }

    [Fact]
    public void ParseListingMeta_parses_ammo_quantity_and_slot_usage()
    {
        var (sellQty, totalQty, willUse, available) = ScreenProbe.ParseListingMeta("出售数量: 60/90   使用售位: 1/8");
        Assert.Equal(60, sellQty);
        Assert.Equal(90, totalQty);
        Assert.Equal(1, willUse);
        Assert.Equal(8, available);
    }

    [Fact]
    public void ValidateListingModal_accepts_valid_auction_house_listing_modal()
    {
        var (ok, reason) = ScreenProbe.ValidateListingModal(
            "△ 上架物品",
            "出售数量: 60/90 使用售位: 1/8",
            "4547",
            "预期收入: 237,335",
            "上架");

        Assert.True(ok, reason);
    }

    [Theory]
    [InlineData("△ 出售", "军需处回收价 54,517", "54517", "交易行税后价 59,218", "上架", "军需处")]
    [InlineData("△ 上架物品", "出售数量: 1/1 使用售位: 1/8", "1000", "预期收入: 900", "出售", "非上架")]
    [InlineData("△ 上架物品", "出售数量: 1/1 使用售位: 1/8", "1000", "预期收入: 900", "下架", "非上架")]
    [InlineData("△ 上架物品", "该物品已绑定", "1000", "预期收入: 900", "上架", "绑定")]
    [InlineData("△ 上架物品", "该物品不可上架", "1000", "预期收入: 900", "上架", "不可上架")]
    [InlineData("△ 上架物品", "出售数量: 60/90 使用售位: 1/0", "4547", "预期收入: 237,335", "上架", "售位")]
    [InlineData("△ 上架物品", "出售数量: 60/90 使用售位: 2/1", "4547", "预期收入: 237,335", "上架", "售位")]
    [InlineData("仓库详情", "出售数量: 1/1 使用售位: 1/8", "1000", "预期收入: 900", "上架", "不是上架物品")]
    public void ValidateListingModal_rejects_vendor_bound_full_slot_or_wrong_button(
        string title, string meta, string price, string income, string button, string expectedReasonFragment)
    {
        var (ok, reason) = ScreenProbe.ValidateListingModal(title, meta, price, income, button);
        Assert.False(ok);
        Assert.Contains(expectedReasonFragment, reason);
    }

    [Theory]
    [InlineData("5.7×28mm SS190", "5.7×28mm SS190", "", 100)]
    [InlineData("精密护甲", "精密护甲维修包", "", 80)]
    [InlineData("高级护甲", "高级护甲维修组合", "", 80)]
    [InlineData("视点3倍", "视点3倍瞄准镜", "", 80)]
    [InlineData("SS190", "5.7×28mm SS190", "", 70)]
    [InlineData("精密户甲", "精密护甲维修包", "", 55)]
    [InlineData("战地医疗箱", "5.7×28mm SS190", "", 0)]
    public void ScoreMarketGridCandidate_handles_truncated_labels_without_false_matches(
        string tileText, string displayName, string matchName, int minExpectedScore)
    {
        int score = ScreenProbe.ScoreMarketGridCandidate(tileText, displayName, matchName);
        if (minExpectedScore == 0) Assert.Equal(0, score);
        else Assert.True(score >= minExpectedScore, $"Expected >= {minExpectedScore} for '{tileText}' vs '{displayName}', got {score}");
    }

    [Fact]
    public void SplitLineWordsIntoTileClusters_splits_horizontally_merged_adjacent_tiles()
    {
        // 2560px 宽画面下，同一格内词间距 ~4px，相邻格间距 ~60px (> 2560 * 0.011 = 28.16px)
        IReadOnlyList<OcrWordBox> row =
        [
            new("精密", 1680, 300, 1710, 316),
            new("护甲", 1714, 300, 1744, 316),
            new("高级", 1840, 300, 1870, 316),
            new("护甲", 1874, 300, 1904, 316),
            new("高级", 2000, 300, 2030, 316),
            new("护甲", 2034, 300, 2064, 316),
        ];

        var clusters = ScreenProbe.SplitLineWordsIntoTileClusters(row, 2560);
        Assert.Equal(3, clusters.Count);
        Assert.Equal("精密护甲", clusters[0].Text);
        Assert.Equal("高级护甲", clusters[1].Text);
        Assert.Equal("高级护甲", clusters[2].Text);
        Assert.True(clusters[1].Left > clusters[0].Right + 50);
    }

    [Fact]
    public async Task ConfirmListingOnceAsync_clicks_exactly_once_and_never_retries_on_unconfirmed_close()
    {
        int clicks = 0;
        bool result = await MarketSellFlow.ConfirmListingOnceAsync(
            () => Task.FromResult(true),
            () => clicks++,
            () => Task.FromResult(false),
            CancellationToken.None);

        Assert.False(result);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public async Task ConfirmListingOnceAsync_never_clicks_when_precheck_fails_or_cancelled()
    {
        int clicks = 0;
        bool failedCheck = await MarketSellFlow.ConfirmListingOnceAsync(
            () => Task.FromResult(false),
            () => clicks++,
            () => Task.FromResult(true),
            CancellationToken.None);
        Assert.False(failedCheck);
        Assert.Equal(0, clicks);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            MarketSellFlow.ConfirmListingOnceAsync(
                () => Task.FromResult(true),
                () => clicks++,
                () => Task.FromResult(true),
                cts.Token));
        Assert.Equal(0, clicks);
    }

    [Fact]
    public async Task TryEnterMarketWithRetryAsync_skips_click_when_already_on_market_sell()
    {
        int clicks = 0;
        bool clicked = await MarketSellFlow.TryEnterMarketWithRetryAsync(
            () => Task.FromResult(true),
            () => { clicks++; return Task.FromResult(true); },
            (_, _) => Task.CompletedTask,
            CancellationToken.None);

        Assert.False(clicked);
        Assert.Equal(0, clicks);
    }

    [Fact]
    public async Task RunAutoSellStageAsync_does_not_call_market_when_master_switch_is_off()
    {
        var settings = new AppSettings { AutoSellCraftedItems = false };
        var coordinator = CreateMinimalCoordinator(settings);
        var report = new RunReport("测试");
        bool called = false;

        await coordinator.RunAutoSellStageAsync(
            (_, _, _) => { called = true; return Task.FromResult(new MarketSellBatchResult([])); },
            [new MarketSellRequest(FacilityKey.Workbench, "5.7×28mm SS190", "5.7×28mm SS190")],
            report, CancellationToken.None);

        Assert.False(called);
        Assert.DoesNotContain("交易行", report.Summary());
    }

    [Fact]
    public async Task RunAutoSellStageAsync_clamps_price_steps_and_isolates_non_cancellation_errors()
    {
        var settings = new AppSettings { AutoSellCraftedItems = true, AutoSellPriceAdjustSteps = 9 };
        var coordinator = CreateMinimalCoordinator(settings);
        var report = new RunReport("测试");
        int observedSteps = -1;

        await coordinator.RunAutoSellStageAsync(
            (items, steps, _) =>
            {
                observedSteps = steps;
                return Task.FromResult(new MarketSellBatchResult(
                [
                    new MarketSellItemOutcome(items[0], MarketSellStatus.Listed, "已上架(数量:60/150,降价3档)"),
                ]));
            },
            [new MarketSellRequest(FacilityKey.Workbench, "5.7×28mm SS190", "5.7×28mm SS190")],
            report, CancellationToken.None);

        Assert.Equal(3, observedSteps);
        Assert.Contains("交易行已上架「5.7×28mm SS190」", report.Summary());

        var report2 = new RunReport("异常隔离测试");
        await coordinator.RunAutoSellStageAsync(
            (_, _, _) => throw new StepFailedException("交易行", "模拟识别超时"),
            [new MarketSellRequest(FacilityKey.ArmorStation, "H09防暴头盔", "H09防暴头盔")],
            report2, CancellationToken.None);

        Assert.False(report2.HasFailure);
        Assert.Contains("不影响本轮制造调度", report2.Summary());
    }

    [Fact]
    public void TryCreateAutoSellRequest_blocks_manually_crafted_precious_item_that_differs_from_preset()
    {
        var plan = new FacilityPlan
        {
            Key = FacilityKey.ArmorStation,
            Enabled = true,
            AutoSell = true,
            ItemName = "重型突击背心",
            MatchName = "重型突击背心",
        };

        var req = AutomationCoordinator.TryCreateAutoSellRequest(plan, "泰坦防弹装甲", "泰坦防弹装甲", out string reason);

        Assert.Null(req);
        Assert.Contains("不一致", reason);
        Assert.Contains("保护留仓", reason);
    }

    [Theory]
    [InlineData("5.45×39mm BT", "5.45×39mm BS")]
    [InlineData("5.45×39mm BS", "5.45×39mm BS ST+")]
    [InlineData("精密护甲维修包", "高级护甲维修组合")]
    [InlineData("XCOG突击3.5倍瞄准镜", "视点3倍瞄准镜")]
    [InlineData("4.6×30mm AP SX", "")]
    public void TryCreateAutoSellRequest_rejects_sibling_models_and_unrecognized_items(string preset, string collected)
    {
        var plan = new FacilityPlan
        {
            Key = FacilityKey.Workbench,
            Enabled = true,
            AutoSell = true,
            ItemName = preset,
            MatchName = preset,
        };

        var req = AutomationCoordinator.TryCreateAutoSellRequest(plan, collected, collected, out string reason);

        Assert.Null(req);
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public void TryCreateAutoSellRequest_allows_exact_preset_match_and_carries_preset_guard_into_L2()
    {
        var plan = new FacilityPlan
        {
            Key = FacilityKey.Workbench,
            Enabled = true,
            AutoSell = true,
            ItemName = "4.6x30mm AP SX",
            MatchName = "4.6×30mm AP SX",
        };

        var req = AutomationCoordinator.TryCreateAutoSellRequest(plan, "4.6×30mm AP SX", "4.6x30mm AP SX", out string reason);

        Assert.NotNull(req);
        Assert.Equal("", reason);
        Assert.Equal("4.6x30mm AP SX", req.ExpectedPresetName);
        Assert.Equal("4.6×30mm AP SX", req.ExpectedPresetMatchName);
        Assert.True(MarketSellFlow.IsRequestAllowedByPreset(req, out _));
    }

    [Fact]
    public void TryCreateAutoSellRequest_blocks_when_facility_autoSell_is_disabled_or_preset_empty()
    {
        var selfKeep = new FacilityPlan { Key = FacilityKey.PharmacyLab, AutoSell = false, ItemName = "战地医疗箱" };
        Assert.Null(AutomationCoordinator.TryCreateAutoSellRequest(selfKeep, "战地医疗箱", "战地医疗箱", out string r1));
        Assert.Equal("", r1);

        var emptyPreset = new FacilityPlan { Key = FacilityKey.PharmacyLab, AutoSell = true, ItemName = "" };
        Assert.Null(AutomationCoordinator.TryCreateAutoSellRequest(emptyPreset, "战地医疗箱", "战地医疗箱", out string r2));
        Assert.Contains("未配置制造预设", r2);
    }

    [Fact]
    public void MarketSellFlow_IsRequestAllowedByPreset_rejects_mismatched_item_as_L2_defense_in_depth()
    {
        var mismatched = new MarketSellRequest(
            FacilityKey.TechCenter,
            DisplayName: "AWM狙击步枪",
            MatchName: "AWM狙击步枪",
            ExpectedPresetName: "XCOG突击3.5倍瞄准镜",
            ExpectedPresetMatchName: "XCOG突击3.5倍瞄准镜");

        Assert.False(MarketSellFlow.IsRequestAllowedByPreset(mismatched, out string reason));
        Assert.Contains("不一致", reason);
    }

    [Fact]
    public void IsGridRegionUnchanged_distinguishes_identical_and_scrolled_grid_frames()
    {
        var f1 = CreateSolidFrame(400, 300, 40, 44, 52);
        var f2 = CreateSolidFrame(400, 300, 40, 44, 52);
        var grid = new NRect { X = 0.60, Y = 0.15, W = 0.35, H = 0.75 };

        Assert.True(ScreenProbe.IsGridRegionUnchanged(f1, f2, grid));

        for (int y = 60; y < 220; y++)
            for (int x = 250; x < 360; x++)
                SetPixel(f2, x, y, 160, 170, 180);

        Assert.False(ScreenProbe.IsGridRegionUnchanged(f1, f2, grid));
    }

    [Fact]
    public void BuildMarketGridLabelStrips_covers_all_rows_and_any_scrolled_label_position()
    {
        var grid = new NRect { X = 0.642, Y = 0.163, W = 0.308, H = 0.744 };
        var topStrips = ScreenProbe.BuildMarketGridLabelStrips(grid, scrolled: false);
        Assert.InRange(topStrips.Count, 12, 13);
        Assert.All(topStrips, s => Assert.InRange(s.H, 0.014, 0.028));

        // 滚动后任意 y 位置处的 0.013H 高物品标签，都必须完整落在至少一条紧致窄条带内部，避免带入下方 3D 图标。
        var scrolledStrips = ScreenProbe.BuildMarketGridLabelStrips(grid, scrolled: true);
        Assert.All(scrolledStrips, s => Assert.InRange(s.H, 0.015, 0.026));
        for (double labelY = grid.Y; labelY <= grid.Y + grid.H - 0.016; labelY += 0.004)
        {
            double labelBottom = labelY + 0.013;
            Assert.Contains(scrolledStrips, s => s.Y <= labelY + 0.0001 && s.Y + s.H >= labelBottom - 0.0001);
        }
    }

    [Fact]
    public void HasStripVisualContent_skips_flat_empty_rows_and_keeps_labeled_rows()
    {
        var flat = CreateSolidFrame(400, 300, 62, 66, 72);
        var strip = new NRect { X = 0.64, Y = 0.20, W = 0.30, H = 0.03 };
        Assert.False(ScreenProbe.HasStripVisualContent(flat, strip));

        for (int x = 270; x < 310; x++)
            SetPixel(flat, x, 64, 210, 210, 210);
        Assert.True(ScreenProbe.HasStripVisualContent(flat, strip));
    }

    [Fact]
    public void InnerActionButtonRoi_insets_past_green_button_border_while_preserving_center()
    {
        var roi = new NRect { X = 0.82, Y = 0.85, W = 0.15, H = 0.062 };
        var inner = ScreenProbe.InnerActionButtonRoi(roi);

        // 2560×1440 实测亮绿边框位于 y=0.854 与 y=0.907，去边框内部 ROI 必须严格落入其内并覆盖文字中心 y≈0.880。
        Assert.True(inner.Y > 0.855);
        Assert.True(inner.Y + inner.H < 0.906);
        Assert.True(inner.Y < 0.880 && inner.Y + inner.H > 0.880);
        Assert.True(inner.X > roi.X && inner.X + inner.W < roi.X + roi.W);
    }

    [Fact]
    public void Main_warehouse_allows_deep_scroll_pages_and_expansion_box_has_bounded_pages()
    {
        Assert.True(MarketSellFlow.MaxScrollPagesForContainer(0) >= 20);
        Assert.True(MarketSellFlow.MaxScrollPagesForContainer(1) >= 10);
        Assert.True(MarketSellFlow.MaxScrollPagesForContainer(0) > MarketSellFlow.MaxScrollPagesForContainer(1));
        Assert.True(MarketSellFlow.ScrollNotchesPerPage <= -8);
    }

    [Fact]
    public void MatchCandidatesFromClusters_matches_multiple_targets_from_single_page_scan()
    {
        IReadOnlyList<MarketGridCluster> pageClusters =
        [
            new("高级头盔", 1700, 350, 72.0, false),
            new("重型突击背心", 1750, 620, 88.0, false),
            new("体能强佬剂", 2380, 660, 58.1, false),
        ];

        var vestHits = ScreenProbe.MatchCandidatesFromClusters(pageClusters, 2560, 1440, "重型突击背心", "重型突击背心");
        Assert.Single(vestHits);
        Assert.Equal("重型突击背心", vestHits[0].LabelText);
        Assert.Equal(100, vestHits[0].MatchScore);

        var medHits = ScreenProbe.MatchCandidatesFromClusters(pageClusters, 2560, 1440, "体能强化剂", "体能强化剂");
        Assert.Single(medHits);
        Assert.Equal("体能强佬剂", medHits[0].LabelText);
    }

    [Fact]
    public void ComputePageSignatureOverlap_detects_stagnant_shimmering_box_with_minor_ocr_noise()
    {
        string p1 = "金笔纯金打火机纯金打火机纯金打火机军用网络";
        string p2 = "金笔纯全打火机纯金打火机纯金打火机军用网络";
        string p3 = "高级头盔重型突击背心特里克MAS2间谍笔";

        Assert.True(ScreenProbe.ComputePageSignatureOverlap(p1, p2) >= 0.85);
        Assert.True(ScreenProbe.ComputePageSignatureOverlap(p1, p3) < 0.20);
    }

    [Theory]
    [InlineData("重型突击背心（全新）", "重型突击背心", true)]
    [InlineData("重型突击背心（全新的", "重型突击背心", true)]
    [InlineData("H09防暴头盔(全新)", "H09防暴头盔", true)]
    [InlineData("重型突击背心（轻微磨损）", "重型突击背心", false)]
    [InlineData("重型突击背心（破损）", "重型突击背心", false)]
    [InlineData("泰坦防弹装甲（全新）", "重型突击背心", false)]
    public void MatchesListingModalItemName_accepts_brand_new_suffix_and_rejects_worn_or_different_armor(
        string modalTitle, string target, bool expected)
    {
        Assert.Equal(expected, ScreenProbe.MatchesListingModalItemName(modalTitle, target, target));
    }

    [Fact]
    public void FacilityPlan_RecordRecommendedItem_keeps_latest_5_unique_recommendations_and_snapshot_isolates_it()
    {
        var cfg = CraftPlanConfig.CreateDefault();
        var tech = cfg.For(FacilityKey.TechCenter);
        tech.Mode = CraftMode.HourlyProfit;

        foreach (var name in new[] { "A1", "A2", "A3", "A4", "A5", "A6", "A4" })
            tech.RecordRecommendedItem(name);

        // 保留最近 5 条且去重：A4 置顶，最早的 A1 被挤出。
        Assert.Equal(["A4", "A6", "A5", "A3", "A2"], tech.RecentRecommendedItems);

        var snap = cfg.CreateExecutionSnapshot();
        tech.RecentRecommendedItems.Clear();
        Assert.Equal(["A4", "A6", "A5", "A3", "A2"], snap.For(FacilityKey.TechCenter).RecentRecommendedItems);
    }

    [Fact]
    public void TryCreateAutoSellRequest_allows_item_A_after_profit_rotated_to_B_within_last_5_rounds()
    {
        var plan = new FacilityPlan
        {
            Key = FacilityKey.TechCenter,
            Enabled = true,
            AutoSell = true,
            Mode = CraftMode.HourlyProfit,
            ItemName = "LA-3C绿色激光镭指",
            MatchName = "LA-3C绿色激光镭指",
        };
        plan.RecordRecommendedItem("OLIGHT WARRIOR 3S战术手电");
        plan.RecordRecommendedItem("XCOG突击3.5倍瞄准镜");
        plan.RecordRecommendedItem("LA-3C绿色激光镭指");

        // 造的时候推荐 A(手电)，造完时榜单切成了 B(镭指)，因 A 在近 5 轮推荐历史中仍允许安全上架 A！
        var req = AutomationCoordinator.TryCreateAutoSellRequest(
            plan, "OLIGHT WARRIOR 3S战术手电", "0凵GHTWARRIOR3S战术手电", lastAssistantCraftedItem: null, out string reason);

        Assert.NotNull(req);
        Assert.Equal("", reason);
        Assert.Equal("OLIGHT WARRIOR 3S战术手电", req.DisplayName);
        Assert.Equal("OLIGHT WARRIOR 3S战术手电", req.ExpectedPresetName);

        // 若用户手动造了既不在当前推荐也不在近 5 轮推荐历史、且非助手亲手开工的贵重品，仍严格拦截保护！
        var blocked = AutomationCoordinator.TryCreateAutoSellRequest(
            plan, "AWM狙击步枪", "AWM狙击步枪", lastAssistantCraftedItem: "OLIGHT WARRIOR 3S战术手电", out string blockReason);

        Assert.Null(blocked);
        Assert.Contains("近 5 轮推荐物品均不一致", blockReason);
        Assert.Contains("保护留仓", blockReason);
    }

    [Fact]
    public void TryCreateAutoSellRequest_allows_assistant_started_item_in_profit_mode_even_after_6_rotations_but_keeps_custom_strict()
    {
        var profitPlan = new FacilityPlan
        {
            Key = FacilityKey.ArmorStation,
            Enabled = true,
            AutoSell = true,
            Mode = CraftMode.HourlyProfit,
            ItemName = "精英防弹背心",
            MatchName = "精英防弹背心",
        };
        foreach (var rec in new[] { "R1", "R2", "R3", "R4", "R5" })
            profitPlan.RecordRecommendedItem(rec);

        // 本轮由助手亲手开工的「重型突击背心」即便超过 5 次行情刷新，因有明确开工记录仍放行。
        var allowed = AutomationCoordinator.TryCreateAutoSellRequest(
            profitPlan, "重型突击背心", "重型突击背心", lastAssistantCraftedItem: "重型突击背心", out _);
        Assert.NotNull(allowed);
        Assert.Equal("重型突击背心", allowed.DisplayName);

        // 自定义模式下绝不使用历史推荐放行：与当前手选预设不符一律拦截。
        var customPlan = new FacilityPlan
        {
            Key = FacilityKey.ArmorStation,
            Enabled = true,
            AutoSell = true,
            Mode = CraftMode.Custom,
            ItemName = "H09防暴头盔",
            MatchName = "H09防暴头盔",
        };
        customPlan.RecordRecommendedItem("重型突击背心");
        var blockedCustom = AutomationCoordinator.TryCreateAutoSellRequest(
            customPlan, "重型突击背心", "重型突击背心", lastAssistantCraftedItem: "重型突击背心", out string customReason);
        Assert.Null(blockedCustom);
        Assert.Contains("不一致", customReason);
    }

    [Fact]
    public async Task ExecuteSingleListAttemptAsync_distinguishes_precheck_failed_timeout_and_confirmed_without_double_click()
    {
        int clicks = 0;
        var preFail = await MarketSellFlow.ExecuteSingleListAttemptAsync(
            () => Task.FromResult(false),
            () => clicks++,
            () => Task.FromResult(true),
            CancellationToken.None);
        Assert.Equal(MarketSellFlow.ListingAttemptOutcome.PreCheckFailed, preFail);
        Assert.Equal(0, clicks);

        var timeout = await MarketSellFlow.ExecuteSingleListAttemptAsync(
            () => Task.FromResult(true),
            () => clicks++,
            () => Task.FromResult(false),
            CancellationToken.None);
        Assert.Equal(MarketSellFlow.ListingAttemptOutcome.ClickedButNotClosed, timeout);
        Assert.Equal(1, clicks);

        var ok = await MarketSellFlow.ExecuteSingleListAttemptAsync(
            () => Task.FromResult(true),
            () => clicks++,
            () => Task.FromResult(true),
            CancellationToken.None);
        Assert.Equal(MarketSellFlow.ListingAttemptOutcome.Confirmed, ok);
        Assert.Equal(2, clicks);
    }

    [Fact]
    public void Listing_confirm_settle_and_neutral_hover_point_stay_safely_outside_modal_and_esc()
    {
        Assert.True(MarketSellFlow.ListingModalSettleMs >= 700);
        var neutral = MarketSellFlow.ListingHoverNeutralPoint;
        // 位于弹窗底部(y≈0.745)下方、底部 Esc 返回(y≈0.873)上方，远离「上架」按钮(y≈0.693)。
        Assert.InRange(neutral.Y, 0.755, 0.830);
        Assert.InRange(neutral.X, 0.58, 0.78);
    }

    [Theory]
    [InlineData("脎密护丰", "精密护甲维修包", 80)]
    [InlineData("精护丰", "精密护甲维修包", 55)]
    [InlineData("密护", "精密护甲维修包", 40)]
    [InlineData("X密护Y", "精密护甲维修包", 40)]
    [InlineData("体能强倦", "体能强化剂", 80)]
    [InlineData("英防", "精英防弹背心", 40)]
    [InlineData("精密头盔", "精密护甲维修包", 0)]
    [InlineData("标准护甲", "精密护甲维修包", 0)]
    [InlineData("高级护甲", "精密护甲维修包", 0)]
    [InlineData("自制护甲", "精密护甲维修包", 0)]
    [InlineData("感知强化剂", "体能强化剂", 0)]
    public void ScoreMarketGridCandidate_recalls_degraded_small_cjk_labels_while_rejecting_siblings(
        string tileText, string target, int minExpectedScore)
    {
        int score = ScreenProbe.ScoreMarketGridCandidate(tileText, target, target);
        if (minExpectedScore == 0) Assert.Equal(0, score);
        else Assert.True(score >= minExpectedScore, $"Expected >= {minExpectedScore} for '{tileText}' vs '{target}', got {score}");
    }

    [Fact]
    public void HasBrightLabelCandidates_and_BuildSplitHalfStrips_isolate_bright_tiles_with_overlap()
    {
        var darkDimmed = CreateSolidFrame(400, 300, 75, 80, 88);
        var strip = new NRect { X = 0.642, Y = 0.640, W = 0.308, H = 0.024 };
        Assert.False(ScreenProbe.HasBrightLabelCandidates(darkDimmed, strip));

        // 模拟金色亮底(lum~110)上的白色可售小字(lum~220)
        var goldTile = CreateSolidFrame(400, 300, 102, 112, 120);
        for (int y = 194; y <= 198; y++)
            for (int x = 296; x <= 316; x++)
                SetPixel(goldTile, x, y, 220, 222, 225);
        Assert.True(ScreenProbe.HasBrightLabelCandidates(goldTile, strip));

        var (left, right) = ScreenProbe.BuildSplitHalfStrips(strip);
        Assert.Equal(strip.X, left.X, 4);
        Assert.Equal(strip.X + strip.W, right.X + right.W, 4);
        Assert.True(left.X + left.W > right.X + 0.01); // 中线重叠防止切字
    }

    [Fact]
    public async Task FindOrRestoreGameClientAsync_restores_minimized_window_before_debug_dump()
    {
        int finds = 0, restores = 0;
        var expected = new GameWindowInfo(12345, "三角洲行动", "UnrealWindow", 999);
        var win = await AutomationCoordinator.FindOrRestoreGameClientAsync(
            () => ++finds >= 3 ? expected : null,
            () => { restores++; return true; },
            (_, _) => Task.CompletedTask,
            CancellationToken.None);

        Assert.Equal(expected, win);
        Assert.Equal(1, restores);

        var none = await AutomationCoordinator.FindOrRestoreGameClientAsync(
            () => null,
            () => false,
            (_, _) => Task.CompletedTask,
            CancellationToken.None);
        Assert.Null(none);
    }

    [Theory]
    [InlineData("4.6x30mm AP SX * 150", 150)]
    [InlineData("4，6x30mmAPSX*150", 150)]
    [InlineData("※LA一3C绿色激光镭指*4", 4)]
    [InlineData(".300 BLK TAC-TX × 120", 120)]
    [InlineData(".50 BMG M903 SLAP * 10", 10)]
    [InlineData("0精英防弹背心", 1)]
    [InlineData("4.6x30mm AP SX", 1)]
    [InlineData("7.62x51", 1)]
    [InlineData("", 1)]
    public void ParseRecipeBatchQuantity_extracts_trailing_craft_count_without_confusing_caliber(
        string detailTitle, int expected)
    {
        Assert.Equal(expected, ScreenProbe.ParseRecipeBatchQuantity(detailTitle));
    }

    [Fact]
    public async Task AdjustListingQuantityAsync_jumps_via_slider_and_finetunes_to_exact_150_ammo()
    {
        int cur = 60, total = 300;
        int plusClicks = 0, minusClicks = 0, sliderClicks = 0;

        var res = await MarketSellFlow.AdjustListingQuantityAsync(
            targetQty: 150,
            initialSellQty: cur,
            totalQty: total,
            initialWillUse: 1,
            initialAvail: 6,
            clickPlus: () => { plusClicks++; cur = Math.Min(total, cur + 1); },
            clickMinus: () => { minusClicks++; cur = Math.Max(1, cur - 1); },
            clickSliderAtRatio: ratio =>
            {
                sliderClicks++;
                // 模拟滑条点击有 ±2 发误差，由后续微调精准收口到 150。
                cur = Math.Clamp(1 + (int)Math.Round(ratio * (total - 1)) - 2, 1, total);
            },
            readMetaAsync: () => Task.FromResult<(int?, int?, int?, int?)>((cur, total, 1, 6)),
            delayAsync: (_, _) => Task.CompletedTask,
            CancellationToken.None);

        Assert.Equal(150, res.SellQty);
        Assert.Equal(1, sliderClicks);
        Assert.InRange(plusClicks, 1, 5);
        Assert.Equal(0, minusClicks);
    }

    [Fact]
    public async Task AdjustListingQuantityAsync_steps_small_batch_4_stops_at_game_cap_and_never_oversells()
    {
        // 1) 小批量 1 → 4（直接按 + 3 次，不动滑条）
        int cur = 1, total = 10, sliderClicks = 0;
        var small = await MarketSellFlow.AdjustListingQuantityAsync(
            4, cur, total, 1, 8,
            () => cur = Math.Min(total, cur + 1),
            () => cur = Math.Max(1, cur - 1),
            _ => sliderClicks++,
            () => Task.FromResult<(int?, int?, int?, int?)>((cur, total, 1, 8)),
            (_, _) => Task.CompletedTask,
            CancellationToken.None);
        Assert.Equal(4, small.SellQty);
        Assert.Equal(0, sliderClicks);

        // 2) 游戏单笔上限卡在 120（目标 150）：触顶停滞即优雅停手，绝不死循环。
        int capped = 60, capPlus = 0;
        var capRes = await MarketSellFlow.AdjustListingQuantityAsync(
            150, capped, 300, 1, 6,
            () => { capPlus++; capped = Math.Min(120, capped + 60); },
            () => capped = Math.Max(1, capped - 60),
            _ => { },
            () => Task.FromResult<(int?, int?, int?, int?)>((capped, 300, 1, 6)),
            (_, _) => Task.CompletedTask,
            CancellationToken.None);
        Assert.Equal(120, capRes.SellQty);
        Assert.InRange(capPlus, 2, 4);

        // 3) 大步长（每次 +60）若跨过目标 150 到达 180，必须立即按 - 退回 <= 150，绝不超卖库存。
        int bigStep = 60;
        var noOversell = await MarketSellFlow.AdjustListingQuantityAsync(
            150, bigStep, 300, 1, 6,
            () => bigStep = Math.Min(300, bigStep + 60),
            () => bigStep = Math.Max(60, bigStep - 60),
            _ => { },
            () => Task.FromResult<(int?, int?, int?, int?)>((bigStep, 300, 1, 6)),
            (_, _) => Task.CompletedTask,
            CancellationToken.None);
        Assert.True(noOversell.SellQty <= 150);
    }

    [Fact]
    public void TryCreateAutoSellRequest_attaches_assistant_batch_quantity_only_when_item_matches()
    {
        var plan = new FacilityPlan
        {
            Key = FacilityKey.Workbench,
            Enabled = true,
            AutoSell = true,
            Mode = CraftMode.HourlyProfit,
            ItemName = "4.6x30mm AP SX",
            MatchName = "4.6×30mm AP SX",
        };
        plan.RecordRecommendedItem("4.6x30mm AP SX");
        plan.RecordRecommendedItem(".300 BLK TAC-TX");

        var matched = AutomationCoordinator.TryCreateAutoSellRequest(
            plan, "4.6x30mm AP SX", "4.6×30mm AP SX", "4.6x30mm AP SX", 150, out _);
        Assert.NotNull(matched);
        Assert.Equal(150, matched.DesiredQuantity);

        // 若领取物匹配的是历史推荐而非最近开工记录，不张冠李戴地套用另一物品的产量。
        var rotated = AutomationCoordinator.TryCreateAutoSellRequest(
            plan, ".300 BLK TAC-TX", ".300 BLK TAC-TX", "4.6x30mm AP SX", 150, out _);
        Assert.NotNull(rotated);
        Assert.Null(rotated.DesiredQuantity);
    }

    [Theory]
    [InlineData("4.6x30", "4.6x30mm AP SX", 65)]
    [InlineData("46x30", "4.6x30mm AP SX", 65)]
    [InlineData(".300 Blac...", ".300 BLK TAC-TX", 65)]
    [InlineData("5.7x28", "5.7×28mm SS190", 65)]
    [InlineData("7.62x51", "7.62x51mm M61", 65)]
    [InlineData("5.56x45", "4.6x30mm AP SX", 0)]
    [InlineData(".45 ACP", ".300 BLK TAC-TX", 0)]
    public void ScoreMarketGridCandidate_recalls_truncated_ammo_caliber_labels_without_cross_caliber_false_hits(
        string tileText, string target, int minExpectedScore)
    {
        int score = ScreenProbe.ScoreMarketGridCandidate(tileText, target, target);
        if (minExpectedScore == 0) Assert.Equal(0, score);
        else Assert.True(score >= minExpectedScore, $"Expected >= {minExpectedScore} for '{tileText}' vs '{target}', got {score}");
    }

    [Fact]
    public void IsTileDimmedUnsellable_rejects_dimmed_unsellable_tiles_and_keeps_bright_sellable_tiles()
    {
        // 压暗不可售格：背景 ~52，即使白字也被交易行着色器压暗至 ~120（< 148）
        var dimmed = CreateSolidFrame(200, 200, 50, 52, 56);
        for (int y = 24; y < 34; y++)
            for (int x = 24; x < 70; x++)
                SetPixel(dimmed, x, y, 118, 120, 124);
        Assert.True(ItemBindingBadgeDetector.IsTileDimmedUnsellable(dimmed, 20, 20, 80, 80));

        // 高亮可售深紫底格（如 LA-3C）：底色 ~85，但白字达到 ~205（>= 148）
        var brightPurple = CreateSolidFrame(200, 200, 78, 82, 95);
        for (int y = 24; y < 34; y++)
            for (int x = 24; x < 70; x++)
                SetPixel(brightPurple, x, y, 200, 205, 210);
        Assert.False(ItemBindingBadgeDetector.IsTileDimmedUnsellable(brightPurple, 20, 20, 80, 80));

        // 匹配排序时，亮格必须严格排在压暗格之前。
        IReadOnlyList<MarketGridCluster> clusters =
        [
            new("精密护甲", 1700, 300, 108.7, HasBoundBadge: false, IsDimmed: true),
            new("精护甲", 1900, 620, 219.2, HasBoundBadge: false, IsDimmed: false),
        ];
        var ranked = ScreenProbe.MatchCandidatesFromClusters(clusters, 2560, 1440, "精密护甲维修包", "精密护甲维修包");
        Assert.Equal(2, ranked.Count);
        Assert.False(ranked[0].IsDimmed);
        Assert.True(ranked[1].IsDimmed);
    }

    [Theory]
    [InlineData("4.6x30mm AP SX", "4.6×30mm AP SX", true)]
    [InlineData("LA-3C绿色激光镭指", "LA-3C绿色激光镭指", true)]
    [InlineData(".300 BLK TAC-TX", "", true)]
    [InlineData("H09防暴头盔", "H09防暴头盔", true)]
    [InlineData("PEQ-2红色激光镭指", "", true)]
    [InlineData("精密护甲维修包", "精密护甲维修包", false)]
    [InlineData("精英防弹背心", "精英防弹背心", false)]
    [InlineData("体能强化剂", "体能强化剂", false)]
    public void HasAsciiTargetPrefix_identifies_latin_and_caliber_items_for_optional_english_ocr(
        string displayName, string matchName, bool expected)
    {
        Assert.Equal(expected, ScreenProbe.HasAsciiTargetPrefix(displayName, matchName));
    }

    [Fact]
    public async Task OcrBrick_ReadEnglishDetailedAsync_handles_optional_english_engine_safely()
    {
        var ocr = OcrBrick.CreateSimplifiedChinese();
        var blank = CreateSolidFrame(120, 40, 20, 20, 20);
        var result = await ocr.ReadEnglishDetailedAsync(blank, roi: null, 2.0);
        Assert.NotNull(result);
        Assert.Empty(result.Readout.Lines);
    }

    [Theory]
    [InlineData("4.6x30mm AP SX", "4.6×30mm AP SX", 150)]
    [InlineData("4.6×30mm AP SX", "", 150)]
    [InlineData(".300BLK TAC-TX", "", 120)]
    [InlineData(".300 BLK TAC-TX", ".300 BLK TAC-TX", 120)]
    [InlineData(".50 BMG M903 SLAP", "", 10)]
    [InlineData(".50 BMG M3 K-0", "", 15)]
    [InlineData(".50 BMG M10 RAZOR", "", 15)]
    [InlineData("7.62×54R SNB", "", 60)]
    [InlineData("7.62x51mm M61", "", 60)]
    [InlineData("6.8x51mm AP", "", 60)]
    [InlineData("LA-3C绿色激光镭指", "LA-3C绿色激光镭指", 4)]
    [InlineData("未知单件新配方", "", null)]
    public void ScheduleEngine_resolves_verified_default_batch_quantities_without_guessing_unknown_recipes(
        string displayName, string matchName, int? expected)
    {
        Assert.Equal(expected, ScheduleEngine.TryGetVerifiedDefaultBatchQuantity(displayName, matchName));
    }

    [Fact]
    public void ScheduleEngine_persists_learned_recipe_batch_quantities_and_overrides_defaults()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "dc-batch-qty-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string statePath = Path.Combine(tempDir, "state.json");
            var log = new LoggerConfiguration().CreateLogger();
            var store = new JsonStoreBrick();
            var clock = new FixedClock(DateTimeOffset.UtcNow);

            var engine1 = new ScheduleEngine(store, statePath, clock, log);
            // 尚未开工过的新配方，未知项返回 null；实机标定项返回默认产量。
            Assert.Null(engine1.ResolveKnownRecipeBatchQuantity("自定义配件批量测试", ""));
            Assert.Equal(4, engine1.ResolveKnownRecipeBatchQuantity("LA-3C绿色激光镭指", ""));

            // 开工或选中配方时学习并持久化到 state.json。
            engine1.RecordAssistantCraftStarted(FacilityKey.TechCenter, "自定义配件批量测试", 6);
            engine1.RecordKnownRecipeBatchQuantity("LA-3C绿色激光镭指", 5);

            // 模拟应用重启：重新加载 state.json，实机学习值必须完整保留且优先于内置默认表。
            var engine2 = new ScheduleEngine(store, statePath, clock, log);
            Assert.Equal(6, engine2.ResolveKnownRecipeBatchQuantity("自定义配件批量测试", ""));
            Assert.Equal(5, engine2.ResolveKnownRecipeBatchQuantity("LA-3C绿色激光镭指", ""));
            Assert.Equal(150, engine2.ResolveKnownRecipeBatchQuantity("4.6×30mm AP SX", "4.6x30mm AP SX"));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void BackfillSaleRequestQuantities_fills_null_from_same_run_recraft_or_defaults_without_overwriting_existing()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "dc-backfill-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var engine = new ScheduleEngine(
                new JsonStoreBrick(),
                Path.Combine(tempDir, "state.json"),
                new FixedClock(DateTimeOffset.UtcNow),
                new LoggerConfiguration().CreateLogger());

            // 复现 2026-11-29 15:43 实机场景：升级前已开工的 LA-3C 与 4.6x30mm AP SX 领取时 DesiredQuantity 为 null；
            // 同轮技术中心续造刚读出自定义配方 *8；另一项已携带明确 DesiredQuantity=90 不得被覆盖。
            engine.RecordAssistantCraftStarted(FacilityKey.TechCenter, "同轮续造新配件", 8);
            var requests = new List<MarketSellRequest>
            {
                new(FacilityKey.TechCenter, "LA-3C绿色激光镭指", "LA-3C绿色激光镭指", "LA-3C绿色激光镭指", "LA-3C绿色激光镭指", DesiredQuantity: null),
                new(FacilityKey.Workbench, "4.6x30mm AP SX", "4.6×30mm AP SX", "4.6x30mm AP SX", "4.6×30mm AP SX", DesiredQuantity: null),
                new(FacilityKey.TechCenter, "同轮续造新配件", "同轮续造新配件", "同轮续造新配件", "同轮续造新配件", DesiredQuantity: null),
                new(FacilityKey.Workbench, "4.6x30mm AP SX", "4.6×30mm AP SX", "4.6x30mm AP SX", "4.6×30mm AP SX", DesiredQuantity: 90),
                new(FacilityKey.ArmorStation, "精英防弹背心", "精英防弹背心", "精英防弹背心", "精英防弹背心", DesiredQuantity: null),
            };

            AutomationCoordinator.BackfillSaleRequestQuantities(requests, engine.ResolveKnownRecipeBatchQuantity);

            Assert.Equal(4, requests[0].DesiredQuantity);
            Assert.Equal(150, requests[1].DesiredQuantity);
            Assert.Equal(8, requests[2].DesiredQuantity);
            Assert.Equal(90, requests[3].DesiredQuantity);
            Assert.Null(requests[4].DesiredQuantity);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task AdjustListingQuantityAsync_falls_back_to_slider_drag_when_track_click_is_ignored()
    {
        int cur = 60, total = 150;
        int clickSliderCount = 0, dragSliderCount = 0;

        var res = await MarketSellFlow.AdjustListingQuantityAsync(
            targetQty: 150,
            initialSellQty: cur,
            totalQty: total,
            initialWillUse: 1,
            initialAvail: 10,
            clickPlus: () => cur = Math.Min(total, cur + 1),
            clickMinus: () => cur = Math.Max(1, cur - 1),
            clickSliderAtRatio: _ => clickSliderCount++, // 模拟 UMG 滑条忽略单点轨道
            dragSliderBetweenRatios: (_, toRatio) =>
            {
                dragSliderCount++;
                cur = Math.Clamp(1 + (int)Math.Round(toRatio * (total - 1)) - 1, 1, total);
            },
            readMetaAsync: () => Task.FromResult<(int?, int?, int?, int?)>((cur, total, (cur + 59) / 60, 10)),
            delayAsync: (_, _) => Task.CompletedTask,
            CancellationToken.None);

        Assert.Equal(150, res.SellQty);
        Assert.Equal(3, res.WillUse);
        Assert.Equal(1, clickSliderCount);
        Assert.Equal(1, dragSliderCount);
    }

    [Fact]
    public async Task AdjustListingQuantityAsync_steps_back_cleanly_when_available_slots_are_exceeded()
    {
        // 1) 小批量 LA-3C（目标 4，每件 1 售位，仅剩 2 售位）：加到 3 发现 3/2 立即回调到 2/2 停手。
        int curSmall = 1;
        var smallRes = await MarketSellFlow.AdjustListingQuantityAsync(
            targetQty: 4,
            initialSellQty: curSmall,
            totalQty: 4,
            initialWillUse: 1,
            initialAvail: 2,
            clickPlus: () => curSmall = Math.Min(4, curSmall + 1),
            clickMinus: () => curSmall = Math.Max(1, curSmall - 1),
            clickSliderAtRatio: _ => { },
            dragSliderBetweenRatios: null,
            readMetaAsync: () => Task.FromResult<(int?, int?, int?, int?)>((curSmall, 4, curSmall, 2)),
            delayAsync: (_, _) => Task.CompletedTask,
            CancellationToken.None);

        Assert.Equal(2, smallRes.SellQty);
        Assert.Equal(2, smallRes.WillUse);
        Assert.Equal(2, smallRes.Avail);

        // 2) 大批量子弹 4.6x30mm AP SX（目标 150，60 发/售位，仅剩 2 售位 → 最大可售 120）：
        // 滑条跳过 2 售位到达 150(3/2) 后必须立刻回拉并收敛到 120(2/2)，绝不以 3/2 触发安全拒单。
        int curAmmo = 60;
        var ammoRes = await MarketSellFlow.AdjustListingQuantityAsync(
            targetQty: 150,
            initialSellQty: curAmmo,
            totalQty: 150,
            initialWillUse: 1,
            initialAvail: 2,
            clickPlus: () => curAmmo = Math.Min(150, curAmmo + 1),
            clickMinus: () => curAmmo = Math.Max(1, curAmmo - 1),
            clickSliderAtRatio: ratio => curAmmo = Math.Clamp(1 + (int)Math.Round(ratio * 149), 1, 150),
            dragSliderBetweenRatios: null,
            readMetaAsync: () => Task.FromResult<(int?, int?, int?, int?)>((curAmmo, 150, (curAmmo + 59) / 60, 2)),
            delayAsync: (_, _) => Task.CompletedTask,
            CancellationToken.None);

        Assert.Equal(120, ammoRes.SellQty);
        Assert.Equal(2, ammoRes.WillUse);
        Assert.True(ammoRes.WillUse <= ammoRes.Avail);

        // 3) 仅剩 1 售位的子弹（初始 60=1/1）：首步探针 +1 触发 2/1 后立刻退回 60(1/1)。
        int curOneSlot = 60;
        var oneSlotRes = await MarketSellFlow.AdjustListingQuantityAsync(
            targetQty: 150,
            initialSellQty: curOneSlot,
            totalQty: 150,
            initialWillUse: 1,
            initialAvail: 1,
            clickPlus: () => curOneSlot = Math.Min(150, curOneSlot + 1),
            clickMinus: () => curOneSlot = Math.Max(1, curOneSlot - 1),
            clickSliderAtRatio: _ => { },
            dragSliderBetweenRatios: null,
            readMetaAsync: () => Task.FromResult<(int?, int?, int?, int?)>((curOneSlot, 150, (curOneSlot + 59) / 60, 1)),
            delayAsync: (_, _) => Task.CompletedTask,
            CancellationToken.None);

        Assert.Equal(60, oneSlotRes.SellQty);
        Assert.Equal(1, oneSlotRes.WillUse);
    }

    [Theory]
    [InlineData("4.6x30mm AP SX * 150目", 150)]
    [InlineData("LA-3C绿色激光镭指*4目", 4)]
    public void ParseRecipeBatchQuantity_strips_trailing_list_icon_ocr_noise(string title, int expected)
    {
        Assert.Equal(expected, ScreenProbe.ParseRecipeBatchQuantity(title));
        Assert.True(TextMatch.MatchesRecipeName(title, title.Split('*')[0].Trim()));
    }

    [Fact]
    public void BuildMarketGridCluster_never_false_skips_bright_multicell_item_with_white_artwork_and_clamps_click_in_grid()
    {
        // 复现 2026-11-29 18:11:51 实机故障：3×2 亮起可售「精密护甲维修包」在 1×cellH 下沿存在白色金属箱体与暗阴影，
        // 直接运行 1×1 HasBoundBadge 会假阳性返回 true；但同帧纯白基准压暗检测已明确判定其为亮格(!IsDimmed)，
        // BuildMarketGridCluster 绝不得将其误标为 HasBoundBadge 跳过。
        var frame = CreateSolidFrame(1000, 600, 62, 66, 72);
        // 写入高亮白字标签笔画（y=102..112, x=660..710）
        for (int y = 102; y <= 112; y++)
            for (int x = 660; x <= 710; x++)
                SetPixel(frame, x, y, 235, 238, 240);
        // 在 1×cellH 左下角（y=128..137, x=658..668）绘制亮银白箱体边角 + 深阴影，使其精确命中 HasBoundBadge
        for (int y = 128; y <= 136; y++)
            for (int x = 660; x <= 666; x++)
                SetPixel(frame, x, y, 225, 228, 230);

        Assert.True(ItemBindingBadgeDetector.HasBoundBadge(frame, 656, 100, 60, 38));

        var brightCluster = ScreenProbe.BuildMarketGridCluster(
            frame,
            ("精密护甲", 658, 100, 712, 114),
            refWhiteLum: 240,
            cellW: 36,
            cellH: 38,
            gridLeftPx: 642,
            gridRightLimitPx: 946,
            gridBottomLimitPx: 540);
        Assert.False(brightCluster.IsDimmed);
        Assert.False(brightCluster.HasBoundBadge);

        // 底边半露出格子的点击坐标必须被夹紧在网格视口内，绝不点到网格外。
        var bottomEdgeCluster = ScreenProbe.BuildMarketGridCluster(
            frame,
            ("LA-3C", 940, 535, 960, 545),
            refWhiteLum: 240,
            cellW: 36,
            cellH: 38,
            gridLeftPx: 642,
            gridRightLimitPx: 946,
            gridBottomLimitPx: 540);
        Assert.InRange(bottomEdgeCluster.ClickFrameX, 646, 946);
        Assert.InRange(bottomEdgeCluster.ClickFrameY, 4, 540);

        // 真正压暗不可售的格子（字亮 100 / 240 = 0.42）必须继续被稳定判为 IsDimmed=true 跳过。
        var dimFrame = CreateSolidFrame(1000, 600, 42, 44, 48);
        for (int y = 102; y <= 112; y++)
            for (int x = 660; x <= 710; x++)
                SetPixel(dimFrame, x, y, 100, 102, 104);
        var dimmedCluster = ScreenProbe.BuildMarketGridCluster(
            dimFrame,
            ("精密护甲", 658, 100, 712, 114),
            refWhiteLum: 240,
            cellW: 36,
            cellH: 38,
            gridLeftPx: 642,
            gridRightLimitPx: 946,
            gridBottomLimitPx: 540);
        Assert.True(dimmedCluster.IsDimmed);
    }

    [Fact]
    public void IsGridScrollbarUnchanged_ignores_outer_mist_animation_and_detects_real_thumb_movement()
    {
        var grid = new NRect { X = 0.642, Y = 0.163, W = 0.308, H = 0.744 };
        var frameA = CreateSolidFrame(1000, 600, 40, 45, 50);
        var frameB = CreateSolidFrame(1000, 600, 40, 45, 50);

        // 在实际滚动条轨道（x=948..950）绘制相同位置的亮滑块
        for (int y = 120; y <= 240; y++)
            for (int x = 948; x <= 950; x++)
            {
                SetPixel(frameA, x, y, 220, 220, 220);
                SetPixel(frameB, x, y, 220, 220, 220);
            }
        // 在面板右侧外雾面背景（x=954..970）制造大幅亮度变化，不应干扰滚动条静止判定。
        for (int y = 100; y <= 540; y++)
            for (int x = 954; x <= 970; x++)
                SetPixel(frameB, x, y, 165, 170, 175);

        Assert.True(ScreenProbe.IsGridScrollbarUnchanged(frameA, frameB, grid));

        // 真正下滚时滑块移至 y=300..420，必须立即检出滚动条变化。
        var frameScrolled = CreateSolidFrame(1000, 600, 40, 45, 50);
        for (int y = 300; y <= 420; y++)
            for (int x = 948; x <= 950; x++)
                SetPixel(frameScrolled, x, y, 220, 220, 220);
        Assert.False(ScreenProbe.IsGridScrollbarUnchanged(frameA, frameScrolled, grid));
    }

    private static AutomationCoordinator CreateMinimalCoordinator(AppSettings settings)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "dc-market-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var log = new LoggerConfiguration().CreateLogger();
        var store = new JsonStoreBrick();
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var engine = new ScheduleEngine(store, Path.Combine(tempDir, "state.json"), clock, log);
        var windowBrick = new GameWindowBrick();
        var sleepGuard = new SleepGuardBrick(log);
        return new AutomationCoordinator(
            launch: null!, nav: null!, collect: null!, craft: null!, abort: null!, scan: null!,
            catalogSink: null!, catalogLookup: null!, windowGuard: null!, shutdown: null!,
            engine: engine, probe: null!, windowBrick: windowBrick, sleepGuard: sleepGuard,
            settings: () => settings, plan: CraftPlanConfig.CreateDefault, notifier: new NullNotifier(),
            clock: clock, log: log, setSleepActive: _ => { });
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now => now;
    }

    private sealed class NullNotifier : INotifier
    {
        public void Notify(string title, string body) { }
    }
}
