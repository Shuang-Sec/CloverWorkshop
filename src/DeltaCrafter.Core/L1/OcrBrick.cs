using System.Runtime.InteropServices.WindowsRuntime;
using DeltaCrafter.Core.L0;
using Serilog;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace DeltaCrafter.Core.L1;

/// <summary>一行 OCR 结果。中心坐标为原始帧内的物理像素(已换算回裁剪/缩放前)。</summary>
public sealed record OcrLine(string Text, double CenterX, double CenterY);

public sealed record OcrReadout(string FullText, IReadOnlyList<OcrLine> Lines);

/// <summary>单个 OCR 词框（原始帧物理像素坐标），用于在合并行内精确定位子标签。</summary>
internal sealed record OcrWordBox(string Text, double Left, double Top, double Right, double Bottom);

internal sealed record OcrDetailedReadout(OcrReadout Readout, IReadOnlyList<IReadOnlyList<OcrWordBox>> LineWords);

/// <summary>
/// 双引擎本地离线 OCR 封装：
/// 1) 主引擎：PaddleOCR PP-OCRv5 中文移动版 ONNX（RapidOcrNet + SkiaSharp + ONNX Runtime），
///    彻底解决 Windows 内置 OCR 在游戏彩底白字、亮绿边框按钮、中英混排口径与弹药标签上的频发误读/漏读；
/// 2) 兜底引擎：Windows 内置简体中文 OCR（及可选 en-US 英文 OCR），在模型缺失或异常时自动无缝回退，绝不崩溃；
/// 3) 若主引擎已正常加载，即便精简版 Windows 未安装系统简体中文 OCR 语言包，程序仍可完整运行。
/// </summary>
public sealed class OcrBrick : IDisposable
{
    private readonly RapidOcrEngineBackend? _neural;
    private readonly OcrEngine? _windowsZh;
    private readonly OcrEngine? _windowsEn;
    private readonly ILogger? _log;
    private bool _disposed;

    private OcrBrick(
        RapidOcrEngineBackend? neural,
        OcrEngine? windowsZh,
        OcrEngine? windowsEn,
        string? neuralInitFailureReason,
        ILogger? log)
    {
        _neural = neural;
        _windowsZh = windowsZh;
        _windowsEn = windowsEn;
        NeuralInitFailureReason = neuralInitFailureReason;
        _log = log?.ForContext<OcrBrick>();
    }

    /// <summary>是否正在使用 PP-OCRv5 ONNX 深度学习主引擎。</summary>
    public bool IsNeuralEngineActive => _neural is not null;

    /// <summary>当前生效的 OCR 引擎说明（供启动日志与设置页展示）。</summary>
    public string ActiveEngineName => _neural is not null
        ? "PP-OCRv5 ONNX (本地深度学习)"
        : "Windows 内置 OCR (兼容回退)";

    /// <summary>若深度学习主引擎未能加载，记录原因供诊断；正常加载时为 null。</summary>
    public string? NeuralInitFailureReason { get; }

    internal bool HasEnglishEngine => _windowsEn is not null;

    public static OcrBrick CreateSimplifiedChinese(string? modelsDirectory = null, ILogger? log = null)
    {
        var (neural, neuralErr) = RapidOcrEngineBackend.TryCreate(modelsDirectory);
        var windowsZh = TryCreateWindowsChineseEngine();
        var windowsEn = TryCreateWindowsEnglishEngine();

        if (neural is null && windowsZh is null)
        {
            throw new InvalidOperationException(
                $"本地深度学习 OCR 初始化失败（{neuralErr}），且系统缺少简体中文 OCR 组件：" +
                "请检查程序 Data\\ocr 模型文件完整性，或到 Windows 设置 → 时间和语言 → 语言和区域 → " +
                "中文(简体) → 语言选项安装「光学字符识别」后重启本程序。");
        }

        if (neural is not null)
        {
            log?.Information("OCR 主引擎已加载:{Engine} (模型目录:{Dir}, 系统回退:{HasFallback}, 英文辅助:{HasEn})。",
                "PP-OCRv5 ONNX", neural.ModelsDirectory, windowsZh is not null, windowsEn is not null);
        }
        else
        {
            log?.Warning("PP-OCRv5 ONNX 主引擎未就绪({Reason})，已自动回退到 Windows 内置简体中文 OCR。", neuralErr);
        }

        return new OcrBrick(neural, windowsZh, windowsEn, neuralErr, log);
    }

    /// <summary>仅使用 Windows 内置 OCR（供单元测试回归与离线基线对比）。</summary>
    internal static OcrBrick CreateWindowsOnly(ILogger? log = null)
    {
        var windowsZh = TryCreateWindowsChineseEngine()
            ?? throw new InvalidOperationException("系统缺少简体中文 OCR 组件，无法创建 Windows OCR 基线实例。");
        return new OcrBrick(null, windowsZh, TryCreateWindowsEnglishEngine(), "显式指定 Windows OCR 模式", log);
    }

    private static OcrEngine? TryCreateWindowsChineseEngine()
    {
        try
        {
            var lang = new Language("zh-Hans");
            return OcrEngine.IsLanguageSupported(lang) ? OcrEngine.TryCreateFromLanguage(lang) : null;
        }
        catch
        {
            return null;
        }
    }

    private static OcrEngine? TryCreateWindowsEnglishEngine()
    {
        try
        {
            var enUs = new Language("en-US");
            if (OcrEngine.IsLanguageSupported(enUs))
                return OcrEngine.TryCreateFromLanguage(enUs);
            var anyEn = OcrEngine.AvailableRecognizerLanguages
                .FirstOrDefault(l => l.LanguageTag.StartsWith("en", StringComparison.OrdinalIgnoreCase));
            return anyEn is not null ? OcrEngine.TryCreateFromLanguage(anyEn) : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>识别帧内区域文本。roi 为空表示整帧(诊断用)或已预裁剪帧。</summary>
    public async Task<OcrReadout> ReadAsync(CapturedFrame frame, NRect? roi = null, double upscale = 2.0) =>
        (await ReadDetailedAsync(frame, roi, upscale)).Readout;

    /// <summary>识别帧内区域文本并保留逐词边界框，便于在相邻标签合并为同行时精确定位目标词。</summary>
    internal Task<OcrDetailedReadout> ReadDetailedAsync(CapturedFrame frame, NRect? roi = null, double upscale = 2.0) =>
        ReadDetailedInternalAsync(frame, roi, upscale, denseGrid: false);

    /// <summary>交易行高密度仓库网格专用分带识别入口（主引擎使用收紧 UnClipRatio 的神经网络预设，避免邻格粘连）。</summary>
    internal Task<OcrDetailedReadout> ReadDenseGridDetailedAsync(CapturedFrame frame, NRect roi, double upscale = 1.5) =>
        ReadDetailedInternalAsync(frame, roi, upscale, denseGrid: true);

    /// <summary>
    /// 英文（en-US）辅助 OCR 通道：
    /// 当 Windows OCR 回退或极端小字场景需要纯 ASCII 复核时提供不含汉字脑补的补充识别；
    /// 未安装英文语言包时优雅退回当前主引擎。
    /// </summary>
    internal Task<OcrDetailedReadout> ReadEnglishDetailedAsync(CapturedFrame frame, NRect? roi = null, double upscale = 2.5)
    {
        if (_windowsEn is not null)
            return ReadWithWindowsEngineAsync(_windowsEn, frame, roi, upscale);
        return ReadDetailedAsync(frame, roi, upscale);
    }

    private async Task<OcrDetailedReadout> ReadDetailedInternalAsync(
        CapturedFrame frame, NRect? roi, double upscale, bool denseGrid)
    {
        if (_neural is not null && !_disposed)
        {
            try
            {
                return await Task.Run(() => _neural.ReadDetailed(frame, roi, upscale, denseGrid));
            }
            catch (ObjectDisposedException)
            {
                throw;
            }
            catch (Exception ex) when (_windowsZh is not null)
            {
                _log?.Warning(ex, "PP-OCRv5 单帧推理异常，本次自动回退到 Windows 内置 OCR。");
            }
        }

        if (_windowsZh is not null)
            return await ReadWithWindowsEngineAsync(_windowsZh, frame, roi, upscale);

        return new OcrDetailedReadout(new OcrReadout("", []), []);
    }

    private static async Task<OcrDetailedReadout> ReadWithWindowsEngineAsync(
        OcrEngine engine, CapturedFrame frame, NRect? roi, double upscale)
    {
        var (cx, cy, cw, ch) = roi is null
            ? (0, 0, frame.Width, frame.Height)
            : PixelMapper.ToPixelRect(roi, frame.Width, frame.Height);

        // 实际倍率 = 期望倍率与引擎尺寸上限的较小者;全帧转储时可能 <1(降采样)。
        double maxDim = OcrEngine.MaxImageDimension;
        double s = Math.Min(upscale, Math.Min(maxDim / cw, maxDim / ch));
        int dw = Math.Max(1, (int)(cw * s));
        int dh = Math.Max(1, (int)(ch * s));

        var resampled = NearestResample(frame, cx, cy, cw, ch, dw, dh);
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            resampled.AsBuffer(), BitmapPixelFormat.Bgra8, dw, dh, BitmapAlphaMode.Ignore);
        var result = await engine.RecognizeAsync(bitmap);

        double sx = (double)dw / cw, sy = (double)dh / ch;
        var lines = new List<OcrLine>();
        var lineWords = new List<IReadOnlyList<OcrWordBox>>();
        foreach (var line in result.Lines)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = 0, maxY = 0;
            var words = new List<OcrWordBox>(line.Words.Count);
            foreach (var word in line.Words)
            {
                var r = word.BoundingRect;
                minX = Math.Min(minX, r.X);
                minY = Math.Min(minY, r.Y);
                maxX = Math.Max(maxX, r.X + r.Width);
                maxY = Math.Max(maxY, r.Y + r.Height);
                words.Add(new OcrWordBox(
                    word.Text,
                    cx + r.X / sx,
                    cy + r.Y / sy,
                    cx + (r.X + r.Width) / sx,
                    cy + (r.Y + r.Height) / sy));
            }
            if (minX > maxX) continue; // 无词的空行,丢弃
            lines.Add(new OcrLine(line.Text,
                cx + (minX + maxX) / 2 / sx,
                cy + (minY + maxY) / 2 / sy));
            lineWords.Add(words);
        }
        return new OcrDetailedReadout(
            new OcrReadout(string.Join("\n", lines.Select(l => l.Text)), lines),
            lineWords);
    }

    /// <summary>最近邻重采样(裁剪+缩放一步完成)。保留供 Windows OCR 回退路径与既有单测共用。</summary>
    internal static byte[] NearestResample(CapturedFrame f, int cx, int cy, int cw, int ch, int dw, int dh)
    {
        var dst = new byte[dw * dh * 4];
        var srcPixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(f.Bgra.AsSpan());
        var dstPixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(dst.AsSpan());
        var xMap = new int[dw];
        for (int x = 0; x < dw; x++)
            xMap[x] = cx + (int)((long)x * cw / dw);

        int stride = f.Width;
        for (int y = 0; y < dh; y++)
        {
            int sy = cy + (int)((long)y * ch / dh);
            int srcRow = sy * stride;
            int dstRow = y * dw;
            for (int x = 0; x < dw; x++)
                dstPixels[dstRow + x] = srcPixels[srcRow + xMap[x]];
        }
        return dst;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _neural?.Dispose();
    }
}
