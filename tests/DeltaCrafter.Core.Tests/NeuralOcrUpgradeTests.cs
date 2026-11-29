using System.Runtime.InteropServices;
using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using DeltaCrafter.Core.L2;
using SkiaSharp;
using Xunit;

namespace DeltaCrafter.Core.Tests;

/// <summary>
/// PP-OCRv5 ONNX 双引擎核心层、零 Alpha GDI 帧兼容、异常回退、多线程安全、
/// 以及交易行 4 段重叠神经网络分带与同格双行标签合成的完整契约与实机模型集成测试。
/// </summary>
public class NeuralOcrUpgradeTests
{
    private static CapturedFrame RenderGameUiCard(
        int width,
        int height,
        SKColor background,
        SKColor borderColor,
        (string Text, float X, float Y, float FontSize, SKColor Color)[] labels,
        bool zeroAlphaGdi = false)
    {
        using var bmp = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(background);
            if (borderColor != SKColors.Transparent)
            {
                using var borderPaint = new SKPaint
                {
                    Color = borderColor,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 3f,
                    IsAntialias = false,
                };
                canvas.DrawRect(4, 4, width - 8, height - 8, borderPaint);
            }

            using var typeface = SKTypeface.FromFamilyName("Microsoft YaHei")
                ?? SKTypeface.FromFamilyName("SimHei")
                ?? SKTypeface.Default;
            foreach (var item in labels)
            {
                using var font = new SKFont(typeface, item.FontSize);
                using var paint = new SKPaint
                {
                    Color = item.Color,
                    IsAntialias = true,
                };
                canvas.DrawText(item.Text, item.X, item.Y, SKTextAlign.Left, font, paint);
            }
        }

        byte[] bgra = new byte[bmp.ByteCount];
        Marshal.Copy(bmp.GetPixels(), bgra, 0, bgra.Length);
        if (zeroAlphaGdi)
        {
            // 模拟 Windows GDI BitBlt 输出 alpha=0 的原始帧，验证 SKAlphaType.Opaque 不会抹黑画面。
            for (int i = 3; i < bgra.Length; i += 4)
                bgra[i] = 0;
        }
        return new CapturedFrame(width, height, bgra);
    }

    [Fact]
    public void Bundled_ppocrv5_models_initialize_neural_engine_and_report_status()
    {
        using var ocr = OcrBrick.CreateSimplifiedChinese();
        Assert.True(ocr.IsNeuralEngineActive);
        Assert.Contains("PP-OCRv5", ocr.ActiveEngineName, StringComparison.Ordinal);
        Assert.Null(ocr.NeuralInitFailureReason);
    }

    [Fact]
    public async Task Missing_models_directory_gracefully_falls_back_to_windows_ocr()
    {
        string missingDir = Path.Combine(Path.GetTempPath(), "deltacrafter-missing-ocr-" + Guid.NewGuid().ToString("N"));
        using var ocr = OcrBrick.CreateSimplifiedChinese(modelsDirectory: missingDir);

        Assert.False(ocr.IsNeuralEngineActive);
        Assert.Contains("Windows", ocr.ActiveEngineName, StringComparison.Ordinal);
        Assert.NotNull(ocr.NeuralInitFailureReason);

        // Windows 内置 OCR 在黑字白底文档样式下稳定，用于验证缺失模型时的无缝回退能力。
        var frame = RenderGameUiCard(
            320, 100, SKColors.White, SKColors.Transparent,
            [("上架物品", 40, 62, 30, SKColors.Black)]);
        var readout = await ocr.ReadAsync(frame, roi: null, upscale: 1.5);
        Assert.Contains("上架", ScreenProbe.Normalize(readout.FullText), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Neural_ocr_reads_green_bordered_button_gold_banner_and_mixed_ammo_labels()
    {
        using var ocr = OcrBrick.CreateSimplifiedChinese();
        Assert.True(ocr.IsNeuralEngineActive);

        // 1) 暗绿底亮绿框「生产」按钮（历史 Windows OCR 读空痛点）
        var greenBtn = RenderGameUiCard(
            260, 80, new SKColor(22, 68, 52), new SKColor(45, 220, 130),
            [("生产", 95, 52, 30, new SKColor(220, 255, 235))]);
        string btnText = ScreenProbe.Normalize((await ocr.ReadAsync(greenBtn, roi: null, upscale: 1.5)).FullText);
        Assert.Contains("生产", btnText, StringComparison.Ordinal);

        // 2) 金色品质栏白字「精密护甲维修包」（历史 Windows OCR 误读精栌甲痛点）
        var goldBanner = RenderGameUiCard(
            420, 76, new SKColor(158, 122, 48), SKColors.Transparent,
            [("精密护甲维修包", 24, 50, 28, new SKColor(245, 245, 245))]);
        string goldText = ScreenProbe.Normalize((await ocr.ReadAsync(goldBanner, roi: null, upscale: 1.5)).FullText);
        Assert.True(TextMatch.MatchesRecipeName(goldText, "精密护甲维修包"), $"实际读出:{goldText}");

        // 3) 中英数字混排口径与批量「4.6x30mm AP SX * 150」+ 栏位分数「上架数量 9/15」
        var mixedFrame = RenderGameUiCard(
            560, 150, new SKColor(24, 30, 38), SKColors.Transparent,
            [
                ("4.6x30mm AP SX * 150", 24, 54, 28, SKColors.White),
                ("上架数量 9/15", 24, 118, 28, SKColors.White),
            ]);
        var detailed = await ocr.ReadDetailedAsync(mixedFrame, roi: null, upscale: 1.5);
        string full = ScreenProbe.Normalize(detailed.Readout.FullText);
        Assert.Contains("4.6", full, StringComparison.Ordinal);
        Assert.Contains("APSX", full, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(150, ScreenProbe.ParseRecipeBatchQuantity(detailed.Readout.Lines[0].Text));
        Assert.True(ScreenProbe.TryParseMarketSlotUsage(full, out int used, out int max));
        Assert.Equal(9, used);
        Assert.Equal(15, max);
        Assert.Equal(detailed.Readout.Lines.Count, detailed.LineWords.Count);
        Assert.All(detailed.LineWords, words => Assert.NotEmpty(words));
    }

    [Fact]
    public async Task Neural_ocr_handles_zero_alpha_gdi_frames_and_maps_roi_coordinates_back_to_frame()
    {
        using var ocr = OcrBrick.CreateSimplifiedChinese();
        Assert.True(ocr.IsNeuralEngineActive);

        // 在 800×400 画布右下象限绘制文字，并模拟 GDI BitBlt 将全部 Alpha 通道置 0。
        var frame = RenderGameUiCard(
            800, 400, new SKColor(22, 28, 34), SKColors.Transparent,
            [("LA-3C绿色激光镭指", 440, 270, 28, SKColors.White)],
            zeroAlphaGdi: true);

        var roi = new NRect { X = 0.50, Y = 0.50, W = 0.48, H = 0.40 };
        var detailed = await ocr.ReadDetailedAsync(frame, roi, upscale: 1.5);

        Assert.NotEmpty(detailed.Readout.Lines);
        var line = detailed.Readout.Lines[0];
        Assert.Contains("LA-3C", ScreenProbe.Normalize(line.Text), StringComparison.OrdinalIgnoreCase);
        Assert.InRange(line.CenterX, 400, 784);
        Assert.InRange(line.CenterY, 200, 360);
    }

    [Fact]
    public async Task Neural_ocr_supports_concurrent_reads_and_idempotent_dispose()
    {
        var ocr = OcrBrick.CreateSimplifiedChinese();
        try
        {
            var frame = RenderGameUiCard(
                320, 90, new SKColor(20, 26, 32), SKColors.Transparent,
                [("确认重连", 80, 56, 30, SKColors.White)]);

            var tasks = Enumerable.Range(0, 4)
                .Select(_ => ocr.ReadAsync(frame, roi: null, upscale: 1.5))
                .ToArray();
            var results = await Task.WhenAll(tasks);

            Assert.All(results, r => Assert.Contains("确认重连", ScreenProbe.Normalize(r.FullText), StringComparison.Ordinal));
        }
        finally
        {
            ocr.Dispose();
            ocr.Dispose(); // 第二次 Dispose 必须幂等不抛异常
        }
    }

    [Fact]
    public void Market_grid_neural_bands_cover_full_grid_with_vertical_overlap()
    {
        var grid = new NRect { X = 0.642, Y = 0.163, W = 0.308, H = 0.744 };
        var bands = ScreenProbe.BuildMarketGridNeuralBands(grid);

        Assert.Equal(4, bands.Count);
        Assert.Equal(grid.Y, bands[0].Y, 6);
        Assert.Equal(grid.Y + grid.H, bands[^1].Y + bands[^1].H, 6);

        for (int i = 0; i < bands.Count; i++)
        {
            Assert.Equal(grid.X, bands[i].X, 6);
            Assert.Equal(grid.W, bands[i].W, 6);
            Assert.True(bands[i].Y >= grid.Y - 1e-6);
            Assert.True(bands[i].Y + bands[i].H <= grid.Y + grid.H + 1e-6);
            if (i > 0)
            {
                double overlap = (bands[i - 1].Y + bands[i - 1].H) - bands[i].Y;
                Assert.True(overlap >= 0.03, $"相邻分带重叠不足:{overlap}");
            }
        }
    }

    [Fact]
    public void Two_line_tile_cluster_merger_combines_stacked_ammo_caliber_and_variant_only()
    {
        int cellW = 86, cellH = 86;
        var raw = new (string Text, double Left, double Top, double Right, double Bottom)[]
        {
            // 同格两行弹药标签：4.6x30 + AP SX
            ("4.6x30", 100, 100, 152, 116),
            ("AP SX", 102, 120, 146, 136),
            // 同格右下角纯堆叠数量 80（严禁拼入名称）
            ("80", 160, 162, 180, 178),
            // 右侧相邻格子：4.6x30 + FMJ
            ("4.6x30", 190, 100, 242, 116),
            ("FMJ", 192, 120, 224, 136),
            // 下一行独立格子（严禁跨行拼入上格）
            ("7.62x51", 100, 188, 158, 204),
        };

        var merged = ScreenProbe.MergeAdjacentTwoLineTileClusters(raw, cellW, cellH);

        Assert.Contains(merged, m => m.Text == "4.6x30 AP SX");
        Assert.Contains(merged, m => m.Text == "4.6x30 FMJ");
        Assert.DoesNotContain(merged, m => m.Text.Contains(' ') && m.Text.Contains("80", StringComparison.Ordinal));
        Assert.DoesNotContain(merged, m => m.Text.Contains("4.6x30 7.62x51", StringComparison.Ordinal));

        // 合成后的「4.6x30 AP SX」在阶段一打分应显著高于同口径异弹种「4.6x30 FMJ」
        int exactVariantScore = ScreenProbe.ScoreMarketGridCandidate("4.6x30 AP SX", "4.6×30mm AP SX", "4.6x30mm AP SX");
        int wrongVariantScore = ScreenProbe.ScoreMarketGridCandidate("4.6x30 FMJ", "4.6×30mm AP SX", "4.6x30mm AP SX");
        Assert.True(exactVariantScore > wrongVariantScore, $"exact={exactVariantScore}, wrong={wrongVariantScore}");
    }

    [Theory]
    [InlineData("4.6x30mm AP SX * 150=", "4.6×30mm AP SX", true, 150)]
    [InlineData("4.6x30mm AP SX * 150≡", "4.6×30mm AP SX", true, 150)]
    [InlineData("4.6x30mm AP SX * 150三", "4.6×30mm AP SX", true, 150)]
    [InlineData("4.6x30mm AP SX * 150A", "4.6×30mm AP SX", false, 1)]
    public void Detail_title_trailing_list_icon_artifact_is_stripped_without_relaxing_model_suffixes(
        string observed, string expected, bool shouldMatch, int expectedBatchQty)
    {
        Assert.Equal(shouldMatch, TextMatch.MatchesRecipeName(observed, expected));
        Assert.Equal(expectedBatchQty, ScreenProbe.ParseRecipeBatchQuantity(observed));
    }

    [Theory]
    [InlineData(200, 48, false, 2.0, false, 2.0)]
    [InlineData(1280, 432, false, 2.0, false, 1.125)]
    [InlineData(2560, 1440, true, 1.0, false, 0.625)]
    [InlineData(315, 120, false, 1.5, true, 3.0)]
    [InlineData(788, 320, false, 1.5, true, 1.4213)]
    public void ComputeEffectiveScale_bounds_input_tensors_cleanly(
        int w, int h, bool fullFrame, double requested, bool denseGrid, double expected)
    {
        double actual = RapidOcrEngineBackend.ComputeEffectiveScale(w, h, fullFrame, requested, denseGrid);
        Assert.InRange(actual, expected - 0.01, expected + 0.01);
    }
}
