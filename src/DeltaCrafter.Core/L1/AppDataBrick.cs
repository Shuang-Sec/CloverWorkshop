using System.Text;

namespace DeltaCrafter.Core.L1;

/// <summary>
/// 应用数据目录规划(默认 %LocalAppData%\DeltaCrafterFixed，支持 --data-dir 隔离覆盖)。
/// 可变数据一律在此，构建输出目录(Data\)只放默认模板，首次运行复制过来后即以本目录为准。
/// 默认模板缺失说明构建产物不完整，直接抛错终止启动。
/// </summary>
public sealed class AppDataBrick
{
    public const string DefaultSingleInstanceKey = "DeltaCrafterFixed-Main";

    public string Root { get; }

    public AppDataBrick(string? rootOverride = null)
    {
        Root = string.IsNullOrWhiteSpace(rootOverride)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeltaCrafterFixed")
            : Path.GetFullPath(rootOverride.Trim());
    }

    /// <summary>从命令行参数解析可选的 --data-dir &lt;path&gt; 或 --data-dir=&lt;path&gt; 覆盖目录。</summary>
    public static string? ParseDataDirArg(string[]? args)
    {
        if (args is null || args.Length == 0) return null;
        for (int i = 0; i < args.Length; i++)
        {
            string? arg = args[i];
            if (string.IsNullOrWhiteSpace(arg)) continue;
            if (string.Equals(arg, "--data-dir", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Length) return null;
                string next = args[i + 1]?.Trim() ?? "";
                if (next.Length == 0 || next.StartsWith("--", StringComparison.Ordinal))
                    return null;
                return NormalizeDataDirPath(next);
            }
            const string prefix = "--data-dir=";
            if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                string val = arg[prefix.Length..].Trim();
                return val.Length > 0 ? NormalizeDataDirPath(val) : null;
            }
        }
        return null;
    }

    private static string NormalizeDataDirPath(string raw)
    {
        string trimmed = raw.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
            trimmed = trimmed[1..^1].Trim();
        if (trimmed.Length == 0)
            throw new ArgumentException("命令行参数 --data-dir 不能为空路径。");
        if (trimmed.IndexOfAny(Path.GetInvalidPathChars()) >= 0
            || trimmed.IndexOfAny(['*', '?', '<', '>', '|']) >= 0)
            throw new ArgumentException($"命令行参数 --data-dir 包含非法路径字符：{trimmed}");
        return Path.GetFullPath(trimmed);
    }

    /// <summary>根据数据目录返回单实例互斥键；默认目录严格保持 DeltaCrafterFixed-Main 不变。</summary>
    public static string ResolveSingleInstanceKey(string? dataDirOverride)
    {
        if (string.IsNullOrWhiteSpace(dataDirOverride))
            return DefaultSingleInstanceKey;

        string normalized = Path.GetFullPath(dataDirOverride.Trim())
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .ToUpperInvariant();
        ulong hash = 14695981039346656037UL;
        foreach (byte b in Encoding.UTF8.GetBytes(normalized))
        {
            hash ^= b;
            hash *= 1099511628211UL;
        }
        return $"DeltaCrafterFixed-Custom-{hash:x16}";
    }

    public string SettingsPath => Path.Combine(Root, "settings.json");
    public string PlanPath => Path.Combine(Root, "plan.json");
    public string StatePath => Path.Combine(Root, "state.json");
    public string AnchorsPath => Path.Combine(Root, "anchors.json");
    public string ItemsPath => Path.Combine(Root, "items.json");
    public string LogsDir => Path.Combine(Root, "logs");
    public string ShotsDir => Path.Combine(Root, "shots");
    /// <summary>更新安装包下载目录。每次下载前清空,避免误用旧包或半截文件。</summary>
    public string UpdatesDir => Path.Combine(Root, "updates");

    /// <param name="defaultsDir">构建输出中的默认数据目录(exe 旁的 Data\)。</param>
    public void EnsureInitialized(string defaultsDir)
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(ShotsDir);
        CopyDefaultIfMissing(defaultsDir, "anchors.json", AnchorsPath);
        CopyDefaultIfMissing(defaultsDir, "items.json", ItemsPath);
    }

    private static void CopyDefaultIfMissing(string defaultsDir, string fileName, string targetPath)
    {
        if (File.Exists(targetPath)) return;
        string source = Path.Combine(defaultsDir, fileName);
        if (!File.Exists(source))
            throw new FileNotFoundException(
                $"默认数据文件缺失:{source}。构建产物不完整,请重新生成解决方案。", source);
        File.Copy(source, targetPath);
    }
}
