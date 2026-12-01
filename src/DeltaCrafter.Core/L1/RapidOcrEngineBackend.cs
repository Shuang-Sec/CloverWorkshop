using System.Runtime.InteropServices;
using DeltaCrafter.Core.L0;
using RapidOcrNet;
using SkiaSharp;

namespace DeltaCrafter.Core.L1;

/// <summary>
/// 本地离线深度学习 OCR 后端（PaddleOCR PP-OCRv5 中文移动版 ONNX + SkiaSharp + ONNX Runtime）。
/// 设计约束：
/// 1) 100% 本地 CPU 推理，零云端上传、零 Python 运行时依赖；
/// 2) 面向正置游戏 UI 关闭 180° 方向分类（DoAngle = false），省去约 20% 延迟并避免短词误翻转；
/// 3) 保留 48px 检测留白（Padding = 48）以匹配 PP-OCRv5 DBNet 感受野，确保小按钮与窄行不被边界截断；
/// 4) 通过 SkiaSharp 线性重采样（SKAlphaType.Opaque）忽略 GDI 截屏可能产生的零 Alpha 通道；
/// 5) 推理会话加锁保证多线程调用安全，资源在 Dispose 时完整释放。
/// </summary>
internal sealed class RapidOcrEngineBackend : IDisposable
{
    internal const string DetModelFileName = "ch_PP-OCRv5_det_mobile.onnx";
    internal const string ClsModelFileName = "ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx";
    internal const string RecModelFileName = "ch_PP-OCRv5_rec_mobile.onnx";
    internal const string KeysFileName = "ppocrv5_dict.txt";

    private const int StandardMaxSidePx = 1440;
    private const int FullFrameMaxSidePx = 1600;
    private const int DenseGridTargetWidthPx = 1120;
    private const int DenseGridMaxSidePx = 1600;

    /// <summary>常规游戏 ROI（按钮、弹窗、标题、倒计时、槽位、配方列表）标定参数。</summary>
    internal static readonly RapidOcrOptions StandardOptions = RapidOcrOptions.Default with
    {
        DoAngle = false,
        Padding = 48,
        ImgResize = 1280,
        BoxThresh = 0.25f,
        BoxScoreThresh = 0.40f,
        UnClipRatio = 1.55f,
        TextScore = 0.30f,
        ReturnWordBox = true,
    };

    /// <summary>交易行高密度仓库网格分带扫描参数：适当收紧 UnClipRatio 避免相邻格子标签粘连。</summary>
    internal static readonly RapidOcrOptions DenseGridOptions = RapidOcrOptions.Default with
    {
        DoAngle = false,
        Padding = 32,
        ImgResize = 1440,
        BoxThresh = 0.22f,
        BoxScoreThresh = 0.35f,
        UnClipRatio = 1.45f,
        TextScore = 0.25f,
        ReturnWordBox = true,
    };

    private readonly RapidOcr _ocr;
    private readonly object _inferGate = new();
    private bool _disposed;

    private RapidOcrEngineBackend(RapidOcr ocr, string modelsDirectory)
    {
        _ocr = ocr;
        ModelsDirectory = modelsDirectory;
    }

    internal string ModelsDirectory { get; }

    internal static string DefaultModelsDirectory =>
        Path.Combine(AppContext.BaseDirectory, "Data", "ocr");

    internal static (RapidOcrEngineBackend? Backend, string? FailureReason) TryCreate(string? modelsDirectory = null)
    {
        string dir = string.IsNullOrWhiteSpace(modelsDirectory) ? DefaultModelsDirectory : modelsDirectory;
        string detPath = Path.Combine(dir, DetModelFileName);
        string clsPath = Path.Combine(dir, ClsModelFileName);
        string recPath = Path.Combine(dir, RecModelFileName);
        string keysPath = Path.Combine(dir, KeysFileName);

        var missing = new[] { detPath, clsPath, recPath, keysPath }
            .Where(p => !File.Exists(p))
            .Select(Path.GetFileName)
            .ToArray();
        if (missing.Length > 0)
            return (null, $"缺少 PP-OCRv5 模型文件({string.Join(", ", missing)})，目录:{dir}");

        RapidOcr? ocr = null;
        try
        {
            ocr = new RapidOcr();
            var modelSet = RapidOcrModelSet.PPOCRv5Latin with
            {
                DetModelPath = detPath,
                ClsModelPath = clsPath,
                RecModelPath = recPath,
                KeysPath = keysPath,
            };
            int threads = Math.Clamp(Environment.ProcessorCount / 2, 2, 4);
            using var sessionOptions = RapidOcr.GetDefaultSessionOptions(threads);
            ocr.InitModels(modelSet, sessionOptions);
            return (new RapidOcrEngineBackend(ocr, dir), null);
        }
        catch (Exception ex)
        {
            ocr?.Dispose();
            return (null, $"PP-OCRv5 ONNX 初始化失败:{ex.Message}");
        }
    }

    internal OcrDetailedReadout ReadDetailed(CapturedFrame frame, NRect? roi, double upscale, bool denseGrid = false)
    {
        var (cx, cy, cw, ch) = roi is null
            ? (0, 0, frame.Width, frame.Height)
            : PixelMapper.ToPixelRect(roi, frame.Width, frame.Height);

        if (cw <= 0 || ch <= 0 || frame.Width <= 0 || frame.Height <= 0)
            return new OcrDetailedReadout(new OcrReadout("", []), []);

        double effectiveScale = ComputeEffectiveScale(cw, ch, roi is null, upscale, denseGrid);
        int dw = Math.Max(1, (int)Math.Round(cw * effectiveScale));
        int dh = Math.Max(1, (int)Math.Round(ch * effectiveScale));

        using var inputBitmap = CropAndResizeBgra(frame, cx, cy, cw, ch, dw, dh);
        var options = denseGrid ? DenseGridOptions : StandardOptions;

        OcrResult result;
        lock (_inferGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            result = _ocr.Detect(inputBitmap, options);
        }

        double sx = (double)dw / cw;
        double sy = (double)dh / ch;
        return ConvertResult(result, cx, cy, cw, ch, sx, sy);
    }

    internal static double ComputeEffectiveScale(int cropWidth, int cropHeight, bool isFullFrameOrPreCropped, double requestedUpscale, bool denseGrid)
    {
        double scale = requestedUpscale > 0 ? requestedUpscale : 1.0;
        int maxSide = Math.Max(cropWidth, cropHeight);
        if (maxSide <= 0) return 1.0;

        if (denseGrid)
        {
            // 高密度仓库网格：窄图（如 1080p/预览图）适度放大至 ~1120px 宽，1440p 原图保持 1.35x~1.5x 清晰字高。
            double target = cropWidth < DenseGridTargetWidthPx
                ? Math.Clamp((double)DenseGridTargetWidthPx / cropWidth, 1.0, 3.0)
                : Math.Clamp(scale, 1.0, 1.5);
            return Math.Min(target, (double)DenseGridMaxSidePx / maxSide);
        }

        int cap = isFullFrameOrPreCropped ? FullFrameMaxSidePx : StandardMaxSidePx;
        return Math.Min(scale, (double)cap / maxSide);
    }

    private static SKBitmap CropAndResizeBgra(CapturedFrame frame, int cx, int cy, int cw, int ch, int dw, int dh)
    {
        byte[] cropped = new byte[cw * ch * 4];
        int srcStride = frame.Width * 4;
        int dstStride = cw * 4;
        for (int row = 0; row < ch; row++)
        {
            Buffer.BlockCopy(frame.Bgra, (cy + row) * srcStride + cx * 4, cropped, row * dstStride, dstStride);
        }
        // Windows GDI BitBlt/GetDIBits 在部分显卡驱动下会将 BGRA32 的 Alpha 字节填为 0；
        // SkiaSharp 的 SKAlphaType.Opaque 契约要求源像素 Alpha 必须为 255，显式归一化避免缩放/补边时画面变黑。
        for (int i = 3; i < cropped.Length; i += 4)
            cropped[i] = 255;

        var srcBmp = new SKBitmap(cw, ch, SKColorType.Bgra8888, SKAlphaType.Opaque);
        Marshal.Copy(cropped, 0, srcBmp.GetPixels(), cropped.Length);

        if (dw == cw && dh == ch)
            return srcBmp;

        try
        {
            var dstBmp = new SKBitmap(dw, dh, SKColorType.Bgra8888, SKAlphaType.Opaque);
            using var canvas = new SKCanvas(dstBmp);
            using var img = SKImage.FromBitmap(srcBmp);
            using var paint = new SKPaint { IsAntialias = true };
            canvas.DrawImage(
                img,
                new SKRect(0, 0, cw, ch),
                new SKRect(0, 0, dw, dh),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None),
                paint);
            return dstBmp;
        }
        finally
        {
            srcBmp.Dispose();
        }
    }

    private static OcrDetailedReadout ConvertResult(
        OcrResult result, int cx, int cy, int cw, int ch, double sx, double sy)
    {
        var blocks = result.TextBlocks;
        if (blocks is null || blocks.Length == 0)
            return new OcrDetailedReadout(new OcrReadout("", []), []);

        var lines = new List<OcrLine>(blocks.Length);
        var lineWords = new List<IReadOnlyList<OcrWordBox>>(blocks.Length);

        foreach (var block in blocks)
        {
            string text = CjkSimplifiedNormalizer.ToSimplified(
                CjkSimplifiedNormalizer.StripFormatCharacters(block.Text)).Trim();
            if (text.Length == 0 || block.BoxPoints is not { Length: >= 4 } pts)
                continue;

            var (bLeft, bTop, bRight, bBottom) = MapPolygonToFrameRect(pts, cx, cy, cw, ch, sx, sy);
            if (bRight <= bLeft || bBottom <= bTop)
                continue;

            var words = new List<OcrWordBox>();
            if (block.WordResults is { Length: > 0 } wordResults)
            {
                foreach (var w in wordResults)
                {
                    string wt = CjkSimplifiedNormalizer.ToSimplified(
                        CjkSimplifiedNormalizer.StripFormatCharacters(w.Text));
                    if (wt.Length == 0 || w.BoxPoints is not { Length: >= 4 } wPts)
                        continue;
                    var (wl, wtTop, wr, wb) = MapPolygonToFrameRect(wPts, cx, cy, cw, ch, sx, sy);
                    if (wr <= wl) wr = Math.Min(cx + cw, wl + 1.0);
                    if (wb <= wtTop) wb = Math.Min(cy + ch, wtTop + 1.0);
                    words.Add(new OcrWordBox(wt, wl, wtTop, wr, wb));
                }
            }

            if (words.Count == 0)
                words.Add(new OcrWordBox(text, bLeft, bTop, bRight, bBottom));

            lines.Add(new OcrLine(text, (bLeft + bRight) / 2.0, (bTop + bBottom) / 2.0));
            lineWords.Add(words);
        }

        return new OcrDetailedReadout(
            new OcrReadout(string.Join("\n", lines.Select(l => l.Text)), lines),
            lineWords);
    }

    private static (double Left, double Top, double Right, double Bottom) MapPolygonToFrameRect(
        SKPointI[] pts, int cx, int cy, int cw, int ch, double sx, double sy)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        for (int i = 0; i < pts.Length; i++)
        {
            int px = pts[i].X;
            int py = pts[i].Y;
            if (px < minX) minX = px;
            if (py < minY) minY = py;
            if (px > maxX) maxX = px;
            if (py > maxY) maxY = py;
        }

        double left = Math.Clamp(cx + minX / sx, cx, cx + cw);
        double top = Math.Clamp(cy + minY / sy, cy, cy + ch);
        double right = Math.Clamp(cx + maxX / sx, cx, cx + cw);
        double bottom = Math.Clamp(cy + maxY / sy, cy, cy + ch);
        return (left, top, right, bottom);
    }

    public void Dispose()
    {
        lock (_inferGate)
        {
            if (_disposed) return;
            _disposed = true;
            _ocr.Dispose();
        }
    }
}
