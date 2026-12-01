using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Tsr.Shared.Api;

namespace Tsr.Search.Api.Domain;

/// <summary>One first-page search of a Library route. <paramref name="Surface"/> is <c>articles</c> or <c>lectures</c>; <paramref name="Offset"/> and the raw <paramref name="Query"/> decide whether it is recorded at all.</summary>
internal sealed record SearchEvent(string Surface, string Query, int Offset, int ResultCount, string Engine, long TookMs, string? Language = null, string? Category = null);

/// <summary>A click on a search result, as the website's beacon posts it (tsr-web <c>api/v1/events/route.ts</c>).</summary>
internal sealed record ClickEvent(string Surface, string Query, string Slug, int Rank)
{
    private const int MaxQuery = 512;

    private const int MaxSlug = 256;

    private const int MaxRank = 1000;

    /// <summary>Reads and checks a posted body with tsr-web's rules; false for anything that is not exactly a <c>search_click</c> event (never throws).</summary>
    public static bool TryParse(string body, out ClickEvent? click)
    {
        click = null;
        try
        {
            using var document = JsonDocument.Parse(body);
            click = Read(document.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            // A string holding half a surrogate pair is not valid text: refused here (tsr-web accepts it; plan 3.10).
            return false;
        }

        return click is not null;
    }

    private static ClickEvent? Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || Text(root, "type") != "search_click")
        {
            return null;
        }

        var surface = Text(root, "surface");
        var query = Text(root, "query");
        var slug = Text(root, "slug");
        if (surface is not ("articles" or "lectures") || query is null || query.Trim().Length == 0 || query.Length > MaxQuery)
        {
            return null;
        }

        if (slug is not { Length: > 0 and <= MaxSlug } || !TryRank(root, out var rank))
        {
            return null;
        }

        return new ClickEvent(surface, query, slug, rank);
    }

    // JavaScript's Number.isInteger: 5.0 and 1e2 are whole numbers. A string is not a number.
    private static bool TryRank(JsonElement root, out int rank)
    {
        rank = 0;
        if (!root.TryGetProperty("rank", out var element) || element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out var value))
        {
            return false;
        }

        if (value != Math.Floor(value) || value < 0 || value > MaxRank)
        {
            return false;
        }

        rank = (int)value;
        return true;
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>
/// First-party search analytics (SRCH-R19 to SRCH-R22), as tsr-web's <c>api/lib/analytics-service.ts</c>: a fire-and-forget write of one anonymous document to the index <c>tsr-analytics</c> for each first-page search
/// and each result click. It never blocks or fails the request it observes: every failure is swallowed and warned once per process (the line names the error, never the query), at most <see cref="MaxInFlight"/> writes run at once
/// (more are dropped; 8, because analytics shares the Elasticsearch connection pool with the searches, so a hung analytics index must not hold many connections), and a write gives up after <see cref="WriteTimeout"/>. It stores no address, cookie or user agent; the event types carry none. The document goes through the index's bulk call as one <c>index</c> action
/// (the boundary <see cref="ILibraryIndex"/> already has, so no new method is faked). Registered as a singleton.
/// </summary>
internal sealed partial class SearchAnalytics(ILibraryIndex index, ILogger logger)
{
    public const string IndexName = "tsr-analytics";

    public const int MaxInFlight = 8;

    private const int MaxQuery = 512;

    private const int MaxSlug = 256;

    private const string Action = """{"index":{"_index":"tsr-analytics"}}""";

    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(10);

    // Explicit mapping, tsr-web's: query_norm and slug must be keyword (aggregatable); dynamic mapping would make them text.
    internal const string Mapping =
        """
        {"mappings":{"properties":{"ts":{"type":"date"},"type":{"type":"keyword"},"surface":{"type":"keyword"},"query":{"type":"text"},"query_norm":{"type":"keyword","ignore_above":512},"result_count":{"type":"integer"},"zero_results":{"type":"boolean"},"engine":{"type":"keyword"},"took_ms":{"type":"integer"},"language":{"type":"keyword"},"category":{"type":"keyword"},"slug":{"type":"keyword"},"rank":{"type":"integer"}}}}
        """;

    private readonly object gate = new();

    private readonly ConcurrentDictionary<Task, byte> writes = new();

    private int inFlight;

    private int warned;

    private Task? indexing;

    /// <summary>Starts the write of a first-page search; does nothing for a blank query or a later page. Returns at once.</summary>
    public void RecordSearch(SearchEvent searchEvent)
    {
        if (SearchEventJson(searchEvent, DateTimeOffset.UtcNow) is { } document)
        {
            Start(document);
        }
    }

    /// <summary>Starts the write of a click. Returns at once.</summary>
    public void RecordClick(ClickEvent click) => Start(ClickEventJson(click, DateTimeOffset.UtcNow));

    /// <summary>The document of a search, or null when it is not recorded: not the first page, or a query that is blank after a trim (lecture browse).</summary>
    public static string? SearchEventJson(SearchEvent searchEvent, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(searchEvent);
        var query = searchEvent.Query.Trim();
        if (searchEvent.Offset != 0 || query.Length == 0)
        {
            return null;
        }

        return Write(json =>
        {
            Header(json, now, "search", searchEvent.Surface, query);
            json.WriteNumber("result_count", searchEvent.ResultCount);
            json.WriteBoolean("zero_results", searchEvent.ResultCount == 0);
            json.WriteString("engine", searchEvent.Engine);
            json.WriteNumber("took_ms", searchEvent.TookMs);
            if (!string.IsNullOrEmpty(searchEvent.Language))
            {
                json.WriteString("language", searchEvent.Language);
            }

            if (!string.IsNullOrEmpty(searchEvent.Category))
            {
                json.WriteString("category", searchEvent.Category);
            }
        });
    }

    /// <summary>The document of a click (its fields were checked by <see cref="ClickEvent.TryParse"/>).</summary>
    public static string ClickEventJson(ClickEvent click, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(click);
        return Write(json =>
        {
            Header(json, now, "search_click", click.Surface, click.Query.Trim());
            json.WriteString("slug", Cut(click.Slug, MaxSlug));
            json.WriteNumber("rank", click.Rank);
        });
    }

    /// <summary>tsr-web <c>normalizeQuery</c>: trimmed, lower-cased, each run of white space folded to one space, cut to 512.</summary>
    public static string Normalize(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var folded = new StringBuilder(query.Length);
        var space = false;
        foreach (var c in query.Trim().ToLowerInvariant())
        {
            if (char.IsWhiteSpace(c))
            {
                space = true;
                continue;
            }

            if (space)
            {
                folded.Append(' ');
                space = false;
            }

            folded.Append(c);
        }

        return Cut(folded.ToString(), MaxQuery);
    }

    /// <summary>Makes the index when it is not made yet (once; a failure is tried again by the next event), then sends the document. Never throws.</summary>
    internal async Task WriteAsync(string document)
    {
        try
        {
            using var timeout = new CancellationTokenSource(WriteTimeout);
            await EnsureIndexAsync(timeout.Token);
            await index.BulkAsync(Action + "\n" + document + "\n", timeout.Token);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Warn(exception);
        }
    }

    /// <summary>Completes when every write started so far has ended. For tests.</summary>
    internal Task WaitForWritesAsync() => Task.WhenAll(writes.Keys);

    private void Start(string document)
    {
        if (!index.IsConfigured)
        {
            return;
        }

        if (Interlocked.Increment(ref inFlight) > MaxInFlight)
        {
            Interlocked.Decrement(ref inFlight);
            return;
        }

        var write = WriteAsync(document);
        writes[write] = 0;
        _ = write.ContinueWith(
            finished =>
            {
                writes.TryRemove(finished, out _);
                Interlocked.Decrement(ref inFlight);
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    // One creator at a time: concurrent first events share one create call (two PUTs would get one refused). A failed or cancelled attempt is forgotten, so the next event tries again.
    private async Task EnsureIndexAsync(CancellationToken ct)
    {
        Task attempt;
        lock (gate)
        {
            attempt = indexing ??= index.EnsureIndexAsync(IndexName, Mapping, ct);
        }

        try
        {
            await attempt;
        }
        catch (Exception)
        {
            lock (gate)
            {
                indexing = ReferenceEquals(indexing, attempt) ? null : indexing;
            }

            throw;
        }
    }

    private void Warn(Exception exception)
    {
        if (Interlocked.Exchange(ref warned, 1) == 0)
        {
            // The text of a SearchUnavailableException is a fixed reason that never holds content; any other exception is named by its type only.
            var reason = exception is SearchUnavailableException ? exception.Message : exception.GetType().Name;
            LogWriteFailed(logger, reason);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Search analytics write failed, further failures are not logged: {Reason}")]
    private static partial void LogWriteFailed(ILogger logger, string reason);

    private static void Header(Utf8JsonWriter json, DateTimeOffset now, string type, string surface, string query)
    {
        json.WriteString("ts", WebsiteV1.Iso(now));
        json.WriteString("type", type);
        json.WriteString("surface", surface);
        json.WriteString("query", Cut(query, MaxQuery));
        json.WriteString("query_norm", Normalize(query));
    }

    private static string Write(Action<Utf8JsonWriter> fields)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            fields(json);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // A cut in UTF-16 units, as JavaScript's slice, but never between the halves of a surrogate pair (that would not be valid text).
    private static string Cut(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        var length = char.IsHighSurrogate(text[max - 1]) ? max - 1 : max;
        return text[..length];
    }
}
