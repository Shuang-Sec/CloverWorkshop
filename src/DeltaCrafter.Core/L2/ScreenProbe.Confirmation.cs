using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using System.Text.RegularExpressions;

namespace DeltaCrafter.Core.L2;

internal enum ConfirmationKind { Unknown, NetworkReconnect, Purchase, Abort }

/// <summary>单帧「价格变动提醒」弹窗离线/现场识别分类。</summary>
internal enum PurchaseDialogKind
{
    None,
    /// <summary>可点击确认的价格变动提醒弹窗（不含已售罄，且唯一命中确认/金额按钮）。</summary>
    Confirmable,
    /// <summary>价格变动提醒弹窗中包含「(已售罄)」条目，无法继续确认购买。</summary>
    SoldOut,
    /// <summary>画面仍停留在价格变动提醒弹窗，但未出现唯一可点确认按钮（或确认后无变化）。</summary>
    StuckWithoutAction,
}

/// <summary>一次「价格变动提醒」弹窗探测结果，供生产流程与离线原图回放共用。</summary>
internal sealed record PurchaseDialogReadout(
    PurchaseDialogKind Kind,
    string Text,
    OcrLine? Button,
    NRect ButtonRoi,
    double Scale);

/// <summary>一次补齐等待轮询中对「价格变动提醒」弹窗的处置状态。</summary>
internal enum PurchaseDialogStatus
{
    None,
    /// <summary>首次命中可确认的价格变动提醒弹窗，且已发送唯一一次确认点击。</summary>
    ConfirmedClicked,
    /// <summary>命中含「(已售罄)」的价格变动提醒弹窗，未点击确认，应直接 ESC 退回生产页。</summary>
    SoldOut,
    /// <summary>已发送一次确认点击后，价格变动提醒弹窗仍停留在画面上。</summary>
    StillOpenAfterConfirm,
    /// <summary>价格变动提醒弹窗可见，但当前帧未定位到唯一可点确认按钮。</summary>
    StillOpenWithoutButton,
}

/// <summary>一次现场识别的证据；按钮坐标属于该原始帧，不能跨窗口复用。</summary>
internal sealed record ConfirmationReadout(ConfirmationKind Kind, string Text, OcrLine? Button,
    CapturedFrame Frame, nint Hwnd, long CapturedAt, PixelRect Bounds, NRect Roi, double Scale);

public sealed partial class ScreenProbe
{
    internal static OcrLine? SelectConfirmationButton(ConfirmationKind kind, IReadOnlyList<OcrLine> lines)
    {
        var matches = lines.Where(line =>
        {
            string label = Normalize(line.Text);
            return kind switch
            {
                ConfirmationKind.NetworkReconnect => label == "确认重连",
                ConfirmationKind.Purchase => label is "确认" or "确定" or "确认购买"
                    || IsPurchaseAmountLabel(label),
                ConfirmationKind.Abort => label is "确认" or "确定" or "确认中止",
                _ => false
            };
        }).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    /// <summary>
    /// 购买确认按钮只显示绿色总金额，不带「确认」字样。2026-11-09 真实帧把它读成
    /// 「125，2彐ø」（千分位→全角逗号、3→彐、0→ø），2026-10-27 读成「52，872」。
    /// 这里只折叠已在金额按钮上实测到的形近字，并要求整段仍是金额（整数或千分位），
    /// 不从价格行里截取片段；点击点还必须落在按钮 ROI 内。
    /// </summary>
    internal static bool IsPurchaseAmountLabel(string label)
    {
        var folded = new System.Text.StringBuilder(label.Length);
        foreach (char character in label)
        {
            folded.Append(character switch
            {
                '，' or '．' or '。' or '》' or '〉' or ',' => ',',
                '彐' or 'ヨ' => '3',
                'ø' or 'Ø' or 'O' or 'o' or '口' or '囗' or '〇' or '○' => '0',
                'l' or 'I' or '|' => '1',
                'S' or 's' => '5',
                'Z' or 'z' => '2',
                _ => character,
            });
        }
        string value = folded.ToString().Trim(',');
        if (value.Length == 0) return false;
        return Regex.IsMatch(value, @"^[0-9]{1,3}(?:,[0-9]{3})+$")
            || Regex.IsMatch(value, @"^[0-9]+$");
    }

    /// <summary>
    /// 补齐等待专用「价格变动提醒」弹窗探测与单次确认：
    /// 1) 优先拦截网络断线弹窗；
    /// 2) 优先识别含「(已售罄)」的价格变动提醒弹窗并直接返回 SoldOut（绝不盲点确认）；
    /// 3) 首次见到可确认价格变动提醒弹窗时点击一次确认/总金额按钮；
    /// 4) 已点击过确认仍停留在价格变动提醒弹窗时返回 StillOpenAfterConfirm，交由上层按 ESC 优雅退回。
    /// </summary>
    internal async Task<PurchaseDialogStatus> InspectOrConfirmPurchaseDialogAsync(
        nint hwnd, CancellationToken ct, bool allowClick = true)
    {
        ct.ThrowIfCancellationRequested();
        var bounds = _window.ClientRectOnScreen(hwnd);
        var frame = Capture(hwnd);
        long capturedAt = _lastCapturedAt;
        if ((await ReadNetworkReconnectFromFrameAsync(frame, ct)).Detected)
        {
            await TryHandleNetworkReconnectAsync(hwnd, ct);
            throw new StepFailedException("业务中断", "检测到网络断线，已停止当前业务，等待重新观察；不重放购买或中止。");
        }

        var readout = await ReadPurchaseDialogStateFromFrameAsync(frame, ct);
        switch (readout.Kind)
        {
            case PurchaseDialogKind.SoldOut:
                return PurchaseDialogStatus.SoldOut;
            case PurchaseDialogKind.Confirmable:
                if (!allowClick)
                    return PurchaseDialogStatus.StillOpenAfterConfirm;
                var evidence = new ConfirmationReadout(ConfirmationKind.Purchase, readout.Text, readout.Button,
                    frame, hwnd, capturedAt, bounds, readout.ButtonRoi, readout.Scale);
                ClickConfirmation(evidence, ct);
                _log.Information("已发送{Kind}确认，原图坐标({X},{Y})，等待业务结果。",
                    ConfirmationKind.Purchase, readout.Button!.CenterX, readout.Button.CenterY);
                return PurchaseDialogStatus.ConfirmedClicked;
            case PurchaseDialogKind.StuckWithoutAction:
                return allowClick
                    ? PurchaseDialogStatus.StillOpenWithoutButton
                    : PurchaseDialogStatus.StillOpenAfterConfirm;
            default:
                await StopOnUnknownConfirmationAsync(frame, hwnd, ConfirmationKind.Purchase.ToString(), ct);
                return PurchaseDialogStatus.None;
        }
    }

    /// <summary>判断当前画面是否仍停留在「价格变动提醒」弹窗（供异常隔离返页恢复探测使用）。</summary>
    internal async Task<bool> IsPriceChangeDialogVisibleAsync(nint hwnd, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var frame = Capture(hwnd);
        if ((await ReadNetworkReconnectFromFrameAsync(frame, ct)).Detected)
            return false;
        return (await ReadPurchaseDialogStateFromFrameAsync(frame, ct)).Kind != PurchaseDialogKind.None;
    }

    /// <summary>
    /// 单帧按模态层级从最深到最浅分类当前所处的制造/补齐界面：
    /// price-change-dialog → replenish-popup → production → specops-home。
    /// 彻底避免半透明遮罩下露出的顶栏「全部类型」把上层弹窗误判为 production，也消除多帧竞态。
    /// </summary>
    internal async Task<string?> DetectCraftOverlayScreenFromFrameAsync(CapturedFrame frame, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if ((await ReadNetworkReconnectFromFrameAsync(frame, ct)).Detected)
            return null;
        if ((await ReadPurchaseDialogStateFromFrameAsync(frame, ct)).Kind != PurchaseDialogKind.None)
            return CraftStartFlow.PriceChangeDialogScreen;
        if (await MatchScreenFromFrameAsync(frame, AnchorKeys.ReplenishPopup, ct))
            return AnchorKeys.ReplenishPopup;
        if (await MatchScreenFromFrameAsync(frame, AnchorKeys.Production, ct))
            return AnchorKeys.Production;
        if (await MatchScreenFromFrameAsync(frame, AnchorKeys.SpecOpsHome, ct))
            return AnchorKeys.SpecOpsHome;
        return null;
    }

    internal Task<string?> DetectCraftOverlayScreenAsync(nint hwnd, CancellationToken ct) =>
        DetectCraftOverlayScreenFromFrameAsync(Capture(hwnd), ct);

    private async Task<(bool SoldOut, string Text)> ReadSoldOutFromStatusColumnAsync(
        CapturedFrame frame, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string raw = (await _ocr.ReadAsync(frame, PurchaseConfirmationStatusColumnRoi, 2.0)).FullText;
        if (HasSoldOutMarker(raw))
            return (true, raw);
        var redEnhanced = CropAndEnhanceRedText(frame, PurchaseConfirmationStatusColumnRoi);
        string red2x = (await _ocr.ReadAsync(redEnhanced, roi: null, 2.0)).FullText;
        if (HasSoldOutMarker(red2x))
            return (true, red2x);
        if (!_ocr.IsNeuralEngineActive)
        {
            string red3x = (await _ocr.ReadAsync(redEnhanced, roi: null, 3.0)).FullText;
            if (HasSoldOutMarker(red3x))
                return (true, red3x);
        }
        return (false, red2x.Length > 0 ? red2x : raw);
    }

    /// <summary>从同一原始帧识别「价格变动提醒」弹窗状态（正常可确认 / 含已售罄 / 滞留无按钮 / 非此弹窗）。</summary>
    internal async Task<PurchaseDialogReadout> ReadPurchaseDialogStateFromFrameAsync(
        CapturedFrame frame, CancellationToken ct)
    {
        double[] scales = _ocr.IsNeuralEngineActive ? [1.0, 1.5] : [1.5, 1.0, 2.0];
        bool sawPriceChangeDialog = false;
        bool checkedRightColumn = false;
        string lastDialogText = "";
        foreach (double scale in scales)
        {
            ct.ThrowIfCancellationRequested();
            string text = (await _ocr.ReadAsync(frame, PurchaseConfirmationDialogRoi, scale)).FullText;
            if (IsPriceChangeSoldOutText(text))
            {
                return new PurchaseDialogReadout(
                    PurchaseDialogKind.SoldOut, text, null, PurchaseConfirmationButtonRoi, scale);
            }
            if (IsPurchaseConfirmationText(text))
            {
                sawPriceChangeDialog = true;
                lastDialogText = text;
                if (!checkedRightColumn)
                {
                    checkedRightColumn = true;
                    var (colSoldOut, colText) = await ReadSoldOutFromStatusColumnAsync(frame, ct);
                    if (colSoldOut)
                    {
                        return new PurchaseDialogReadout(
                            PurchaseDialogKind.SoldOut, text + "\n" + colText, null, PurchaseConfirmationButtonRoi, 2.0);
                    }
                }
                var read = await _ocr.ReadAsync(frame, PurchaseConfirmationButtonRoi, scale);
                var button = SelectConfirmationButton(ConfirmationKind.Purchase, read.Lines);
                if (button is not null)
                {
                    return new PurchaseDialogReadout(
                        PurchaseDialogKind.Confirmable, text, button, PurchaseConfirmationButtonRoi, scale);
                }
            }
            else if (IsPriceChangeDialogText(text))
            {
                sawPriceChangeDialog = true;
                lastDialogText = text;
            }
        }
        if (sawPriceChangeDialog && !checkedRightColumn)
        {
            var (colSoldOut, colText) = await ReadSoldOutFromStatusColumnAsync(frame, ct);
            if (colSoldOut)
            {
                return new PurchaseDialogReadout(
                    PurchaseDialogKind.SoldOut, lastDialogText + "\n" + colText, null, PurchaseConfirmationButtonRoi, 2.0);
            }
        }
        return sawPriceChangeDialog
            ? new PurchaseDialogReadout(PurchaseDialogKind.StuckWithoutAction, lastDialogText, null, PurchaseConfirmationButtonRoi, 0)
            : new PurchaseDialogReadout(PurchaseDialogKind.None, "", null, PurchaseConfirmationButtonRoi, 0);
    }

    /// <summary>仅由购买等待或明确中止流程调用；网络弹窗交回统一恢复路径。</summary>
    internal async Task<bool> TryConfirmBusinessDialogAsync(nint hwnd, ConfirmationKind expected, CancellationToken ct, bool allowClick = true)
    {
        ct.ThrowIfCancellationRequested();
        var bounds = _window.ClientRectOnScreen(hwnd);
        var frame = Capture(hwnd);
        long capturedAt = _lastCapturedAt;
        if ((await ReadNetworkReconnectFromFrameAsync(frame, ct)).Detected)
        {
            await TryHandleNetworkReconnectAsync(hwnd, ct);
            throw new StepFailedException("业务中断", "检测到网络断线，已停止当前业务，等待重新观察；不重放购买或中止。");
        }
        var result = await ReadBusinessConfirmationFromFrameAsync(frame, expected, ct);
        if (result.Button is null)
        {
            await StopOnUnknownConfirmationAsync(frame, hwnd, expected.ToString(), ct);
            return false;
        }
        if (!allowClick) return true; // 已点击仍显示时继续等待，不能穿透到背景生产页。
        var evidence = new ConfirmationReadout(expected, result.Text, result.Button, frame, hwnd, capturedAt,
            bounds, result.Roi, result.Scale);
        ClickConfirmation(evidence, ct);
        _log.Information("已发送{Kind}确认，原图坐标({X},{Y})，等待业务结果。", expected, result.Button.CenterX, result.Button.CenterY);
        return true;
    }

    /// <summary>无法分类的模态确认保留同帧证据；普通页面孤立的“确认”文字不算弹窗。</summary>
    internal async Task StopOnUnknownConfirmationAsync(CapturedFrame frame, nint hwnd, string context, CancellationToken ct)
    {
        var roi = new NRect { X=.25, Y=.25, W=.50, H=.50 };
        var read = await _ocr.ReadAsync(frame, roi, 1.5);
        ct.ThrowIfCancellationRequested();
        var labels = read.Lines.Select(l => Normalize(l.Text)).ToArray();
        bool modal = labels.Any(s => s is "确认" or "确定") && labels.Any(s => s is "取消" or "返回");
        if (!modal) return;
        var (png,dump) = await DumpFrameAsync(frame, "unknown-confirmation-" + Guid.NewGuid().ToString("N"));
        var (left,top,width,height) = PixelMapper.ToPixelRect(roi,frame.Width,frame.Height);
        var pixels = new byte[width*height*4];
        for(int row=0;row<height;row++)
            Buffer.BlockCopy(frame.Bgra,((top+row)*frame.Width+left)*4,pixels,row*width*4,width*4);
        await _capture.SavePngAsync(new CapturedFrame(width,height,pixels),Path.ChangeExtension(png,".crop.png"));
        await File.WriteAllTextAsync(Path.ChangeExtension(png,".json"),
            System.Text.Json.JsonSerializer.Serialize(new { hwnd=hwnd.ToInt64(),context,at=DateTimeOffset.Now,
                roi,scale=1.5,threshold=(int?)null,text=read.FullText,lines=read.Lines }),ct);
        throw new StepFailedException("未知确认弹窗", "当前业务无法分类此确认框，已保存现场且未点击。" + png,png,dump);
    }

    internal async Task<(string Text, OcrLine? Button, NRect Roi, double Scale)> ReadBusinessConfirmationFromFrameAsync(
        CapturedFrame frame, ConfirmationKind expected, CancellationToken ct)
    {
        var roi = expected == ConfirmationKind.Purchase ? PurchaseConfirmationDialogRoi
            : new NRect { X = .25, Y = .25, W = .50, H = .45 };
        var buttonRoi = expected == ConfirmationKind.Purchase
            ? PurchaseConfirmationButtonRoi
            : new NRect { X = .30, Y = .50, W = .40, H = .22 };
        // 1.0x 放在 2.0x 之前：实测 2x 会把千分位金额粘成「1253」，而 1x 能读到完整「125,230」。
        bool checkedPurchaseRightColumn = false;
        foreach (double scale in new[] { 1.5, 1.0, 2.0 })
        {
            ct.ThrowIfCancellationRequested();
            string text = (await _ocr.ReadAsync(frame, roi, scale)).FullText;
            string normalized = Normalize(text);
            if (expected == ConfirmationKind.Purchase && IsPriceChangeSoldOutText(text))
                return ("", null, buttonRoi, 0);
            bool recognized = expected switch
            {
                ConfirmationKind.Purchase => IsPurchaseConfirmationText(text),
                ConfirmationKind.Abort => normalized.Contains("中止")
                    && (normalized.Contains("是否") || normalized.Contains("确定要") || normalized.Contains("确认中止")),
                _ => false
            };
            if (!recognized) continue;
            if (expected == ConfirmationKind.Purchase && !checkedPurchaseRightColumn)
            {
                checkedPurchaseRightColumn = true;
                var (colSoldOut, _) = await ReadSoldOutFromStatusColumnAsync(frame, ct);
                if (colSoldOut)
                    return ("", null, buttonRoi, 0);
            }
            var read = await _ocr.ReadAsync(frame, buttonRoi, scale);
            var button = SelectConfirmationButton(expected, read.Lines);
            if (button is null) continue;
            return (text, button, buttonRoi, scale);
        }
        return ("", null, buttonRoi, 0);
    }

    private void ClickConfirmation(ConfirmationReadout evidence, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var current = FocusedClientRect(evidence.Hwnd);
        if (evidence.Kind == ConfirmationKind.Unknown || evidence.Button is not { } button
            || Environment.TickCount64 - evidence.CapturedAt > 5000
            || current.Left != evidence.Bounds.Left || current.Top != evidence.Bounds.Top
            || current.Width != evidence.Frame.Width || current.Height != evidence.Frame.Height)
            throw new StepFailedException("确认点击", "窗口位置、尺寸或识别证据发生变化，未点击。");
        var (x,y,w,h) = PixelMapper.ToPixelRect(evidence.Roi, evidence.Frame.Width, evidence.Frame.Height);
        if (!double.IsFinite(button.CenterX) || !double.IsFinite(button.CenterY)
            || button.CenterX < x || button.CenterX >= x+w || button.CenterY < y || button.CenterY >= y+h)
            throw new StepFailedException("确认点击", "识别按钮不在确认区域内，未点击。");
        ct.ThrowIfCancellationRequested();
        ClickFramePointCore(evidence.Hwnd, button.CenterX, button.CenterY,
            evidence.Kind == ConfirmationKind.NetworkReconnect);
    }
}
