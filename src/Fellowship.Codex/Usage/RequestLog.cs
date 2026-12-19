using System.Diagnostics;
using System.IO.Pipelines;

using Microsoft.AspNetCore.Http.Features;

namespace Fellowship.Codex.Usage;

/// <summary>
/// One request in the request log. It has no address, no client tag and no query string, so no row
/// identifies a visitor.
/// </summary>
/// <param name="At">Unix time in milliseconds of the request's arrival.</param>
/// <param name="Id">The route's <c>id</c> value.</param>
/// <param name="Microseconds">Time to the response's end. A circuit's request has none.</param>
/// <param name="QueueMicroseconds">Time in the rate limiter's queue. A request the limiter never admitted has none.</param>
/// <param name="Bytes">Response body bytes, after compression. A WebSocket request has none.</param>
public readonly record struct LoggedRequest(
    long At,
    UsageArea Area,
    string Method,
    string Route,
    string Entity,
    int? Id,
    int Status,
    bool Cached,
    long? Microseconds,
    long? QueueMicroseconds,
    long? Bytes,
    Agent Agent);

/// <summary>Times on either side of the rate limiter. Their difference is the request's time in its queue.</summary>
public static class RequestQueue
{
    private static readonly object Arrived = new();

    private static readonly object Admitted = new();

    /// <summary>The rate limiter, with a time mark before it and after it.</summary>
    public static IApplicationBuilder UseTimedRateLimiter(this IApplicationBuilder app) =>
        app.Use(Mark(Arrived)).UseRateLimiter().Use(Mark(Admitted));

    public static long? Microseconds(HttpContext http) =>
        http.Items.TryGetValue(Arrived, out var arrived) && arrived is long start &&
        http.Items.TryGetValue(Admitted, out var admitted) && admitted is long end
            ? Stopwatch.GetElapsedTime(start, end).Ticks / TimeSpan.TicksPerMicrosecond
            : null;

    private static Func<HttpContext, RequestDelegate, Task> Mark(object key) =>
        (http, next) =>
        {
            http.Items[key] = Stopwatch.GetTimestamp();

            return next(http);
        };
}

/// <summary>Response body that counts the bytes written through it to the body it wraps.</summary>
public sealed class CountingBody(IHttpResponseBodyFeature inner) : Stream, IHttpResponseBodyFeature
{
    private PipeWriter? writer;

    public long Bytes { get; private set; }

    public Stream Stream => this;

    public PipeWriter Writer => writer ??= PipeWriter.Create(this, new StreamPipeWriterOptions(leaveOpen: true));

    /// <summary>Flushes the bytes a handler left in <see cref="Writer" />, before the original body is restored.</summary>
    public async Task FlushWriterAsync()
    {
        if (writer is null) return;

        // A client gone before the flush has no use for the bytes.
        try
        {
            await writer.FlushAsync();
        }
        catch (Exception failure) when (failure is IOException or OperationCanceledException)
        {
        }
    }

    public void DisableBuffering() => inner.DisableBuffering();

    public Task StartAsync(CancellationToken cancellationToken = default) => inner.StartAsync(cancellationToken);

    // The file's bytes are written through this stream, so its writes count them and the file is opened once.
    public Task SendFileAsync(string path, long offset, long? count, CancellationToken cancellationToken = default) =>
        SendFileFallback.SendFileAsync(this, path, offset, count, cancellationToken);

    public async Task CompleteAsync()
    {
        if (writer is not null) await writer.CompleteAsync();

        await inner.CompleteAsync();
    }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        Bytes += count;
        inner.Stream.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        Bytes += buffer.Length;
        inner.Stream.Write(buffer);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        Bytes += count;

        return inner.Stream.WriteAsync(buffer, offset, count, cancellationToken);
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Bytes += buffer.Length;

        return inner.Stream.WriteAsync(buffer, cancellationToken);
    }

    public override void Flush() => inner.Stream.Flush();

    public override Task FlushAsync(CancellationToken cancellationToken) => inner.Stream.FlushAsync(cancellationToken);

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}
