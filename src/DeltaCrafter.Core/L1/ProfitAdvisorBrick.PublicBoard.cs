using System.Globalization;
using System.Text;
using System.Text.Json;
using DeltaCrafter.Core.L0;

namespace DeltaCrafter.Core.L1;

public sealed partial class ProfitAdvisorBrick
{
    private async Task<ProfitMarketSnapshot> FetchPublicBoardAsync(HttpClient http, CancellationToken ct)
    {
        try
        {
            return await ReadPublicBoardAsync(http, ct);
        }
        catch (Exception ex) when (IsTransientDfmFailure(ex))
        {
            await _delay(TimeSpan.FromSeconds(2), ct);
            return await ReadPublicBoardAsync(http, ct);
        }
    }

    private async Task<ProfitMarketSnapshot> ReadPublicBoardAsync(HttpClient http, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(_timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://shushu.fan/chi/profitRank");
            request.Headers.UserAgent.ParseAdd("CloverWorkshop/0.6.2");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(FormatHttpStatus(response.StatusCode), null, response.StatusCode);

            await response.Content.LoadIntoBufferAsync(4 * 1024 * 1024).WaitAsync(deadline.Token);
            string page = await response.Content.ReadAsStringAsync(deadline.Token);
            return ParsePublicBoard(page, DateTimeOffset.UtcNow);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"公开榜在 {_timeout.TotalSeconds:0} 秒内没有响应。");
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("公开榜数据格式已变化。");
        }
    }

    // 只读公开排名页已有的数据。按顺序解码 Next.js 文本分片，不运行脚本或访问站内 API。
    private static string DecodePage(string page)
    {
        const string start = "self.__next_f.push([1,";
        const string end = "])</script>";
        var text = new StringBuilder();
        int offset = 0;
        while ((offset = page.IndexOf(start, offset, StringComparison.Ordinal)) >= 0)
        {
            offset += start.Length;
            int stop = page.IndexOf(end, offset, StringComparison.Ordinal);
            if (stop < 0) throw new InvalidOperationException("公开榜页面不完整。");
            text.Append(JsonSerializer.Deserialize<string>(page.AsSpan(offset, stop - offset)));
            offset = stop + end.Length;
        }
        return text.ToString();
    }

    internal static ProfitMarketSnapshot ParsePublicBoard(string page, DateTimeOffset now)
    {
        string text = DecodePage(page);
        int offset = text.IndexOf("{\"stations\":", StringComparison.Ordinal);
        if (offset < 0) throw new InvalidOperationException("公开榜缺少制造排名。");
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(text[offset..]));
        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;
        var stations = root.GetProperty("stations");

        // 榜单自身标注的是北京时间，不能用物品元数据的 updatedAt 或本机抓取时间替代。
        if (stations.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("updateTime", out var stamp) || stamp.ValueKind != JsonValueKind.String ||
            !DateTimeOffset.TryParseExact(stamp.GetString() + " +08:00", "yyyy-MM-dd HH:mm:ss zzz",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var updated) ||
            updated > now.AddMinutes(5) || now - updated > MaxSourceAge)
            throw new InvalidOperationException("公开榜的更新时间无效或已过期。");

        var totals = new List<ProfitRecommendation>();
        var hourly = new List<ProfitRecommendation>();
        foreach (var (key, facility) in FacilityMap)
        {
            if (!stations.TryGetProperty(key, out var station) || station.ValueKind != JsonValueKind.Object ||
                !station.TryGetProperty("level_3", out var rows) || rows.ValueKind != JsonValueKind.Array ||
                rows.GetArrayLength() == 0)
                throw new InvalidOperationException($"公开榜缺少{FacilityKeys.DisplayName(facility)}三级数据。");

            var entries = new List<(string Name, double Total, double Hourly)>();
            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object ||
                    !row.TryGetProperty("game_name", out var name) || name.ValueKind != JsonValueKind.String ||
                    !row.TryGetProperty("profit", out var total) || total.ValueKind != JsonValueKind.Number ||
                    !total.TryGetDouble(out double t) || !double.IsFinite(t) ||
                    !row.TryGetProperty("profit_per_hour", out var rate) || rate.ValueKind != JsonValueKind.Number ||
                    !rate.TryGetDouble(out double h) || !double.IsFinite(h))
                    throw new InvalidOperationException("公开榜包含不完整的利润条目。");

                string item = CjkSimplifiedNormalizer.StripFormatCharacters(name.GetString()).Trim();
                if (item.Length == 0 || item.Any(char.IsControl))
                    throw new InvalidOperationException("公开榜物品名无效。");
                entries.Add((item, t, h));
            }

            var bestTotal = entries.MaxBy(e => (e.Total, e.Hourly));
            var bestHourly = entries.MaxBy(e => (e.Hourly, e.Total));
            totals.Add(new(facility, bestTotal.Name, bestTotal.Total));
            hourly.Add(new(facility, bestHourly.Name, bestHourly.Hourly));
        }
        return new(new(totals, hourly), updated, now, "shushu.fan");
    }
}
