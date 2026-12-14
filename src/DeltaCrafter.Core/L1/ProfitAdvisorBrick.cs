using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using DeltaCrafter.Core.L0;

namespace DeltaCrafter.Core.L1;

/// <summary>利润行情抓取策略与可选数据源参数快照。</summary>
public sealed record ProfitSourceOptions(
    ProfitSourceMode Mode = ProfitSourceMode.Auto,
    string CustomMirrorUrl = "",
    string OrziceApiToken = "",
    int OrziceFacilityLevel = 3)
{
    public static ProfitSourceOptions Default { get; } = new();

    public static ProfitSourceOptions FromSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new(
            settings.ProfitSourceMode,
            settings.ProfitCustomMirrorUrl ?? "",
            settings.OrziceApiToken ?? "",
            Math.Clamp(settings.OrziceFacilityLevel, 1, 3));
    }
}

/// <summary>
/// 读取特勤处四个设施的时利润/总利润推荐排名：
/// 默认读取 DFMInfo 公开接口（及可选自定义兼容镜像），失败时可自动或手动切换至
/// 已配置的三角洲数据帝；未填 Token 时，自动模式在网络故障后可读取鼠鼠工具公开榜。
/// </summary>
public sealed partial class ProfitAdvisorBrick
{
    private const string PrimaryHost = "dfapi1.eleven.icu";
    private const string BackupHost = "dfapi.eleven.icu";
    private const string PrimaryBaseUrl = "https://" + PrimaryHost;
    private const string BackupBaseUrl = "https://" + BackupHost;
    private const string OrziceBaseUrl = "https://orzice.com/workApi";
    private const string OrziceSourceLabel = "orzice.com/workApi";
    private static readonly TimeSpan MaxSourceAge = TimeSpan.FromHours(3);

    /// <summary>推荐分组内的网站设施键 → 本项目设施键。四个键必须全部出现。</summary>
    private static readonly (string Key, FacilityKey Facility)[] FacilityMap =
    [
        ("tech", FacilityKey.TechCenter),
        ("workbench", FacilityKey.Workbench),
        ("pharmacy", FacilityKey.PharmacyLab),
        ("armory", FacilityKey.ArmorStation),
    ];

    /// <summary>三角洲数据帝 manufacturePro 接口的 t 参数 → 本项目设施键。</summary>
    private static readonly (int TypeId, FacilityKey Facility)[] OrziceFacilityMap =
    [
        (1, FacilityKey.TechCenter),
        (2, FacilityKey.Workbench),
        (3, FacilityKey.PharmacyLab),
        (4, FacilityKey.ArmorStation),
    ];

    private readonly TimeSpan _timeout;
    private readonly Func<HttpMessageHandler>? _handlerFactory;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<ProfitSourceOptions> _optionsProvider;

    public ProfitAdvisorBrick()
        : this(TimeSpan.FromSeconds(20), handlerFactory: null, delay: null, optionsProvider: null) { }

    public ProfitAdvisorBrick(Func<ProfitSourceOptions> optionsProvider)
        : this(TimeSpan.FromSeconds(20), handlerFactory: null, delay: null, optionsProvider: optionsProvider) { }

    /// <summary>测试可替换传输、等待时间与数据源选项，以复现 429、超时、多源故障转移与 Token 脱敏。</summary>
    internal ProfitAdvisorBrick(TimeSpan timeout, Func<HttpMessageHandler>? handlerFactory,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        Func<ProfitSourceOptions>? optionsProvider = null)
    {
        _timeout = timeout;
        _handlerFactory = handlerFactory;
        _delay = delay ?? Task.Delay;
        _optionsProvider = optionsProvider ?? (() => ProfitSourceOptions.Default);
    }

    public async Task<ProfitRecommendationSet> FetchRecommendationsAsync(CancellationToken ct) =>
        (await FetchSnapshotAsync(ct)).Recommendations;

    /// <summary>按当前数据源策略读取四个工位的完整行情快照，并对所有失败路径聚合诊断与脱敏。</summary>
    internal async Task<ProfitMarketSnapshot> FetchSnapshotAsync(CancellationToken ct)
    {
        var options = _optionsProvider();
        using var handler = _handlerFactory?.Invoke()
            ?? new HttpClientHandler
            {
                UseCookies = false, AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
            };
        using var http = new HttpClient(handler, disposeHandler: false)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };

        if (options.Mode == ProfitSourceMode.OrziceOnly)
            return await FetchOrziceAsync(http, options, ct);

        var failures = new List<string>();
        try
        {
            return await FetchDfmInfoAsync(http, options, failures, ct);
        }
        catch (Exception dfmEx) when (dfmEx is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            if (options.Mode != ProfitSourceMode.Auto)
                throw;

            // 未配置替代接口时，仅在网络/源站故障后读公开榜；限流与数据校验失败不扩大请求。
            if (string.IsNullOrWhiteSpace(options.OrziceApiToken))
            {
                if (!IsTransientDfmFailure(dfmEx)) throw;
                try
                {
                    return await FetchPublicBoardAsync(http, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    failures.Add($"shushu.fan：{TrimTrailingSentencePunctuation(ex.Message)}");
                    throw BuildAggregatedException(failures, ex);
                }
            }

            if (failures.Count == 0)
                failures.Add(TrimTrailingSentencePunctuation(dfmEx.Message));

            try
            {
                return await FetchOrziceAsync(http, options, ct);
            }
            catch (Exception orziceEx) when (orziceEx is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                failures.Add($"三角洲数据帝：{TrimTrailingSentencePunctuation(SanitizeErrorMessage(orziceEx.Message, options.OrziceApiToken))}");
                throw BuildAggregatedException(failures, orziceEx, options.OrziceApiToken);
            }
        }
    }

    /// <summary>校验并规范化可选的自定义 DFMInfo 兼容 HTTPS 镜像基地址。</summary>
    public static bool TryNormalizeCustomMirrorBaseUrl(
        string? raw, out string normalizedBaseUrl, out string displayHost, out string error)
    {
        normalizedBaseUrl = "";
        displayHost = "";
        error = "";

        string trimmed = raw?.Trim() ?? "";
        if (trimmed.Length == 0)
            return false;

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            error = "自定义镜像地址格式无效，请填写完整的 https:// 地址。";
            return false;
        }
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            error = "自定义镜像仅支持安全的 https:// 协议。";
            return false;
        }
        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            error = "自定义镜像地址不得包含用户名或密码信息。";
            return false;
        }
        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            error = "自定义镜像请填写基础域名或路径前缀，不要附带查询参数或锚点。";
            return false;
        }

        string path = uri.AbsolutePath.TrimEnd('/');
        normalizedBaseUrl = $"https://{uri.Authority}{path}";
        displayHost = path.Length > 0 ? $"{uri.Authority}{path}" : uri.Authority;
        return true;
    }

    private async Task<ProfitMarketSnapshot> FetchDfmInfoAsync(
        HttpClient http, ProfitSourceOptions options, List<string> failures, CancellationToken ct)
    {
        bool triedPrimary = false;
        bool triedBackup = false;

        if (!string.IsNullOrWhiteSpace(options.CustomMirrorUrl))
        {
            if (!TryNormalizeCustomMirrorBaseUrl(options.CustomMirrorUrl,
                out string customBase, out string customDisplay, out string validationError))
            {
                throw new InvalidOperationException(validationError);
            }

            triedPrimary = string.Equals(customBase, PrimaryBaseUrl, StringComparison.OrdinalIgnoreCase);
            triedBackup = string.Equals(customBase, BackupBaseUrl, StringComparison.OrdinalIgnoreCase);

            try
            {
                return await FetchDfmHostWith429RetryAsync(http, customBase, customDisplay, ct);
            }
            catch (Exception mirrorEx) when (mirrorEx is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                failures.Add($"自定义镜像（{customDisplay}）：{TrimTrailingSentencePunctuation(mirrorEx.Message)}");
                await _delay(TimeSpan.FromSeconds(2), ct);
            }
        }

        if (!triedPrimary)
        {
            try
            {
                return await FetchDfmEndpointPairAsync(http, PrimaryBaseUrl, PrimaryHost, ct);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests)
            {
                // 限流属于同一服务，等待后只重试原地址。
                try
                {
                    await _delay(TimeSpan.FromSeconds(20), ct);
                    return await FetchDfmEndpointPairAsync(http, PrimaryBaseUrl, PrimaryHost, ct);
                }
                catch (Exception retryEx) when (retryEx is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    failures.Add($"主站：{TrimTrailingSentencePunctuation(retryEx.Message)}");
                    if (failures.Count == 1)
                        throw;
                    throw BuildAggregatedException(failures, retryEx);
                }
            }
            catch (Exception ex) when (IsTransientDfmFailure(ex))
            {
                failures.Add($"主站：{TrimTrailingSentencePunctuation(ex.Message)}");
                if (!triedBackup)
                {
                    await _delay(TimeSpan.FromSeconds(2), ct);
                    return await TryBackupDfmHostAsync(http, failures, ct);
                }
                throw BuildAggregatedException(failures, ex);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                failures.Add($"主站：{TrimTrailingSentencePunctuation(ex.Message)}");
                if (failures.Count == 1)
                    throw;
                throw BuildAggregatedException(failures, ex);
            }
        }

        if (!triedBackup)
            return await TryBackupDfmHostAsync(http, failures, ct);

        throw new InvalidOperationException(string.Join("；", failures) + "。");
    }

    private async Task<ProfitMarketSnapshot> TryBackupDfmHostAsync(
        HttpClient http, List<string> failures, CancellationToken ct)
    {
        try
        {
            return await FetchDfmEndpointPairAsync(http, BackupBaseUrl, BackupHost, ct);
        }
        catch (Exception backupEx) when (backupEx is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            failures.Add($"备站：{TrimTrailingSentencePunctuation(backupEx.Message)}");
            throw BuildAggregatedException(failures, backupEx);
        }
    }

    private async Task<ProfitMarketSnapshot> FetchDfmHostWith429RetryAsync(
        HttpClient http, string baseUrl, string displayHost, CancellationToken ct)
    {
        try
        {
            return await FetchDfmEndpointPairAsync(http, baseUrl, displayHost, ct);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests)
        {
            await _delay(TimeSpan.FromSeconds(20), ct);
            return await FetchDfmEndpointPairAsync(http, baseUrl, displayHost, ct);
        }
    }

    private static bool IsTransientDfmFailure(Exception ex) =>
        ex is TimeoutException ||
        (ex is HttpRequestException httpError &&
         (httpError.StatusCode is null || (int)httpError.StatusCode.Value >= 500));

    private async Task<ProfitMarketSnapshot> FetchDfmEndpointPairAsync(
        HttpClient http, string baseUrl, string displayHost, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(_timeout);
        try
        {
            using var status = await GetDfmJsonAsync(http, baseUrl, displayHost, "/status", cts.Token);
            var updatedAt = ParseSourceUpdatedAt(status.RootElement, DateTimeOffset.UtcNow);
            using var data = await GetDfmJsonAsync(http, baseUrl, displayHost, "/getOVData", cts.Token);
            return new ProfitMarketSnapshot(
                ParseOverviewData(data.RootElement), updatedAt, DateTimeOffset.UtcNow, displayHost);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"行情接口 {displayHost} 在 {_timeout.TotalSeconds:0} 秒内没有响应。");
        }
    }

    private static async Task<JsonDocument> GetDfmJsonAsync(
        HttpClient http, string baseUrl, string displayHost, string path, CancellationToken ct)
    {
        using var response = await http.GetAsync($"{baseUrl}{path}",
            HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"行情接口 {displayHost}{path} 返回 {FormatHttpStatus(response.StatusCode)}。",
                null, response.StatusCode);

        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"行情接口 {displayHost}{path} 未返回有效 JSON。", ex);
        }
    }

    private async Task<ProfitMarketSnapshot> FetchOrziceAsync(
        HttpClient http, ProfitSourceOptions options, CancellationToken ct)
    {
        string token = options.OrziceApiToken?.Trim() ?? "";
        if (token.Length == 0)
            throw new InvalidOperationException("已选择「仅三角洲数据帝」行情源，请先在工坊设置中填写有效的 API Token。");

        int level = Math.Clamp(options.OrziceFacilityLevel, 1, 3);
        var totals = new List<ProfitRecommendation>(OrziceFacilityMap.Length);
        var hourlies = new List<ProfitRecommendation>(OrziceFacilityMap.Length);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(_timeout);
        try
        {
            foreach (var (typeId, facility) in OrziceFacilityMap)
            {
                using var doc = await GetOrziceFacilityJsonAsync(http, typeId, level, token, facility, cts.Token);
                var (total, hourly) = ParseOrziceManufactureData(facility, doc.RootElement, level);
                totals.Add(total);
                hourlies.Add(hourly);
            }

            var now = DateTimeOffset.UtcNow;
            return new ProfitMarketSnapshot(
                new ProfitRecommendationSet(totals.AsReadOnly(), hourlies.AsReadOnly()),
                now, now, OrziceSourceLabel);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"三角洲数据帝接口在 {_timeout.TotalSeconds:0} 秒内没有响应。");
        }
        catch (HttpRequestException ex) when (!ct.IsCancellationRequested)
        {
            string clean = SanitizeErrorMessage(ex.Message, token);
            if (clean == ex.Message) throw;
            throw new HttpRequestException(clean, ex, ex.StatusCode);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            string clean = SanitizeErrorMessage(ex.Message, token);
            if (clean == ex.Message) throw;
            throw new InvalidOperationException(clean, ex);
        }
    }

    private static async Task<JsonDocument> GetOrziceFacilityJsonAsync(
        HttpClient http, int typeId, int level, string token, FacilityKey facility, CancellationToken ct)
    {
        string url = $"{OrziceBaseUrl}/v1/sjz_api/manufacturePro?t={typeId}&l={level}&token={Uri.EscapeDataString(token)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", "CloverWorkshop/0.6.2");

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            throw new HttpRequestException(
                "三角洲数据帝接口返回 HTTP 404（无权限访问，请检查 API Token 是否正确以及是否已开通「特勤处制造利润 Pro」服务）。",
                null, HttpStatusCode.NotFound);
        }
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"三角洲数据帝接口（{FacilityKeys.DisplayName(facility)}）返回 {FormatHttpStatus(response.StatusCode)}。",
                null, response.StatusCode);
        }

        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"三角洲数据帝接口（{FacilityKeys.DisplayName(facility)}）未返回有效 JSON。", ex);
        }
    }

    /// <summary>
    /// 解析三角洲数据帝 /v1/sjz_api/manufacturePro 单工位数组响应，
    /// 分别按净收益 price（单次总利润）与 price_hour（每小时利润）选出最高条目。
    /// </summary>
    internal static (ProfitRecommendation Total, ProfitRecommendation Hourly) ParseOrziceManufactureData(
        FacilityKey facility, JsonElement root, int facilityLevel = 3)
    {
        string facilityName = FacilityKeys.DisplayName(facility);
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException($"三角洲数据帝「{facilityName}」返回结构无效。");

        if (!root.TryGetProperty("code", out var codeProp)
            || codeProp.ValueKind != JsonValueKind.Number
            || !codeProp.TryGetInt32(out int code))
            throw new InvalidOperationException($"三角洲数据帝「{facilityName}」缺少 code 字段，数据结构可能已变化。");

        if (code != 0)
        {
            string msg = ReadFirstString(root, "msg", "message");
            string reason = msg.Length > 0 ? $"：{msg}" : "";
            throw new InvalidOperationException($"三角洲数据帝「{facilityName}」返回错误（code={code}）{reason}。");
        }

        if (!root.TryGetProperty("data", out var dataProp) || dataProp.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException($"三角洲数据帝「{facilityName}」缺少 data 列表字段。");

        int effectiveLevel = Math.Clamp(facilityLevel, 1, 3);
        string? bestTotalName = null;
        double bestTotalPrice = double.NegativeInfinity;
        double bestTotalTieHourly = double.NegativeInfinity;

        string? bestHourlyName = null;
        double bestHourlyPrice = double.NegativeInfinity;
        double bestHourlyTieTotal = double.NegativeInfinity;

        foreach (var entry in dataProp.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object) continue;
            if (entry.TryGetProperty("isGet", out var isGetProp)
                && isGetProp.ValueKind == JsonValueKind.Number
                && isGetProp.TryGetInt32(out int isGet)
                && isGet != 1)
                continue;

            if (entry.TryGetProperty("unlockLevel", out var unlockProp)
                && unlockProp.ValueKind == JsonValueKind.Number
                && unlockProp.TryGetInt32(out int unlockLevel)
                && unlockLevel > effectiveLevel)
                continue;

            if (!entry.TryGetProperty("name", out var nameProp) || nameProp.ValueKind != JsonValueKind.String)
                continue;
            string itemName = CjkSimplifiedNormalizer.StripFormatCharacters(nameProp.GetString()).Trim();
            if (itemName.Length == 0) continue;

            if (!entry.TryGetProperty("price", out var priceProp)
                || priceProp.ValueKind != JsonValueKind.Number
                || !priceProp.TryGetDouble(out double totalProfit)
                || !double.IsFinite(totalProfit))
                continue;

            if (!entry.TryGetProperty("price_hour", out var hourlyProp)
                || hourlyProp.ValueKind != JsonValueKind.Number
                || !hourlyProp.TryGetDouble(out double hourlyProfit)
                || !double.IsFinite(hourlyProfit))
                continue;

            if (totalProfit > bestTotalPrice || (totalProfit == bestTotalPrice && hourlyProfit > bestTotalTieHourly))
            {
                bestTotalName = itemName;
                bestTotalPrice = totalProfit;
                bestTotalTieHourly = hourlyProfit;
            }

            if (hourlyProfit > bestHourlyPrice || (hourlyProfit == bestHourlyPrice && totalProfit > bestHourlyTieTotal))
            {
                bestHourlyName = itemName;
                bestHourlyPrice = hourlyProfit;
                bestHourlyTieTotal = totalProfit;
            }
        }

        if (bestTotalName is null || bestHourlyName is null)
            throw new InvalidOperationException($"三角洲数据帝「{facilityName}」（等级 {effectiveLevel}）没有可用的已收录行情条目。");

        return (
            new ProfitRecommendation(facility, bestTotalName, bestTotalPrice),
            new ProfitRecommendation(facility, bestHourlyName, bestHourlyPrice));
    }

    private static string ReadFirstString(JsonElement obj, string firstKey, string secondKey)
    {
        if (obj.TryGetProperty(firstKey, out var first) && first.ValueKind == JsonValueKind.String)
        {
            string s = (first.GetString() ?? "").Trim();
            if (s.Length > 0) return s;
        }
        if (obj.TryGetProperty(secondKey, out var second) && second.ValueKind == JsonValueKind.String)
            return (second.GetString() ?? "").Trim();
        return "";
    }

    internal static string SanitizeErrorMessage(string? message, string? secretToken)
    {
        if (string.IsNullOrEmpty(message))
            return "";

        string sanitized = message;
        if (!string.IsNullOrWhiteSpace(secretToken))
        {
            string trimmed = secretToken.Trim();
            sanitized = sanitized.Replace(trimmed, "***", StringComparison.Ordinal);
            string escaped = Uri.EscapeDataString(trimmed);
            if (!string.IsNullOrEmpty(escaped))
                sanitized = sanitized.Replace(escaped, "***", StringComparison.Ordinal);
        }

        return TokenQueryRegex().Replace(sanitized, "${prefix}***");
    }

    [GeneratedRegex(@"(?<prefix>(?:\?|&)token=)[^&\s""'；;，,。]+", RegexOptions.IgnoreCase)]
    private static partial Regex TokenQueryRegex();

    private static Exception BuildAggregatedException(
        IReadOnlyList<string> failures, Exception lastException, string? secretToken = null)
    {
        var cleanParts = failures
            .Select(f => TrimTrailingSentencePunctuation(SanitizeErrorMessage(f, secretToken)))
            .Where(f => f.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        string combined = cleanParts.Length > 0
            ? string.Join("；", cleanParts) + "。"
            : SanitizeErrorMessage(lastException.Message, secretToken);

        return lastException switch
        {
            TimeoutException => new TimeoutException(combined, lastException),
            HttpRequestException hre => new HttpRequestException(combined, hre, hre.StatusCode),
            _ => new InvalidOperationException(combined, lastException),
        };
    }

    private static string FormatHttpStatus(HttpStatusCode code) => (int)code switch
    {
        522 => "HTTP 522（源站连接超时）",
        524 => "HTTP 524（源站响应超时）",
        _ => $"HTTP {(int)code}",
    };

    private static string TrimTrailingSentencePunctuation(string? text) =>
        (text ?? "").Trim().TrimEnd('。', ';', '；');

    private static DateTimeOffset ParseSourceUpdatedAt(JsonElement status, DateTimeOffset now)
    {
        if (status.ValueKind != JsonValueKind.Object
            || !status.TryGetProperty("status", out var result) || result.ValueKind != JsonValueKind.String
            || result.GetString() != "success"
            || !status.TryGetProperty("has_data", out var hasData) || hasData.ValueKind != JsonValueKind.True
            || !status.TryGetProperty("last_update", out var stamp) || stamp.ValueKind != JsonValueKind.Number
            || !stamp.TryGetDouble(out double seconds) || !double.IsFinite(seconds) || seconds <= 0
            || seconds > now.AddMinutes(5).ToUnixTimeSeconds())
            throw new InvalidOperationException("行情站点没有提供有效的更新时间或可用数据。");

        var updatedAt = DateTimeOffset.FromUnixTimeSeconds((long)seconds);
        if (now - updatedAt > MaxSourceAge)
            throw new InvalidOperationException($"行情源数据已过期（上游 {updatedAt.ToLocalTime():MM-dd HH:mm} 更新）。");
        return updatedAt;
    }

    /// <summary>
    /// 解析 getOVData 的两套设施摘要:spData 是单次总利润最高,
    /// sphData 是每小时利润最高。两套对象的 profit 字段分别承载对应口径,
    /// 且推荐物品可以不同。任一分组缺设施或字段即拒绝整批数据。
    /// </summary>
    internal static ProfitRecommendationSet ParseOverviewData(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("推荐数据缺少 data 字段,站点数据结构可能已变化。");

        var total = ParseRecommendationGroup(data, "spData", "总利润");
        var hourly = ParseRecommendationGroup(data, "sphData", "每小时利润");
        return new ProfitRecommendationSet(total, hourly);
    }

    private static IReadOnlyList<ProfitRecommendation> ParseRecommendationGroup(
        JsonElement data, string groupName, string metricName)
    {
        if (!data.TryGetProperty(groupName, out var group)
            || group.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException(
                $"推荐数据缺少 {groupName}({metricName})字段,站点数据结构可能已变化。");

        var result = new List<ProfitRecommendation>(FacilityMap.Length);
        foreach (var (key, facility) in FacilityMap)
        {
            if (!group.TryGetProperty(key, out var entry) || entry.ValueKind != JsonValueKind.Object)
                throw new InvalidOperationException(
                    $"{metricName}推荐缺少设施「{FacilityKeys.DisplayName(facility)}」({key}),拒绝按残缺数据改计划。");
            string itemName = entry.TryGetProperty("itemName", out var n) && n.ValueKind == JsonValueKind.String
                ? CjkSimplifiedNormalizer.StripFormatCharacters(n.GetString()).Trim() : "";
            if (itemName.Length == 0)
                throw new InvalidOperationException(
                    $"{metricName}推荐中「{FacilityKeys.DisplayName(facility)}」缺少物品名,站点数据结构可能已变化。");

            if (!entry.TryGetProperty("profit", out var p) || p.ValueKind != JsonValueKind.Number
                || !p.TryGetDouble(out double profit) || !double.IsFinite(profit))
                throw new InvalidOperationException(
                    $"{metricName}推荐中「{FacilityKeys.DisplayName(facility)}」缺少数值 profit 字段,站点数据结构可能已变化。");

            result.Add(new ProfitRecommendation(facility, itemName, profit));
        }
        return result.AsReadOnly();
    }
}
