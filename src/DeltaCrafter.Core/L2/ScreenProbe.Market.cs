using System.Text;
using System.Text.RegularExpressions;
using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;

namespace DeltaCrafter.Core.L2;

/// <summary>交易行「请选择要上架的道具」网格中检出的一个候选物品格。</summary>
internal sealed record MarketGridCandidate(
    string LabelText,
    int MatchScore,
    double ClickFrameX,
    double ClickFrameY,
    double TileHighlightScore,
    bool HasBoundBadge,
    bool IsDimmed = false,
    double RelLabelLum = 1.0);

/// <summary>网格单页提取出的原始词簇（供单遍扫描同时匹配多个待上架物品，避免重复翻箱与重复 OCR）。</summary>
internal sealed record MarketGridCluster(
    string Text,
    double ClickFrameX,
    double ClickFrameY,
    double TileHighlightScore,
    bool HasBoundBadge,
    bool IsDimmed = false,
    double RelLabelLum = 1.0);

/// <summary>「△ 上架物品」弹窗的单帧只读核验快照。</summary>
internal sealed record MarketListingSnapshot(
    bool IsSafe,
    string RejectReason,
    string ModalTitle,
    string ItemTitle,
    string MetaText,
    string PriceText,
    string IncomeText,
    string ActionButtonText,
    int? SellQuantity,
    int? TotalQuantity,
    int? SlotsWillUse,
    int? SlotsAvailable,
    int? ExpectedIncome);

/// <summary>
/// 交易行出售页与「△ 上架物品」弹窗的 OCR 识别、安全校验与候选定位原语。
/// 所有判定与解析均抽离为纯函数，便于离线单元测试与实机截图回放。
/// </summary>
public sealed partial class ScreenProbe
{
    internal bool HasEnglishOcr => _ocr.HasEnglishEngine;
    internal bool IsNeuralOcrActive => _ocr.IsNeuralEngineActive;

    /// <summary>判断目标物品是否包含 2 位及以上连续英文字母或数字（如弹药口径 4.6x30 / .300、配件 LA-3C / PEQ-2 / H09），
    /// 以便仅在原图未命中这类目标时按需触发 en-US 英文 OCR 通道，零影响纯中文物品扫描耗时。</summary>
    internal static bool HasAsciiTargetPrefix(string displayName, string matchName)
    {
        string combined = (displayName ?? "") + " " + (matchName ?? "");
        int asciiRun = 0;
        foreach (char c in combined)
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                asciiRun++;
                if (asciiRun >= 2) return true;
            }
            else if (c is not '.' and not '-' and not '×' and not 'x' and not 'X')
            {
                asciiRun = 0;
            }
        }
        return false;
    }

    private static readonly NRect MarketTopNavRoi = new() { X = 0.06, Y = 0.025, W = 0.51, H = 0.05 };
    private static readonly NRect MarketSubNavRoi = new() { X = 0.05, Y = 0.080, W = 0.26, H = 0.045 };
    private static readonly string[] ForbiddenVendorKeywords = ["军需处", "回收价", "回收", "绑定", "不可上架"];
    private static readonly Regex FractionPattern = new(@"(?<a>\d{1,4})\s*[/／]\s*(?<b>\d{1,4})", RegexOptions.Compiled);
    private static readonly Regex ListingMetaSlotsPattern = new(@"(?:使用售位|售位|槽位)[^0-9]{0,6}(?<a>\d{1,2})\s*[/／]\s*(?<b>\d{1,2})", RegexOptions.Compiled);
    private static readonly Regex ListingMetaQtyPattern = new(@"(?:出售数量|数量)[^0-9]{0,6}(?<a>\d{1,4})\s*[/／]\s*(?<b>\d{1,4})", RegexOptions.Compiled);
    private static readonly Regex AmountNumberPattern = new(@"\d{1,3}(?:[,，]\d{3})+|\d{2,9}", RegexOptions.Compiled);
    private static readonly Regex AlnumTokenPattern = new(@"[A-Z0-9]{2,}(?:-[A-Z0-9]+)*", RegexOptions.Compiled);
    private static readonly Regex RecipeBatchQuantityPattern = new(@"(?:[*×＊]|(?<![\d.])[xX])\s*(?<q>\d{1,4})(?:\s*[=≡三\|目])?\s*$", RegexOptions.Compiled);
    private static readonly Regex PureStackCountPattern = new(@"^(?:\d{1,4}|\d{1,2}/\d{1,2}|[+＋]\d{1,4})$", RegexOptions.Compiled);

    /// <summary>
    /// 从生产详情标题解析单次制造产出数量（如「4.6x30mm AP SX * 150」→ 150、「※LA一3C绿色激光镭指*4」→ 4、
    /// 无数量尾缀的单件装备/维修包 → 1）；严格忽略口径中的 x（如 4.6x30mm）。
    /// </summary>
    internal static int ParseRecipeBatchQuantity(string? detailTitle)
    {
        if (string.IsNullOrWhiteSpace(detailTitle)) return 1;
        var match = RecipeBatchQuantityPattern.Match(detailTitle.Trim());
        if (!match.Success || !int.TryParse(match.Groups["q"].Value, out int qty))
            return 1;
        return qty is >= 1 and <= 999 ? qty : 1;
    }

    /// <summary>仅读取「△ 上架物品」弹窗的出售数量与使用售位行，供数量调节闭环快速复读。</summary>
    internal async Task<(int? SellQty, int? TotalQty, int? WillUse, int? Avail)> ReadListingMetaFromFrameAsync(
        CapturedFrame frame, CancellationToken ct)
    {
        var roi = Screen(AnchorKeys.MarketListing).Roi(AnchorKeys.RoiListingMeta);
        ct.ThrowIfCancellationRequested();
        string metaText = (await _ocr.ReadAsync(frame, roi, 2.0)).FullText;
        var parsed = ParseListingMeta(metaText);
        if (parsed.SellQty is null)
        {
            ct.ThrowIfCancellationRequested();
            string meta3x = (await _ocr.ReadAsync(frame, roi, 3.0)).FullText;
            var parsed3x = ParseListingMeta(meta3x);
            if (parsed3x.SellQty is not null)
                return parsed3x;
        }
        return parsed;
    }

    /// <summary>从顶栏行中选取唯一「交易行」标签（兼容历史日志实测误读「交男行」）。</summary>
    internal static OcrLine? SelectMarketEntry(IReadOnlyList<OcrLine> lines)
    {
        var matches = lines.Where(line => Normalize(line.Text) is "交易行" or "交男行").ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    /// <summary>顶栏多个页签被 OCR 合并为同行时，从逐词边界框提取唯一「交易行」中心。</summary>
    internal static OcrLine? SelectMarketEntryFromWords(IReadOnlyList<IReadOnlyList<OcrWordBox>> lineWords) =>
        SelectUniqueNavTokenFromWords(lineWords, ["交易行", "交男行"], excludedPrefix: null);

    /// <summary>交易行二级导航栏定位「出售」子页签。</summary>
    internal static OcrLine? SelectMarketSellSubTab(IReadOnlyList<OcrLine> lines)
    {
        var matches = lines.Where(line => Normalize(line.Text) == "出售").ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    internal static OcrLine? SelectMarketSellSubTabFromWords(IReadOnlyList<IReadOnlyList<OcrWordBox>> lineWords) =>
        SelectUniqueNavTokenFromWords(lineWords, ["出售"], excludedPrefix: null);

    private static OcrLine? SelectUniqueNavTokenFromWords(
        IReadOnlyList<IReadOnlyList<OcrWordBox>> lineWords,
        IReadOnlyList<string> targets,
        string? excludedPrefix)
    {
        var matches = new List<OcrLine>();
        foreach (var words in lineWords)
        {
            if (words.Count == 0) continue;
            var sb = new StringBuilder();
            var owners = new List<OcrWordBox>();
            foreach (var word in words)
            {
                string norm = Normalize(word.Text);
                foreach (char c in norm)
                {
                    sb.Append(c);
                    owners.Add(word);
                }
            }
            string full = sb.ToString();
            foreach (string target in targets)
            {
                if (full.Length < target.Length) continue;
                int searchFrom = 0;
                while (true)
                {
                    int idx = full.IndexOf(target, searchFrom, StringComparison.Ordinal);
                    if (idx < 0) break;
                    searchFrom = idx + target.Length;
                    if (excludedPrefix is { Length: > 0 } prefix &&
                        idx >= prefix.Length &&
                        full.AsSpan(idx - prefix.Length, prefix.Length).SequenceEqual(prefix))
                        continue;
                    double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                    for (int k = idx; k < idx + target.Length; k++)
                    {
                        var box = owners[k];
                        minX = Math.Min(minX, box.Left);
                        minY = Math.Min(minY, box.Top);
                        maxX = Math.Max(maxX, box.Right);
                        maxY = Math.Max(maxY, box.Bottom);
                    }
                    matches.Add(new OcrLine(target, (minX + maxX) / 2.0, (minY + maxY) / 2.0));
                }
            }
        }
        return matches.Count == 1 ? matches[0] : null;
    }

    /// <summary>同帧词级定位并点击顶栏「交易行」页签；若顶栏已确认为大厅/特勤处导航栏且仅交易行单字糊掉，允许退回标定点。</summary>
    internal async Task<bool> ClickMarketEntryAsync(nint hwnd, CancellationToken ct)
    {
        var frame = Capture(hwnd);
        if ((await ReadNetworkReconnectFromFrameAsync(frame, ct)).Detected) return false;
        bool confirmedTopBar = false;
        foreach (double scale in new[] { 1.5, 2.0, 1.0 })
        {
            ct.ThrowIfCancellationRequested();
            var detailed = await _ocr.ReadDetailedAsync(frame, MarketTopNavRoi, scale);
            if (IsLobbyMenuHeader(detailed.Readout.FullText)) confirmedTopBar = true;
            var entry = SelectMarketEntry(detailed.Readout.Lines)
                ?? SelectMarketEntryFromWords(detailed.LineWords);
            if (entry is null) continue;
            ClickFramePoint(hwnd, entry.CenterX, entry.CenterY);
            _log.Information("已按当前帧顶栏「交易行」标签点击导航，原图坐标({X:0},{Y:0})。",
                entry.CenterX, entry.CenterY);
            return true;
        }
        if (confirmedTopBar)
        {
            ClickPoint(hwnd, AnchorKeys.SpecOpsHome, AnchorKeys.PointMarketEntry);
            _log.Information("已确认顶栏导航存在，按标定点点击「交易行」。");
            return true;
        }
        return false;
    }

    /// <summary>在交易行二级导航栏定位并点击「出售」子页签。</summary>
    internal async Task<bool> ClickMarketSellSubTabAsync(nint hwnd, CancellationToken ct)
    {
        var frame = Capture(hwnd);
        if ((await ReadNetworkReconnectFromFrameAsync(frame, ct)).Detected) return false;
        bool confirmedMarketSubBar = false;
        foreach (double scale in new[] { 2.0, 1.5, 1.0 })
        {
            ct.ThrowIfCancellationRequested();
            var detailed = await _ocr.ReadDetailedAsync(frame, MarketSubNavRoi, scale);
            string compact = Normalize(detailed.Readout.FullText);
            if (compact.Contains("购买", StringComparison.Ordinal) || compact.Contains("交易记录", StringComparison.Ordinal))
                confirmedMarketSubBar = true;
            var tab = SelectMarketSellSubTab(detailed.Readout.Lines)
                ?? SelectMarketSellSubTabFromWords(detailed.LineWords);
            if (tab is null) continue;
            ClickFramePoint(hwnd, tab.CenterX, tab.CenterY);
            _log.Information("已按交易行子导航「出售」标签点击，原图坐标({X:0},{Y:0})。", tab.CenterX, tab.CenterY);
            return true;
        }
        if (confirmedMarketSubBar)
        {
            ClickPoint(hwnd, AnchorKeys.MarketSell, AnchorKeys.PointSellTab);
            _log.Information("已确认交易行子导航栏存在，按标定点点击「出售」。");
            return true;
        }
        return false;
    }

    /// <summary>判定「交易行 → 出售（请选择要上架的道具）」页面是否就绪。</summary>
    internal static bool IsMarketSellPageText(string rightHeader, string leftHeader)
    {
        string right = Normalize(rightHeader);
        string left = Normalize(leftHeader);
        if (right.Contains("军需处", StringComparison.Ordinal) || left.Contains("军需处", StringComparison.Ordinal))
            return false;
        bool rightOk = right.Contains("要上架", StringComparison.Ordinal)
            || right.Contains("上架的道具", StringComparison.Ordinal)
            || (right.Contains("请选", StringComparison.Ordinal) && right.Contains("上架", StringComparison.Ordinal));
        bool leftOk = left.Contains("上架数量", StringComparison.Ordinal);
        return rightOk || (leftOk && right.Contains("上架", StringComparison.Ordinal));
    }

    internal async Task<bool> IsOnMarketSellFromFrameAsync(CapturedFrame frame, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if ((await ReadNetworkReconnectFromFrameAsync(frame, ct)).Detected) return false;
        var spec = Screen(AnchorKeys.MarketSell);
        foreach (double scale in new[] { 2.0, 1.5 })
        {
            ct.ThrowIfCancellationRequested();
            string right = (await _ocr.ReadAsync(frame, spec.Probe.Roi, scale)).FullText;
            string left = (await _ocr.ReadAsync(frame, spec.Roi(AnchorKeys.RoiMarketSlotCount), scale)).FullText;
            if (IsMarketSellPageText(right, left)) return true;
        }
        return false;
    }

    internal Task<bool> IsOnMarketSellAsync(nint hwnd, CancellationToken ct) =>
        IsOnMarketSellFromFrameAsync(Capture(hwnd), ct);

    /// <summary>解析「上架数量 7/15」中的已用与上限栏位。</summary>
    internal static bool TryParseMarketSlotUsage(string text, out int used, out int max)
    {
        used = 0; max = 0;
        string compact = Normalize(text);
        var match = FractionPattern.Match(compact);
        if (!match.Success) return false;
        if (!int.TryParse(match.Groups["a"].Value, out int a) ||
            !int.TryParse(match.Groups["b"].Value, out int b))
            return false;
        if (b < 1 || b > 60 || a < 0 || a > b) return false;
        used = a;
        max = b;
        return true;
    }

    internal async Task<(int Used, int Max)?> ReadMarketSlotUsageFromFrameAsync(CapturedFrame frame, CancellationToken ct)
    {
        var roi = Screen(AnchorKeys.MarketSell).Roi(AnchorKeys.RoiMarketSlotCount);
        string lastRaw = "";
        // 2560×1440 下「上架数量 7/15」字号较大，1.0x 原图优先；同时兼容小屏 1.5x/2.0x/2.5x/3.0x。
        foreach (double scale in new[] { 1.0, 1.5, 2.0, 2.5, 3.0 })
        {
            ct.ThrowIfCancellationRequested();
            string text = (await _ocr.ReadAsync(frame, roi, scale)).FullText;
            if (Normalize(text).Length > 0) lastRaw = text;
            if (TryParseMarketSlotUsage(text, out int used, out int max))
            {
                _log.Debug("交易行上架栏位解析({Scale:0.#}x):{Used}/{Max} (原文:{Raw})", scale, used, max, Compact(text));
                return (used, max);
            }
        }
        // 大字白字在复杂背景上做两次局部对比度增强回退（吸收「9/15」偶发粘连为「町15/酊15」）。
        string enhText = "";
        foreach (int threshold in new[] { 145, 170 })
        {
            var enhanced = CropAndEnhanceContrast(frame, roi, threshold);
            enhText = (await _ocr.ReadAsync(enhanced, roi: null, 1.5)).FullText;
            if (TryParseMarketSlotUsage(enhText, out int eUsed, out int eMax))
            {
                _log.Debug("交易行上架栏位解析(对比度增强 th={Th}):{Used}/{Max} (原文:{Raw})", threshold, eUsed, eMax, Compact(enhText));
                return (eUsed, eMax);
            }
        }
        // 英文 OCR 引擎不会把数字与斜杠「9/15」误读为汉字「町/酊」，作为数字分数最终兜底。
        if (_ocr.HasEnglishEngine)
        {
            foreach (double scale in new[] { 2.0, 1.5 })
            {
                ct.ThrowIfCancellationRequested();
                string enText = (await _ocr.ReadEnglishDetailedAsync(frame, roi, scale)).Readout.FullText;
                if (TryParseMarketSlotUsage(enText, out int enUsed, out int enMax))
                {
                    _log.Debug("交易行上架栏位解析(英文OCR,{Scale:0.#}x):{Used}/{Max} (原文:{Raw})", scale, enUsed, enMax, Compact(enText));
                    return (enUsed, enMax);
                }
            }
        }
        _log.Debug("交易行上架栏位未解析出合法分数(原文:{Raw}, 增强:{Enh})。", Compact(lastRaw), Compact(enhText));
        return null;
    }

    /// <summary>
    /// 检测两个帧在网格+滚动条区域内的像素是否几乎无变化，用于判断滚动已触底或当前箱子无需滚动。
    /// 阈值设为 5%（单格悬停高亮或大红收藏品闪光仅变动 1%–3%，而真实滚动 -10 档通常变动 60%–95%），
    /// 并向右延伸覆盖滚动条区域，确保即便连续多行相同物品也能凭滚动条位置准确感知是否仍在下翻。
    /// </summary>
    internal static bool IsGridRegionUnchanged(CapturedFrame previous, CapturedFrame current, NRect gridRoi)
    {
        if (previous.Width != current.Width || previous.Height != current.Height || previous.Width <= 0)
            return false;
        var expanded = new NRect
        {
            X = gridRoi.X,
            Y = gridRoi.Y,
            W = Math.Min(1.0 - gridRoi.X, gridRoi.W + 0.014),
            H = gridRoi.H,
        };
        var (left, top, width, height) = PixelMapper.ToPixelRect(expanded, current.Width, current.Height);
        if (width < 8 || height < 8) return false;
        int stepX = Math.Max(4, width / 45);
        int stepY = Math.Max(4, height / 45);
        int changed = 0, total = 0;
        for (int y = top; y < top + height; y += stepY)
        {
            int row = y * current.Width * 4;
            for (int x = left; x < left + width; x += stepX)
            {
                int o = row + x * 4;
                int diff = Math.Abs(previous.Bgra[o] - current.Bgra[o])
                         + Math.Abs(previous.Bgra[o + 1] - current.Bgra[o + 1])
                         + Math.Abs(previous.Bgra[o + 2] - current.Bgra[o + 2]);
                if (diff >= 32) changed++;
                total++;
            }
        }
        return total > 0 && (double)changed / total < 0.05;
    }

    /// <summary>
    /// 单独检测网格右侧滚动条轨道是否未移动（不受箱内大红/纯金收藏品闪光动画干扰）。
    /// 当两页文本高度相似且滚动条未移动时，可立即确认已达箱底，避免在闪光箱里重复空翻。
    /// </summary>
    internal static bool IsGridScrollbarUnchanged(CapturedFrame previous, CapturedFrame current, NRect gridRoi)
    {
        if (previous.Width != current.Width || previous.Height != current.Height || previous.Width <= 0)
            return false;
        var track = new NRect
        {
            X = Math.Min(0.99, gridRoi.X + gridRoi.W - 0.002),
            Y = gridRoi.Y,
            W = Math.Min(0.016, 1.0 - Math.Min(0.99, gridRoi.X + gridRoi.W - 0.002)),
            H = gridRoi.H,
        };
        var (left, top, width, height) = PixelMapper.ToPixelRect(track, current.Width, current.Height);
        if (width < 2 || height < 16) return false;
        int changed = 0, total = 0;
        int stepY = Math.Max(2, height / 60);
        for (int y = top; y < top + height; y += stepY)
        {
            int row = y * current.Width * 4;
            for (int x = left; x < left + width; x += 2)
            {
                int o = row + x * 4;
                int diff = Math.Abs(previous.Bgra[o] - current.Bgra[o])
                         + Math.Abs(previous.Bgra[o + 1] - current.Bgra[o + 1])
                         + Math.Abs(previous.Bgra[o + 2] - current.Bgra[o + 2]);
                if (diff >= 30) changed++;
                total++;
            }
        }
        return total > 0 && (double)changed / total < 0.03;
    }

    /// <summary>两页 OCR 签名重合度（0..1，按词频加权二元组 Dice 系数），容忍重复收藏品中的单字 OCR 噪点。</summary>
    internal static double ComputePageSignatureOverlap(string prevSig, string curSig)
    {
        if (prevSig.Length < 2 || curSig.Length < 2) return 0;
        if (prevSig == curSig) return 1.0;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        int prevTotal = prevSig.Length - 1;
        for (int i = 0; i < prevTotal; i++)
        {
            string bg = prevSig.Substring(i, 2);
            counts[bg] = counts.TryGetValue(bg, out int c) ? c + 1 : 1;
        }
        int curTotal = curSig.Length - 1;
        int shared = 0;
        for (int i = 0; i < curTotal; i++)
        {
            string bg = curSig.Substring(i, 2);
            if (counts.TryGetValue(bg, out int c) && c > 0)
            {
                shared++;
                counts[bg] = c - 1;
            }
        }
        return (2.0 * shared) / (prevTotal + curTotal);
    }

    /// <summary>解析「出售数量: 60/90」与「使用售位: 1/8」。</summary>
    internal static (int? SellQty, int? TotalQty, int? WillUseSlots, int? AvailableSlots) ParseListingMeta(string metaText)
    {
        string compact = Normalize(metaText);
        int? sellQty = null, totalQty = null, willUse = null, available = null;

        var qtyMatch = ListingMetaQtyPattern.Match(compact);
        if (qtyMatch.Success &&
            int.TryParse(qtyMatch.Groups["a"].Value, out int sq) &&
            int.TryParse(qtyMatch.Groups["b"].Value, out int tq) &&
            sq >= 1 && tq >= sq)
        {
            sellQty = sq;
            totalQty = tq;
        }

        var slotMatch = ListingMetaSlotsPattern.Match(compact);
        if (slotMatch.Success &&
            int.TryParse(slotMatch.Groups["a"].Value, out int wu) &&
            int.TryParse(slotMatch.Groups["b"].Value, out int av) &&
            wu >= 0 && av >= 0 && av <= 60)
        {
            willUse = wu;
            available = av;
        }

        // 若中文标签因低清截断只读出两个分数（左数量、右售位），按顺序回退提取。
        if (sellQty is null || available is null)
        {
            var all = FractionPattern.Matches(compact);
            if (all.Count >= 1 && sellQty is null &&
                int.TryParse(all[0].Groups["a"].Value, out int sq0) &&
                int.TryParse(all[0].Groups["b"].Value, out int tq0) &&
                sq0 >= 1 && tq0 >= sq0)
            {
                sellQty = sq0;
                totalQty = tq0;
            }
            if (all.Count >= 2 && available is null &&
                int.TryParse(all[1].Groups["a"].Value, out int wu1) &&
                int.TryParse(all[1].Groups["b"].Value, out int av1) &&
                wu1 >= 0 && av1 >= 0 && av1 <= 60)
            {
                willUse = wu1;
                available = av1;
            }
        }
        return (sellQty, totalQty, willUse, available);
    }

    internal static bool TryParsePositiveAmount(string text, out int amount)
    {
        amount = 0;
        var matches = AmountNumberPattern.Matches(Normalize(text));
        int best = 0;
        foreach (Match m in matches)
        {
            string digits = m.Value.Replace(",", "", StringComparison.Ordinal).Replace("，", "", StringComparison.Ordinal);
            if (int.TryParse(digits, out int val) && val > best)
                best = val;
        }
        if (best <= 0) return false;
        amount = best;
        return true;
    }

    /// <summary>
    /// 「△ 上架物品」弹窗安全闸门（纯函数）：
    /// 1) 任何区域出现「军需处」「回收」「不可上架」「绑定」一律硬拒绝；
    /// 2) 标题必须含「上架物品」（或「上架」），按钮必须含「上架」且不含「出售/下架」；
    /// 3) 必须出现「预期收入」或有效正数预期收益；若读取到售位则要求剩余售位足够。
    /// </summary>
    internal static (bool IsSafe, string RejectReason) ValidateListingModal(
        string modalTitle,
        string metaText,
        string priceText,
        string incomeText,
        string actionButtonText)
    {
        string title = Normalize(modalTitle);
        string meta = Normalize(metaText);
        string price = Normalize(priceText);
        string income = Normalize(incomeText);
        string button = Normalize(actionButtonText);
        string combined = title + "\n" + meta + "\n" + price + "\n" + income + "\n" + button;

        foreach (string forbidden in ForbiddenVendorKeywords)
        {
            if (combined.Contains(forbidden, StringComparison.Ordinal))
                return (false, $"检测到禁售/军需处关键字「{forbidden}」，已硬中止");
        }
        if (combined.Contains("售位已满", StringComparison.Ordinal) || combined.Contains("栏位已满", StringComparison.Ordinal))
            return (false, "交易行售位已满");

        if (!title.Contains("上架物品", StringComparison.Ordinal) && !title.Contains("上架", StringComparison.Ordinal))
            return (false, $"弹窗标题「{title}」不是上架物品窗口");

        if (button.Contains("下架", StringComparison.Ordinal) || button.Contains("出售", StringComparison.Ordinal))
            return (false, $"底部按钮「{button}」存在非上架风险，已拒点");
        if (!button.Contains("上架", StringComparison.Ordinal))
            return (false, $"未在确认按钮区读到「上架」（实际:{button}）");

        bool hasIncomeSignal = income.Contains("收入", StringComparison.Ordinal)
            || TryParsePositiveAmount(income, out _)
            || TryParsePositiveAmount(price, out _);
        if (!hasIncomeSignal)
            return (false, $"未识别到有效价格或预期收入（价格:{price}，收入:{income}）");

        var (_, _, willUse, available) = ParseListingMeta(meta);
        if (available is { } avail && (avail <= 0 || (willUse is { } wu && wu > avail)))
            return (false, $"交易行可用售位不足({willUse}/{avail})");

        return (true, "");
    }

    /// <summary>单帧完整读取并校验「△ 上架物品」弹窗，供正式执行与实机截图离线回放共用。</summary>
    internal async Task<MarketListingSnapshot> ReadListingModalFromFrameAsync(CapturedFrame frame, CancellationToken ct)
    {
        var spec = Screen(AnchorKeys.MarketListing);
        ct.ThrowIfCancellationRequested();
        string modalTitle = (await _ocr.ReadAsync(frame, spec.Probe.Roi, 2.0)).FullText;
        if (!Normalize(modalTitle).Contains("上架", StringComparison.Ordinal))
            modalTitle = (await _ocr.ReadAsync(frame, spec.Probe.Roi, 1.5)).FullText;

        string itemTitle = await ReadListingItemTitleFromFrameAsync(frame, spec.Roi(AnchorKeys.RoiDetailTitle), ct);
        string metaText = (await _ocr.ReadAsync(frame, spec.Roi(AnchorKeys.RoiListingMeta), 2.0)).FullText;
        if (ParseListingMeta(metaText).SellQty is null)
        {
            string meta3x = (await _ocr.ReadAsync(frame, spec.Roi(AnchorKeys.RoiListingMeta), 3.0)).FullText;
            if (ParseListingMeta(meta3x).SellQty is not null || Normalize(meta3x).Length > Normalize(metaText).Length)
                metaText = meta3x;
        }
        var (sellQty, totalQty, willUse, available) = ParseListingMeta(metaText);
        string priceText = (await _ocr.ReadAsync(frame, spec.Roi(AnchorKeys.RoiListingPrice), 2.0)).FullText;
        var incomeRoi = spec.Roi(AnchorKeys.RoiListingIncome);
        string incomeText = (await _ocr.ReadAsync(frame, incomeRoi, 2.0)).FullText;
        // 预期收入金色小字在 2x 下偶发丢位（如 26,825 → 2,625 或 180,050 → 50）；
        // 结合「单价 × 当前出售数量」计算税前基准额（适配 4/4 配件与 150/150 子弹等多件总收入），
        // 若金额显著偏低或未解析出数字，同帧追加 3x/1.5x 及局部亮度二值化复核。
        if (TryParsePositiveAmount(priceText, out int priceVal))
        {
            long expectedGross = (long)priceVal * Math.Max(1, sellQty ?? 1);
            if (!TryParsePositiveAmount(incomeText, out int incVal) || incVal < expectedGross * 0.5)
            {
                bool recovered = false;
                foreach (double scale in new[] { 3.0, 1.5 })
                {
                    ct.ThrowIfCancellationRequested();
                    string alt = (await _ocr.ReadAsync(frame, incomeRoi, scale)).FullText;
                    if (TryParsePositiveAmount(alt, out int altVal) &&
                        altVal >= expectedGross * 0.5 && altVal <= expectedGross * 1.05)
                    {
                        incomeText = alt;
                        recovered = true;
                        break;
                    }
                }
                if (!recovered)
                {
                    foreach (int th in new[] { 135, 155 })
                    {
                        ct.ThrowIfCancellationRequested();
                        var enh = CropAndEnhanceContrast(frame, incomeRoi, th);
                        string alt = (await _ocr.ReadAsync(enh, roi: null, 2.5)).FullText;
                        if (TryParsePositiveAmount(alt, out int altVal) &&
                            altVal >= expectedGross * 0.5 && altVal <= expectedGross * 1.05)
                        {
                            incomeText = alt;
                            break;
                        }
                    }
                }
            }
        }

        string actionButtonText = "";
        var actionRoi = spec.Roi(AnchorKeys.RoiActionButton);
        foreach (double scale in new[] { 2.0, 3.0, 1.5, 1.0 })
        {
            ct.ThrowIfCancellationRequested();
            actionButtonText = (await _ocr.ReadAsync(frame, actionRoi, scale)).FullText;
            if (Normalize(actionButtonText).Contains("上架", StringComparison.Ordinal)) break;
        }
        // 若原图多倍率仍读不出按钮字，再做一次温和灰度提亮回退（不猜测文案）。
        if (!Normalize(actionButtonText).Contains("上架", StringComparison.Ordinal))
        {
            var enhanced = CropAndEnhanceContrast(frame, actionRoi, 115);
            string enhancedText = (await _ocr.ReadAsync(enhanced, roi: null, 2.0)).FullText;
            if (Normalize(enhancedText).Contains("上架", StringComparison.Ordinal))
                actionButtonText = enhancedText;
        }

        var (isSafe, rejectReason) = ValidateListingModal(modalTitle, metaText, priceText, incomeText, actionButtonText);
        int? incomeVal = TryParsePositiveAmount(incomeText, out int inc) ? inc : null;

        return new MarketListingSnapshot(
            isSafe, rejectReason, modalTitle, itemTitle, metaText, priceText, incomeText, actionButtonText,
            sellQty, totalQty, willUse, available, incomeVal);
    }

    internal async Task<string> ReadListingItemTitleFromFrameAsync(CapturedFrame frame, NRect titleRoi, CancellationToken ct)
    {
        // 「△ 上架物品」右侧物品名位于品质色条上的浅色抗锯齿字：原图多倍率优先保留完整字形。
        string best = "";
        foreach (double scale in new[] { 2.0, 1.5, 3.0, 1.0 })
        {
            ct.ThrowIfCancellationRequested();
            string text = (await _ocr.ReadAsync(frame, titleRoi, scale)).FullText;
            if (Normalize(text).Length > Normalize(best).Length)
                best = text;
            if (Normalize(text).Length >= 2)
                return text;
        }
        return best;
    }

    private static readonly Regex ListingBrandNewSuffixPattern =
        new(@"[\(（]\s*全\s*新\s*(?:[\)）的])?\s*$", RegexOptions.Compiled);

    /// <summary>
    /// 剥离「△ 上架物品」弹窗中护甲/头盔专属的「（全新）」耐久成色尾缀（兼容实机 OCR 误读「（全新的」）。
    /// 绝不剥离「磨损」「破损」「几乎全新」等非全新尾缀，确保只匹配特勤处刚造出的满耐久全新装备。
    /// </summary>
    internal static string StripListingBrandNewSuffix(string observed) =>
        ListingBrandNewSuffixPattern.Replace(observed.Trim(), "").Trim();

    internal static bool MatchesListingModalItemName(string observed, string displayName, string matchName)
    {
        if (MatchesTargetItemName(observed, displayName, matchName))
            return true;
        string stripped = StripListingBrandNewSuffix(observed);
        return stripped.Length > 0 && stripped != observed.Trim()
            && MatchesTargetItemName(stripped, displayName, matchName);
    }

    internal async Task<bool> IsListingTitleMatchAsync(CapturedFrame frame, string displayName, string matchName, CancellationToken ct) =>
        (await MatchListingTitleWithTextAsync(frame, displayName, matchName, ct)).Matched;

    internal async Task<(bool Matched, string ConfirmedTitle)> MatchListingTitleWithTextAsync(
        CapturedFrame frame, string displayName, string matchName, CancellationToken ct)
    {
        var roi = Screen(AnchorKeys.MarketListing).Roi(AnchorKeys.RoiDetailTitle);
        foreach (double scale in new[] { 2.0, 1.5, 3.0, 1.0 })
        {
            ct.ThrowIfCancellationRequested();
            string text = (await _ocr.ReadAsync(frame, roi, scale)).FullText;
            if (MatchesListingModalItemName(text, displayName, matchName))
                return (true, text);
        }
        // 金色/红色/紫色高亮品质标题栏（实测底色亮度 62–105，白字笔画亮度 140–212；10:08 实机原图将
        // 金底「精密护甲维修包」误读成「精栌甲维修包」）：按实测分布做白字二值化提取，仍严格走 MatchesListingModalItemName。
        foreach (int threshold in new[] { 145, 130, 160, 175 })
        {
            ct.ThrowIfCancellationRequested();
            var enhanced = CropAndEnhanceContrast(frame, roi, threshold);
            foreach (double scale in new[] { 2.5, 2.0, 3.0 })
            {
                ct.ThrowIfCancellationRequested();
                string text = (await _ocr.ReadAsync(enhanced, roi: null, scale)).FullText;
                if (MatchesListingModalItemName(text, displayName, matchName))
                {
                    _log.Debug("上架弹窗标题经白字二值化复核确认(th={Th},{Scale:0.#}x):{Text}", threshold, scale, Compact(text));
                    return (true, text);
                }
            }
        }
        return (false, "");
    }

    internal static bool MatchesTargetItemName(string observed, string displayName, string matchName) =>
        (displayName.Length > 0 && TextMatch.MatchesRecipeName(observed, displayName)) ||
        (matchName.Length > 0 && TextMatch.MatchesRecipeName(observed, matchName));

    /// <summary>
    /// 仅用于阶段一网格候选召回的小字 OCR 形近字规整（绝不用于阶段二弹窗全名核验）：
    /// 覆盖 2560×1440 实机日志反复出现的小字形近错读（如「护丰/户甲→护甲」「脎密/唁密→精密」「强佬/强倦→强化」）。
    /// </summary>
    internal static string NormalizeGridLabelForRecall(string tileText)
    {
        string s = TextMatch.Canonical(tileText);
        if (s.Length == 0) return s;
        return s
            .Replace("护丰", "护甲", StringComparison.Ordinal)
            .Replace("护早", "护甲", StringComparison.Ordinal)
            .Replace("户甲", "护甲", StringComparison.Ordinal)
            .Replace("脎密", "精密", StringComparison.Ordinal)
            .Replace("唁密", "精密", StringComparison.Ordinal)
            .Replace("强佬", "强化", StringComparison.Ordinal)
            .Replace("强倦", "强化", StringComparison.Ordinal)
            .Replace("头盆", "头盔", StringComparison.Ordinal)
            .Replace("头盖", "头盔", StringComparison.Ordinal)
            .Replace("背必", "背心", StringComparison.Ordinal);
    }

    /// <summary>
    /// 阶段一网格候选打分（纯函数）：仅用于决定「点哪个格子打开上架预览」，绝不直接上架！
    /// 兼容仓库/出售页格子对长物品名的截断（如「精密护甲维修包」显示「精密护甲」、「视点3倍瞄准镜」显示「视点3倍」）。
    /// 真正上架前，阶段二会在「△ 上架物品」弹窗用完整名称做严格 TextMatch.MatchesRecipeName 复核。
    /// </summary>
    internal static int ScoreMarketGridCandidate(string tileText, string displayName, string matchName)
    {
        string tileNorm = NormalizeGridLabelForRecall(tileText);
        if (tileNorm.Length < 2) return 0;

        int best = 0;
        foreach (string target in new[] { displayName, matchName }.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct())
        {
            if (TextMatch.MatchesRecipeName(tileText, target) || TextMatch.MatchesRecipeName(tileNorm, target))
                return 100;

            string targetNorm = TextMatch.Canonical(target);
            if (targetNorm.Length == 0) continue;

            // 1) 截断前缀命中：如 精密护甲 -> 精密护甲维修包、H09防暴 -> H09防暴头盔
            if (tileNorm.Length >= 3 && targetNorm.StartsWith(tileNorm, StringComparison.Ordinal))
            {
                best = Math.Max(best, 80 + Math.Min(15, tileNorm.Length));
                continue;
            }
            if (targetNorm.Length >= 3 && tileNorm.Contains(targetNorm, StringComparison.Ordinal))
            {
                best = Math.Max(best, 90);
                continue;
            }

            // 2) 特征型号/口径后缀命中：先按空白/中文边界拆词，避免 Canonical 去空格把「5.7×28mm SS190」粘成整串。
            var tokens = target
                .Split([' ', '\t', '\r', '\n', '/', '／'], StringSplitOptions.RemoveEmptyEntries)
                .SelectMany(part => AlnumTokenPattern.Matches(TextMatch.Canonical(part)).Select(m => m.Value))
                .Where(t => t.Length >= 3 && t != "MM" && !t.EndsWith("MM", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            if (tokens.Any(t => tileNorm.Contains(t, StringComparison.Ordinal)))
            {
                best = Math.Max(best, 70);
                continue;
            }

            // 2.5) 弹药口径前缀命中：游戏仓库格子会截断弹药后缀（如「4.6x30mm AP SX」第一行显示「4.6x30」、
            //      第二行显示「AP SX」）；若同格双行合成同时命中精确弹种后缀（如 APSX / M61 / M995），优先打 92 分；
            //      若明确携带相互冲突的其它弹种后缀（如目标 AP SX 而该格写着 FMJ SX），直接返回 -1 显式冲突拒点，
            //      否则按同口径弹盒打 65 分召回，阶段二仍在弹窗严格核对全名。
            if (TryMatchAmmoCaliberPrefix(tileNorm, targetNorm, out string targetVariant, out string tileVariant))
            {
                bool variantMatched = targetVariant.Length >= 2 &&
                    tileNorm.Contains(targetVariant, StringComparison.Ordinal);
                if (variantMatched)
                {
                    best = Math.Max(best, 92);
                    continue;
                }
                if (IsConflictingAmmoVariant(tileVariant, targetVariant))
                    return -1;
                best = Math.Max(best, 65);
                continue;
            }

            // 3) 3~4 字中文前缀容错（允许小字 OCR 出现 1 个错别字，如「精密户甲」命中「精密护甲维修包」）
            string cjkPrefix = ExtractLeadingCjk(targetNorm, 4);
            if (cjkPrefix.Length >= 3 && tileNorm.Length >= 3 &&
                TextMatch.SubstringDistance(tileNorm, cjkPrefix) <= 1)
            {
                best = Math.Max(best, 55);
                continue;
            }

            // 4) 通用双半段保底召回（针对 4 字+ 中文截断标签在小字 OCR 中同时损毁 2 字的场景）：
            //    要求前半修饰词(前2字)与后半品类名(第3-4字)在词簇中各至少保留 1 字且保持先后顺序，
            //    既能救回「精护/密甲/X密护Y」，又严格拒绝同修饰异品类(如「精密头盔」)与异修饰同品类(如「标准护甲/高级护甲」)。
            if (cjkPrefix.Length == 4 && tileNorm.Length is >= 2 and <= 7 &&
                MatchesSplitCjkPrefix(tileNorm, cjkPrefix))
            {
                best = Math.Max(best, 40);
            }
        }
        return best;
    }

    private static readonly Regex MetricCaliberPattern = new(@"^(?<a1>\d+(?:\.\d+)?)X(?<a2>\d+)(?:MM|R)?", RegexOptions.Compiled);
    private static readonly Regex DotCaliberPattern = new(@"^\.?(?<num>\d{2,3})(?<tag>BLK|ACP|BMG|LAP)", RegexOptions.Compiled);

    internal static bool MatchesAmmoCaliberPrefix(string tileNorm, string targetNorm) =>
        TryMatchAmmoCaliberPrefix(tileNorm, targetNorm, out _, out _);

    private static bool TryMatchAmmoCaliberPrefix(
        string tileNorm, string targetNorm, out string targetVariant, out string tileVariant)
    {
        targetVariant = "";
        tileVariant = "";
        var metric = MetricCaliberPattern.Match(targetNorm);
        if (metric.Success)
        {
            string cal = metric.Groups["a1"].Value + "X" + metric.Groups["a2"].Value;
            int idx = tileNorm.IndexOf(cal, StringComparison.Ordinal);
            int matchedLen = cal.Length;
            if (idx < 0)
            {
                // 容忍小字 OCR 漏掉小数点或把 x 丢掉（如 4.6x30 → 46X30 / 4.630）
                string noDot = cal.Replace(".", "", StringComparison.Ordinal);
                string tileNoDot = tileNorm.Replace(".", "", StringComparison.Ordinal);
                if (noDot.Length >= 4 && tileNoDot.Contains(noDot, StringComparison.Ordinal))
                {
                    targetVariant = targetNorm[metric.Length..];
                    return true;
                }
                return false;
            }
            targetVariant = targetNorm[metric.Length..];
            string tail = tileNorm[(idx + matchedLen)..];
            if (tail.StartsWith("MM", StringComparison.Ordinal)) tail = tail[2..];
            else if (tail.StartsWith("R", StringComparison.Ordinal)) tail = tail[1..];
            tileVariant = tail;
            return true;
        }
        var dot = DotCaliberPattern.Match(targetNorm);
        if (dot.Success)
        {
            string num = dot.Groups["num"].Value;
            string tag = dot.Groups["tag"].Value;
            if (!tileNorm.Contains(num, StringComparison.Ordinal)) return false;
            // .300 BLK 在仓库格子里显示为「.300 Blac...」；匹配数字 + 前 2 字母（BL/AC/BM/LA）
            if (!tileNorm.Contains(tag[..2], StringComparison.Ordinal)) return false;
            targetVariant = targetNorm[dot.Length..];
            return true;
        }
        return false;
    }

    /// <summary>判断双行合并后的弹药格子后缀是否与目标弹种明确冲突（如 FMJSX vs APSX），容忍单字符 OCR 误差（距离 &lt;= 1）。</summary>
    internal static bool IsConflictingAmmoVariant(string tileVariant, string targetVariant)
    {
        if (tileVariant.Length < 2 || targetVariant.Length < 2) return false;
        int asciiLetters = tileVariant.Count(char.IsAsciiLetter);
        if (asciiLetters < 2) return false;
        if (tileVariant.Contains(targetVariant, StringComparison.Ordinal) ||
            targetVariant.Contains(tileVariant, StringComparison.Ordinal))
            return false;
        return TextMatch.SubstringDistance(tileVariant, targetVariant) >= 2 &&
               TextMatch.SubstringDistance(targetVariant, tileVariant) >= 2;
    }

    private static bool MatchesSplitCjkPrefix(string tileNorm, string cjkPrefix4)
    {
        int firstHalfIdx = -1;
        for (int i = 0; i < 2; i++)
        {
            int pos = tileNorm.IndexOf(cjkPrefix4[i]);
            if (pos >= 0 && (firstHalfIdx < 0 || pos < firstHalfIdx))
                firstHalfIdx = pos;
        }
        if (firstHalfIdx < 0) return false;

        for (int j = 2; j < 4; j++)
        {
            int pos = tileNorm.IndexOf(cjkPrefix4[j], firstHalfIdx + 1);
            if (pos > firstHalfIdx)
                return true;
        }
        return false;
    }

    private static string ExtractLeadingCjk(string canonical, int maxChars)
    {
        var sb = new StringBuilder(maxChars);
        foreach (char c in canonical)
        {
            if (c >= '\u4E00' && c <= '\u9FFF')
            {
                sb.Append(c);
                if (sb.Length >= maxChars) break;
            }
            else if (sb.Length > 0)
            {
                break;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// 按水平词间距把合并的同行 OCR 词框拆分成独立格子的文本簇，
    /// 避免相邻格子的标签（如「精密护甲 | 高级护甲 | 高级护甲」）被合并成一行导致点击点落偏。
    /// </summary>
    internal static IReadOnlyList<(string Text, double Left, double Top, double Right, double Bottom)>
        SplitLineWordsIntoTileClusters(IReadOnlyList<OcrWordBox> words, int frameWidth)
    {
        var clusters = new List<(string Text, double Left, double Top, double Right, double Bottom)>();
        if (words.Count == 0 || frameWidth <= 0) return clusters;

        double maxIntraTileGap = frameWidth * 0.011;
        var ordered = words.OrderBy(w => w.Left).ToList();
        var sb = new StringBuilder();
        double left = ordered[0].Left, top = ordered[0].Top, right = ordered[0].Right, bottom = ordered[0].Bottom;
        sb.Append(ordered[0].Text);

        for (int i = 1; i < ordered.Count; i++)
        {
            var w = ordered[i];
            if (w.Left - right > maxIntraTileGap)
            {
                clusters.Add((sb.ToString(), left, top, right, bottom));
                sb.Clear();
                sb.Append(w.Text);
                left = w.Left; top = w.Top; right = w.Right; bottom = w.Bottom;
            }
            else
            {
                sb.Append(w.Text);
                right = Math.Max(right, w.Right);
                top = Math.Min(top, w.Top);
                bottom = Math.Max(bottom, w.Bottom);
            }
        }
        clusters.Add((sb.ToString(), left, top, right, bottom));
        return clusters;
    }

    /// <summary>
    /// 生成「请选择要上架的道具」网格的紧致水平标签条带：
    /// 实机 1440p 原图测试证实，带入下方 3D 物品图标（尤其是大件 2×2 装备/维修包白色提手等亮图标）会显著干扰中文 OCR；
    /// 将条带收紧至贴合约 0.013H 的真实字高：
    /// - 未滚动首页（scrolled=false）按实机精确格距 0.0595H 切 0.022H（~32px）窄条带；
    /// - 滚动后（scrolled=true）用高 0.024H（~35px）、步距 0.011H（~16px）半重叠扫描，
    ///   保证任意滚动偏移下每行标签都至少有 1 条纯文字无图标干扰的紧致条带。
    /// </summary>
    internal static IReadOnlyList<NRect> BuildMarketGridLabelStrips(NRect grid, bool scrolled)
    {
        var strips = new List<NRect>();
        double gridBottom = grid.Y + grid.H;
        if (!scrolled)
        {
            const double stripH = 0.027;
            for (int row = 0; row < 14; row++)
            {
                double y = grid.Y + row * ItemBindingBadgeDetector.GridCellHeightNorm - 0.002;
                if (y >= gridBottom - 0.010) break;
                double clampedY = Math.Max(0.0, y);
                double h = Math.Min(stripH, gridBottom - clampedY);
                if (h >= 0.014)
                    strips.Add(new NRect { X = grid.X, Y = clampedY, W = grid.W, H = h });
            }
        }
        else
        {
            const double stripH = 0.025;
            const double stride = 0.012;
            for (double y = grid.Y; y < gridBottom - 0.012; y += stride)
            {
                double h = Math.Min(stripH, gridBottom - y);
                if (h >= 0.015)
                    strips.Add(new NRect { X = grid.X, Y = y, W = grid.W, H = h });
            }
        }
        return strips;
    }

    /// <summary>将一条横跨 9 列的水平窄条带拆成左右两半（中线留 6% 重叠防切字），避免一侧高密 ASCII 标签干扰另一侧中文字识别。</summary>
    internal static (NRect LeftHalf, NRect RightHalf) BuildSplitHalfStrips(NRect strip)
    {
        double halfW = strip.W * 0.53;
        return (
            new NRect { X = strip.X, Y = strip.Y, W = halfW, H = strip.H },
            new NRect { X = strip.X + strip.W - halfW, Y = strip.Y, W = halfW, H = strip.H });
    }

    /// <summary>快速跳过无物品的纯色空白行条带（&lt;0.1ms），减少半空扩容箱的无效 OCR 调用。</summary>
    internal static bool HasStripVisualContent(CapturedFrame frame, NRect strip)
    {
        var (left, top, width, height) = PixelMapper.ToPixelRect(strip, frame.Width, frame.Height);
        if (width < 8 || height < 4) return false;
        int minLum = 255, maxLum = 0;
        int stepX = Math.Max(4, width / 60);
        int stepY = Math.Max(2, height / 8);
        for (int y = top; y < top + height; y += stepY)
        {
            int row = y * frame.Width * 4;
            for (int x = left; x < left + width; x += stepX)
            {
                int o = row + x * 4;
                int lum = (frame.Bgra[o] + frame.Bgra[o + 1] + frame.Bgra[o + 2]) / 3;
                if (lum < minLum) minLum = lum;
                if (lum > maxLum) maxLum = lum;
            }
        }
        return (maxLum - minLum) >= 25;
    }

    /// <summary>
    /// 检测条带内是否存在高亮可售白字前景（用于按需二值化补扫，快速跳过全暗绑定行与空白行）。
    /// 交易行可售物品的白色小字亮度普遍 &gt;= 180，而变暗绑定格通常 &lt; 150。
    /// </summary>
    internal static bool HasBrightLabelCandidates(CapturedFrame frame, NRect strip)
    {
        var (left, top, width, height) = PixelMapper.ToPixelRect(strip, frame.Width, frame.Height);
        if (width < 8 || height < 4) return false;
        int minLum = 255, maxLum = 0, brightHits = 0;
        int stepX = Math.Max(2, width / 120);
        int stepY = Math.Max(2, height / 10);
        for (int y = top; y < top + height; y += stepY)
        {
            int row = y * frame.Width * 4;
            for (int x = left; x < left + width; x += stepX)
            {
                int o = row + x * 4;
                int lum = (frame.Bgra[o] + frame.Bgra[o + 1] + frame.Bgra[o + 2]) / 3;
                if (lum < minLum) minLum = lum;
                if (lum > maxLum) maxLum = lum;
                if (lum >= 155) brightHits++;
            }
        }
        return brightHits >= 4 && (maxLum - minLum) >= 38;
    }

    /// <summary>
    /// 神经网络 OCR 专用的 4 段重叠水平分带（取代 Windows OCR 的 14–58 条窄切条带）：
    /// 每带高约 22.5% 画面（约 3.8 个格子行），相邻带重叠约 4.5%（约 0.75 个格子行），
    /// 无论首页还是任意滚动偏移，每行标签（含 2 行弹药口径+弹种）都完整落于至少 1 个完整上下文分带内，
    /// 单页仅需 4 次 ONNX 推理即可覆盖全部 9×12 网格。
    /// </summary>
    internal static IReadOnlyList<NRect> BuildMarketGridNeuralBands(NRect grid)
    {
        const int bandCount = 4;
        double step = grid.H / bandCount;
        double overlap = Math.Min(0.045, step * 0.25);
        double gridBottom = grid.Y + grid.H;
        var bands = new List<NRect>(bandCount);
        for (int i = 0; i < bandCount; i++)
        {
            double y = Math.Max(grid.Y, grid.Y + i * step - (i > 0 ? overlap * 0.5 : 0));
            double desiredBottom = i == bandCount - 1
                ? gridBottom
                : Math.Min(gridBottom, grid.Y + (i + 1) * step + overlap * 0.5);
            double h = desiredBottom - y;
            if (h >= 0.03)
                bands.Add(new NRect { X = grid.X, Y = y, W = grid.W, H = h });
        }
        return bands;
    }

    /// <summary>
    /// 将同一仓库格子内上下紧邻的两行标签（如第 1 行「4.6x30」+ 第 2 行「AP SX」、或「7.62x51」+「M61」）
    /// 合成一个完整双行候选簇，同时保留原始单行簇。
    /// 严格过滤纯堆叠数量/耐久数字（如 80、120、5/5），并约束水平左沿对齐与上半格纵向范围，绝不跨格误拼。
    /// </summary>
    internal static IReadOnlyList<(string Text, double Left, double Top, double Right, double Bottom)>
        MergeAdjacentTwoLineTileClusters(
            IReadOnlyList<(string Text, double Left, double Top, double Right, double Bottom)> rawClusters,
            int cellWidth,
            int cellHeight)
    {
        if (rawClusters.Count < 2 || cellWidth <= 0 || cellHeight <= 0)
            return rawClusters;

        var result = new List<(string Text, double Left, double Top, double Right, double Bottom)>(rawClusters.Count + 8);
        result.AddRange(rawClusters);

        double maxLeftDrift = cellWidth * 0.45;
        double maxVerticalGap = cellHeight * 0.22;
        double maxCombinedHeight = cellHeight * 0.56;

        for (int i = 0; i < rawClusters.Count; i++)
        {
            var top = rawClusters[i];
            string topNorm = Normalize(top.Text);
            if (topNorm.Length < 2 || PureStackCountPattern.IsMatch(topNorm)) continue;

            for (int j = 0; j < rawClusters.Count; j++)
            {
                if (i == j) continue;
                var bottom = rawClusters[j];
                if (bottom.Top <= top.Top + 1.0) continue;

                double vGap = bottom.Top - top.Bottom;
                if (vGap < -cellHeight * 0.12 || vGap > maxVerticalGap) continue;
                if (bottom.Bottom - top.Top > maxCombinedHeight) continue;
                if (Math.Abs(bottom.Left - top.Left) > maxLeftDrift) continue;

                string botNorm = Normalize(bottom.Text);
                if (botNorm.Length < 2 || PureStackCountPattern.IsMatch(botNorm)) continue;
                if (string.Equals(topNorm, botNorm, StringComparison.OrdinalIgnoreCase)) continue;

                result.Add((
                    top.Text.Trim() + " " + bottom.Text.Trim(),
                    Math.Min(top.Left, bottom.Left),
                    top.Top,
                    Math.Max(top.Right, bottom.Right),
                    bottom.Bottom));
            }
        }
        return result;
    }

    /// <summary>
    /// 单遍提取「请选择要上架的道具」网格当前页的全部词簇（供多个待上架物品复用同一页 OCR 结果）。
    /// PP-OCRv5 ONNX 主引擎走 4 段重叠神经网络分带 + 同格双行合成；Windows OCR 回退时走紧致行条带。
    /// </summary>
    internal async Task<(IReadOnlyList<MarketGridCluster> Clusters, string PageSignature, string SampleLabels)>
        ExtractMarketGridClustersFromFrameAsync(CapturedFrame frame, CancellationToken ct, bool scrolled = false)
    {
        var grid = Screen(AnchorKeys.MarketSell).Roi(AnchorKeys.RoiMarketGridArea);
        int cellW = Math.Max(20, (int)Math.Round(frame.Width * ItemBindingBadgeDetector.GridCellWidthNorm));
        int cellH = Math.Max(20, (int)Math.Round(frame.Height * ItemBindingBadgeDetector.GridCellHeightNorm));
        var rawBoxes = new List<(string Text, double Left, double Top, double Right, double Bottom)>();
        var sigBuilder = new StringBuilder();

        void CollectBoxes(OcrDetailedReadout detailed)
        {
            sigBuilder.Append(Normalize(detailed.Readout.FullText));
            foreach (var words in detailed.LineWords)
            {
                foreach (var cluster in SplitLineWordsIntoTileClusters(words, frame.Width))
                {
                    if (Normalize(cluster.Text).Length == 0) continue;
                    // 去除重叠分带接缝处的完全同位重复检出
                    double cx = (cluster.Left + cluster.Right) / 2.0;
                    double cy = (cluster.Top + cluster.Bottom) / 2.0;
                    string norm = Normalize(cluster.Text);
                    bool duplicate = rawBoxes.Any(existing =>
                        Math.Abs(((existing.Left + existing.Right) / 2.0) - cx) < cellW * 0.35 &&
                        Math.Abs(((existing.Top + existing.Bottom) / 2.0) - cy) < cellH * 0.28 &&
                        string.Equals(Normalize(existing.Text), norm, StringComparison.OrdinalIgnoreCase));
                    if (!duplicate)
                        rawBoxes.Add(cluster);
                }
            }
        }

        if (_ocr.IsNeuralEngineActive)
        {
            var bands = BuildMarketGridNeuralBands(grid);
            foreach (var band in bands)
            {
                ct.ThrowIfCancellationRequested();
                if (!HasStripVisualContent(frame, band)) continue;
                var detailed = await _ocr.ReadDenseGridDetailedAsync(frame, band, 1.5);
                CollectBoxes(detailed);
            }
        }
        else
        {
            var strips = BuildMarketGridLabelStrips(grid, scrolled);
            foreach (var strip in strips)
            {
                ct.ThrowIfCancellationRequested();
                if (!HasStripVisualContent(frame, strip)) continue;
                var detailed = await _ocr.ReadDetailedAsync(frame, strip, 2.5);
                if (detailed.Readout.Lines.Count > 0)
                {
                    CollectBoxes(detailed);
                }
                else
                {
                    ct.ThrowIfCancellationRequested();
                    var fallback = await _ocr.ReadDetailedAsync(frame, strip, 2.0);
                    CollectBoxes(fallback);
                }
            }
        }

        var mergedBoxes = _ocr.IsNeuralEngineActive
            ? MergeAdjacentTwoLineTileClusters(rawBoxes, cellW, cellH)
            : rawBoxes;

        var marketSpec = Screen(AnchorKeys.MarketSell);
        int refWhiteLum = ItemBindingBadgeDetector.MeasureReferenceWhiteLum(frame, marketSpec.Probe.Roi);
        var (gridPxX, _, gridPxW, _) = PixelMapper.ToPixelRect(grid, frame.Width, frame.Height);
        int gridRightLimitPx = Math.Max(gridPxX + 8, gridPxX + gridPxW - 4);

        var clusters = new List<MarketGridCluster>(mergedBoxes.Count);
        var sampleLabels = new List<string>(24);
        foreach (var cluster in mergedBoxes)
        {
            string clean = Normalize(cluster.Text);
            if (clean.Length >= 2 && sampleLabels.Count < 24 && !sampleLabels.Contains(clean))
                sampleLabels.Add(clean);

            double clickX = (cluster.Left + cluster.Right) / 2.0;
            double clickY = Math.Min(frame.Height - 4, cluster.Top + cellH * 0.45);
            int tileLeft = Math.Max(0, (int)Math.Round(cluster.Left - cellW * 0.04));
            int tileTop = Math.Max(0, (int)Math.Round(cluster.Top));
            int tileW = Math.Max(cellW, (int)Math.Round((cluster.Right - cluster.Left) * 1.10));

            bool bound = ItemBindingBadgeDetector.HasBoundBadge(frame, tileLeft, tileTop, tileW, cellH);
            var (dimmed, relLabel, _) = ItemBindingBadgeDetector.EvaluateTileDimmedRelative(
                frame, refWhiteLum, cluster.Left, cluster.Top, cluster.Right, cluster.Bottom, cellW, cellH, gridRightLimitPx);
            double bright = ItemBindingBadgeDetector.MeasureTileHighlightScore(frame, tileLeft, tileTop, tileW, cellH);
            clusters.Add(new MarketGridCluster(cluster.Text, clickX, clickY, bright, bound, dimmed, relLabel));
        }

        return (clusters, sigBuilder.ToString(), string.Join("/", sampleLabels));
    }

    /// <summary>
    /// 按需亮字二值化分半补扫（仅当原图首遍未能命中当前页待上架目标时复用同一帧执行）：
    /// 1) 仅扫描含高亮白字前景的条带，跳过空白与变暗绑定行；
    /// 2) 按左右两半拆分（中线 6% 重叠）并做阈值 165 二值化，将金色/红色/紫色等各品质浅底全部归黑、白字归纯白，
    ///    彻底解决金色亮底白字（如精密护甲维修包、高价值大金/医疗维修件）原图对比度不足与邻格 ASCII 串扰漏读问题。
    /// </summary>
    internal async Task<IReadOnlyList<MarketGridCluster>> ExtractMarketGridEnhancedClustersFromFrameAsync(
        CapturedFrame frame, CancellationToken ct, bool scrolled = false)
    {
        var grid = Screen(AnchorKeys.MarketSell).Roi(AnchorKeys.RoiMarketGridArea);
        int cellW = Math.Max(20, (int)Math.Round(frame.Width * ItemBindingBadgeDetector.GridCellWidthNorm));
        int cellH = Math.Max(20, (int)Math.Round(frame.Height * ItemBindingBadgeDetector.GridCellHeightNorm));
        var rawBoxes = new List<(string Text, double Left, double Top, double Right, double Bottom)>();

        async Task ScanEnhancedRegionAsync(NRect region, double scale)
        {
            ct.ThrowIfCancellationRequested();
            if (!HasBrightLabelCandidates(frame, region)) return;
            var (cropLeft, cropTop, _, _) = PixelMapper.ToPixelRect(region, frame.Width, frame.Height);
            var enhanced = CropAndEnhanceContrast(frame, region, threshold: 145);
            var detailed = _ocr.IsNeuralEngineActive
                ? await _ocr.ReadDenseGridDetailedAsync(enhanced, new NRect { X = 0, Y = 0, W = 1, H = 1 }, scale)
                : await _ocr.ReadDetailedAsync(enhanced, roi: null, scale);
            foreach (var words in detailed.LineWords)
            {
                var mappedWords = words
                    .Select(w => new OcrWordBox(w.Text, w.Left + cropLeft, w.Top + cropTop, w.Right + cropLeft, w.Bottom + cropTop))
                    .ToList();
                foreach (var cluster in SplitLineWordsIntoTileClusters(mappedWords, frame.Width))
                {
                    if (Normalize(cluster.Text).Length > 0)
                        rawBoxes.Add(cluster);
                }
            }
        }

        if (_ocr.IsNeuralEngineActive)
        {
            foreach (var band in BuildMarketGridNeuralBands(grid))
                await ScanEnhancedRegionAsync(band, 1.5);
            rawBoxes = MergeAdjacentTwoLineTileClusters(rawBoxes, cellW, cellH).ToList();
        }
        else
        {
            var strips = BuildMarketGridLabelStrips(grid, scrolled);
            foreach (var strip in strips)
            {
                ct.ThrowIfCancellationRequested();
                if (!HasBrightLabelCandidates(frame, strip)) continue;
                var (leftHalf, rightHalf) = BuildSplitHalfStrips(strip);
                await ScanEnhancedRegionAsync(leftHalf, 2.5);
                await ScanEnhancedRegionAsync(rightHalf, 2.5);
            }
        }

        var marketSpec = Screen(AnchorKeys.MarketSell);
        int refWhiteLum = ItemBindingBadgeDetector.MeasureReferenceWhiteLum(frame, marketSpec.Probe.Roi);
        var (gridPxX, _, gridPxW, _) = PixelMapper.ToPixelRect(grid, frame.Width, frame.Height);
        int gridRightLimitPx = Math.Max(gridPxX + 8, gridPxX + gridPxW - 4);

        var clusters = new List<MarketGridCluster>(rawBoxes.Count);
        foreach (var cluster in rawBoxes)
        {
            double clickX = (cluster.Left + cluster.Right) / 2.0;
            double clickY = Math.Min(frame.Height - 4, cluster.Top + cellH * 0.45);
            int tileLeft = Math.Max(0, (int)Math.Round(cluster.Left - cellW * 0.04));
            int tileTop = Math.Max(0, (int)Math.Round(cluster.Top));
            int tileW = Math.Max(cellW, (int)Math.Round((cluster.Right - cluster.Left) * 1.10));

            bool bound = ItemBindingBadgeDetector.HasBoundBadge(frame, tileLeft, tileTop, tileW, cellH);
            var (dimmed, relLabel, _) = ItemBindingBadgeDetector.EvaluateTileDimmedRelative(
                frame, refWhiteLum, cluster.Left, cluster.Top, cluster.Right, cluster.Bottom, cellW, cellH, gridRightLimitPx);
            double bright = ItemBindingBadgeDetector.MeasureTileHighlightScore(frame, tileLeft, tileTop, tileW, cellH);
            clusters.Add(new MarketGridCluster(cluster.Text, clickX, clickY, bright, bound, dimmed, relLabel));
        }
        return clusters;
    }

    /// <summary>
    /// 按需英文（en-US）OCR 网格补扫（仅当页面尚有未命中的含英文/数字/口径目标且本机已装英文 OCR 时复用同一帧）：
    /// 彻底解决简体中文 OCR 引擎将小号纯英文数字标签强行拆成汉字的问题（如 10:26 实机日志 LA-3C → -老lu灬、
    /// 4.6x30 → 43/4彐、5.7x28 → 5.娌8、.300 Blac → 引a以..3）。
    /// </summary>
    internal async Task<IReadOnlyList<MarketGridCluster>> ExtractMarketGridAsciiClustersFromFrameAsync(
        CapturedFrame frame, CancellationToken ct, bool scrolled = false)
    {
        if (!_ocr.HasEnglishEngine) return [];
        var grid = Screen(AnchorKeys.MarketSell).Roi(AnchorKeys.RoiMarketGridArea);
        var strips = BuildMarketGridLabelStrips(grid, scrolled);
        int cellW = Math.Max(20, (int)Math.Round(frame.Width * ItemBindingBadgeDetector.GridCellWidthNorm));
        int cellH = Math.Max(20, (int)Math.Round(frame.Height * ItemBindingBadgeDetector.GridCellHeightNorm));
        var clusters = new List<MarketGridCluster>();

        var marketSpec = Screen(AnchorKeys.MarketSell);
        int refWhiteLum = ItemBindingBadgeDetector.MeasureReferenceWhiteLum(frame, marketSpec.Probe.Roi);
        var (gridPxX, _, gridPxW, _) = PixelMapper.ToPixelRect(grid, frame.Width, frame.Height);
        int gridRightLimitPx = Math.Max(gridPxX + 8, gridPxX + gridPxW - 4);

        void CollectMapped(OcrDetailedReadout detailed, int offsetX, int offsetY)
        {
            foreach (var words in detailed.LineWords)
            {
                var mappedWords = offsetX == 0 && offsetY == 0
                    ? words
                    : words.Select(w => new OcrWordBox(w.Text, w.Left + offsetX, w.Top + offsetY, w.Right + offsetX, w.Bottom + offsetY)).ToList();
                foreach (var cluster in SplitLineWordsIntoTileClusters(mappedWords, frame.Width))
                {
                    double clickX = (cluster.Left + cluster.Right) / 2.0;
                    double clickY = Math.Min(frame.Height - 4, cluster.Top + cellH * 0.45);
                    int tileLeft = Math.Max(0, (int)Math.Round(cluster.Left - cellW * 0.04));
                    int tileTop = Math.Max(0, (int)Math.Round(cluster.Top));
                    int tileW = Math.Max(cellW, (int)Math.Round((cluster.Right - cluster.Left) * 1.10));

                    bool bound = ItemBindingBadgeDetector.HasBoundBadge(frame, tileLeft, tileTop, tileW, cellH);
                    var (dimmed, relLabel, _) = ItemBindingBadgeDetector.EvaluateTileDimmedRelative(
                        frame, refWhiteLum, cluster.Left, cluster.Top, cluster.Right, cluster.Bottom, cellW, cellH, gridRightLimitPx);
                    double bright = ItemBindingBadgeDetector.MeasureTileHighlightScore(frame, tileLeft, tileTop, tileW, cellH);
                    clusters.Add(new MarketGridCluster(cluster.Text, clickX, clickY, bright, bound, dimmed, relLabel));
                }
            }
        }

        foreach (var strip in strips)
        {
            ct.ThrowIfCancellationRequested();
            if (!HasBrightLabelCandidates(frame, strip)) continue;
            var (leftHalf, rightHalf) = BuildSplitHalfStrips(strip);
            foreach (var half in new[] { leftHalf, rightHalf })
            {
                ct.ThrowIfCancellationRequested();
                if (!HasBrightLabelCandidates(frame, half)) continue;
                var rawEn = await _ocr.ReadEnglishDetailedAsync(frame, half, 3.0);
                CollectMapped(rawEn, 0, 0);
                if (rawEn.Readout.Lines.Count == 0)
                {
                    var (cropLeft, cropTop, _, _) = PixelMapper.ToPixelRect(half, frame.Width, frame.Height);
                    var enhanced = CropAndEnhanceContrast(frame, half, threshold: 145);
                    var enhEn = await _ocr.ReadEnglishDetailedAsync(enhanced, roi: null, 3.0);
                    CollectMapped(enhEn, cropLeft, cropTop);
                }
            }
        }
        return clusters;
    }

    /// <summary>从已提取的页内词簇中为单个目标物品筛选、排序并去重候选格（纯函数，便于单遍多目标匹配与单元测试）。</summary>
    internal static IReadOnlyList<MarketGridCandidate> MatchCandidatesFromClusters(
        IReadOnlyList<MarketGridCluster> clusters,
        int frameWidth,
        int frameHeight,
        string displayName,
        string matchName)
    {
        int cellW = Math.Max(20, (int)Math.Round(frameWidth * ItemBindingBadgeDetector.GridCellWidthNorm));
        int cellH = Math.Max(20, (int)Math.Round(frameHeight * ItemBindingBadgeDetector.GridCellHeightNorm));
        var rawCandidates = new List<MarketGridCandidate>();
        var conflictCells = new List<(double X, double Y)>();

        foreach (var c in clusters)
        {
            int score = ScoreMarketGridCandidate(c.Text, displayName, matchName);
            if (score < 0)
            {
                conflictCells.Add((c.ClickFrameX, c.ClickFrameY));
                continue;
            }
            if (score == 0) continue;
            rawCandidates.Add(new MarketGridCandidate(
                c.Text, score, c.ClickFrameX, c.ClickFrameY, c.TileHighlightScore, c.HasBoundBadge, c.IsDimmed, c.RelLabelLum));
        }

        // 若同一格子经双行合成已明确确认属于其它冲突弹种（如 4.6x30 FMJ SX vs 目标 AP SX），
        // 屏蔽该格子的单行裸口径（4.6x30）召回，避免连续无效点开多组错弹弹窗。
        if (conflictCells.Count > 0)
        {
            double conflictRadiusX = cellW * 0.55;
            double conflictRadiusY = cellH * 0.45;
            rawCandidates.RemoveAll(cand =>
                cand.MatchScore < 90 &&
                conflictCells.Any(cf => Math.Abs(cf.X - cand.ClickFrameX) < conflictRadiusX
                                     && Math.Abs(cf.Y - cand.ClickFrameY) < conflictRadiusY));
        }

        var deduped = new List<MarketGridCandidate>();
        double mergeRadiusX = cellW * 0.65;
        double mergeRadiusY = cellH * 0.55;
        foreach (var c in rawCandidates
            .OrderBy(c => c.HasBoundBadge || c.IsDimmed)
            .ThenByDescending(c => c.RelLabelLum >= 0.61)
            .ThenByDescending(c => c.MatchScore)
            .ThenByDescending(c => c.RelLabelLum)
            .ThenByDescending(c => c.TileHighlightScore))
        {
            if (deduped.Any(e => Math.Abs(e.ClickFrameX - c.ClickFrameX) < mergeRadiusX
                              && Math.Abs(e.ClickFrameY - c.ClickFrameY) < mergeRadiusY))
                continue;
            deduped.Add(c);
        }
        return deduped;
    }

    /// <summary>兼容既有单目标调用入口：单页提取词簇并筛选指定目标候选格。</summary>
    internal async Task<(IReadOnlyList<MarketGridCandidate> Candidates, string PageSignature, int ClusterCount, string SampleLabels)>
        ScanMarketGridCandidatesFromFrameAsync(CapturedFrame frame, string displayName, string matchName, CancellationToken ct, bool scrolled = false)
    {
        var (clusters, sig, samples) = await ExtractMarketGridClustersFromFrameAsync(frame, ct, scrolled);
        var candidates = MatchCandidatesFromClusters(clusters, frame.Width, frame.Height, displayName, matchName);
        return (candidates, sig, clusters.Count, samples);
    }
}
