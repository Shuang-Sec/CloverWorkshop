using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using DeltaCrafter.Core.L2;
using Serilog;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Xunit;

namespace DeltaCrafter.Core.Tests;

/// <summary>
/// 覆盖「价格变动提醒」弹窗含「(已售罄)」/确认后滞留场景的文本分类、真实失败原图双引擎回放、
/// WaitForReplenishOutcomeCoreAsync 状态机以及单设施开工失败后的安全返页恢复 DAG。
/// </summary>
public sealed class PriceChangeSoldOutReplenishTests
{
    private static readonly StateKeywords DefaultKeywords = new()
    {
        Idle = ["空闲中", "空闲"],
        ButtonProduce = ["生产"],
        ButtonReplenish = ["一键补齐", "补齐"],
        ButtonAbort = ["中止"],
        ButtonCollect = ["领取"],
    };

    private static async Task<CapturedFrame> LoadImageAsBgraFrameAsync(
        string path, uint? scaledWidth = null, uint? scaledHeight = null)
    {
        using var memory = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(memory))
        {
            writer.WriteBytes(await File.ReadAllBytesAsync(path));
            await writer.StoreAsync();
            writer.DetachStream();
        }
        memory.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(memory);
        var transform = new BitmapTransform();
        uint width = decoder.PixelWidth;
        uint height = decoder.PixelHeight;
        if (scaledWidth is { } sw && scaledHeight is { } sh)
        {
            transform.ScaledWidth = sw;
            transform.ScaledHeight = sh;
            transform.InterpolationMode = BitmapInterpolationMode.Fant;
            width = sw;
            height = sh;
        }
        var pixels = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Ignore,
            transform,
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage);
        return new CapturedFrame((int)width, (int)height, pixels.DetachPixelData());
    }

    [Theory]
    [InlineData("A价格变动提醒\n强力胶\n(已售罄)\n部分数量的物品价格有变动，请确认是否购买", true, true, false)]
    [InlineData("价格变动提醒 强力胶 (已售馨) 部分数量的物品价格有变动，请确认是否购买", true, true, false)]
    [InlineData("厶 价格变动提醒 强力胶 部分数量的物品价格有变动 〔已罄〕", true, true, false)]
    [InlineData("厶 价格变动提醒 强力胶 部分数量的物品价格有变动 〔己售〕", true, true, false)]
    [InlineData("价格变动提醒 强力胶 (已售) 请确认是否购买", true, true, false)]
    [InlineData("价格变动提醒 强力胶 己售罄 请确认是否购买", true, true, false)]
    [InlineData("价格变动提醒 购买成功 咖啡 强力胶(已售罄)", true, true, false)]
    [InlineData("价格变动提醒 购买成功 盒装挂耳咖啡 低级燃料*2 50,872", false, true, true)]
    [InlineData("价格变动提醒 强力胶 部分数量的物品价格有变动，请确认是否购买", false, true, true)]
    [InlineData("价格变动提醒 返回登录", false, false, false)]
    [InlineData("一键补齐清单 强力胶 (已售罄)", false, false, false)]
    [InlineData("仓库空间不足", false, false, false)]
    [InlineData("", false, false, false)]
    public void Price_change_text_classifiers_separate_sold_out_confirmable_and_unrelated_dialogs(
        string text, bool expectedSoldOut, bool expectedDialog, bool expectedConfirmable)
    {
        Assert.Equal(expectedSoldOut, ScreenProbe.IsPriceChangeSoldOutText(text));
        Assert.Equal(expectedDialog, ScreenProbe.IsPriceChangeDialogText(text));
        Assert.Equal(expectedConfirmable, ScreenProbe.IsPurchaseConfirmationText(text));
    }

    [Fact]
    public void Purchase_confirmation_dialog_roi_covers_right_hand_sold_out_badge_column()
    {
        var roi = ScreenProbe.PurchaseConfirmationDialogRoi;
        Assert.True(roi.X <= 0.16, "左侧应覆盖标题「价格变动提醒」");
        Assert.True(roi.X + roi.W >= 0.80, "右侧必须覆盖 x≈0.72..0.78 处的「(已售罄)」与变动单价");
        Assert.True(roi.Y <= 0.15 && roi.Y + roi.H >= 0.65, "纵向应同时覆盖标题与底部红字变动提示");
    }

    [Fact]
    public async Task Real_sold_out_price_change_fixture_is_classified_as_SoldOut_without_clicking_under_neural_ocr()
    {
        string fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "price-change-sold-out.png");
        var frame = await LoadImageAsBgraFrameAsync(fixturePath);
        var anchors = new JsonStoreBrick().Load<AnchorTable>(Path.Combine(AppContext.BaseDirectory, "Data", "anchors.json"));
        using var ocr = OcrBrick.CreateSimplifiedChinese();
        Assert.True(ocr.IsNeuralEngineActive);
        using var logger = new LoggerConfiguration().CreateLogger();
        var probe = new ScreenProbe(null!, null!, ocr, null!, () => anchors, "", logger);

        // 确认脱敏夹具不含任何顶部 UID 水印
        string fullText = (await ocr.ReadAsync(frame, roi: null, upscale: 1.0)).FullText;
        Assert.DoesNotContain("UID", fullText, StringComparison.OrdinalIgnoreCase);

        var readout = await probe.ReadPurchaseDialogStateFromFrameAsync(frame, CancellationToken.None);
        Assert.Equal(PurchaseDialogKind.SoldOut, readout.Kind);
        Assert.Null(readout.Button);
        Assert.Contains("价格变动提醒", ScreenProbe.Normalize(readout.Text));

        // 旧确认路径亦不得再对含「(已售罄)」弹窗返回可点按钮
        var legacyConfirm = await probe.ReadBusinessConfirmationFromFrameAsync(frame, ConfirmationKind.Purchase, CancellationToken.None);
        Assert.Null(legacyConfirm.Button);
    }

    [Fact]
    public async Task Real_sold_out_price_change_fixture_is_also_detected_under_windows_ocr_fallback()
    {
        string fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "price-change-sold-out.png");
        var frame = await LoadImageAsBgraFrameAsync(fixturePath);
        var anchors = new JsonStoreBrick().Load<AnchorTable>(Path.Combine(AppContext.BaseDirectory, "Data", "anchors.json"));
        using var ocr = OcrBrick.CreateWindowsOnly();
        using var logger = new LoggerConfiguration().CreateLogger();
        var probe = new ScreenProbe(null!, null!, ocr, null!, () => anchors, "", logger);

        var readout = await probe.ReadPurchaseDialogStateFromFrameAsync(frame, CancellationToken.None);
        Assert.Equal(PurchaseDialogKind.SoldOut, readout.Kind);
        Assert.Null(readout.Button);

        // 单帧模态层级分类必须优先返回 price-change-dialog，不得被生产页或其他低层页面覆盖
        Assert.Equal(CraftStartFlow.PriceChangeDialogScreen,
            await probe.DetectCraftOverlayScreenFromFrameAsync(frame, CancellationToken.None));
    }

    [Theory]
    [InlineData(1920u, 1080u)]
    [InlineData(1600u, 900u)]
    [InlineData(1280u, 720u)]
    public async Task Real_sold_out_price_change_fixture_stays_SoldOut_across_lower_16_9_resolutions_under_both_engines(
        uint width, uint height)
    {
        string fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "price-change-sold-out.png");
        var frame = await LoadImageAsBgraFrameAsync(fixturePath, width, height);
        var anchors = new JsonStoreBrick().Load<AnchorTable>(Path.Combine(AppContext.BaseDirectory, "Data", "anchors.json"));
        using var logger = new LoggerConfiguration().CreateLogger();

        using (var neuralOcr = OcrBrick.CreateSimplifiedChinese())
        {
            Assert.True(neuralOcr.IsNeuralEngineActive);
            var probe = new ScreenProbe(null!, null!, neuralOcr, null!, () => anchors, "", logger);
            var readout = await probe.ReadPurchaseDialogStateFromFrameAsync(frame, CancellationToken.None);
            Assert.True(readout.Kind == PurchaseDialogKind.SoldOut,
                $"Neural {width}x{height} got {readout.Kind} (scale={readout.Scale}, btn={readout.Button?.Text}), text=[{readout.Text}]");
            Assert.Null(readout.Button);
            var legacy = await probe.ReadBusinessConfirmationFromFrameAsync(frame, ConfirmationKind.Purchase, CancellationToken.None);
            Assert.Null(legacy.Button);
        }

        using (var winOcr = OcrBrick.CreateWindowsOnly())
        {
            var probe = new ScreenProbe(null!, null!, winOcr, null!, () => anchors, "", logger);
            var readout = await probe.ReadPurchaseDialogStateFromFrameAsync(frame, CancellationToken.None);
            Assert.True(readout.Kind == PurchaseDialogKind.SoldOut,
                $"WinOCR {width}x{height} got {readout.Kind} (scale={readout.Scale}, btn={readout.Button?.Text}), text=[{readout.Text}]");
            Assert.Null(readout.Button);
            var legacy = await probe.ReadBusinessConfirmationFromFrameAsync(frame, ConfirmationKind.Purchase, CancellationToken.None);
            Assert.Null(legacy.Button);
        }
    }

    [Fact]
    public async Task Real_confirmable_price_change_fixture_stays_Confirmable_with_amount_button_under_neural_ocr_and_never_false_sold_out_under_windows_ocr()
    {
        string fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "purchase-confirm.jpg");
        var frame = await LoadImageAsBgraFrameAsync(fixturePath);
        var anchors = new JsonStoreBrick().Load<AnchorTable>(Path.Combine(AppContext.BaseDirectory, "Data", "anchors.json"));
        using var logger = new LoggerConfiguration().CreateLogger();

        // 1) PP-OCRv5 主引擎：即使在 1600×900 压缩文档图上也必须精准命中 Confirmable 与绿色总金额按钮
        using (var neuralOcr = OcrBrick.CreateSimplifiedChinese())
        {
            Assert.True(neuralOcr.IsNeuralEngineActive);
            var probe = new ScreenProbe(null!, null!, neuralOcr, null!, () => anchors, "", logger);
            var readout = await probe.ReadPurchaseDialogStateFromFrameAsync(frame, CancellationToken.None);
            Assert.Equal(PurchaseDialogKind.Confirmable, readout.Kind);
            Assert.NotNull(readout.Button);
            Assert.True(ScreenProbe.IsPurchaseAmountLabel(ScreenProbe.Normalize(readout.Button!.Text)),
                $"期望识别为绿色总金额按钮，实际读到: {readout.Button.Text}");
        }

        // 2) Windows OCR 回退引擎：扩宽后的 PurchaseConfirmationDialogRoi（含右侧 +11% 单价列）绝不可把正常涨价误判为已售罄
        using (var winOcr = OcrBrick.CreateWindowsOnly())
        {
            var probe = new ScreenProbe(null!, null!, winOcr, null!, () => anchors, "", logger);
            var readout = await probe.ReadPurchaseDialogStateFromFrameAsync(frame, CancellationToken.None);
            Assert.NotEqual(PurchaseDialogKind.None, readout.Kind);
            Assert.NotEqual(PurchaseDialogKind.SoldOut, readout.Kind);
            Assert.True(ScreenProbe.IsPurchaseConfirmationText(readout.Text));
            Assert.False(ScreenProbe.IsPriceChangeSoldOutText(readout.Text));
        }
    }

    [Fact]
    public async Task WaitForReplenishOutcome_exits_immediately_on_sold_out_price_change_dialog_without_waiting_15s()
    {
        using var logger = new LoggerConfiguration().CreateLogger();
        long now = 1_000;
        int dismissCalls = 0;
        var allowClickHistory = new List<bool>();

        var outcome = await CraftStartFlow.WaitForReplenishOutcomeCoreAsync(
            "技术中心", "XCOG突击3.5倍瞄准镜", DefaultKeywords,
            (allowClick, _) =>
            {
                allowClickHistory.Add(allowClick);
                return Task.FromResult(PurchaseDialogStatus.SoldOut);
            },
            _ => { dismissCalls++; return Task.CompletedTask; },
            _ => Task.FromResult(false),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(false),
            _ => Task.FromResult(""),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(new StepFailedException("确认购买缺料", "不应超时")),
            () => now,
            (ms, _) => { now += ms; return Task.CompletedTask; },
            logger,
            CancellationToken.None);

        Assert.Equal(1, dismissCalls);
        Assert.Equal([true], allowClickHistory);
        Assert.Equal(1_000, now); // 零空等
        Assert.NotNull(outcome.BlockReason);
        Assert.Contains("已售罄", outcome.BlockReason);
    }

    [Fact]
    public async Task WaitForReplenishOutcome_handles_overnight_sequence_confirm_once_then_sold_out_gracefully()
    {
        // 精准复现 2026-12-02 03:34:50 实机顺序：
        // 第 1 帧点了一次确认 -> 延迟 900ms -> 第 2 帧变为含「(已售罄)」的价格变动提醒 -> 立即 ESC 退回优雅受阻，不再干等 15s。
        using var logger = new LoggerConfiguration().CreateLogger();
        long now = 10_000;
        int dismissCalls = 0;
        var statuses = new Queue<PurchaseDialogStatus>([
            PurchaseDialogStatus.ConfirmedClicked,
            PurchaseDialogStatus.SoldOut,
        ]);
        var allowClickHistory = new List<bool>();

        var outcome = await CraftStartFlow.WaitForReplenishOutcomeCoreAsync(
            "技术中心", "XCOG突击3.5倍瞄准镜", DefaultKeywords,
            (allowClick, _) =>
            {
                allowClickHistory.Add(allowClick);
                return Task.FromResult(statuses.Dequeue());
            },
            _ => { dismissCalls++; return Task.CompletedTask; },
            _ => Task.FromResult(false),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(false),
            _ => Task.FromResult(""),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(new StepFailedException("确认购买缺料", "不应超时")),
            () => now,
            (ms, _) => { now += ms; return Task.CompletedTask; },
            logger,
            CancellationToken.None);

        Assert.Equal([true, false], allowClickHistory);
        Assert.Equal(1, dismissCalls);
        Assert.True(now - 10_000 < 2_000, "应在首次确认后约 1 秒内优雅退出，不得卡满 15 秒");
        Assert.Contains("已售罄", outcome.BlockReason);
    }

    [Fact]
    public async Task WaitForReplenishOutcome_exits_after_grace_period_when_dialog_stays_open_after_confirm_without_double_clicking()
    {
        using var logger = new LoggerConfiguration().CreateLogger();
        long now = 5_000;
        int dismissCalls = 0;
        int confirmClicks = 0;
        var allowClickHistory = new List<bool>();

        var outcome = await CraftStartFlow.WaitForReplenishOutcomeCoreAsync(
            "技术中心", "XCOG突击3.5倍瞄准镜", DefaultKeywords,
            (allowClick, _) =>
            {
                allowClickHistory.Add(allowClick);
                if (allowClick)
                {
                    confirmClicks++;
                    return Task.FromResult(PurchaseDialogStatus.ConfirmedClicked);
                }
                return Task.FromResult(PurchaseDialogStatus.StillOpenAfterConfirm);
            },
            _ => { dismissCalls++; return Task.CompletedTask; },
            _ => Task.FromResult(false),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(false),
            _ => Task.FromResult(""),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(new StepFailedException("确认购买缺料", "不应超时")),
            () => now,
            (ms, _) => { now += ms; return Task.CompletedTask; },
            logger,
            CancellationToken.None);

        Assert.Equal(1, confirmClicks);
        Assert.True(allowClickHistory.Count >= 2 && allowClickHistory[0] && allowClickHistory.Skip(1).All(a => !a));
        Assert.Equal(1, dismissCalls);
        Assert.InRange(now - 5_000, CraftStartFlow.PriceChangePostConfirmGraceMs, 6_000);
        Assert.NotNull(outcome.BlockReason);
        Assert.Contains("确认后未完成购买", outcome.BlockReason);
    }

    [Fact]
    public async Task WaitForReplenishOutcome_succeeds_when_confirmed_dialog_closes_within_grace_window()
    {
        using var logger = new LoggerConfiguration().CreateLogger();
        long now = 0;
        int dismissCalls = 0;
        var statuses = new Queue<PurchaseDialogStatus>([
            PurchaseDialogStatus.ConfirmedClicked,
            PurchaseDialogStatus.StillOpenAfterConfirm,
            PurchaseDialogStatus.None,
        ]);

        var outcome = await CraftStartFlow.WaitForReplenishOutcomeCoreAsync(
            "工作台", "5.7x28mm SS190", DefaultKeywords,
            (_, _) => Task.FromResult(statuses.Count > 0 ? statuses.Dequeue() : PurchaseDialogStatus.None),
            _ => { dismissCalls++; return Task.CompletedTask; },
            _ => Task.FromResult(false),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(true),
            _ => Task.FromResult("生产"),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(new StepFailedException("确认购买缺料", "不应超时")),
            () => now,
            (ms, _) => { now += ms; return Task.CompletedTask; },
            logger,
            CancellationToken.None);

        Assert.Equal(0, dismissCalls);
        Assert.Equal("生产", outcome.ActionLabel);
        Assert.Null(outcome.BlockReason);
    }

    [Fact]
    public async Task WaitForReplenishOutcome_exits_gracefully_when_dialog_has_no_clickable_button_past_grace()
    {
        using var logger = new LoggerConfiguration().CreateLogger();
        long now = 0;
        int dismissCalls = 0;

        var outcome = await CraftStartFlow.WaitForReplenishOutcomeCoreAsync(
            "技术中心", "XCOG突击3.5倍瞄准镜", DefaultKeywords,
            (_, _) => Task.FromResult(PurchaseDialogStatus.StillOpenWithoutButton),
            _ => { dismissCalls++; return Task.CompletedTask; },
            _ => Task.FromResult(false),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(false),
            _ => Task.FromResult(""),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(new StepFailedException("确认购买缺料", "不应超时")),
            () => now,
            (ms, _) => { now += ms; return Task.CompletedTask; },
            logger,
            CancellationToken.None);

        Assert.Equal(1, dismissCalls);
        Assert.InRange(now, CraftStartFlow.PriceChangeWithoutButtonGraceMs, 6_000);
        Assert.NotNull(outcome.BlockReason);
    }

    [Fact]
    public async Task WaitForReplenishOutcome_still_throws_WarehouseFullException_and_15s_timeout()
    {
        using var logger = new LoggerConfiguration().CreateLogger();
        long now = 0;

        await Assert.ThrowsAsync<WarehouseFullException>(() => CraftStartFlow.WaitForReplenishOutcomeCoreAsync(
            "防具台", "重型突击背心", DefaultKeywords,
            (_, _) => Task.FromResult(PurchaseDialogStatus.None),
            _ => Task.CompletedTask,
            _ => Task.FromResult(true),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(false),
            _ => Task.FromResult(""),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(new StepFailedException("确认购买缺料", "不应超时")),
            () => now,
            (ms, _) => { now += ms; return Task.CompletedTask; },
            logger,
            CancellationToken.None));

        now = 0;
        var timeoutEx = await Assert.ThrowsAsync<StepFailedException>(() => CraftStartFlow.WaitForReplenishOutcomeCoreAsync(
            "防具台", "重型突击背心", DefaultKeywords,
            (_, _) => Task.FromResult(PurchaseDialogStatus.None),
            _ => Task.CompletedTask,
            _ => Task.FromResult(false),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(false),
            _ => Task.FromResult(""),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(new StepFailedException("确认购买缺料", "15s 内未识别到购买结果。")),
            () => now,
            (ms, _) => { now += ms; return Task.CompletedTask; },
            logger,
            CancellationToken.None));

        Assert.Equal("确认购买缺料", timeoutEx.StepName);
        Assert.True(now >= CraftStartFlow.ReplenishOutcomeTimeoutMs);
    }

    [Fact]
    public async Task RecoverToSpecOpsHome_escapes_strictly_along_known_craft_hierarchy_and_never_blinds_unknown()
    {
        using var logger = new LoggerConfiguration().CreateLogger();

        // 1) 已在特勤处总览：0 次 ESC，直接 true
        int escCount = 0;
        Assert.True(await CraftStartFlow.RecoverToSpecOpsHomeCoreAsync(
            _ => Task.FromResult(true),
            _ => Task.FromResult<string?>(null),
            (_, _, _) => { escCount++; return Task.CompletedTask; },
            logger, CancellationToken.None));
        Assert.Equal(0, escCount);

        // 2) price-change-dialog → production → specops-home（实机 2 步退回）
        string current = CraftStartFlow.PriceChangeDialogScreen;
        var escSteps = new List<(string Step, string[] Targets)>();
        bool recovered = await CraftStartFlow.RecoverToSpecOpsHomeCoreAsync(
            _ => Task.FromResult(current == AnchorKeys.SpecOpsHome),
            _ => Task.FromResult<string?>(current == AnchorKeys.SpecOpsHome ? null : current),
            (step, targets, _) =>
            {
                escSteps.Add((step, targets));
                current = current == CraftStartFlow.PriceChangeDialogScreen
                    ? AnchorKeys.Production
                    : AnchorKeys.SpecOpsHome;
                return Task.CompletedTask;
            },
            logger, CancellationToken.None);
        Assert.True(recovered);
        Assert.Equal(2, escSteps.Count);
        Assert.DoesNotContain(CraftStartFlow.PriceChangeDialogScreen, escSteps[0].Targets);
        Assert.Equal([AnchorKeys.SpecOpsHome], escSteps[1].Targets);

        // 3) 未知画面：0 次 ESC，立即返回 false
        escCount = 0;
        Assert.False(await CraftStartFlow.RecoverToSpecOpsHomeCoreAsync(
            _ => Task.FromResult(false),
            _ => Task.FromResult<string?>(null),
            (_, _, _) => { escCount++; return Task.CompletedTask; },
            logger, CancellationToken.None));
        Assert.Equal(0, escCount);

        // 4) 卡在同一层级无进展：按 1 次 ESC 后层级未减立即停手返回 false，不死循环
        escCount = 0;
        Assert.False(await CraftStartFlow.RecoverToSpecOpsHomeCoreAsync(
            _ => Task.FromResult(false),
            _ => Task.FromResult<string?>(AnchorKeys.Production),
            (_, _, _) => { escCount++; return Task.CompletedTask; },
            logger, CancellationToken.None));
        Assert.Equal(1, escCount);

        // 5) 恢复期间发生窗口失焦（全局中断）：必须立刻向上传播，不吞异常
        await Assert.ThrowsAsync<StepFailedException>(() => CraftStartFlow.RecoverToSpecOpsHomeCoreAsync(
            _ => Task.FromResult(false),
            _ => Task.FromResult<string?>(AnchorKeys.Production),
            (_, _, _) => throw new StepFailedException("窗口状态", "游戏窗口已切到后台"),
            logger, CancellationToken.None));
    }

    [Fact]
    public void IsIsolatableCraftFailure_allows_local_step_errors_and_blocks_global_abort_exceptions()
    {
        Assert.True(CraftStartFlow.IsIsolatableCraftFailure(new StepFailedException("确认购买缺料", "15s 内未识别到购买结果")));
        Assert.True(CraftStartFlow.IsIsolatableCraftFailure(new StepFailedException("查找物品「XCOG突击3.5倍瞄准镜」", "未找到")));
        Assert.True(CraftStartFlow.IsIsolatableCraftFailure(new StepFailedException("技术中心识别操作按钮", "未知文字")));

        Assert.False(CraftStartFlow.IsIsolatableCraftFailure(new OperationCanceledException()));
        Assert.False(CraftStartFlow.IsIsolatableCraftFailure(new WarehouseFullException("技术中心补料")));
        Assert.False(CraftStartFlow.IsIsolatableCraftFailure(new UnknownScreenStuckException("等待大厅", "未知", null, null)));
        Assert.False(CraftStartFlow.IsIsolatableCraftFailure(new IOException("磁盘满")));
        Assert.False(CraftStartFlow.IsIsolatableCraftFailure(new StepFailedException("窗口状态", "已切到后台")));
        Assert.False(CraftStartFlow.IsIsolatableCraftFailure(new StepFailedException("读取游戏画面", "窗口变化")));
        Assert.False(CraftStartFlow.IsIsolatableCraftFailure(new StepFailedException("窗口前台化", "无法前台化")));
        Assert.False(CraftStartFlow.IsIsolatableCraftFailure(new StepFailedException("业务中断", "检测到网络断线")));
        Assert.False(CraftStartFlow.IsIsolatableCraftFailure(new StepFailedException("流程中网络断开", "已重连")));
        Assert.False(CraftStartFlow.IsIsolatableCraftFailure(new StepFailedException("未知确认弹窗", "未分类")));

        // 包装在外层 StepFailedException 中的窗口失焦同样必须判定为不可隔离的全局中断
        var wrappedFocusLoss = new StepFailedException("核对物品「X」", "窗口变化",
            inner: new StepFailedException("窗口状态", "游戏窗口已切到后台"));
        Assert.False(CraftStartFlow.IsIsolatableCraftFailure(wrappedFocusLoss));
    }

    [Fact]
    public async Task WaitForReplenishOutcome_throws_WarehouseFull_immediately_even_while_price_change_dialog_stays_open()
    {
        using var logger = new LoggerConfiguration().CreateLogger();
        long now = 0;
        int dismissCalls = 0;
        var statuses = new Queue<PurchaseDialogStatus>([
            PurchaseDialogStatus.ConfirmedClicked,
            PurchaseDialogStatus.StillOpenAfterConfirm,
        ]);

        await Assert.ThrowsAsync<WarehouseFullException>(() => CraftStartFlow.WaitForReplenishOutcomeCoreAsync(
            "技术中心", "XCOG突击3.5倍瞄准镜", DefaultKeywords,
            (_, _) => Task.FromResult(statuses.Count > 0 ? statuses.Dequeue() : PurchaseDialogStatus.StillOpenAfterConfirm),
            _ => { dismissCalls++; return Task.CompletedTask; },
            _ => Task.FromResult(true),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(false),
            _ => Task.FromResult(""),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(new StepFailedException("确认购买缺料", "不应超时")),
            () => now,
            (ms, _) => { now += ms; return Task.CompletedTask; },
            logger,
            CancellationToken.None));

        Assert.Equal(0, dismissCalls);
    }

    [Fact]
    public async Task WaitForReplenishOutcome_handles_late_price_change_confirm_straddling_15s_deadline_without_false_timeout()
    {
        using var logger = new LoggerConfiguration().CreateLogger();

        // 1) t=14s 才弹出并点击确认，随后仍滞留超过宽限窗：应优雅 ESC 退回，绝不抛 15s 超时
        long now = 0;
        int dismissCalls = 0;
        var outcome = await CraftStartFlow.WaitForReplenishOutcomeCoreAsync(
            "技术中心", "XCOG突击3.5倍瞄准镜", DefaultKeywords,
            (allowClick, _) =>
            {
                if (now < 14_000) return Task.FromResult(PurchaseDialogStatus.None);
                return Task.FromResult(allowClick
                    ? PurchaseDialogStatus.ConfirmedClicked
                    : PurchaseDialogStatus.StillOpenAfterConfirm);
            },
            _ => { dismissCalls++; return Task.CompletedTask; },
            _ => Task.FromResult(false),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(false),
            _ => Task.FromResult(""),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(new StepFailedException("确认购买缺料", "不应超时")),
            () => now,
            (ms, _) => { now += ms; return Task.CompletedTask; },
            logger,
            CancellationToken.None);

        Assert.Equal(1, dismissCalls);
        Assert.Contains("确认后未完成购买", outcome.BlockReason);

        // 2) t=14.4s 才弹出并点击确认，延迟 900ms 后弹窗自然关闭并显示「生产」：应正常成功开工，绝不误按 ESC
        now = 0;
        dismissCalls = 0;
        bool clickedLate = false;
        var succeeded = await CraftStartFlow.WaitForReplenishOutcomeCoreAsync(
            "工作台", "5.7x28mm SS190", DefaultKeywords,
            (allowClick, _) =>
            {
                if (now >= 14_400 && allowClick)
                {
                    clickedLate = true;
                    return Task.FromResult(PurchaseDialogStatus.ConfirmedClicked);
                }
                return Task.FromResult(PurchaseDialogStatus.None);
            },
            _ => { dismissCalls++; return Task.CompletedTask; },
            _ => Task.FromResult(false),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(clickedLate),
            _ => Task.FromResult(clickedLate ? "生产" : ""),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(new StepFailedException("确认购买缺料", "不应超时")),
            () => now,
            (ms, _) => { now += ms; return Task.CompletedTask; },
            logger,
            CancellationToken.None);

        Assert.Equal(0, dismissCalls);
        Assert.Equal("生产", succeeded.ActionLabel);
        Assert.Null(succeeded.BlockReason);

        // 3) t=13.5s 才出现无按钮滞留弹窗，触及 15s 截止时复核仍在画面上：应优雅 ESC 退回，绝不抛超时
        now = 0;
        dismissCalls = 0;
        var lateNoBtn = await CraftStartFlow.WaitForReplenishOutcomeCoreAsync(
            "技术中心", "XCOG突击3.5倍瞄准镜", DefaultKeywords,
            (_, _) => Task.FromResult(now >= 13_500
                ? PurchaseDialogStatus.StillOpenWithoutButton
                : PurchaseDialogStatus.None),
            _ => { dismissCalls++; return Task.CompletedTask; },
            _ => Task.FromResult(false),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(false),
            _ => Task.FromResult(""),
            _ => Task.FromResult(false),
            _ => Task.CompletedTask,
            _ => Task.FromResult(new StepFailedException("确认购买缺料", "不应超时")),
            () => now,
            (ms, _) => { now += ms; return Task.CompletedTask; },
            logger,
            CancellationToken.None);

        Assert.Equal(1, dismissCalls);
        Assert.NotNull(lateNoBtn.BlockReason);
    }

    [Fact]
    public async Task DismissPriceChangeDialogToProductionCore_handles_direct_production_two_step_replenish_and_specops_home()
    {
        // 1) 价格变动提醒 -> 1 次 ESC 直达生产页
        var steps1 = new List<(string Step, string[] Targets)>();
        string current = CraftStartFlow.PriceChangeDialogScreen;
        await CraftStartFlow.DismissPriceChangeDialogToProductionCoreAsync(
            _ => Task.FromResult<string?>(current),
            (step, targets, _) =>
            {
                steps1.Add((step, targets));
                current = AnchorKeys.Production;
                return Task.CompletedTask;
            },
            CancellationToken.None);
        Assert.Single(steps1);
        Assert.Equal(AnchorKeys.ReplenishPopup, steps1[0].Targets[0]);

        // 2) 价格变动提醒 -> 补齐清单 -> 生产页（第 2 步目标不含 replenish-popup，杜绝半透明背景穿透提前结束）
        var steps2 = new List<(string Step, string[] Targets)>();
        current = CraftStartFlow.PriceChangeDialogScreen;
        await CraftStartFlow.DismissPriceChangeDialogToProductionCoreAsync(
            _ => Task.FromResult<string?>(current),
            (step, targets, _) =>
            {
                steps2.Add((step, targets));
                current = current == CraftStartFlow.PriceChangeDialogScreen
                    ? AnchorKeys.ReplenishPopup
                    : AnchorKeys.Production;
                return Task.CompletedTask;
            },
            CancellationToken.None);
        Assert.Equal(2, steps2.Count);
        Assert.DoesNotContain(AnchorKeys.ReplenishPopup, steps2[1].Targets);
        Assert.Contains(AnchorKeys.Production, steps2[1].Targets);

        // 3) 价格变动提醒 -> 1 次 ESC 直达特勤处总览（不发送多余 ESC）
        var steps3 = new List<string>();
        current = CraftStartFlow.PriceChangeDialogScreen;
        await CraftStartFlow.DismissPriceChangeDialogToProductionCoreAsync(
            _ => Task.FromResult<string?>(current),
            (step, _, _) =>
            {
                steps3.Add(step);
                current = AnchorKeys.SpecOpsHome;
                return Task.CompletedTask;
            },
            CancellationToken.None);
        Assert.Single(steps3);
    }
}
