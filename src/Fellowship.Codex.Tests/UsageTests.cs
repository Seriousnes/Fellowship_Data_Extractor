using Fellowship.Codex.Usage;

namespace Fellowship.Codex.Tests;

public class UserAgentTests
{
    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36", "Chrome", 141, "Windows", false)]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.0.0 Safari/537.36 Edg/141.0.3537.57", "Edge", 141, "Windows", false)]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36 OPR/124.0.0.0", "Opera", 124, "macOS", false)]
    [InlineData("Mozilla/5.0 (X11; Linux x86_64; rv:144.0) Gecko/20100101 Firefox/144.0", "Firefox", 144, "Linux", false)]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_6 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.6 Mobile/15E148 Safari/604.1", "Safari", 18, "iOS", true)]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.0 Safari/605.1.15", "Safari", 26, "macOS", false)]
    [InlineData("Mozilla/5.0 (Linux; Android 14; SM-S918B) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/28.0 Chrome/130.0.0.0 Mobile Safari/537.36", "Samsung Internet", 28, "Android", true)]
    [InlineData("Mozilla/5.0 (compatible; Discordbot/2.0; +https://discordapp.com)", "Discordbot", 0, "Other", false)]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_10_1) AppleWebKit/600.2.5 (KHTML, like Gecko) Version/8.0.2 Safari/600.2.5 (Applebot/0.1)", "Applebot", 0, "macOS", false)]
    [InlineData("Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; GPTBot/1.2; +https://openai.com/gptbot)", "GPTBot", 0, "Other", false)]
    [InlineData("Mozilla/5.0 (Linux; Android 6.0.1; Nexus 5X Build/MMB29P) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/141.0.7390.122 Mobile Safari/537.36 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)", "Googlebot", 0, "Android", true)]
    [InlineData("Mozilla/5.0 (compatible; SomeNewCrawler/1.0)", "Bot", 0, "Other", false)]
    [InlineData("Twitterbot/1.0", "Twitterbot", 0, "Other", false)]
    [InlineData("facebookexternalhit/1.1 (+http://www.facebook.com/externalhit_uatext.php)", "Facebook", 0, "Other", false)]
    [InlineData("curl/8.9.1", "curl", 0, "Other", false)]
    [InlineData("", "Other", 0, "Other", false)]
    public void A_header_reads_as_its_family_version_and_system(string header, string browser, int major, string os, bool mobile)
    {
        Assert.Equal(new Agent(browser, major, os, mobile), UserAgents.Classify(header));
    }
}

public class LatencyTests
{
    [Fact]
    public void Each_duration_is_in_the_first_bucket_bounding_it()
    {
        Assert.Equal(0, Latency.Bucket(Latency.Bounds[0]));
        Assert.Equal(1, Latency.Bucket(Latency.Bounds[0] + 1));
        Assert.Equal(Latency.Bounds.Length, Latency.Bucket(Latency.Bounds[^1] + 1));
    }

    [Fact]
    public void The_95th_percentile_is_the_bucket_reaching_95_percent()
    {
        long[] buckets = [90, 4, 1, 4, 1];

        Assert.Equal(2, Latency.Percentile(buckets, 0.95));
        Assert.Equal(3, Latency.Percentile(buckets, 0.99));
        Assert.Equal(0, Latency.Percentile(buckets, 0.5));
        Assert.Null(Latency.Percentile([0, 0, 0, 0, 0], 0.95));
    }

    [Fact]
    public void Each_legacy_bound_is_a_bound()
    {
        Assert.All(Latency.LegacyBounds, bound => Assert.Contains(bound, Latency.Bounds));
    }
}

public sealed class UsageStoreTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("usage-").FullName;

    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public void Two_flushes_of_one_route_add_into_one_row()
    {
        var store = new UsageStore(Path.Combine(folder, "usage.db"));
        var time = new FixedTime(DateTimeOffset.UtcNow);
        var counter = new UsageCounter(time);
        var route = new UsageRoute(UsageArea.Card, "/og/{slug}/{id:int}/{named}.png", "item");
        var agent = new Agent("Discordbot", 0, Agent.Other, false);

        counter.Request(route, "GET", 200, false, agent, 120);
        store.Write(counter.Drain());
        counter.Request(route, "GET", 200, false, agent, 4);
        counter.Request(route, "GET", 503, false, agent, 2000);
        store.Write(counter.Drain());

        var since = time.GetUtcNow() - TimeSpan.FromDays(1);
        var row = Assert.Single(store.Routes(since));

        Assert.Equal(3, row.Requests);
        Assert.Equal(1, row.ServerErrors);
        Assert.Equal(2000, row.MaxMilliseconds);
        Assert.Equal(Percentile.Bounded(Latency.Bucket(2000)), row.Uncached.P95);
        Assert.Equal(Percentile.Bounded(Latency.Bucket(2000)), row.Uncached.P99);

        var browser = Assert.Single(store.Clients(since));

        Assert.Equal(3, browser.Requests);
        Assert.Equal(1, browser.ServerErrors);
    }

    [Fact]
    public void A_rollup_merges_the_hours_of_one_day_and_keeps_the_totals()
    {
        var store = new UsageStore(Path.Combine(folder, "usage.db"));
        var day = new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero);
        var route = new UsageRoute(UsageArea.Api, "/api/catalog", UsageRoute.None);

        foreach (var hour in new[] { 1, 5, 23 })
        {
            var counter = new UsageCounter(new FixedTime(day.AddHours(hour)));
            counter.Request(route, "GET", 200, false, Agent.Unknown, hour);
            counter.Error("Category", "System.Exception");
            store.Write(counter.Drain());
        }

        store.Prune(day.AddDays(-1), day.AddDays(2), day.AddDays(-1), DateTimeOffset.MinValue);
        store.Prune(day.AddDays(-1), day.AddDays(2), day.AddDays(-1), DateTimeOffset.MinValue);

        var row = Assert.Single(store.Routes(day.AddDays(-1)));
        Assert.Equal(3, row.Requests);
        Assert.Equal(23, row.MaxMilliseconds);
        Assert.Equal(3, Assert.Single(store.Errors(day.AddDays(-1))).Count);

        store.Prune(day.AddDays(1), day.AddDays(2), day.AddDays(1), DateTimeOffset.MinValue);
        Assert.Empty(store.Routes(day.AddDays(-1)));
    }

    [Fact]
    public void Clearing_deletes_the_counts_older_than_the_cutoff_and_keeps_the_rest()
    {
        var store = new UsageStore(Path.Combine(folder, "usage.db"));
        var day = new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero);
        var route = new UsageRoute(UsageArea.Api, "/api/catalog", UsageRoute.None);

        foreach (var at in new[] { day, day.AddDays(5) })
        {
            var counter = new UsageCounter(new FixedTime(at));
            counter.Request(route, "GET", 200, false, Agent.Unknown, 1);
            counter.Error("Category", "System.Exception");
            store.Write(counter.Drain());
        }

        store.Clear(day.AddDays(1));

        var since = day.AddDays(-1);

        Assert.Equal(1, Assert.Single(store.Routes(since)).Requests);
        Assert.Equal(1, Assert.Single(store.Clients(since)).Requests);
        Assert.Equal(1, Assert.Single(store.Errors(since)).Count);
    }

    [Fact]
    public void Percentiles_read_the_uncached_responses_alone()
    {
        var store = new UsageStore(Path.Combine(folder, "usage.db"));
        var time = new FixedTime(DateTimeOffset.UtcNow);
        var counter = new UsageCounter(time);
        var route = new UsageRoute(UsageArea.Card, "/og/{slug}/{id:int}/{named}.png", "item");

        for (var at = 0; at < 50; at++) counter.Request(route, "GET", 200, true, Agent.Unknown, 1);
        counter.Request(route, "GET", 200, false, Agent.Unknown, 300);
        store.Write(counter.Drain());

        var area = Assert.Single(store.Areas(time.GetUtcNow() - TimeSpan.FromDays(1)));

        Assert.Equal(Percentile.Bounded(Latency.Bucket(300)), area.Uncached.P95);
        Assert.Equal(Percentile.Bounded(Latency.Bucket(300)), area.Uncached.P99);
    }

    [Fact]
    public void An_untimed_area_has_no_mean_or_max()
    {
        var store = new UsageStore(Path.Combine(folder, "usage.db"));
        var counter = new UsageCounter(TimeProvider.System);

        counter.Request(new UsageRoute(UsageArea.Circuit, "/_blazor", UsageRoute.None), "GET", 101, false, Agent.Unknown, null);
        store.Write(counter.Drain());

        var area = Assert.Single(store.Areas(DateTimeOffset.UtcNow - TimeSpan.FromDays(1)));

        Assert.Null(area.MeanMilliseconds);
        Assert.Null(area.MaxMilliseconds);
        Assert.Null(area.Uncached.P95);
    }

    [Fact]
    public void A_database_with_the_legacy_buckets_moves_each_count_to_its_bound()
    {
        var path = Path.Combine(folder, "usage.db");
        var hour = UsageCounter.Hour(DateTimeOffset.UtcNow);

        using (var open = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False"))
        {
            open.Open();
            using var command = open.CreateCommand();
            command.CommandText =
                $"""
                CREATE TABLE requests (
                    hour INTEGER NOT NULL, area TEXT NOT NULL, method TEXT NOT NULL, route TEXT NOT NULL,
                    entity TEXT NOT NULL, status INTEGER NOT NULL, cached INTEGER NOT NULL, count INTEGER NOT NULL,
                    sum_ms REAL NOT NULL, max_ms REAL NOT NULL,
                    b0 INTEGER NOT NULL, b1 INTEGER NOT NULL, b2 INTEGER NOT NULL, b3 INTEGER NOT NULL, b4 INTEGER NOT NULL,
                    PRIMARY KEY (hour, area, method, route, entity, status, cached)
                ) WITHOUT ROWID;
                INSERT INTO requests VALUES ({hour}, 'Api', 'GET', '/api/catalog', '', 200, 0, 15, 30000, 4000, 1, 2, 3, 4, 5);
                """;
            command.ExecuteNonQuery();
        }

        var store = new UsageStore(path);
        var counter = new UsageCounter(TimeProvider.System);
        counter.Request(new UsageRoute(UsageArea.Api, "/api/catalog", UsageRoute.None), "GET", 200, false, Agent.Unknown, 1);
        store.Write(counter.Drain());

        using var read = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False");
        read.Open();
        using var select = read.CreateCommand();
        select.CommandText =
            $"SELECT {string.Join(", ", Enumerable.Range(0, Latency.Count).Select(bucket => $"b{bucket}"))} FROM requests;";
        using var row = select.ExecuteReader();
        Assert.True(row.Read());

        var buckets = Enumerable.Range(0, Latency.Count).Select(bucket => row.GetInt64(bucket)).ToArray();
        var expected = new long[Latency.Count];
        expected[Latency.Bucket(1)] += 1;
        expected[Latency.Bucket(10)] += 1;
        expected[Latency.Bucket(50)] += 2;
        expected[Latency.Bucket(200)] += 3;
        expected[Latency.Bucket(1000)] += 4;
        expected[Latency.Bucket(4000)] += 5;

        Assert.Equal(expected, buckets);
        Assert.Equal(16, Assert.Single(store.Routes(DateTimeOffset.UtcNow - TimeSpan.FromDays(1))).Requests);

        row.Close();
        var now = DateTimeOffset.UtcNow;
        store.Prune(now.AddDays(-2), now.AddHours(2), now.AddDays(-2), DateTimeOffset.MinValue);

        var rolled = Assert.Single(store.Routes(now.AddDays(-2)));
        Assert.Equal(16, rolled.Requests);
        Assert.Equal(4000, rolled.MaxMilliseconds);
        Assert.Equal(Percentile.Bounded(Latency.Bucket(4000)), rolled.Uncached.P99);
    }

    private static LoggedRequest Logged(DateTimeOffset at, UsageRoute route, long microseconds, bool cached = false) =>
        new(at.ToUnixTimeMilliseconds(), route.Area, "GET", route.Route, route.Entity, 7, 200, cached, microseconds, 50, 2048, Agent.Unknown);

    [Fact]
    public void Exact_percentiles_are_the_nearest_rank_of_the_logged_uncached_durations()
    {
        var store = new UsageStore(Path.Combine(folder, "usage.db"));
        var now = DateTimeOffset.UtcNow;
        var counter = new UsageCounter(new FixedTime(now));
        var route = new UsageRoute(UsageArea.Page, "/{slug}/{id:int}", "item");

        // Durations 1 ms to 100 ms, and one cached response the percentiles leave out.
        for (var at = 1; at <= 100; at++)
        {
            counter.Request(route, "GET", 200, false, Agent.Unknown, at);
            counter.Log(Logged(now.AddMilliseconds(at), route, at * 1000));
        }

        counter.Log(Logged(now, route, 900_000, cached: true));
        store.Write(counter.Drain());

        var since = now - TimeSpan.FromDays(1);
        var log = store.Durations(since);
        var row = Assert.Single(store.Routes(since, log));

        Assert.Equal(Percentile.Exact(50), row.Uncached.P50);
        Assert.Equal(Percentile.Exact(95), row.Uncached.P95);
        Assert.Equal(Percentile.Exact(99), row.Uncached.P99);
        Assert.Equal(0.05, row.Uncached.MeanQueueMilliseconds);
        Assert.Equal(2048, row.Uncached.MeanBytes);
        Assert.Equal(Percentile.Exact(99), Assert.Single(store.Areas(since, log)).Uncached.P99);
        Assert.Equal(Percentile.Bounded(Latency.Bucket(99)), Assert.Single(store.Routes(since)).Uncached.P99);
    }

    [Fact]
    public void The_slowest_requests_come_longest_first_with_their_millisecond_times()
    {
        var store = new UsageStore(Path.Combine(folder, "usage.db"));
        var now = DateTimeOffset.UtcNow;
        var counter = new UsageCounter(new FixedTime(now));
        var route = new UsageRoute(UsageArea.Tooltip, "/api/item/{id:int}/tooltip", UsageRoute.None);
        var at = DateTimeOffset.FromUnixTimeMilliseconds(now.ToUnixTimeMilliseconds()).AddMilliseconds(-123);

        counter.Log(Logged(at, route, 4_000));
        counter.Log(Logged(at, route, 250_500));
        store.Write(counter.Drain());

        var slowest = store.Slowest(now - TimeSpan.FromDays(1), 1);
        var row = Assert.Single(slowest);

        Assert.Equal(250.5, row.Milliseconds);
        Assert.Equal(at, row.At);
        Assert.Equal(7, row.Id);
        Assert.Equal(2048, row.Bytes);
    }

    [Fact]
    public void Pruning_deletes_the_logged_requests_older_than_the_log_cutoff()
    {
        var store = new UsageStore(Path.Combine(folder, "usage.db"));
        var now = DateTimeOffset.UtcNow;
        var counter = new UsageCounter(new FixedTime(now));
        var route = new UsageRoute(UsageArea.Api, "/api/catalog", UsageRoute.None);

        counter.Log(Logged(now.AddDays(-20), route, 1_000));
        counter.Log(Logged(now, route, 2_000));
        store.Write(counter.Drain());

        store.Prune(now.AddDays(-90), now.AddDays(-30), now.AddDays(-2), now.AddDays(-UsageRanges.LogDays));

        Assert.Equal(2, Assert.Single(store.Slowest(now.AddDays(-90), 10)).Milliseconds);
    }

    [Fact]
    public void Requests_past_the_log_capacity_are_counted_as_unlogged()
    {
        var now = DateTimeOffset.UtcNow;
        var counter = new UsageCounter(new FixedTime(now));
        var route = new UsageRoute(UsageArea.Api, "/api/catalog", UsageRoute.None);

        for (var at = 0; at <= UsageCounter.LogCapacity; at++) counter.Log(Logged(now, route, 1));

        var batch = counter.Drain();

        Assert.Equal(UsageCounter.LogCapacity, batch.Log.Count);
        Assert.Equal(1, batch.Unlogged);
    }

    [Theory]
    [InlineData("GET", "GET")]
    [InlineData("get", "GET")]
    [InlineData("QUERY", "QUERY")]
    [InlineData("PROPFIND", UsageMiddleware.OtherMethod)]
    public void A_method_outside_the_known_set_is_one_row(string method, string counted)
    {
        Assert.Equal(counted, UsageMiddleware.Method(method));
    }

    [Fact]
    public void A_snapshot_is_a_readable_copy()
    {
        var store = new UsageStore(Path.Combine(folder, "usage.db"));
        var counter = new UsageCounter(TimeProvider.System);

        counter.Request(new UsageRoute(UsageArea.Api, "/api/catalog", UsageRoute.None), "GET", 200, true, Agent.Unknown, 3);
        store.Write(counter.Drain());

        var copy = Path.Combine(folder, "copy.db");
        store.Snapshot(copy);

        Assert.Single(new UsageStore(copy).Areas(DateTimeOffset.UtcNow - TimeSpan.FromDays(1)));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
