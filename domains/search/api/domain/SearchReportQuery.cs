using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Tsr.Search.Api.Domain;

/// <summary>A query that found nothing, with how many searches of it found nothing (SRCH-R23).</summary>
internal sealed record NoResultRow(string Query, string Surface, long Searches);

/// <summary>A query with its searches and how many of them found nothing (SRCH-R24).</summary>
internal sealed record TopRow(string Query, string Surface, long Searches, long NoResults);

internal sealed record SearchReportData(IReadOnlyList<NoResultRow> NoResults, IReadOnlyList<TopRow> Top, long LeftOut);

/// <summary>
/// The request of the search report (issue 159) and the reading of its answer. The body is written with <see cref="Utf8JsonWriter"/> and the answer read with <see cref="JsonDocument"/>, as
/// <see cref="ArticleSearchQuery"/> does, so nothing depends on reflection. One aggregation per surface, because a two-level <c>_count</c> then <c>_key</c> order is exact on a plain
/// <c>terms</c> aggregation of a one-shard index. The days are counted in UTC.
/// </summary>
internal static class SearchReportQuery
{
    public const int MaxRows = 50;

    private static readonly string[] Surfaces = ["articles", "lectures"];

    // Equal rows are ordered by query, code point by code point: the order Elasticsearch gives its keys (UTF-8 bytes). An ordinal comparison is by UTF-16 unit, which differs for a
    // character outside the basic plane.
    private static readonly Comparer<string> ByCodePoint = Comparer<string>.Create(CompareByCodePoint);

    /// <summary>Asks the index for the report. An answer that is partial or unreadable, and any engine failure, is a <see cref="SearchUnavailableException"/>.</summary>
    /// <exception cref="SearchUnavailableException">The index could not be read.</exception>
    public static async Task<SearchReportData> ReadAsync(ILibraryIndex index, DateOnly from, DateOnly to, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(index);

        // A missing index means that no search was ever recorded: it must answer empty lists, and a search of a missing index throws.
        await index.EnsureIndexAsync(SearchAnalytics.IndexName, SearchAnalytics.Mapping, ct);
        var answer = await index.SearchAsync(SearchAnalytics.IndexName, Body(from, to), ct);
        return Read(answer);
    }

    public static string Body(DateOnly from, DateOnly to)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteNumber("size", 0);
            json.WriteStartObject("query");
            WriteTerm(json, "type", "search");
            json.WriteEndObject();
            json.WriteStartObject("aggregations");
            WriteNoTime(json);
            WriteInPeriod(json, from, to);
            json.WriteEndObject();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <exception cref="SearchUnavailableException">The answer is partial, or is not the answer this request asks for.</exception>
    public static SearchReportData Read(string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        try
        {
            using var document = JsonDocument.Parse(answer);
            return ReadRoot(document.RootElement);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        {
            throw new SearchUnavailableException("Elasticsearch answered with a body that is not the search report answer");
        }
    }

    private static SearchReportData ReadRoot(JsonElement root)
    {
        if (root.GetProperty("timed_out").GetBoolean() || root.GetProperty("_shards").GetProperty("failed").GetInt64() > 0)
        {
            throw new SearchUnavailableException("Elasticsearch answered only in part");
        }

        var aggregations = root.GetProperty("aggregations");
        var inPeriod = aggregations.GetProperty("in_period");
        var usable = inPeriod.GetProperty("usable");
        var leftOut = inPeriod.GetProperty("doc_count").GetInt64() - usable.GetProperty("doc_count").GetInt64() + aggregations.GetProperty("no_time").GetProperty("doc_count").GetInt64();

        var top = Surfaces
            .SelectMany(surface => Buckets(usable, "top_" + surface).Select(bucket => new TopRow(bucket.Key, surface, bucket.Count, bucket.GetProperty("none").GetProperty("doc_count").GetInt64())))
            .OrderByDescending(row => row.Searches).ThenBy(row => row.Query, ByCodePoint).ThenBy(row => Array.IndexOf(Surfaces, row.Surface))
            .Take(MaxRows).ToList();
        var noResults = Surfaces
            .SelectMany(surface => Buckets(usable, "none_" + surface).Select(bucket => new NoResultRow(bucket.Key, surface, bucket.Count)))
            .OrderByDescending(row => row.Searches).ThenBy(row => row.Query, ByCodePoint).ThenBy(row => Array.IndexOf(Surfaces, row.Surface))
            .Take(MaxRows).ToList();
        return new SearchReportData(noResults, top, leftOut);
    }

    private static int CompareByCodePoint(string? left, string? right)
    {
        var leftRunes = (left ?? string.Empty).EnumerateRunes().GetEnumerator();
        var rightRunes = (right ?? string.Empty).EnumerateRunes().GetEnumerator();
        while (true)
        {
            var hasLeft = leftRunes.MoveNext();
            var hasRight = rightRunes.MoveNext();
            if (!hasLeft || !hasRight)
            {
                return hasLeft.CompareTo(hasRight);
            }

            var order = leftRunes.Current.Value.CompareTo(rightRunes.Current.Value);
            if (order != 0)
            {
                return order;
            }
        }
    }

    private readonly record struct Bucket(string Key, long Count, JsonElement Element)
    {
        public JsonElement GetProperty(string name) => Element.GetProperty(name);
    }

    private static IEnumerable<Bucket> Buckets(JsonElement usable, string name) =>
        usable.GetProperty(name).GetProperty("queries").GetProperty("buckets").EnumerateArray()
            .Select(bucket => new Bucket(bucket.GetProperty("key").GetString() ?? throw new InvalidOperationException("A bucket has no key"), bucket.GetProperty("doc_count").GetInt64(), bucket));

    private static void WriteNoTime(Utf8JsonWriter json)
    {
        json.WriteStartObject("no_time");
        json.WriteStartObject("filter");
        json.WriteStartObject("bool");
        json.WriteStartObject("must_not");
        WriteExists(json, "ts");
        json.WriteEndObject();
        json.WriteEndObject();
        json.WriteEndObject();
        json.WriteEndObject();
    }

    // The period ends before the midnight after its last day. The last day a date can hold has no day after it, so that period has no end.
    private static void WriteInPeriod(Utf8JsonWriter json, DateOnly from, DateOnly to)
    {
        json.WriteStartObject("in_period");
        json.WriteStartObject("filter");
        json.WriteStartObject("range");
        json.WriteStartObject("ts");
        json.WriteString("gte", Midnight(from));
        if (to < DateOnly.MaxValue)
        {
            json.WriteString("lt", Midnight(to.AddDays(1)));
        }

        json.WriteEndObject();
        json.WriteEndObject();
        json.WriteEndObject();
        json.WriteStartObject("aggs");
        WriteUsable(json);
        json.WriteEndObject();
        json.WriteEndObject();
    }

    private static string Midnight(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "T00:00:00Z";

    private static void WriteUsable(Utf8JsonWriter json)
    {
        json.WriteStartObject("usable");
        json.WriteStartObject("filter");
        json.WriteStartObject("bool");
        json.WriteStartArray("filter");
        json.WriteStartObject();
        WriteExists(json, "query_norm");
        json.WriteEndObject();
        json.WriteStartObject();
        json.WriteStartObject("terms");
        json.WriteStartArray("surface");
        foreach (var surface in Surfaces)
        {
            json.WriteStringValue(surface);
        }

        json.WriteEndArray();
        json.WriteEndObject();
        json.WriteEndObject();
        json.WriteStartObject();
        json.WriteStartObject("range");
        json.WriteStartObject("result_count");
        json.WriteNumber("gte", 0);
        json.WriteEndObject();
        json.WriteEndObject();
        json.WriteEndObject();
        json.WriteEndArray();
        json.WriteEndObject();
        json.WriteEndObject();
        json.WriteStartObject("aggs");
        foreach (var surface in Surfaces)
        {
            WriteTop(json, surface);
            WriteNone(json, surface);
        }

        json.WriteEndObject();
        json.WriteEndObject();
    }

    private static void WriteTop(Utf8JsonWriter json, string surface)
    {
        json.WriteStartObject("top_" + surface);
        json.WriteStartObject("filter");
        WriteTerm(json, "surface", surface);
        json.WriteEndObject();
        json.WriteStartObject("aggs");
        WriteQueries(json, withNone: true);
        json.WriteEndObject();
        json.WriteEndObject();
    }

    private static void WriteNone(Utf8JsonWriter json, string surface)
    {
        json.WriteStartObject("none_" + surface);
        json.WriteStartObject("filter");
        json.WriteStartObject("bool");
        json.WriteStartArray("filter");
        json.WriteStartObject();
        WriteTerm(json, "surface", surface);
        json.WriteEndObject();
        json.WriteStartObject();
        WriteTerm(json, "result_count", 0);
        json.WriteEndObject();
        json.WriteEndArray();
        json.WriteEndObject();
        json.WriteEndObject();
        json.WriteStartObject("aggs");
        WriteQueries(json, withNone: false);
        json.WriteEndObject();
        json.WriteEndObject();
    }

    private static void WriteQueries(Utf8JsonWriter json, bool withNone)
    {
        json.WriteStartObject("queries");
        json.WriteStartObject("terms");
        json.WriteString("field", "query_norm");
        json.WriteNumber("size", MaxRows);
        json.WriteStartArray("order");
        json.WriteStartObject();
        json.WriteString("_count", "desc");
        json.WriteEndObject();
        json.WriteStartObject();
        json.WriteString("_key", "asc");
        json.WriteEndObject();
        json.WriteEndArray();
        json.WriteEndObject();
        if (withNone)
        {
            json.WriteStartObject("aggs");
            json.WriteStartObject("none");
            json.WriteStartObject("filter");
            WriteTerm(json, "result_count", 0);
            json.WriteEndObject();
            json.WriteEndObject();
            json.WriteEndObject();
        }

        json.WriteEndObject();
    }

    private static void WriteExists(Utf8JsonWriter json, string field)
    {
        json.WriteStartObject("exists");
        json.WriteString("field", field);
        json.WriteEndObject();
    }

    private static void WriteTerm(Utf8JsonWriter json, string field, string value)
    {
        json.WriteStartObject("term");
        json.WriteString(field, value);
        json.WriteEndObject();
    }

    private static void WriteTerm(Utf8JsonWriter json, string field, int value)
    {
        json.WriteStartObject("term");
        json.WriteNumber(field, value);
        json.WriteEndObject();
    }
}
