namespace DeltaCrafter.Core.L0;

/// <summary>
/// 交易行「出售」页左侧容器栏的一个槽位（0 = 主仓库，1..N = 玩家已装备的扩容箱）。
/// </summary>
internal sealed record MarketBoxTab(int Index, double CenterX, double CenterY, bool IsHighlighted);

/// <summary>
/// 物品格子绑定标志、可售亮度与交易行左侧箱子栏检测（纯像素函数，无 Win32 依赖）。
/// 实机机制：
/// 1) 绑定物品在格子左下角存在高对比度白色斜线方框角标；
/// 2) 在「交易行 → 出售（请选择要上架的道具）」页中，非绑定且可上架物品保持正常高亮，
///    绑定或损耗不可售物品由游戏引擎整体压暗且点击不会弹出「上架物品」窗口；
/// 3) 本检测器与交易行引擎过滤组成双保险：先优先高亮且无绑定角标的候选格子，再进上架弹窗核验全名。
/// </summary>
internal static class ItemBindingBadgeDetector
{
    /// <summary>16:9 画面下「请选择要上架的道具」网格单格归一化宽高（实机 1440p 精确格距 85.6px，9 列横跨 0.308 宽）。</summary>
    internal const double GridCellWidthNorm = 0.0342;
    internal const double GridCellHeightNorm = 0.0595;

    /// <summary>左侧容器切换栏（主仓库 + 扩容箱）实机标定中心 X、首格中心 Y 与垂直步距。</summary>
    internal const double BoxStripCenterXNorm = 0.628;
    internal const double BoxSlot0CenterYNorm = 0.186;
    internal const double BoxSlotPitchYNorm = 0.0468;
    internal const int MaxBoxTabs = 10;

    /// <summary>
    /// 检测指定物品格子左下角是否包含白色斜线方框绑定角标。
    /// 依据实机绑定样本（高级燃料 vs 糖三角/鸟雕/便携燃料瓶）标定：
    /// 仅当左下角区域同时存在成片低饱和度高白像素（角标笔画）与暗底像素（排除纯白底色物品）
    /// 且呈紧致图标分布时判定为绑定。
    /// </summary>
    internal static bool HasBoundBadge(CapturedFrame frame, int tileLeft, int tileTop, int tileWidth, int tileHeight)
    {
        if (tileWidth < 16 || tileHeight < 16 || frame.Width <= 0 || frame.Height <= 0)
            return false;

        int x0 = Math.Clamp(tileLeft + (int)Math.Round(tileWidth * 0.02), 0, frame.Width - 1);
        int x1 = Math.Clamp(tileLeft + (int)Math.Round(tileWidth * 0.28), x0, frame.Width - 1);
        int y0 = Math.Clamp(tileTop + (int)Math.Round(tileHeight * 0.72), 0, frame.Height - 1);
        int y1 = Math.Clamp(tileTop + (int)Math.Round(tileHeight * 0.98), y0, frame.Height - 1);

        int patchW = x1 - x0 + 1;
        int patchH = y1 - y0 + 1;
        int total = patchW * patchH;
        if (total < 16) return false;

        int whitePixels = 0;
        int darkPixels = 0;
        int minWx = int.MaxValue, maxWx = -1, minWy = int.MaxValue, maxWy = -1;
        int whiteColsWithStroke = 0;

        for (int x = x0; x <= x1; x++)
        {
            int colWhite = 0;
            for (int y = y0; y <= y1; y++)
            {
                int o = (y * frame.Width + x) * 4;
                byte b = frame.Bgra[o], g = frame.Bgra[o + 1], r = frame.Bgra[o + 2];
                int maxC = Math.Max(r, Math.Max(g, b));
                int minC = Math.Min(r, Math.Min(g, b));
                int lum = (r + g + b) / 3;

                if (r >= 185 && g >= 185 && b >= 185 && (maxC - minC) <= 38)
                {
                    whitePixels++;
                    colWhite++;
                    if (x < minWx) minWx = x;
                    if (x > maxWx) maxWx = x;
                    if (y < minWy) minWy = y;
                    if (y > maxWy) maxWy = y;
                }
                else if (lum <= 125)
                {
                    darkPixels++;
                }
            }
            if (colWhite >= 2) whiteColsWithStroke++;
        }

        double whiteRatio = (double)whitePixels / total;
        double darkRatio = (double)darkPixels / total;
        if (whiteRatio < 0.05 || whiteRatio > 0.60) return false;
        // 绑定图标叠加在深色格角上，周围必须存在暗色背景像素，防止整块纯白物品误报。
        if (darkRatio < 0.25) return false;
        if (maxWx <= minWx || maxWy <= minWy) return false;

        int spanW = maxWx - minWx + 1;
        int spanH = maxWy - minWy + 1;
        double aspect = (double)spanW / spanH;
        // 白色斜线方框近似正方形（允许不同缩放比例下的轻微畸变）。
        if (aspect < 0.55 || aspect > 1.85) return false;
        int minStrokeSpan = Math.Max(4, (int)Math.Round(Math.Min(patchW, patchH) * 0.30));
        if (spanW < minStrokeSpan || spanH < minStrokeSpan) return false;
        if (whiteColsWithStroke < Math.Max(3, minStrokeSpan / 2)) return false;

        return true;
    }

    /// <summary>
    /// 评估交易行「出售」页内一个格子的亮度得分（高亮=非绑定可售，压暗=绑定或损毁不可售）。
    /// 返回值越高表示越可能是亮起的可上架物品；用于在同页存在多个同名候选时优先点击亮格。
    /// </summary>
    internal static double MeasureTileHighlightScore(CapturedFrame frame, int tileLeft, int tileTop, int tileWidth, int tileHeight)
    {
        if (tileWidth < 8 || tileHeight < 8 || frame.Width <= 0 || frame.Height <= 0)
            return 0;

        int x0 = Math.Clamp(tileLeft, 0, frame.Width - 1);
        int y0 = Math.Clamp(tileTop, 0, frame.Height - 1);
        int x1 = Math.Clamp(tileLeft + tileWidth - 1, x0, frame.Width - 1);
        int y1 = Math.Clamp(tileTop + tileHeight - 1, y0, frame.Height - 1);

        long lumSum = 0;
        int brightPx = 0;
        int total = 0;
        int step = Math.Max(1, Math.Min(tileWidth, tileHeight) / 24);
        for (int y = y0; y <= y1; y += step)
        {
            for (int x = x0; x <= x1; x += step)
            {
                int o = (y * frame.Width + x) * 4;
                int lum = (frame.Bgra[o] + frame.Bgra[o + 1] + frame.Bgra[o + 2]) / 3;
                lumSum += lum;
                if (lum >= 120) brightPx++;
                total++;
            }
        }
        if (total == 0) return 0;
        double avgLum = (double)lumSum / total;
        double brightPct = (double)brightPx / total * 100.0;
        return avgLum + brightPct * 2.5;
    }

    /// <summary>
    /// 测量当前帧交易行出售页纯白标题栏（「请选择要上架的道具」）的 99 分位基准白亮度（130..255）。
    /// 不同显示器亮度、游戏伽马与 HDR 配置下整帧亮度会成比例缩放；以此同帧纯白 UI 字作分母做相对归一化，
    /// 可让压暗不可售格判定在任意亮度/伽马设置下均保持稳定（即便整箱 100% 为暗格也无需依赖格内存在亮格）。
    /// </summary>
    internal static int MeasureReferenceWhiteLum(CapturedFrame frame, NRect headerRoi)
    {
        if (frame.Width <= 0 || frame.Height <= 0) return 220;
        var (x0, y0, w, h) = PixelMapper.ToPixelRect(headerRoi, frame.Width, frame.Height);
        if (w < 8 || h < 4) return 220;

        int step = Math.Max(1, Math.Min(w, h) / 40);
        var lums = new List<int>((w / step + 1) * (h / step + 1));
        for (int y = y0; y < y0 + h; y += step)
        {
            int row = y * frame.Width * 4;
            for (int x = x0; x < x0 + w; x += step)
            {
                int o = row + x * 4;
                lums.Add((frame.Bgra[o] + frame.Bgra[o + 1] + frame.Bgra[o + 2]) / 3);
            }
        }
        if (lums.Count == 0) return 220;
        lums.Sort();
        int p99 = lums[(int)((lums.Count - 1) * 0.99)];
        return Math.Clamp(p99, 130, 255);
    }

    /// <summary>
    /// 基于同帧纯白基准（refWhiteLum）的伽马无关压暗不可售判定：
    /// 1) 仅采样 OCR 文字框内缩 15% 纵向 / 5% 横向的核心笔画区，彻底隔绝 PP-OCRv5 UnClipRatio 框沿越界渗入上一行亮格；
    /// 2) 同时采样文字框正下方、且右沿严禁越过网格滚动条的内缩格体区（95 分位），抵抗单个高光噪点；
    /// 3) 49 个跨高低伽马、全 6 品质与 1×1~4×4 尺寸的真实格子实测：
    ///    全部压暗不可售格相对字亮 &lt;= 0.54 且相对格体 &lt;= 0.64；全部亮起可售格（含深紫 LA-3C）相对字亮 &gt;= 0.67 或格体 &gt;= 0.99；
    ///    以 relLabel &lt; 0.61 &amp;&amp; relBody &lt; 0.90 划分，49/49 零误判、零漏判。
    /// </summary>
    internal static (bool IsDimmed, double RelLabelLum, double RelBodyLum) EvaluateTileDimmedRelative(
        CapturedFrame frame,
        int refWhiteLum,
        double labelLeft,
        double labelTop,
        double labelRight,
        double labelBottom,
        int cellWidth,
        int cellHeight,
        int gridRightLimitPx)
    {
        if (frame.Width <= 0 || frame.Height <= 0 || cellWidth < 8 || cellHeight < 8)
            return (false, 1.0, 1.0);

        int refW = Math.Clamp(refWhiteLum, 130, 255);
        double lw = Math.Max(4.0, labelRight - labelLeft);
        double lh = Math.Max(4.0, labelBottom - labelTop);

        int lx0 = Math.Clamp((int)Math.Round(labelLeft + lw * 0.05), 0, frame.Width - 1);
        int lx1 = Math.Clamp((int)Math.Round(labelRight - lw * 0.05), lx0, frame.Width - 1);
        int ly0 = Math.Clamp((int)Math.Round(labelTop + lh * 0.15), 0, frame.Height - 1);
        int ly1 = Math.Clamp((int)Math.Round(labelBottom - lh * 0.15), ly0, frame.Height - 1);

        var labelLums = new List<int>((lx1 - lx0 + 1) * (ly1 - ly0 + 1));
        for (int y = ly0; y <= ly1; y++)
        {
            int row = y * frame.Width * 4;
            for (int x = lx0; x <= lx1; x++)
            {
                int o = row + x * 4;
                labelLums.Add((frame.Bgra[o] + frame.Bgra[o + 1] + frame.Bgra[o + 2]) / 3);
            }
        }
        int labelP98 = 0;
        if (labelLums.Count > 0)
        {
            labelLums.Sort();
            labelP98 = labelLums[(int)((labelLums.Count - 1) * 0.98)];
        }

        int maxGridX = Math.Clamp(gridRightLimitPx, 0, frame.Width - 1);
        int bx0 = Math.Clamp((int)Math.Round(labelLeft + cellWidth * 0.08), 0, maxGridX);
        int bx1 = Math.Clamp((int)Math.Round(labelLeft + cellWidth * 0.88), bx0, maxGridX);
        int by0 = Math.Clamp((int)Math.Round(Math.Min(labelBottom + 1.0, labelTop + cellHeight * 0.35)), 0, frame.Height - 1);
        int by1 = Math.Clamp((int)Math.Round(labelTop + cellHeight * 0.86), by0, frame.Height - 1);

        int step = Math.Max(1, Math.Min(bx1 - bx0 + 1, by1 - by0 + 1) / 24);
        var bodyLums = new List<int>(((bx1 - bx0) / step + 1) * ((by1 - by0) / step + 1));
        for (int y = by0; y <= by1; y += step)
        {
            int row = y * frame.Width * 4;
            for (int x = bx0; x <= bx1; x += step)
            {
                int o = row + x * 4;
                bodyLums.Add((frame.Bgra[o] + frame.Bgra[o + 1] + frame.Bgra[o + 2]) / 3);
            }
        }
        int bodyP95 = 0;
        if (bodyLums.Count > 0)
        {
            bodyLums.Sort();
            bodyP95 = bodyLums[(int)((bodyLums.Count - 1) * 0.95)];
        }

        double relLabel = (double)labelP98 / refW;
        double relBody = (double)bodyP95 / refW;
        bool isDimmed = relLabel < 0.61 && relBody < 0.90;
        return (isDimmed, relLabel, relBody);
    }

    /// <summary>
    /// 判定交易行「出售」页内一个格子是否被游戏引擎整体压暗（绑定、已磨损或不可上架）。
    /// 保留单格兼容入口（采用 98 分位替代易受单像素噪点干扰的最大值）。
    /// </summary>
    internal static bool IsTileDimmedUnsellable(CapturedFrame frame, int tileLeft, int tileTop, int tileWidth, int tileHeight)
    {
        if (tileWidth < 8 || tileHeight < 8 || frame.Width <= 0 || frame.Height <= 0)
            return false;

        int insetX = Math.Max(1, tileWidth / 12);
        int insetY = Math.Max(1, tileHeight / 12);
        int x0 = Math.Clamp(tileLeft + insetX, 0, frame.Width - 1);
        int y0 = Math.Clamp(tileTop + insetY, 0, frame.Height - 1);
        int x1 = Math.Clamp(tileLeft + tileWidth - 1 - insetX, x0, frame.Width - 1);
        int y1 = Math.Clamp(tileTop + tileHeight - 1 - insetY, y0, frame.Height - 1);

        int step = Math.Max(1, Math.Min(x1 - x0 + 1, y1 - y0 + 1) / 32);
        var lums = new List<int>(((x1 - x0) / step + 1) * ((y1 - y0) / step + 1));
        long sumLum = 0;
        for (int y = y0; y <= y1; y += step)
        {
            int row = y * frame.Width * 4;
            for (int x = x0; x <= x1; x += step)
            {
                int o = row + x * 4;
                int lum = (frame.Bgra[o] + frame.Bgra[o + 1] + frame.Bgra[o + 2]) / 3;
                lums.Add(lum);
                sumLum += lum;
            }
        }
        if (lums.Count == 0) return false;
        lums.Sort();
        int p98 = lums[(int)((lums.Count - 1) * 0.98)];
        double avgLum = (double)sumLum / lums.Count;
        return p98 < 148 || (avgLum < 68.0 && p98 < 162);
    }

    /// <summary>
    /// 估算交易行「出售」页左侧容器栏里存在的所有有效容器（槽位 0 为主仓库，1..N 为实际装备的扩容箱）。
    /// 空槽位背景平滑无图标对比度，自动跳过；适配不同玩家 0~9 个扩容箱配置。
    /// </summary>
    internal static IReadOnlyList<MarketBoxTab> DetectEquippedBoxTabs(CapturedFrame frame)
    {
        var tabs = new List<MarketBoxTab>();
        if (frame.Width <= 0 || frame.Height <= 0) return tabs;

        int halfW = Math.Max(3, (int)Math.Round(frame.Width * 0.008));
        int halfH = Math.Max(3, (int)Math.Round(frame.Height * 0.013));
        int cxPx = Math.Clamp((int)Math.Round(frame.Width * BoxStripCenterXNorm), halfW, frame.Width - 1 - halfW);

        for (int index = 0; index < MaxBoxTabs; index++)
        {
            double cyNorm = BoxSlot0CenterYNorm + index * BoxSlotPitchYNorm;
            if (cyNorm > 0.66) break;
            int cyPx = Math.Clamp((int)Math.Round(frame.Height * cyNorm), halfH, frame.Height - 1 - halfH);

            int minLum = 255, maxLum = 0;
            long sumLum = 0;
            int count = 0;
            for (int y = cyPx - halfH; y <= cyPx + halfH; y++)
            {
                for (int x = cxPx - halfW; x <= cxPx + halfW; x++)
                {
                    int o = (y * frame.Width + x) * 4;
                    int lum = (frame.Bgra[o] + frame.Bgra[o + 1] + frame.Bgra[o + 2]) / 3;
                    if (lum < minLum) minLum = lum;
                    if (lum > maxLum) maxLum = lum;
                    sumLum += lum;
                    count++;
                }
            }
            if (count == 0) continue;
            double avgLum = (double)sumLum / count;
            int contrast = maxLum - minLum;
            bool highlighted = avgLum >= 115.0 && maxLum >= 180;

            // 槽位 0(主仓库)始终有效；后续槽位需具备真实图标对比度才视为已装备的扩容箱。
            if (index == 0 || highlighted || contrast >= 36)
                tabs.Add(new MarketBoxTab(index, BoxStripCenterXNorm, cyNorm, highlighted));
            else if (index >= 1)
                break; // 交易行出售页左侧箱子紧邻排列，首个空白槽位之后不再有已装备箱子
        }
        return tabs;
    }

    internal static bool IsBoxTabHighlighted(CapturedFrame frame, double centerXNorm, double centerYNorm)
    {
        if (frame.Width <= 0 || frame.Height <= 0) return false;
        int halfW = Math.Max(3, (int)Math.Round(frame.Width * 0.008));
        int halfH = Math.Max(3, (int)Math.Round(frame.Height * 0.013));
        int cxPx = Math.Clamp((int)Math.Round(frame.Width * centerXNorm), halfW, frame.Width - 1 - halfW);
        int cyPx = Math.Clamp((int)Math.Round(frame.Height * centerYNorm), halfH, frame.Height - 1 - halfH);

        long sumLum = 0;
        int maxLum = 0;
        int count = 0;
        for (int y = cyPx - halfH; y <= cyPx + halfH; y++)
        {
            for (int x = cxPx - halfW; x <= cxPx + halfW; x++)
            {
                int o = (y * frame.Width + x) * 4;
                int lum = (frame.Bgra[o] + frame.Bgra[o + 1] + frame.Bgra[o + 2]) / 3;
                if (lum > maxLum) maxLum = lum;
                sumLum += lum;
                count++;
            }
        }
        return count > 0 && (double)sumLum / count >= 115.0 && maxLum >= 180;
    }
}
