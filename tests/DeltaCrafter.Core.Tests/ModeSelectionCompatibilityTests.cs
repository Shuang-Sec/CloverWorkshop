using System.Runtime.InteropServices;
using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using DeltaCrafter.Core.L2;
using Serilog;
using SkiaSharp;
using Xunit;

namespace DeltaCrafter.Core.Tests;

public sealed class ModeSelectionCompatibilityTests
{
    [Theory]
    [InlineData("烽 火 地 带\n全 面 战 场\n黑潮爆破\n黑鹰坠落", true)]
    [InlineData("烽火地带 全面战场", true)]
    [InlineData("烽火地带 撤离 生命值100", false)]
    [InlineData("开始游戏 仓库 特勤处", false)]
    [InlineData("全面战场", false)]
    [InlineData("烽火地带\n全面战场上\n黑潮爆破上\n黑鹰坠落\n进入特勤处\n客服\n设置\n退出游戏", false)]
    [InlineData("烽火地带 全面战场 进入特勤处", false)]
    [InlineData("烽火地带 全面战场 客服 设置 退出游戏", false)]
    public void Current_mode_picker_requires_both_distinct_cards(string text, bool expected)
        => Assert.Equal(expected, ScreenProbe.IsModeSelectionMenuText(text));

    [Theory]
    [InlineData("烽火地带\n全面战场上\n黑潮爆破上\n黑鹰坠落", "进入特勤处\n客服\n设置\n退出游戏", true)]
    [InlineData("全面战场 黑潮爆破 黑鹰坠落", "进入特勤处\n客服\n设置\n退出游戏", true)]
    [InlineData("黑潮爆破 黑鹰坠落", "进入特勤处 客服 设置 退出游戏", true)]
    [InlineData("烽火地带 全面战场", "进入特勤处 设置", true)]
    [InlineData("烽火地带 全面战场", "特勤处 退出游戏", true)]
    [InlineData("烽火地带 全面战场", "客服\n设置\n退出游戏", true)]
    [InlineData("烽火地带", "进入特勤处 客服 设置 退出游戏", false)]
    [InlineData("继续游戏 设置 退出对局", "进入特勤处 客服 设置 退出游戏", false)]
    [InlineData("角色 健康 剩余撤离时间 13:32", "客服 设置 退出游戏", false)]
    [InlineData("烽火地带 全面战场", "Tab 进入特勤处", false)]
    [InlineData("烽火地带 全面战场", "战役模式 黑鹰坠落", false)]
    [InlineData("烽火地带 全面战场", "设置 退出游戏", false)]
    [InlineData("", "", false)]
    public void Lobby_system_menu_requires_mode_cards_and_drawer_footer_without_matching_in_match_or_startup(
        string cards, string footer, bool expected)
        => Assert.Equal(expected, ScreenProbe.IsLobbySystemMenuText(cards, footer));

    [Fact]
    public async Task Frame_probe_classifies_lobby_esc_drawer_as_system_menu_and_never_mode_select()
    {
        var frame = RenderSyntheticFrame(1920, 1080,
        [
            ("烽火地带", 0.08f, 0.27f, 28f),
            ("全面战场", 0.08f, 0.41f, 28f),
            ("黑潮爆破", 0.08f, 0.55f, 28f),
            ("黑鹰坠落", 0.08f, 0.69f, 28f),
            ("进入特勤处", 0.10f, 0.78f, 24f),
            ("客服", 0.12f, 0.83f, 24f),
            ("设置", 0.12f, 0.88f, 24f),
            ("退出游戏", 0.11f, 0.94f, 24f),
        ]);

        using var ocr = OcrBrick.CreateSimplifiedChinese();
        using var logger = new LoggerConfiguration().CreateLogger();
        var anchors = LoadDefaultAnchors();
        var probe = new ScreenProbe(null!, null!, ocr, null!, () => anchors, "", logger);

        Assert.True(await probe.MatchScreenFromFrameAsync(frame, LaunchFlow.LobbySystemMenuScreen));
        Assert.False(await probe.MatchScreenFromFrameAsync(frame, AnchorKeys.ModeSelect));
        Assert.False((await probe.ReadModeSelectionFromFrameAsync(frame, CancellationToken.None)).Detected);
    }

    [Fact]
    public async Task Frame_probe_keeps_recognizing_startup_bottom_mode_select_cards()
    {
        var frame = RenderSyntheticFrame(1920, 1080,
        [
            ("烽火地带", 0.12f, 0.84f, 34f),
            ("全面战场", 0.40f, 0.84f, 34f),
        ]);

        using var ocr = OcrBrick.CreateSimplifiedChinese();
        using var logger = new LoggerConfiguration().CreateLogger();
        var anchors = LoadDefaultAnchors();
        var probe = new ScreenProbe(null!, null!, ocr, null!, () => anchors, "", logger);

        Assert.False(await probe.MatchScreenFromFrameAsync(frame, LaunchFlow.LobbySystemMenuScreen));
        Assert.True(await probe.MatchScreenFromFrameAsync(frame, AnchorKeys.ModeSelect));
        var readout = await probe.ReadModeSelectionFromFrameAsync(frame, CancellationToken.None);
        Assert.True(readout.Detected);
        Assert.NotNull(readout.Entry);
        Assert.InRange(readout.Entry!.CenterX, 1920 * 0.04, 1920 * 0.32);
        Assert.InRange(readout.Entry.CenterY, 1080 * 0.70, 1080 * 0.95);
    }

    [Fact]
    public async Task Frame_probe_rejects_in_match_pause_menu_from_both_lobby_drawer_and_mode_select()
    {
        var frame = RenderSyntheticFrame(1920, 1080,
        [
            ("继续游戏", 0.10f, 0.35f, 28f),
            ("设置", 0.10f, 0.82f, 24f),
            ("客服", 0.10f, 0.87f, 24f),
            ("放弃行动", 0.10f, 0.93f, 24f),
        ]);

        using var ocr = OcrBrick.CreateSimplifiedChinese();
        using var logger = new LoggerConfiguration().CreateLogger();
        var anchors = LoadDefaultAnchors();
        var probe = new ScreenProbe(null!, null!, ocr, null!, () => anchors, "", logger);

        Assert.False(await probe.MatchScreenFromFrameAsync(frame, LaunchFlow.LobbySystemMenuScreen));
        Assert.False(await probe.MatchScreenFromFrameAsync(frame, AnchorKeys.ModeSelect));
    }

    private static AnchorTable LoadDefaultAnchors() =>
        new JsonStoreBrick().Load<AnchorTable>(Path.Combine(AppContext.BaseDirectory, "Data", "anchors.json"));

    private static CapturedFrame RenderSyntheticFrame(
        int width, int height, (string Text, float NormX, float NormY, float FontSize)[] labels)
    {
        using var bmp = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(new SKColor(28, 34, 40));
            using var typeface = SKTypeface.FromFamilyName("Microsoft YaHei")
                ?? SKTypeface.FromFamilyName("SimHei")
                ?? SKTypeface.Default;
            foreach (var item in labels)
            {
                using var font = new SKFont(typeface, item.FontSize);
                using var paint = new SKPaint { Color = new SKColor(235, 240, 242), IsAntialias = true };
                canvas.DrawText(item.Text, item.NormX * width, item.NormY * height, SKTextAlign.Left, font, paint);
            }
        }
        byte[] bgra = new byte[bmp.ByteCount];
        Marshal.Copy(bmp.GetPixels(), bgra, 0, bgra.Length);
        return new CapturedFrame(width, height, bgra);
    }
}
