using System.Reflection;
using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L2;
using Xunit;

namespace DeltaCrafter.Core.Tests;

/// <summary>测试生产页领取事务的实际委托顺序，确保同位置的中止/生产/补齐按钮不被误点。</summary>
public class DeepCollectGuardTests
{
    [Theory]
    [InlineData("中止")]
    [InlineData("生产")]
    [InlineData("一键补齐")]
    [InlineData("领取 中止")]
    [InlineData("不可领取")]
    [InlineData("")]
    public async Task Non_collect_action_never_clicks_and_requests_diagnostics(string label)
    {
        var events = new List<string>();
        await Assert.ThrowsAsync<StepFailedException>(() => Invoke(
            () => { events.Add("screen"); return Task.FromResult(true); },
            () => { events.Add("label"); return Task.FromResult(label); },
            () => events.Add("click"),
            _ => { events.Add("dump"); return Task.FromResult(new StepFailedException("领取前检查", "诊断")); }));
        Assert.Equal(new[] { "screen", "label", "dump" }, events);
    }

    [Fact]
    public async Task Changed_screen_fails_before_reading_the_action_or_clicking()
    {
        int reads = 0, clicks = 0;
        await Assert.ThrowsAsync<StepFailedException>(() => Invoke(() => Task.FromResult(false),
            () => { reads++; return Task.FromResult("领取"); }, () => clicks++,
            _ => Task.FromResult(new StepFailedException("领取前检查", "页面变化"))));
        Assert.Equal(0, reads); Assert.Equal(0, clicks);
    }

    [Fact]
    public async Task Confirmed_collect_action_clicks_exactly_once()
    {
        var events = new List<string>();
        await Invoke(() => { events.Add("screen"); return Task.FromResult(true); },
            () => { events.Add("label"); return Task.FromResult("领 取"); },
            () => events.Add("click"), _ => throw new InvalidOperationException("不得保存失败截图"));
        Assert.Equal(new[] { "screen", "label", "click" }, events);
    }

    [Fact]
    public async Task Cancellation_during_label_read_prevents_the_click()
    {
        using var cancellation = new CancellationTokenSource();
        int clicks = 0;
        await Assert.ThrowsAsync<OperationCanceledException>(() => Invoke(() => Task.FromResult(true),
            () => { cancellation.Cancel(); return Task.FromResult("领取"); }, () => clicks++,
            _ => throw new InvalidOperationException(), cancellation.Token));
        Assert.Equal(0, clicks);
    }

    [Fact]
    public async Task Read_error_and_click_error_propagate_without_a_second_click()
    {
        int clicks = 0;
        await Assert.ThrowsAsync<IOException>(() => Invoke(() => Task.FromResult(true),
            () => throw new IOException("OCR失败"), () => clicks++, _ => throw new InvalidOperationException()));
        Assert.Equal(0, clicks);
        await Assert.ThrowsAsync<IOException>(() => Invoke(() => Task.FromResult(true),
            () => Task.FromResult("领取"), () => { clicks++; throw new IOException("点击失败"); },
            _ => throw new InvalidOperationException()));
        Assert.Equal(1, clicks);
    }

    private static async Task Invoke(Func<Task<bool>> screen, Func<Task<string>> label, Action click,
        Func<string, Task<StepFailedException>> failure, CancellationToken ct = default)
    {
        var method = typeof(CollectFlow).GetMethod("ClickCollectOnceAsync", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        await (Task)method.Invoke(null, [screen, label, new StateKeywords(), click, failure, ct])!;
    }

    [Theory]
    [InlineData("连接失败（错误码：29)请求失败！请重试~", true)]
    [InlineData("请求失败，请重试", true)]
    [InlineData("仓库空间不足", false)]
    [InlineData("仓库请求失败请重试", false)]
    [InlineData("", false)]
    public void IsTransientRequestRetryToast_matches_only_transient_server_error_toasts(string toast, bool expected)
    {
        Assert.Equal(expected, CollectFlow.IsTransientRequestRetryToast(toast));
    }

    [Fact]
    public async Task WaitForCollectEntryWithTransientRetryAsync_retries_once_on_error29_and_never_exceeds_one_retry()
    {
        int clicks = 0, retries = 0, polls = 0;
        long now = 0;
        string? result = await CollectFlow.WaitForCollectEntryWithTransientRetryAsync(
            clickSlot: () => clicks++,
            readTopToastAsync: _ => Task.FromResult(++polls == 1 ? "连接失败（错误码：29)请求失败！请重试~" : ""),
            isWarehouseFullText: t => ScreenProbe.IsWarehouseFullText(t),
            whichTargetScreenAsync: _ => Task.FromResult<string?>(clicks >= 2 ? AnchorKeys.CollectResult : null),
            isSpecOpsHomeAsync: _ => Task.FromResult(true),
            delayAsync: (ms, _) => { now += ms; return Task.CompletedTask; },
            tickMs: () => now,
            timeoutMs: 12_000,
            operation: "领取工作台产物",
            onTransientRetry: _ => retries++,
            CancellationToken.None);

        Assert.Equal(AnchorKeys.CollectResult, result);
        Assert.Equal(2, clicks);
        Assert.Equal(1, retries);

        // 若已离开特勤处总览页（不再 onSpecOpsHome），即便读到错误提示也绝不补点。
        int offPageClicks = 0;
        long now2 = 0;
        string? offResult = await CollectFlow.WaitForCollectEntryWithTransientRetryAsync(
            clickSlot: () => offPageClicks++,
            readTopToastAsync: _ => Task.FromResult("连接失败（错误码：29)请求失败！请重试~"),
            isWarehouseFullText: t => ScreenProbe.IsWarehouseFullText(t),
            whichTargetScreenAsync: _ => Task.FromResult<string?>(null),
            isSpecOpsHomeAsync: _ => Task.FromResult(false),
            delayAsync: (ms, _) => { now2 += ms; return Task.CompletedTask; },
            tickMs: () => now2,
            timeoutMs: 2_000,
            operation: "领取工作台产物",
            onTransientRetry: null,
            CancellationToken.None);

        Assert.Null(offResult);
        Assert.Equal(1, offPageClicks);

        // 仓库空间不足必须立刻抛出 WarehouseFullException，绝不补点。
        int fullClicks = 0;
        await Assert.ThrowsAsync<WarehouseFullException>(() => CollectFlow.WaitForCollectEntryWithTransientRetryAsync(
            clickSlot: () => fullClicks++,
            readTopToastAsync: _ => Task.FromResult("仓库空间不足"),
            isWarehouseFullText: t => ScreenProbe.IsWarehouseFullText(t),
            whichTargetScreenAsync: _ => Task.FromResult<string?>(null),
            isSpecOpsHomeAsync: _ => Task.FromResult(true),
            delayAsync: (_, _) => Task.CompletedTask,
            tickMs: () => 0,
            timeoutMs: 2_000,
            operation: "领取工作台产物",
            onTransientRetry: null,
            CancellationToken.None));
        Assert.Equal(1, fullClicks);
    }
}
