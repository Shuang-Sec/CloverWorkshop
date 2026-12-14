using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using System.Net;
using System.Text.Json;
using Xunit;

namespace DeltaCrafter.Core.Tests;

public class ProfitAdvisorBrickTests
{
    /// <summary>
    /// 按 getOVData 实测结构裁剪。spData 与 sphData 故意给技术中心不同物品,
    /// 防止再次把总利润物品的 itemForge 误当成每小时利润榜首。
    /// </summary>
    private static string SampleJson(
        string totalTech = """{"itemName":"灵眼3/7测距狙击瞄准镜","profit":20682.03}""",
        string hourlyTech = """{"itemName":"幻影垂直握把","profit":4618.4175}""",
        string? totalArmory = """{"itemName":"H09 防暴头盔","profit":206003.19}""",
        string? hourlyArmory = """{"itemName":"H09 防暴头盔","profit":25750.39875}""")
    {
        string totalArmoryPart = totalArmory is null ? "" : @",""armory"":" + totalArmory;
        string hourlyArmoryPart = hourlyArmory is null ? "" : @",""armory"":" + hourlyArmory;
        return @"{""code"":1,""data"":{""spData"":{""tech"":" + totalTech
            + @",""workbench"":{""itemName"":""5.8x42mm DVC12 +P"",""profit"":247344.15}"
            + @",""pharmacy"":{""itemName"":""战地医疗箱"",""profit"":36163.19}"
            + totalArmoryPart
            + @"},""sphData"":{""tech"":" + hourlyTech
            + @",""workbench"":{""itemName"":""5.8x42mm DVC12 +P"",""profit"":30918.01875}"
            + @",""pharmacy"":{""itemName"":""战地医疗箱"",""profit"":4520.39875}"
            + hourlyArmoryPart + "}}}";
    }

    private static ProfitRecommendationSet Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return ProfitAdvisorBrick.ParseOverviewData(doc.RootElement);
    }

    [Fact]
    public void Parses_distinct_total_and_hourly_recommendations_for_all_facilities()
    {
        var set = Parse(SampleJson());
        Assert.Equal(4, set.TotalProfitRecommendations.Count);
        Assert.Equal(4, set.HourlyProfitRecommendations.Count);

        var totalTech = Assert.Single(set.TotalProfitRecommendations,
            r => r.Facility == FacilityKey.TechCenter);
        Assert.Equal("灵眼3/7测距狙击瞄准镜", totalTech.ItemName);
        Assert.Equal(20682.03, totalTech.Profit, precision: 2);

        var hourlyTech = Assert.Single(set.HourlyProfitRecommendations,
            r => r.Facility == FacilityKey.TechCenter);
        Assert.Equal("幻影垂直握把", hourlyTech.ItemName);
        Assert.Equal(4618.4175, hourlyTech.Profit, precision: 4);

        Assert.Equal("5.8x42mm DVC12 +P",
            Assert.Single(set.TotalProfitRecommendations,
                r => r.Facility == FacilityKey.Workbench).ItemName);
        Assert.Equal("战地医疗箱",
            Assert.Single(set.HourlyProfitRecommendations,
                r => r.Facility == FacilityKey.PharmacyLab).ItemName);
        Assert.Equal("H09 防暴头盔",
            Assert.Single(set.TotalProfitRecommendations,
                r => r.Facility == FacilityKey.ArmorStation).ItemName);
    }

    [Fact]
    public void Craft_mode_selects_its_matching_recommendation_group()
    {
        var set = Parse(SampleJson());

        Assert.Equal("灵眼3/7测距狙击瞄准镜",
            Assert.Single(set.ForMode(CraftMode.TotalProfit),
                r => r.Facility == FacilityKey.TechCenter).ItemName);
        Assert.Equal("幻影垂直握把",
            Assert.Single(set.ForMode(CraftMode.HourlyProfit),
                r => r.Facility == FacilityKey.TechCenter).ItemName);
        Assert.Equal("灵眼3/7测距狙击瞄准镜",
            set.ForFacility(FacilityKey.TechCenter, CraftMode.TotalProfit).ItemName);
        Assert.Equal("幻影垂直握把",
            set.ForFacility(FacilityKey.TechCenter, CraftMode.HourlyProfit).ItemName);
        Assert.Throws<InvalidOperationException>(() => set.ForMode(CraftMode.Custom));
    }

    [Fact]
    public void Missing_facility_throws_with_display_name()
    {
        // 四设施缺一即拒绝:残缺推荐不允许改用户计划。
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Parse(SampleJson(totalArmory: null)));
        Assert.Contains("防具台", ex.Message);
        Assert.Contains("总利润", ex.Message);
    }

    [Fact]
    public void Missing_hourly_facility_rejects_the_whole_snapshot()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Parse(SampleJson(hourlyArmory: null)));
        Assert.Contains("防具台", ex.Message);
        Assert.Contains("每小时利润", ex.Message);
    }

    [Fact]
    public void Missing_spData_throws() =>
        Assert.Throws<InvalidOperationException>(() =>
            Parse("""{"code":1,"data":{"sphData":{}}}"""));

    [Fact]
    public void Missing_sphData_throws() =>
        Assert.Throws<InvalidOperationException>(() =>
            Parse("""{"code":1,"data":{"spData":{}}}"""));

    [Fact]
    public void Empty_item_name_throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Parse(SampleJson(
            hourlyTech: """{"itemName":"  ","profit":1}""")));
        Assert.Contains("技术中心", ex.Message);
        Assert.Contains("每小时利润", ex.Message);
    }

    [Theory]
    [InlineData("""{"itemName":"物品A"}""")]
    [InlineData("""{"itemName":"物品A","profit":"暂无"}""")]
    [InlineData("""{"itemName":"物品A","profit":1e999}""")]
    public void Missing_or_non_numeric_profit_field_throws(string totalTech)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Parse(SampleJson(totalTech: totalTech)));
        Assert.Contains("总利润", ex.Message);
    }

    [Fact]
    public void Zero_or_negative_profit_is_accepted_as_real_market_data()
    {
        // 行情低谷利润可为 0 或负值,是真实数据;只在字段缺失/非数值时才拒绝。
        var set = Parse(SampleJson(
            totalTech: """{"itemName":"零利润品","profit":0}""",
            hourlyTech: """{"itemName":"每小时亏本品","profit":-120.5}"""));
        Assert.Equal(0, Assert.Single(set.TotalProfitRecommendations,
            r => r.Facility == FacilityKey.TechCenter).Profit);
        Assert.Equal(-120.5, Assert.Single(set.HourlyProfitRecommendations,
            r => r.Facility == FacilityKey.TechCenter).Profit);
    }

    /// <summary>可编程传输桩：验证公开行情的抓取管线，不访问网络。</summary>
    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct) => respond(request, ct);
    }

    private static ProfitAdvisorBrick Brick(
        TimeSpan timeout, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        Func<ProfitSourceOptions>? optionsProvider = null) =>
        new(timeout, () => new StubHandler(respond), delay, optionsProvider);

    private static async Task<HttpResponseMessage> HangForever(HttpRequestMessage _, CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        throw new InvalidOperationException("unreachable");
    }

    [Fact]
    public async Task Internal_deadline_surfaces_as_timeout_not_cancellation()
    {
        // 内部限时到点若原样抛取消异常,调用方会误判为应用退出而静默吞掉,
        // 巡检循环被永久杀死——必须翻译成 TimeoutException 走正常告警重试路径。
        var brick = Brick(TimeSpan.FromMilliseconds(100), HangForever, (_, _) => Task.CompletedTask);
        await Assert.ThrowsAsync<TimeoutException>(
            () => brick.FetchRecommendationsAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Caller_cancellation_stays_cancellation()
    {
        using var cts = new CancellationTokenSource();
        var brick = Brick(TimeSpan.FromSeconds(30), HangForever);
        var task = brick.FetchRecommendationsAsync(cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }

    [Fact]
    public async Task Public_status_and_overview_return_both_complete_rankings_without_a_session()
    {
        var paths = new List<string>();
        var brick = Brick(TimeSpan.FromSeconds(30), (req, _) =>
        {
            paths.Add(req.RequestUri!.AbsolutePath);
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.Equal("dfapi1.eleven.icu", req.RequestUri.Host);
            Assert.False(req.Headers.Contains("Cookie"));
            Assert.False(req.Headers.Contains("Authorization"));
            string body = req.RequestUri!.AbsolutePath switch
            {
                "/status" => SourceStatus(DateTimeOffset.UtcNow),
                "/getOVData" => SampleJson().Replace("\"code\":1,", ""),
                _ => throw new InvalidOperationException("unexpected " + req.RequestUri),
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body),
            });
        });
        var set = await brick.FetchRecommendationsAsync(CancellationToken.None);
        Assert.Equal(4, set.TotalProfitRecommendations.Count);
        Assert.Equal(4, set.HourlyProfitRecommendations.Count);
        Assert.Equal(new[] { "/status", "/getOVData" }, paths);
        Assert.Equal("幻影垂直握把", set.ForFacility(FacilityKey.TechCenter, CraftMode.HourlyProfit).ItemName);
        Assert.Equal("灵眼3/7测距狙击瞄准镜", set.ForFacility(FacilityKey.TechCenter, CraftMode.TotalProfit).ItemName);
    }

    [Fact]
    public async Task Stale_source_status_is_rejected_before_reading_the_rankings()
    {
        var brick = Brick(TimeSpan.FromSeconds(30), (req, _) =>
        {
            Assert.Equal("/status", req.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(SourceStatus(DateTimeOffset.UtcNow.AddHours(-13))),
            });
        });
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            brick.FetchRecommendationsAsync(CancellationToken.None));
        Assert.Contains("过期", ex.Message);
    }

    private static string SourceStatus(DateTimeOffset at) =>
        JsonSerializer.Serialize(new { status = "success", has_data = true, last_update = at.ToUnixTimeSeconds() + 0.5 });

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, 2, "dfapi.eleven.icu")]
    [InlineData(HttpStatusCode.TooManyRequests, 20, "dfapi1.eleven.icu")]
    public async Task Transient_failures_retry_once_with_the_expected_host_and_backoff(
        HttpStatusCode initialFailure, int backoffSeconds, string secondHost)
    {
        var visits = new List<string>();
        var delays = new List<TimeSpan>();
        var brick = Brick(TimeSpan.FromSeconds(30), (req, _) =>
        {
            var uri = req.RequestUri!;
            visits.Add(uri.Host + uri.AbsolutePath);
            return Task.FromResult(visits.Count == 1 ? new HttpResponseMessage(initialFailure)
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(uri.AbsolutePath == "/status"
                        ? SourceStatus(DateTimeOffset.UtcNow) : SampleJson()),
                });
        }, (delay, _) => { delays.Add(delay); return Task.CompletedTask; });

        var snapshot = await brick.FetchSnapshotAsync(CancellationToken.None);
        Assert.Equal(secondHost, snapshot.SourceHost);
        Assert.Equal(new[] { TimeSpan.FromSeconds(backoffSeconds) }, delays);
        Assert.Equal(new[] { "dfapi1.eleven.icu/status", secondHost + "/status", secondHost + "/getOVData" }, visits);
    }

    // 用真实的 Next 页面分片格式，不把第三方网页或用户行情放入仓库。
    private static string FallbackPage(DateTimeOffset at, string omitted = "", bool malformed = false)
    {
        var stations = new Dictionary<string, object>();
        foreach (var id in new[] { "workbench", "pharmacy", "armory", "tech" })
        {
            if (id == omitted) continue;
            stations[id] = new
            {
                level_1 = new[] { new { game_name = "其他等级", profit = 300, profit_per_hour = 30 } },
                level_3 = new[]
                {
                    new { game_name = id + "长", profit = 180, profit_per_hour = 10 },
                    new { game_name = id + "短", profit = 100, profit_per_hour = 25 },
                    new { game_name = malformed ? "" : "普通", profit = 25, profit_per_hour = 5 },
                }
            };
        }
        var updateTime = at.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd HH:mm:ss");
        string row = "18:" + JsonSerializer.Serialize(new object?[] { "$", "$L20", null, new { stations, updateTime } }) + "\n";
        string Chunk(string s) => "<script>self.__next_f.push([1," + JsonSerializer.Serialize(s) + "])</script>";
        return "<html>" + Chunk("1:[]\n" + row[..45]) + Chunk(row[45..]) + "</html>";
    }

    private static ProfitAdvisorBrick OfflineDfm(string html, List<string> visits)
        => Brick(TimeSpan.FromSeconds(2), (req, _) =>
        {
            var uri = req.RequestUri!;
            visits.Add(uri.Host + uri.AbsolutePath);
            return uri.Host switch
            {
                "dfapi1.eleven.icu" => Task.FromResult(new HttpResponseMessage((HttpStatusCode)522)),
                "dfapi.eleven.icu" => throw new TimeoutException("备站超时"),
                "shushu.fan" => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent(html, System.Text.Encoding.UTF8, "text/html") }),
                _ => throw new InvalidOperationException("未知地址")
            };
        }, (_, _) => Task.CompletedTask);

    [Fact]
    public async Task Public_board_recovers_after_primary_522_and_backup_timeout_without_token()
    {
        var visits = new List<string>();
        var stamp = DateTimeOffset.UtcNow.AddMinutes(-25);
        var result = await OfflineDfm(FallbackPage(stamp), visits).FetchSnapshotAsync(CancellationToken.None);
        Assert.Equal(new[] { "dfapi1.eleven.icu/status", "dfapi.eleven.icu/status", "shushu.fan/chi/profitRank" }, visits);
        Assert.Equal("shushu.fan", result.SourceHost);
        Assert.Equal(stamp.ToUnixTimeSeconds(), result.MarketUpdatedAt.ToUnixTimeSeconds());
        Assert.True(result.Recommendations.IsComplete);
        Assert.Equal("tech长", result.Recommendations.ForFacility(FacilityKey.TechCenter, CraftMode.TotalProfit).ItemName);
        Assert.Equal("workbench短", result.Recommendations.ForFacility(FacilityKey.Workbench, CraftMode.HourlyProfit).ItemName);
    }

    [Theory]
    [InlineData(-181, "", false)]
    [InlineData(6, "", false)]
    [InlineData(-10, "pharmacy", false)]
    [InlineData(-10, "", true)]
    public async Task Public_board_refuses_bad_time_missing_facility_and_incomplete_rows(
        int minutes, string missing, bool badRow)
    {
        var page = FallbackPage(DateTimeOffset.UtcNow.AddMinutes(minutes), missing, badRow);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => OfflineDfm(page, []).FetchSnapshotAsync(CancellationToken.None));
        Assert.Contains("522", ex.Message);
        Assert.Contains("备站超时", ex.Message);
        Assert.Contains("shushu.fan", ex.Message);
    }

    [Fact]
    public async Task Dfm_only_does_not_contact_other_services()
    {
        var hosts = new List<string>();
        var brick = Brick(TimeSpan.FromSeconds(2), (req, _) =>
        {
            hosts.Add(req.RequestUri!.Host);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway));
        }, (_, _) => Task.CompletedTask, () => new ProfitSourceOptions(ProfitSourceMode.DfmInfoOnly));
        await Assert.ThrowsAsync<HttpRequestException>(() => brick.FetchSnapshotAsync(CancellationToken.None));
        Assert.Equal(new[] { "dfapi1.eleven.icu", "dfapi.eleven.icu" }, hosts);
    }

    [Fact]
    public async Task Unavailable_mirror_does_not_retry_indefinitely()
    {
        int requests = 0;
        var brick = Brick(TimeSpan.FromSeconds(30), (_, _) =>
        {
            requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }, (_, _) => Task.CompletedTask);
        await Assert.ThrowsAsync<HttpRequestException>(() => brick.FetchSnapshotAsync(CancellationToken.None));
        Assert.Equal(4, requests); // 主备各一次，独立公开榜最多再试一次
    }

    [Fact]
    public async Task Public_board_retries_a_transient_failure_once_and_honors_backoff()
    {
        var waits = new List<TimeSpan>();
        int publicRequests = 0;
        var brick = Brick(TimeSpan.FromSeconds(2), (req, _) =>
        {
            if (req.RequestUri!.Host != "shushu.fan" || ++publicRequests == 1)
                return Task.FromResult(new HttpResponseMessage((HttpStatusCode)522));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent(FallbackPage(DateTimeOffset.UtcNow)) });
        }, (time, _) => { waits.Add(time); return Task.CompletedTask; });
        var snapshot = await brick.FetchSnapshotAsync(default);
        Assert.Equal("shushu.fan", snapshot.SourceHost);
        Assert.Equal(2, publicRequests);
        Assert.Equal(new[] { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2) }, waits);
    }

    [Fact]
    public async Task Non_json_api_response_reports_endpoint_context()
    {
        // 风控挑战页等非 JSON 响应必须带接口名报错,不能抛裸 JsonException。
        var brick = Brick(TimeSpan.FromSeconds(30), (req, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html>challenge</html>"),
            }));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => brick.FetchRecommendationsAsync(CancellationToken.None));
        Assert.Contains("/status", ex.Message);
    }

    [Fact]
    public void ParseOverviewData_strips_zero_width_format_characters_from_item_names()
    {
        string raw = SampleJson().Replace("5.8x42mm DVC12 +P", ".45 ACP Super\\u200B");
        using var doc = System.Text.Json.JsonDocument.Parse(raw);
        var set = ProfitAdvisorBrick.ParseOverviewData(doc.RootElement);
        string parsed = set.ForFacility(FacilityKey.Workbench, CraftMode.HourlyProfit).ItemName;
        Assert.Equal(".45 ACP Super", parsed);
        Assert.Equal(13, parsed.Length);
    }

    [Fact]
    public async Task Primary_522_and_backup_timeout_preserves_timeout_type_and_reports_both_hosts()
    {
        var brick = Brick(TimeSpan.FromMilliseconds(80), (req, ct) =>
        {
            if (req.RequestUri!.Host == "dfapi1.eleven.icu")
                return Task.FromResult(new HttpResponseMessage((HttpStatusCode)522));
            return HangForever(req, ct);
        }, (_, _) => Task.CompletedTask);

        var ex = await Assert.ThrowsAsync<TimeoutException>(
            () => brick.FetchSnapshotAsync(CancellationToken.None));
        Assert.Contains("dfapi1.eleven.icu", ex.Message);
        Assert.Contains("522", ex.Message);
        Assert.Contains("dfapi.eleven.icu", ex.Message);
    }

    [Fact]
    public void Custom_mirror_url_validation_requires_https_and_strips_trailing_slash()
    {
        Assert.True(ProfitAdvisorBrick.TryNormalizeCustomMirrorBaseUrl(
            "  https://mirror.example.com/df/ ", out string baseUrl, out string displayHost, out string err));
        Assert.Equal("https://mirror.example.com/df", baseUrl);
        Assert.Equal("mirror.example.com/df", displayHost);
        Assert.Equal("", err);

        Assert.False(ProfitAdvisorBrick.TryNormalizeCustomMirrorBaseUrl(
            "", out _, out _, out string emptyErr));
        Assert.Equal("", emptyErr);

        Assert.False(ProfitAdvisorBrick.TryNormalizeCustomMirrorBaseUrl(
            "http://mirror.example.com", out _, out _, out string httpErr));
        Assert.Contains("https://", httpErr);

        Assert.False(ProfitAdvisorBrick.TryNormalizeCustomMirrorBaseUrl(
            "https://u:p@mirror.example.com", out _, out _, out string userInfoErr));
        Assert.NotEmpty(userInfoErr);

        Assert.False(ProfitAdvisorBrick.TryNormalizeCustomMirrorBaseUrl(
            "https://mirror.example.com?token=1", out _, out _, out string queryErr));
        Assert.NotEmpty(queryErr);
    }

    [Fact]
    public async Task Custom_mirror_is_tried_before_default_hosts_and_falls_back_on_error()
    {
        var visitedHosts = new List<string>();
        bool failMirror = true;
        var brick = Brick(TimeSpan.FromSeconds(10), (req, _) =>
        {
            var uri = req.RequestUri!;
            visitedHosts.Add(uri.Host);
            if (uri.Host == "custom.example.com" && failMirror)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway));

            string body = uri.AbsolutePath == "/status"
                ? SourceStatus(DateTimeOffset.UtcNow)
                : SampleJson();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body),
            });
        }, (_, _) => Task.CompletedTask,
        () => new ProfitSourceOptions(ProfitSourceMode.Auto, CustomMirrorUrl: "https://custom.example.com/"));

        var fallbackSnap = await brick.FetchSnapshotAsync(CancellationToken.None);
        Assert.Equal("dfapi1.eleven.icu", fallbackSnap.SourceHost);
        Assert.Equal(new[] { "custom.example.com", "dfapi1.eleven.icu", "dfapi1.eleven.icu" }, visitedHosts);

        visitedHosts.Clear();
        failMirror = false;
        var directSnap = await brick.FetchSnapshotAsync(CancellationToken.None);
        Assert.Equal("custom.example.com", directSnap.SourceHost);
        Assert.Equal(new[] { "custom.example.com", "custom.example.com" }, visitedHosts);
    }

    [Fact]
    public void ParseOrziceManufactureData_picks_distinct_best_total_and_hourly_and_filters_unpriced_and_locked()
    {
        const string json = """
        {
          "code": 0,
          "message": "成功",
          "msg": "成功",
          "data": [
            {"name": "未收录暴利物品", "price": 999999, "price_hour": 999999, "isGet": 0, "unlockLevel": 1},
            {"name": "未解锁3级物品", "price": 888888, "price_hour": 888888, "isGet": 1, "unlockLevel": 3},
            {"name": "短时高时利品\u200B", "price": 12000, "price_hour": 6000, "isGet": 1, "unlockLevel": 1},
            {"name": "长时高总利品", "price": 45000, "price_hour": 3000, "isGet": 1, "unlockLevel": 2}
          ]
        }
        """;

        using var doc = JsonDocument.Parse(json);
        var (total, hourly) = ProfitAdvisorBrick.ParseOrziceManufactureData(
            FacilityKey.TechCenter, doc.RootElement, facilityLevel: 2);

        Assert.Equal("长时高总利品", total.ItemName);
        Assert.Equal(45000, total.Profit);
        Assert.Equal("短时高时利品", hourly.ItemName);
        Assert.Equal(6000, hourly.Profit);

        using var errDoc = JsonDocument.Parse("""{"code": 1001, "msg": "参数异常", "data": []}""");
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ProfitAdvisorBrick.ParseOrziceManufactureData(FacilityKey.Workbench, errDoc.RootElement));
        Assert.Contains("code=1001", ex.Message);
    }

    private static string OrziceFacilityPayload(string totalItem, int totalPrice, string hourlyItem, int hourlyPrice) =>
        $$"""
        {
          "code": 0,
          "message": "成功",
          "msg": "成功",
          "data": [
            {"name": "{{totalItem}}", "price": {{totalPrice}}, "price_hour": 1200, "isGet": 1, "unlockLevel": 1},
            {"name": "{{hourlyItem}}", "price": 8000, "price_hour": {{hourlyPrice}}, "isGet": 1, "unlockLevel": 2}
          ]
        }
        """;

    [Fact]
    public async Task Auto_mode_falls_back_to_orzice_when_dfminfo_is_unavailable()
    {
        var requests = new List<string>();
        var brick = Brick(TimeSpan.FromSeconds(10), (req, _) =>
        {
            var uri = req.RequestUri!;
            requests.Add(uri.Host + uri.AbsolutePath + uri.Query);
            if (uri.Host == "dfapi1.eleven.icu")
                return Task.FromResult(new HttpResponseMessage((HttpStatusCode)522));
            if (uri.Host == "dfapi.eleven.icu")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

            Assert.Equal("orzice.com", uri.Host);
            Assert.Contains("l=2", uri.Query);
            Assert.Contains("token=demo-tok-123", uri.Query);
            string payload = uri.Query switch
            {
                var q when q.Contains("t=1") => OrziceFacilityPayload("光学总利", 50000, "光学时利", 4200),
                var q when q.Contains("t=2") => OrziceFacilityPayload("弹药总利", 220000, "弹药时利", 28000),
                var q when q.Contains("t=3") => OrziceFacilityPayload("医疗总利", 36000, "医疗时利", 4500),
                var q when q.Contains("t=4") => OrziceFacilityPayload("护甲总利", 190000, "护甲时利", 24000),
                _ => throw new InvalidOperationException("unexpected query " + uri.Query),
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload),
            });
        }, (_, _) => Task.CompletedTask,
        () => new ProfitSourceOptions(ProfitSourceMode.Auto, OrziceApiToken: "demo-tok-123", OrziceFacilityLevel: 2));

        var snapshot = await brick.FetchSnapshotAsync(CancellationToken.None);
        Assert.Equal("orzice.com/workApi", snapshot.SourceHost);
        Assert.Equal("光学总利", snapshot.Recommendations.ForFacility(FacilityKey.TechCenter, CraftMode.TotalProfit).ItemName);
        Assert.Equal("弹药时利", snapshot.Recommendations.ForFacility(FacilityKey.Workbench, CraftMode.HourlyProfit).ItemName);
        Assert.Equal("医疗总利", snapshot.Recommendations.ForFacility(FacilityKey.PharmacyLab, CraftMode.TotalProfit).ItemName);
        Assert.Equal("护甲时利", snapshot.Recommendations.ForFacility(FacilityKey.ArmorStation, CraftMode.HourlyProfit).ItemName);
        Assert.Equal(6, requests.Count); // 2 failed DFMInfo hosts + 4 Orzice facility endpoints
    }

    [Fact]
    public async Task OrziceOnly_mode_skips_dfminfo_and_requires_non_empty_token()
    {
        int calls = 0;
        var mode = ProfitSourceMode.OrziceOnly;
        string token = "";
        var brick = Brick(TimeSpan.FromSeconds(10), (req, _) =>
        {
            calls++;
            Assert.Equal("orzice.com", req.RequestUri!.Host);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(OrziceFacilityPayload("产物A", 10000, "产物B", 5000)),
            });
        }, (_, _) => Task.CompletedTask,
        () => new ProfitSourceOptions(mode, OrziceApiToken: token, OrziceFacilityLevel: 3));

        var noTokenEx = await Assert.ThrowsAsync<InvalidOperationException>(
            () => brick.FetchSnapshotAsync(CancellationToken.None));
        Assert.Contains("Token", noTokenEx.Message);
        Assert.Equal(0, calls);

        token = "demo-tok-123";
        var snap = await brick.FetchSnapshotAsync(CancellationToken.None);
        Assert.Equal("orzice.com/workApi", snap.SourceHost);
        Assert.Equal(4, calls);
    }

    [Fact]
    public async Task Orzice_404_stops_immediately_and_redacts_token_from_error_message()
    {
        int calls = 0;
        const string secret = "demo-tok-123";
        var brick = Brick(TimeSpan.FromSeconds(10), (req, _) =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }, (_, _) => Task.CompletedTask,
        () => new ProfitSourceOptions(ProfitSourceMode.OrziceOnly, OrziceApiToken: secret, OrziceFacilityLevel: 3));

        var ex = await Assert.ThrowsAsync<HttpRequestException>(
            () => brick.FetchSnapshotAsync(CancellationToken.None));
        Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
        Assert.Equal(1, calls);
        Assert.DoesNotContain(secret, ex.Message);
    }

    [Fact]
    public void SanitizeErrorMessage_redacts_raw_encoded_and_query_tokens()
    {
        const string secret = "tok+slash/eq=9";
        string rawMsg = $"GET https://orzice.com/workApi/v1/sjz_api/manufacturePro?t=1&token={Uri.EscapeDataString(secret)} 失败；token={secret}";
        string cleaned = ProfitAdvisorBrick.SanitizeErrorMessage(rawMsg, secret);
        Assert.DoesNotContain(secret, cleaned);
        Assert.DoesNotContain(Uri.EscapeDataString(secret), cleaned);
        Assert.Contains("token=***", cleaned);
    }
}
