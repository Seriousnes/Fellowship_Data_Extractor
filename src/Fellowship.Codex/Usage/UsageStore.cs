using Microsoft.Data.Sqlite;

namespace Fellowship.Codex.Usage;

/// <summary>A duration percentile: exact milliseconds from the request log, or a bucket's upper bound.</summary>
public readonly record struct Percentile(double Milliseconds, string Label)
{
    public static Percentile Exact(double milliseconds) =>
        new(milliseconds, $"{milliseconds.ToString("N1", System.Globalization.CultureInfo.InvariantCulture)} ms");

    public static Percentile? Bounded(int? bucket) =>
        bucket is { } at
            ? new(at < Latency.Bounds.Length ? Latency.Bounds[at] : double.PositiveInfinity, Latency.Label(at))
            : null;
}

/// <summary>
/// Durations of the responses the output cache did not serve. Queue time and size are from the request
/// log alone.
/// </summary>
public sealed record Uncached(
    Percentile? P50, Percentile? P95, Percentile? P99, double? MeanQueueMilliseconds = null, double? MeanBytes = null)
{
    public static Uncached Of(IReadOnlyList<long> buckets) =>
        new(
            Percentile.Bounded(Latency.Percentile(buckets, 0.5)),
            Percentile.Bounded(Latency.Percentile(buckets, 0.95)),
            Percentile.Bounded(Latency.Percentile(buckets, 0.99)));
}

/// <summary>Area, method, route template and entity type slug of a logged request.</summary>
public readonly record struct LogRoute(UsageArea Area, string Method, string Route, string Entity);

/// <summary>Exact uncached durations from the request log, by area and by route.</summary>
public sealed record LogDurations(IReadOnlyDictionary<UsageArea, Uncached> Areas, IReadOnlyDictionary<LogRoute, Uncached> Routes);

/// <summary>Logged uncached durations of one group, with its queue time and size totals.</summary>
public sealed class LoggedDurations
{
    private readonly List<long> microseconds = [];

    private long queueSum;

    private long queueCount;

    private long bytesSum;

    private long bytesCount;

    public void Add(long duration, long? queue, long? bytes)
    {
        microseconds.Add(duration);

        if (queue is { } waited)
        {
            queueSum += waited;
            queueCount++;
        }

        if (bytes is { } size)
        {
            bytesSum += size;
            bytesCount++;
        }
    }

    public static LoggedDurations Merge(IEnumerable<LoggedDurations> groups)
    {
        var merged = new LoggedDurations();

        foreach (var group in groups)
        {
            merged.microseconds.AddRange(group.microseconds);
            merged.queueSum += group.queueSum;
            merged.queueCount += group.queueCount;
            merged.bytesSum += group.bytesSum;
            merged.bytesCount += group.bytesCount;
        }

        return merged;
    }

    /// <summary>Nearest-rank percentiles: the 95th is the duration at rank ⌈0.95 n⌉ of n sorted durations.</summary>
    public Uncached Uncached()
    {
        microseconds.Sort();

        Percentile Rank(int percent) =>
            Percentile.Exact(microseconds[(int)((microseconds.Count * (long)percent + 99) / 100) - 1] / 1000.0);

        return new Uncached(
            Rank(50), Rank(95), Rank(99),
            queueCount == 0 ? null : queueSum / (double)queueCount / 1000,
            bytesCount == 0 ? null : bytesSum / (double)bytesCount);
    }
}

/// <summary>One request of the request log.</summary>
public sealed record LogRow(
    DateTimeOffset At,
    UsageArea Area,
    string Method,
    string Route,
    string Entity,
    int? Id,
    int Status,
    bool Cached,
    double? Milliseconds,
    double? QueueMilliseconds,
    long? Bytes,
    string Browser,
    int Major,
    string Os);

public sealed record AreaUsage(
    UsageArea Area,
    long Requests,
    long ClientErrors,
    long ServerErrors,
    long Cached,
    double? MeanMilliseconds,
    double? MaxMilliseconds,
    Uncached Uncached);

public sealed record RouteUsage(
    UsageArea Area,
    string Method,
    string Route,
    string Entity,
    long Requests,
    long ClientErrors,
    long ServerErrors,
    long Cached,
    double? MeanMilliseconds,
    double? MaxMilliseconds,
    Uncached Uncached);

public sealed record StatusUsage(int Status, long Requests);

/// <summary>Requests of one browser family on one system, by area.</summary>
public sealed record ClientUsage(
    string Browser,
    string Os,
    bool Mobile,
    long Pages,
    long Circuits,
    long Cards,
    long Api,
    long Tooltips,
    long Static,
    long Requests,
    long ClientErrors,
    long ServerErrors)
{
    public ClientKind Kind => UserAgents.Kind(Browser);
}

/// <summary>Requests and errors of one browser version in one area, for a version with an error.</summary>
public sealed record VersionErrors(
    UsageArea Area, string Browser, int Major, string Os, long Requests, long ClientErrors, long ServerErrors);

public sealed record DayUsage(long Day, UsageArea Area, long Requests);

public sealed record SeriesPoint(long Bucket, string Series, long Requests);

public sealed record ErrorUsage(string Category, string Exception, long Count);

/// <summary>5xx responses of one cause, route and client family.</summary>
public sealed record FailureUsage(
    FailureReason Reason, int Status, UsageArea Area, string Method, string Route, string Entity, string Browser, string Os, long Count)
{
    public ClientKind Kind => UserAgents.Kind(Browser);
}

/// <summary>One process, from its start to its last write, and its stop when it stopped cleanly.</summary>
public sealed record ProcessStart(DateTimeOffset Started, DateTimeOffset Seen, DateTimeOffset? Stopped);

/// <summary>The SQLite database of usage counts.</summary>
public sealed class UsageStore
{
    private static readonly string Buckets =
        string.Join(", ", Enumerable.Range(0, Latency.Count).Select(bucket => $"b{bucket}"));

    private readonly string connection;

    public UsageStore(string path)
    {
        Path = path;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!);

        connection = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString();

        using var open = Open();
        Execute(open, null, Schema);
        Rebucket(open);
    }

    /// <summary>
    /// Rebuckets a database written with <see cref="Latency.LegacyBounds" /> to <see cref="Latency.Bounds" />. An old
    /// bucket's count is in the new bucket with the same upper bound. The old open bucket's count is in the bucket
    /// for the row's max_ms. That bound is an upper bound for each of its requests.
    /// </summary>
    private static void Rebucket(SqliteConnection open)
    {
        var buckets = BucketColumns(open);

        if (buckets == Latency.Count) return;

        if (buckets != Latency.LegacyBounds.Length + 1)
        {
            throw new InvalidOperationException(
                $"The requests table has {buckets} duration buckets, and only {Latency.LegacyBounds.Length + 1} or {Latency.Count} are read.");
        }

        var legacy = Enumerable.Range(0, buckets).ToArray();
        var top = legacy[^1];

        string Moved(int bucket)
        {
            var terms = legacy[..^1]
                .Where(old => Latency.Bucket(Latency.LegacyBounds[old]) == bucket)
                .Select(old => $"legacy_b{old}")
                .Append($"CASE WHEN {MaxBucket} = {bucket} THEN legacy_b{top} ELSE 0 END");

            return $"b{bucket} = {string.Join(" + ", terms)}";
        }

        using var transaction = open.BeginTransaction();

        Execute(open, transaction, string.Concat(legacy.Select(old => $"ALTER TABLE requests RENAME COLUMN b{old} TO legacy_b{old};\n")));
        Execute(open, transaction, string.Concat(
            Enumerable.Range(0, Latency.Count).Select(bucket => $"ALTER TABLE requests ADD COLUMN b{bucket} INTEGER NOT NULL DEFAULT 0;\n")));
        Execute(open, transaction, $"UPDATE requests SET {string.Join(", ", Enumerable.Range(0, Latency.Count).Select(Moved))};");
        Execute(open, transaction, string.Concat(legacy.Select(old => $"ALTER TABLE requests DROP COLUMN legacy_b{old};\n")));

        transaction.Commit();
    }

    private static int BucketColumns(SqliteConnection open)
    {
        using var command = open.CreateCommand();
        command.CommandText = "SELECT count(*) FROM pragma_table_info('requests') WHERE name GLOB 'b[0-9]*';";

        return Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    // The new bucket holding max_ms, as Latency.Bucket computes it.
    private static string MaxBucket =>
        $"CASE {string.Concat(Latency.Bounds.Select((bound, bucket) => $"WHEN max_ms <= {bound.ToString(System.Globalization.CultureInfo.InvariantCulture)} THEN {bucket} "))}ELSE {Latency.Bounds.Length} END";

    public string Path { get; }

    private static string Schema =>
        $"""
        PRAGMA journal_mode = WAL;
        CREATE TABLE IF NOT EXISTS requests (
            hour INTEGER NOT NULL,
            area TEXT NOT NULL,
            method TEXT NOT NULL,
            route TEXT NOT NULL,
            entity TEXT NOT NULL,
            status INTEGER NOT NULL,
            cached INTEGER NOT NULL,
            count INTEGER NOT NULL,
            sum_ms REAL NOT NULL,
            max_ms REAL NOT NULL,
            {string.Join(",\n    ", Enumerable.Range(0, Latency.Count).Select(bucket => $"b{bucket} INTEGER NOT NULL"))},
            PRIMARY KEY (hour, area, method, route, entity, status, cached)
        ) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS agents (
            day INTEGER NOT NULL,
            browser TEXT NOT NULL,
            major INTEGER NOT NULL,
            os TEXT NOT NULL,
            mobile INTEGER NOT NULL,
            area TEXT NOT NULL,
            status_class INTEGER NOT NULL,
            count INTEGER NOT NULL,
            PRIMARY KEY (day, browser, major, os, mobile, area, status_class)
        ) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS errors (
            hour INTEGER NOT NULL,
            category TEXT NOT NULL,
            exception TEXT NOT NULL,
            count INTEGER NOT NULL,
            PRIMARY KEY (hour, category, exception)
        ) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS minutes (
            minute INTEGER NOT NULL,
            kind TEXT NOT NULL,
            area TEXT NOT NULL,
            count INTEGER NOT NULL,
            PRIMARY KEY (minute, kind, area)
        ) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS failures (
            hour INTEGER NOT NULL,
            reason TEXT NOT NULL,
            status INTEGER NOT NULL,
            area TEXT NOT NULL,
            method TEXT NOT NULL,
            route TEXT NOT NULL,
            entity TEXT NOT NULL,
            browser TEXT NOT NULL,
            os TEXT NOT NULL,
            count INTEGER NOT NULL,
            PRIMARY KEY (hour, reason, status, area, method, route, entity, browser, os)
        ) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS failure_minutes (
            minute INTEGER NOT NULL,
            reason TEXT NOT NULL,
            count INTEGER NOT NULL,
            PRIMARY KEY (minute, reason)
        ) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS samples (
            minute INTEGER NOT NULL PRIMARY KEY,
            running INTEGER NOT NULL,
            queued INTEGER NOT NULL,
            pool_queue INTEGER NOT NULL,
            circuits INTEGER NOT NULL,
            processor REAL NOT NULL,
            memory INTEGER NOT NULL,
            heap INTEGER NOT NULL
        ) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS starts (
            started INTEGER NOT NULL PRIMARY KEY,
            seen INTEGER NOT NULL,
            stopped INTEGER
        ) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS log_routes (
            id INTEGER PRIMARY KEY,
            area TEXT NOT NULL,
            method TEXT NOT NULL,
            route TEXT NOT NULL,
            entity TEXT NOT NULL,
            UNIQUE (area, method, route, entity)
        );
        CREATE TABLE IF NOT EXISTS request_log (
            at_ms INTEGER NOT NULL,
            route_id INTEGER NOT NULL REFERENCES log_routes (id),
            entity_id INTEGER,
            status INTEGER NOT NULL,
            cached INTEGER NOT NULL,
            duration_us INTEGER,
            queue_us INTEGER,
            bytes INTEGER,
            browser TEXT NOT NULL,
            major INTEGER NOT NULL,
            os TEXT NOT NULL,
            mobile INTEGER NOT NULL
        );
        CREATE INDEX IF NOT EXISTS request_log_at ON request_log (at_ms);
        """;

    private SqliteConnection Open()
    {
        var open = new SqliteConnection(connection);
        open.Open();
        Execute(open, null, "PRAGMA busy_timeout = 5000;");

        return open;
    }

    private static void Execute(SqliteConnection open, SqliteTransaction? transaction, string sql)
    {
        using var command = open.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    public void Write(UsageBatch batch)
    {
        if (batch.Empty) return;

        using var open = Open();
        using var transaction = open.BeginTransaction();

        WriteRequests(open, transaction, batch.Requests);
        WriteAgents(open, transaction, batch.Agents);
        WriteErrors(open, transaction, batch.Errors);
        WriteMinutes(open, transaction, batch.Minutes);
        WriteFailures(open, transaction, batch.Failures);
        WriteFailureMinutes(open, transaction, batch.FailureMinutes);
        WriteLog(open, transaction, batch.Log);

        transaction.Commit();
    }

    private static void WriteLog(SqliteConnection open, SqliteTransaction transaction, IReadOnlyList<LoggedRequest> log)
    {
        if (log.Count == 0) return;

        var routes = RouteIds(open, transaction, log.Select(request => (request.Area, request.Method, request.Route, request.Entity)).Distinct());

        using var command = open.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO request_log
                (at_ms, route_id, entity_id, status, cached, duration_us, queue_us, bytes, browser, major, os, mobile)
            VALUES ($at, $route, $id, $status, $cached, $duration, $queue, $bytes, $browser, $major, $os, $mobile);
            """;

        string[] names = ["$at", "$route", "$id", "$status", "$cached", "$duration", "$queue", "$bytes", "$browser", "$major", "$os", "$mobile"];
        var parameters = names.Select(name => command.Parameters.Add(new SqliteParameter { ParameterName = name })).ToArray();

        foreach (var request in log)
        {
            object[] values =
            [
                request.At, routes[(request.Area, request.Method, request.Route, request.Entity)], (object?)request.Id ?? DBNull.Value,
                request.Status, request.Cached ? 1 : 0, (object?)request.Microseconds ?? DBNull.Value,
                (object?)request.QueueMicroseconds ?? DBNull.Value, (object?)request.Bytes ?? DBNull.Value,
                request.Agent.Browser, request.Agent.Major, request.Agent.Os, request.Agent.Mobile ? 1 : 0,
            ];

            for (var at = 0; at < values.Length; at++) parameters[at].Value = values[at];

            command.ExecuteNonQuery();
        }
    }

    public void Write(ServerSample sample)
    {
        using var open = Open();
        using var command = open.CreateCommand();
        command.CommandText =
            """
            INSERT INTO samples (minute, running, queued, pool_queue, circuits, processor, memory, heap)
            VALUES ($minute, $running, $queued, $pool, $circuits, $processor, $memory, $heap)
            ON CONFLICT DO UPDATE SET
                running = max(running, excluded.running),
                queued = max(queued, excluded.queued),
                pool_queue = max(pool_queue, excluded.pool_queue),
                circuits = max(circuits, excluded.circuits),
                processor = max(processor, excluded.processor),
                memory = max(memory, excluded.memory),
                heap = max(heap, excluded.heap);
            """;
        command.Parameters.AddWithValue("$minute", sample.Minute);
        command.Parameters.AddWithValue("$running", sample.Running);
        command.Parameters.AddWithValue("$queued", sample.Queued);
        command.Parameters.AddWithValue("$pool", sample.PoolQueue);
        command.Parameters.AddWithValue("$circuits", sample.Circuits);
        command.Parameters.AddWithValue("$processor", sample.Processor);
        command.Parameters.AddWithValue("$memory", sample.Memory);
        command.Parameters.AddWithValue("$heap", sample.Heap);
        command.ExecuteNonQuery();
    }

    public void Started(long started) =>
        WriteStart("INSERT OR IGNORE INTO starts (started, seen) VALUES ($started, $started);", started, started);

    public void Seen(long started, long at) =>
        WriteStart("UPDATE starts SET seen = $at WHERE started = $started;", started, at);

    public void Stopped(long started, long at) =>
        WriteStart("UPDATE starts SET seen = $at, stopped = $at WHERE started = $started;", started, at);

    private void WriteStart(string sql, long started, long at)
    {
        using var open = Open();
        using var command = open.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$started", started);
        if (sql.Contains("$at", StringComparison.Ordinal)) command.Parameters.AddWithValue("$at", at);
        command.ExecuteNonQuery();
    }

    /// <summary>The <c>log_routes</c> id of each route, with a row added for a route the table lacks.</summary>
    private static Dictionary<(UsageArea Area, string Method, string Route, string Entity), long> RouteIds(
        SqliteConnection open, SqliteTransaction transaction, IEnumerable<(UsageArea Area, string Method, string Route, string Entity)> routes)
    {
        using var command = open.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO log_routes (area, method, route, entity) VALUES ($area, $method, $route, $entity) ON CONFLICT DO NOTHING;
            SELECT id FROM log_routes WHERE area = $area AND method = $method AND route = $route AND entity = $entity;
            """;

        var area = command.Parameters.Add("$area", SqliteType.Text);
        var method = command.Parameters.Add("$method", SqliteType.Text);
        var route = command.Parameters.Add("$route", SqliteType.Text);
        var entity = command.Parameters.Add("$entity", SqliteType.Text);
        var ids = new Dictionary<(UsageArea, string, string, string), long>();

        foreach (var key in routes)
        {
            area.Value = key.Area.ToString();
            method.Value = key.Method;
            route.Value = key.Route;
            entity.Value = key.Entity;
            ids[key] = (long)command.ExecuteScalar()!;
        }

        return ids;
    }

    private static void WriteFailures(
        SqliteConnection open, SqliteTransaction transaction, IReadOnlyDictionary<FailureKey, long> failures)
    {
        using var command = open.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO failures (hour, reason, status, area, method, route, entity, browser, os, count)
            VALUES ($hour, $reason, $status, $area, $method, $route, $entity, $browser, $os, $count)
            ON CONFLICT DO UPDATE SET count = count + excluded.count;
            """;

        string[] names = ["$hour", "$reason", "$status", "$area", "$method", "$route", "$entity", "$browser", "$os", "$count"];
        var parameters = names.Select(name => command.Parameters.Add(new SqliteParameter { ParameterName = name })).ToArray();

        foreach (var (key, total) in failures)
        {
            object[] values =
            [
                key.Hour, key.Reason.ToString(), key.Status, key.Area.ToString(), key.Method, key.Route, key.Entity,
                key.Browser, key.Os, total,
            ];

            for (var at = 0; at < values.Length; at++) parameters[at].Value = values[at];

            command.ExecuteNonQuery();
        }
    }

    private static void WriteFailureMinutes(
        SqliteConnection open, SqliteTransaction transaction, IReadOnlyDictionary<FailureMinuteKey, long> minutes)
    {
        using var command = open.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO failure_minutes (minute, reason, count) VALUES ($minute, $reason, $count)
            ON CONFLICT DO UPDATE SET count = count + excluded.count;
            """;

        var minute = command.Parameters.Add("$minute", SqliteType.Integer);
        var reason = command.Parameters.Add("$reason", SqliteType.Text);
        var count = command.Parameters.Add("$count", SqliteType.Integer);

        foreach (var (key, total) in minutes)
        {
            minute.Value = key.Minute;
            reason.Value = key.Reason.ToString();
            count.Value = total;
            command.ExecuteNonQuery();
        }
    }

    private static void WriteMinutes(
        SqliteConnection open, SqliteTransaction transaction, IReadOnlyDictionary<MinuteKey, long> minutes)
    {
        using var command = open.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO minutes (minute, kind, area, count) VALUES ($minute, $kind, $area, $count)
            ON CONFLICT DO UPDATE SET count = count + excluded.count;
            """;

        var minute = command.Parameters.Add("$minute", SqliteType.Integer);
        var kind = command.Parameters.Add("$kind", SqliteType.Text);
        var area = command.Parameters.Add("$area", SqliteType.Text);
        var count = command.Parameters.Add("$count", SqliteType.Integer);

        foreach (var (key, total) in minutes)
        {
            minute.Value = key.Minute;
            kind.Value = key.Kind.ToString();
            area.Value = key.Area.ToString();
            count.Value = total;
            command.ExecuteNonQuery();
        }
    }

    private static void WriteRequests(
        SqliteConnection open, SqliteTransaction transaction, IReadOnlyDictionary<RequestKey, RequestTally> requests)
    {
        using var command = open.CreateCommand();
        command.Transaction = transaction;

        var bucketValues = string.Join(", ", Enumerable.Range(0, Latency.Count).Select(bucket => $"$b{bucket}"));
        var bucketSums = string.Join(", ", Enumerable.Range(0, Latency.Count).Select(bucket => $"b{bucket} = b{bucket} + excluded.b{bucket}"));

        command.CommandText =
            $"""
            INSERT INTO requests (hour, area, method, route, entity, status, cached, count, sum_ms, max_ms, {Buckets})
            VALUES ($hour, $area, $method, $route, $entity, $status, $cached, $count, $sum, $max, {bucketValues})
            ON CONFLICT DO UPDATE SET
                count = count + excluded.count,
                sum_ms = sum_ms + excluded.sum_ms,
                max_ms = max(max_ms, excluded.max_ms),
                {bucketSums};
            """;

        string[] names = ["$hour", "$area", "$method", "$route", "$entity", "$status", "$cached", "$count", "$sum", "$max"];
        var parameters = names.Concat(Enumerable.Range(0, Latency.Count).Select(bucket => $"$b{bucket}"))
            .Select(name => command.Parameters.Add(new SqliteParameter { ParameterName = name }))
            .ToArray();

        foreach (var (key, tally) in requests)
        {
            object[] values =
            [
                key.Hour, key.Area.ToString(), key.Method, key.Route, key.Entity, key.Status, key.Cached ? 1 : 0,
                tally.Count, tally.SumMilliseconds, tally.MaxMilliseconds,
            ];

            for (var at = 0; at < values.Length; at++) parameters[at].Value = values[at];
            for (var bucket = 0; bucket < Latency.Count; bucket++) parameters[values.Length + bucket].Value = tally.Buckets[bucket];

            command.ExecuteNonQuery();
        }
    }

    private static void WriteAgents(
        SqliteConnection open, SqliteTransaction transaction, IReadOnlyDictionary<AgentKey, long> agents)
    {
        using var command = open.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO agents (day, browser, major, os, mobile, area, status_class, count)
            VALUES ($day, $browser, $major, $os, $mobile, $area, $class, $count)
            ON CONFLICT DO UPDATE SET count = count + excluded.count;
            """;

        var day = command.Parameters.Add("$day", SqliteType.Integer);
        var browser = command.Parameters.Add("$browser", SqliteType.Text);
        var major = command.Parameters.Add("$major", SqliteType.Integer);
        var os = command.Parameters.Add("$os", SqliteType.Text);
        var mobile = command.Parameters.Add("$mobile", SqliteType.Integer);
        var area = command.Parameters.Add("$area", SqliteType.Text);
        var statusClass = command.Parameters.Add("$class", SqliteType.Integer);
        var count = command.Parameters.Add("$count", SqliteType.Integer);

        foreach (var (key, total) in agents)
        {
            day.Value = key.Day;
            browser.Value = key.Agent.Browser;
            major.Value = key.Agent.Major;
            os.Value = key.Agent.Os;
            mobile.Value = key.Agent.Mobile ? 1 : 0;
            area.Value = key.Area.ToString();
            statusClass.Value = key.StatusClass;
            count.Value = total;
            command.ExecuteNonQuery();
        }
    }

    private static void WriteErrors(
        SqliteConnection open, SqliteTransaction transaction, IReadOnlyDictionary<ErrorKey, long> errors)
    {
        using var command = open.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO errors (hour, category, exception, count) VALUES ($hour, $category, $exception, $count)
            ON CONFLICT DO UPDATE SET count = count + excluded.count;
            """;

        var hour = command.Parameters.Add("$hour", SqliteType.Integer);
        var category = command.Parameters.Add("$category", SqliteType.Text);
        var exception = command.Parameters.Add("$exception", SqliteType.Text);
        var count = command.Parameters.Add("$count", SqliteType.Integer);

        foreach (var (key, total) in errors)
        {
            hour.Value = key.Hour;
            category.Value = key.Category;
            exception.Value = key.Exception;
            count.Value = total;
            command.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Deletes every count older than the cutoff, and merges each hourly count older than the rollup
    /// into one count for its UTC day, so the database grows by day past the rollup. The request log is kept
    /// from the log cutoff on.
    /// </summary>
    public void Prune(DateTimeOffset cutoff, DateTimeOffset rollup, DateTimeOffset minutes, DateTimeOffset log)
    {
        using var open = Open();
        using var transaction = open.BeginTransaction();
        using var command = open.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            $"""
            DELETE FROM requests WHERE hour < $cutoff;
            DELETE FROM agents WHERE day < $cutoff;
            DELETE FROM errors WHERE hour < $cutoff;
            DELETE FROM minutes WHERE minute < $minutes;
            DELETE FROM failures WHERE hour < $cutoff;
            DELETE FROM failure_minutes WHERE minute < $minutes;
            DELETE FROM samples WHERE minute < $minutes;
            DELETE FROM starts WHERE started < $cutoff;
            DELETE FROM request_log WHERE at_ms < $log;

            CREATE TEMP TABLE rolled_requests AS
                SELECT hour / 86400 * 86400, area, method, route, entity, status, cached,
                       sum(count), sum(sum_ms), max(max_ms),
                       {string.Join(", ", Enumerable.Range(0, Latency.Count).Select(bucket => $"sum(b{bucket})"))}
                FROM requests WHERE hour < $rollup GROUP BY 1, 2, 3, 4, 5, 6, 7;
            DELETE FROM requests WHERE hour < $rollup;
            INSERT INTO requests SELECT * FROM rolled_requests;
            DROP TABLE rolled_requests;

            CREATE TEMP TABLE rolled_errors AS
                SELECT hour / 86400 * 86400, category, exception, sum(count)
                FROM errors WHERE hour < $rollup GROUP BY 1, 2, 3;
            DELETE FROM errors WHERE hour < $rollup;
            INSERT INTO errors SELECT * FROM rolled_errors;
            DROP TABLE rolled_errors;

            CREATE TEMP TABLE rolled_failures AS
                SELECT hour / 86400 * 86400, reason, status, area, method, route, entity, browser, os, sum(count)
                FROM failures WHERE hour < $rollup GROUP BY 1, 2, 3, 4, 5, 6, 7, 8, 9;
            DELETE FROM failures WHERE hour < $rollup;
            INSERT INTO failures SELECT * FROM rolled_failures;
            DROP TABLE rolled_failures;
            """;
        command.Parameters.AddWithValue("$cutoff", cutoff.ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$rollup", rollup.ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$minutes", minutes.ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$log", log.ToUnixTimeMilliseconds());
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    /// <summary>Deletes every count older than the cutoff and returns the freed pages to the disk.</summary>
    public void Clear(DateTimeOffset cutoff)
    {
        using var open = Open();
        using var transaction = open.BeginTransaction();
        using var command = open.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            DELETE FROM requests WHERE hour < $cutoff;
            DELETE FROM agents WHERE day < $cutoff;
            DELETE FROM errors WHERE hour < $cutoff;
            DELETE FROM minutes WHERE minute < $cutoff;
            DELETE FROM failures WHERE hour < $cutoff;
            DELETE FROM failure_minutes WHERE minute < $cutoff;
            DELETE FROM samples WHERE minute < $cutoff;
            DELETE FROM starts WHERE started < $cutoff;
            DELETE FROM request_log WHERE at_ms < $cutoff_ms;
            """;
        command.Parameters.AddWithValue("$cutoff", cutoff.ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$cutoff_ms", cutoff.ToUnixTimeMilliseconds());
        command.ExecuteNonQuery();
        transaction.Commit();

        using var vacuum = open.CreateCommand();
        vacuum.CommandText = "VACUUM;";
        vacuum.ExecuteNonQuery();
    }

    /// <summary>A consistent copy of the database, written to the given file.</summary>
    public void Snapshot(string file)
    {
        File.Delete(file);

        using var open = Open();
        using var command = open.CreateCommand();
        command.CommandText = "VACUUM INTO $file;";
        command.Parameters.AddWithValue("$file", file);
        command.ExecuteNonQuery();
    }

    // Request, error and cache counts, then duration sum, max, timed count and each bucket's uncached count.
    private static readonly string Timings =
        $"""
        sum(count),
               sum(CASE WHEN status BETWEEN 400 AND 499 THEN count ELSE 0 END),
               sum(CASE WHEN status >= 500 THEN count ELSE 0 END),
               sum(CASE WHEN cached = 1 THEN count ELSE 0 END),
               sum(sum_ms), max(max_ms), sum({string.Join(" + ", Enumerable.Range(0, Latency.Count).Select(bucket => $"b{bucket}"))}),
               {string.Join(", ", Enumerable.Range(0, Latency.Count).Select(bucket => $"sum(CASE WHEN cached = 0 THEN b{bucket} ELSE 0 END)"))}
        """;

    private const int TimingColumns = 7;

    private static (long Requests, long ClientErrors, long ServerErrors, long Cached, double? Mean, double? Max, Uncached Uncached)
        ReadTimings(SqliteDataReader row, int first)
    {
        var timed = row.GetInt64(first + 6);
        var buckets = Enumerable.Range(0, Latency.Count).Select(bucket => row.GetInt64(first + TimingColumns + bucket)).ToArray();

        return (
            row.GetInt64(first), row.GetInt64(first + 1), row.GetInt64(first + 2), row.GetInt64(first + 3),
            timed == 0 ? null : row.GetDouble(first + 4) / timed, timed == 0 ? null : row.GetDouble(first + 5),
            Uncached.Of(buckets));
    }

    /// <summary>
    /// Counts and durations by area. With a request log summary, an area's uncached durations are from the
    /// log, and an area with no logged uncached request keeps its buckets.
    /// </summary>
    public IReadOnlyList<AreaUsage> Areas(DateTimeOffset since, LogDurations? log = null) =>
        Read(
            $"SELECT area, {Timings} FROM requests WHERE hour >= $since GROUP BY area ORDER BY sum(count) DESC;",
            since,
            row =>
            {
                var timings = ReadTimings(row, 1);
                var area = Enum.Parse<UsageArea>(row.GetString(0));

                return new AreaUsage(
                    area, timings.Requests, timings.ClientErrors, timings.ServerErrors,
                    timings.Cached, timings.Mean, timings.Max, log?.Areas.GetValueOrDefault(area) ?? timings.Uncached);
            });

    /// <summary>
    /// Counts and durations by route. With a request log summary, a route's uncached durations are from the
    /// log, and a route with no logged uncached request keeps its buckets.
    /// </summary>
    public IReadOnlyList<RouteUsage> Routes(DateTimeOffset since, LogDurations? log = null) =>
        Read(
            $"""
            SELECT area, method, route, entity, {Timings}
            FROM requests WHERE hour >= $since
            GROUP BY area, method, route, entity ORDER BY sum(count) DESC;
            """,
            since,
            row =>
            {
                var timings = ReadTimings(row, 4);
                var key = new LogRoute(Enum.Parse<UsageArea>(row.GetString(0)), row.GetString(1), row.GetString(2), row.GetString(3));

                return new RouteUsage(
                    key.Area, key.Method, key.Route, key.Entity,
                    timings.Requests, timings.ClientErrors, timings.ServerErrors, timings.Cached,
                    timings.Mean, timings.Max, log?.Routes.GetValueOrDefault(key) ?? timings.Uncached);
            });

    /// <summary>
    /// Nearest-rank 50th, 95th and 99th percentiles of the logged uncached durations since the given time, with
    /// mean queue time and mean size, by area and by route.
    /// </summary>
    public LogDurations Durations(DateTimeOffset since)
    {
        var routes = Read(
            "SELECT id, area, method, route, entity FROM log_routes;",
            0L,
            row => (Id: row.GetInt64(0), Route: new LogRoute(
                Enum.Parse<UsageArea>(row.GetString(1)), row.GetString(2), row.GetString(3), row.GetString(4))))
            .ToDictionary(row => row.Id, row => row.Route);

        var logged = new Dictionary<long, LoggedDurations>();

        Read(
            """
            SELECT route_id, duration_us, queue_us, bytes FROM request_log
            WHERE at_ms >= $since AND cached = 0 AND duration_us IS NOT NULL;
            """,
            since.ToUnixTimeMilliseconds(),
            row =>
            {
                var id = row.GetInt64(0);

                if (!logged.TryGetValue(id, out var durations)) logged[id] = durations = new LoggedDurations();

                durations.Add(row.GetInt64(1), row.IsDBNull(2) ? null : row.GetInt64(2), row.IsDBNull(3) ? null : row.GetInt64(3));

                return 0;
            });

        var byRoute = logged.Where(pair => routes.ContainsKey(pair.Key)).ToDictionary(pair => routes[pair.Key], pair => pair.Value);
        var byArea = byRoute
            .GroupBy(pair => pair.Key.Area)
            .ToDictionary(group => group.Key, group => LoggedDurations.Merge(group.Select(pair => pair.Value)));

        return new LogDurations(
            byArea.ToDictionary(pair => pair.Key, pair => pair.Value.Uncached()),
            byRoute.ToDictionary(pair => pair.Key, pair => pair.Value.Uncached()));
    }

    /// <summary>The logged requests with the longest durations since the given time, longest first.</summary>
    public IReadOnlyList<LogRow> Slowest(DateTimeOffset since, int limit) =>
        Read(
            $"""
            SELECT log.at_ms, route.area, route.method, route.route, route.entity, log.entity_id, log.status, log.cached,
                   log.duration_us, log.queue_us, log.bytes, log.browser, log.major, log.os
            FROM request_log AS log JOIN log_routes AS route ON route.id = log.route_id
            WHERE log.at_ms >= $since AND log.duration_us IS NOT NULL
            ORDER BY log.duration_us DESC LIMIT {limit};
            """,
            since.ToUnixTimeMilliseconds(),
            row => new LogRow(
                DateTimeOffset.FromUnixTimeMilliseconds(row.GetInt64(0)), Enum.Parse<UsageArea>(row.GetString(1)),
                row.GetString(2), row.GetString(3), row.GetString(4), row.IsDBNull(5) ? null : row.GetInt32(5),
                row.GetInt32(6), row.GetInt32(7) == 1, row.GetInt64(8) / 1000.0,
                row.IsDBNull(9) ? null : row.GetInt64(9) / 1000.0, row.IsDBNull(10) ? null : row.GetInt64(10),
                row.GetString(11), row.GetInt32(12), row.GetString(13)));

    public IReadOnlyList<StatusUsage> Statuses(DateTimeOffset since) =>
        Read(
            "SELECT status, sum(count) FROM requests WHERE hour >= $since GROUP BY status ORDER BY status;",
            since,
            row => new StatusUsage(row.GetInt32(0), row.GetInt64(1)));

    public IReadOnlyList<ClientUsage> Clients(DateTimeOffset since) =>
        Read(
            $"""
            SELECT browser, os, mobile,
                   {Area(UsageArea.Page)}, {Area(UsageArea.Circuit)}, {Area(UsageArea.Card)},
                   {Area(UsageArea.Api)}, {Area(UsageArea.Tooltip)}, {Area(UsageArea.Static)}, sum(count),
                   sum(CASE WHEN status_class = 4 THEN count ELSE 0 END),
                   sum(CASE WHEN status_class = 5 THEN count ELSE 0 END)
            FROM agents WHERE day >= $since
            GROUP BY browser, os, mobile ORDER BY sum(count) DESC;
            """,
            UsageCounter.Day(since),
            row => new ClientUsage(
                row.GetString(0), row.GetString(1), row.GetInt32(2) == 1,
                row.GetInt64(3), row.GetInt64(4), row.GetInt64(5), row.GetInt64(6), row.GetInt64(7), row.GetInt64(8),
                row.GetInt64(9), row.GetInt64(10), row.GetInt64(11)));

    public IReadOnlyList<VersionErrors> Versions(DateTimeOffset since) =>
        Read(
            """
            SELECT area, browser, major, os, sum(count),
                   sum(CASE WHEN status_class = 4 THEN count ELSE 0 END),
                   sum(CASE WHEN status_class = 5 THEN count ELSE 0 END)
            FROM agents WHERE day >= $since
            GROUP BY area, browser, major, os HAVING sum(CASE WHEN status_class >= 4 THEN count ELSE 0 END) > 0
            ORDER BY 7 DESC, 6 DESC;
            """,
            UsageCounter.Day(since),
            row => new VersionErrors(
                Enum.Parse<UsageArea>(row.GetString(0)), row.GetString(1), row.GetInt32(2), row.GetString(3),
                row.GetInt64(4), row.GetInt64(5), row.GetInt64(6)));

    /// <summary>Requests per minute since the given time, by client kind.</summary>
    public IReadOnlyList<SeriesPoint> Minutes(DateTimeOffset since) =>
        Read(
            "SELECT minute, kind, sum(count) FROM minutes WHERE minute >= $since GROUP BY 1, 2 ORDER BY 1;",
            since,
            row => new SeriesPoint(row.GetInt64(0), row.GetString(1), row.GetInt64(2)));

    /// <summary>Requests per bucket of the given length since the given time, by area.</summary>
    public IReadOnlyList<SeriesPoint> Series(DateTimeOffset since, long bucketSeconds) =>
        Read(
            $"SELECT hour / {bucketSeconds} * {bucketSeconds}, area, sum(count) FROM requests WHERE hour >= $since GROUP BY 1, 2 ORDER BY 1;",
            since,
            row => new SeriesPoint(row.GetInt64(0), row.GetString(1), row.GetInt64(2)));

    /// <summary>4xx and 5xx responses per bucket of the given length since the given time.</summary>
    public IReadOnlyList<SeriesPoint> ErrorSeries(DateTimeOffset since, long bucketSeconds) =>
        Read(
            $"""
            SELECT hour / {bucketSeconds} * {bucketSeconds},
                   CASE WHEN status >= 500 THEN '{UsageRanges.ServerErrors}' ELSE '{UsageRanges.ClientErrors}' END,
                   sum(count)
            FROM requests WHERE hour >= $since AND status >= 400 GROUP BY 1, 2 ORDER BY 1;
            """,
            since,
            row => new SeriesPoint(row.GetInt64(0), row.GetString(1), row.GetInt64(2)));

    /// <summary>5xx responses per minute since the given time, by reason.</summary>
    public IReadOnlyList<SeriesPoint> FailureMinutes(DateTimeOffset since) =>
        Read(
            "SELECT minute, reason, sum(count) FROM failure_minutes WHERE minute >= $since GROUP BY 1, 2 ORDER BY 1;",
            since,
            row => new SeriesPoint(row.GetInt64(0), row.GetString(1), row.GetInt64(2)));

    public IReadOnlyList<FailureUsage> Failures(DateTimeOffset since) =>
        Read(
            """
            SELECT reason, status, area, method, route, entity, browser, os, sum(count)
            FROM failures WHERE hour >= $since
            GROUP BY 1, 2, 3, 4, 5, 6, 7, 8 ORDER BY 9 DESC;
            """,
            since,
            row => new FailureUsage(
                Enum.Parse<FailureReason>(row.GetString(0)), row.GetInt32(1), Enum.Parse<UsageArea>(row.GetString(2)),
                row.GetString(3), row.GetString(4), row.GetString(5), row.GetString(6), row.GetString(7), row.GetInt64(8)));

    public IReadOnlyList<ServerSample> Samples(DateTimeOffset since) =>
        Read(
            "SELECT minute, running, queued, pool_queue, circuits, processor, memory, heap FROM samples WHERE minute >= $since ORDER BY minute;",
            since,
            row => new ServerSample(
                row.GetInt64(0), row.GetInt32(1), row.GetInt32(2), row.GetInt32(3), row.GetInt32(4), row.GetDouble(5), row.GetInt64(6), row.GetInt64(7)));

    /// <summary>Process starts since the given time, newest first.</summary>
    public IReadOnlyList<ProcessStart> Starts(DateTimeOffset since) =>
        Read(
            "SELECT started, seen, stopped FROM starts WHERE started >= $since ORDER BY started DESC;",
            since,
            row => new ProcessStart(
                DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(0)),
                DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(1)),
                row.IsDBNull(2) ? null : DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(2))));

    private static string Area(UsageArea area) => $"sum(CASE WHEN area = '{area}' THEN count ELSE 0 END)";

    public IReadOnlyList<DayUsage> Days(DateTimeOffset since) =>
        Read(
            "SELECT hour / 86400 * 86400, area, sum(count) FROM requests WHERE hour >= $since GROUP BY 1, 2 ORDER BY 1;",
            since,
            row => new DayUsage(row.GetInt64(0), Enum.Parse<UsageArea>(row.GetString(1)), row.GetInt64(2)));

    public IReadOnlyList<ErrorUsage> Errors(DateTimeOffset since) =>
        Read(
            "SELECT category, exception, sum(count) FROM errors WHERE hour >= $since GROUP BY 1, 2 ORDER BY 3 DESC;",
            since,
            row => new ErrorUsage(row.GetString(0), row.GetString(1), row.GetInt64(2)));

    private IReadOnlyList<T> Read<T>(string sql, DateTimeOffset since, Func<SqliteDataReader, T> project) =>
        Read(sql, since.ToUnixTimeSeconds(), project);

    private IReadOnlyList<T> Read<T>(string sql, long since, Func<SqliteDataReader, T> project)
    {
        using var open = Open();
        using var command = open.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$since", since);

        using var reader = command.ExecuteReader();
        var rows = new List<T>();

        while (reader.Read()) rows.Add(project(reader));

        return rows;
    }
}
