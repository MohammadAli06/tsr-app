using System.Text.Json;
using NUnit.Framework;

namespace Tsr.Search.Api.Domain;

/// <summary>The search report's request body and the reading of its answer (SRCH-R23, R24, R30, R31), against hand-made answers of the shape Elasticsearch 9.2.3 gives.</summary>
[TestFixture]
internal sealed class SearchReportQueryTests
{
    private sealed record Bucket(string Key, int Count, int? None = null);

    private static readonly string[] TiedOrder = ["a/articles", "a/lectures", "b/articles"];

    // U+FB50 is one UTF-16 unit (0xFB50); U+1F600 is two (0xD83D 0xDE00). By code point U+FB50 comes first; by UTF-16 unit it comes last.
    private static readonly string[] CodePointOrder = ["\uFB50", "\U0001F600"];

    private static readonly string[] EnsureThenSearch = ["ensure:tsr-analytics", "search:tsr-analytics"];

    private static string Buckets(params Bucket[] buckets) =>
        "{\"buckets\":[" + string.Join(",", buckets.Select(b =>
            $"{{\"key\":\"{b.Key}\",\"doc_count\":{b.Count}" + (b.None is { } none ? $",\"none\":{{\"doc_count\":{none}}}" : string.Empty) + "}")) + "]}";

    private static string Answer(
        Bucket[]? topArticles = null,
        Bucket[]? topLectures = null,
        Bucket[]? noneArticles = null,
        Bucket[]? noneLectures = null,
        int inPeriod = 0,
        int usable = 0,
        int noTime = 0,
        string head = "\"timed_out\":false,\"_shards\":{\"total\":1,\"successful\":1,\"skipped\":0,\"failed\":0}") =>
        "{\"took\":3," + head + ",\"hits\":{\"hits\":[]},\"aggregations\":{"
        + $"\"no_time\":{{\"doc_count\":{noTime}}},"
        + $"\"in_period\":{{\"doc_count\":{inPeriod},\"usable\":{{\"doc_count\":{usable},"
        + $"\"top_articles\":{{\"doc_count\":0,\"queries\":{Buckets(topArticles ?? [])}}},"
        + $"\"top_lectures\":{{\"doc_count\":0,\"queries\":{Buckets(topLectures ?? [])}}},"
        + $"\"none_articles\":{{\"doc_count\":0,\"queries\":{Buckets(noneArticles ?? [])}}},"
        + $"\"none_lectures\":{{\"doc_count\":0,\"queries\":{Buckets(noneLectures ?? [])}}}"
        + "}}}}";

    [Test]
    public void The_no_result_list_counts_only_searches_that_found_nothing()
    {
        var report = SearchReportQuery.Read(Answer(
            noneArticles: [new Bucket("ghadir", 4)],
            noneLectures: [new Bucket("sabr", 2)]));

        Assert.That(report.NoResults, Is.EqualTo(new[] { new NoResultRow("ghadir", "articles", 4), new NoResultRow("sabr", "lectures", 2) }));
    }

    [Test]
    public void Equal_rows_are_ordered_by_query_then_articles_first()
    {
        var report = SearchReportQuery.Read(Answer(
            noneArticles: [new Bucket("b", 3), new Bucket("a", 3)],
            noneLectures: [new Bucket("a", 3)]));

        Assert.That(
            report.NoResults.Select(r => $"{r.Query}/{r.Surface}"),
            Is.EqualTo(TiedOrder));
    }

    [Test]
    public void Each_list_is_cut_to_50_rows()
    {
        var articles = Enumerable.Range(0, 50).Select(i => new Bucket($"a{i:00}", 100 - i, 1)).ToArray();
        var lectures = Enumerable.Range(0, 50).Select(i => new Bucket($"l{i:00}", 200 - i, 1)).ToArray();

        var report = SearchReportQuery.Read(Answer(
            topArticles: articles,
            topLectures: lectures,
            noneArticles: articles,
            noneLectures: lectures));

        Assert.That(report.Top, Has.Count.EqualTo(50));
        Assert.That(report.NoResults, Has.Count.EqualTo(50));
        Assert.That(report.Top.All(r => r.Surface == "lectures"), Is.True);
        Assert.That(report.Top[49].Searches, Is.EqualTo(151));
    }

    [Test]
    public void The_top_list_carries_searches_and_those_that_found_nothing()
    {
        var report = SearchReportQuery.Read(Answer(topArticles: [new Bucket("ghadir", 9, 4)]));

        Assert.That(report.Top, Is.EqualTo(new[] { new TopRow("ghadir", "articles", 9, 4) }));
    }

    [Test]
    public void The_request_covers_both_end_days_in_utc()
    {
        using var body = JsonDocument.Parse(SearchReportQuery.Body(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));

        var range = body.RootElement.GetProperty("aggregations").GetProperty("in_period").GetProperty("filter").GetProperty("range").GetProperty("ts");

        Assert.That(range.GetProperty("gte").GetString(), Is.EqualTo("2026-11-01T00:00:00Z"));
        Assert.That(range.GetProperty("lt").GetString(), Is.EqualTo("2026-12-01T00:00:00Z"));
    }

    // A date can hold no day after 31 December 9999, so that period has no end; a later day than today is allowed and holds no event.
    [Test]
    public void A_period_ending_on_the_last_day_a_date_can_hold_has_no_end()
    {
        using var body = JsonDocument.Parse(SearchReportQuery.Body(new DateOnly(9999, 12, 1), DateOnly.MaxValue));

        var range = body.RootElement.GetProperty("aggregations").GetProperty("in_period").GetProperty("filter").GetProperty("range").GetProperty("ts");

        Assert.That(range.GetRawText(), Is.EqualTo("{\"gte\":\"9999-12-01T00:00:00Z\"}"));
    }

    [Test]
    public void Equal_rows_are_ordered_by_code_point_in_both_lists()
    {
        var report = SearchReportQuery.Read(Answer(
            topArticles: [new Bucket("\U0001F600", 3, 3), new Bucket("\uFB50", 3, 3)],
            noneArticles: [new Bucket("\U0001F600", 3), new Bucket("\uFB50", 3)]));

        Assert.That(report.Top.Select(r => r.Query), Is.EqualTo(CodePointOrder));
        Assert.That(report.NoResults.Select(r => r.Query), Is.EqualTo(CodePointOrder));
    }

    // SRCH-R31: what makes a recorded search usable is decided by the request's filters, so each is pinned here.
    [Test]
    public void The_request_counts_a_search_as_usable_only_with_a_query_a_known_surface_and_a_result_count()
    {
        using var body = JsonDocument.Parse(SearchReportQuery.Body(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));
        var aggregations = body.RootElement.GetProperty("aggregations");
        var usable = aggregations.GetProperty("in_period").GetProperty("aggs").GetProperty("usable");

        Assert.That(aggregations.GetProperty("no_time").GetProperty("filter").GetRawText(), Is.EqualTo("{\"bool\":{\"must_not\":{\"exists\":{\"field\":\"ts\"}}}}"));
        Assert.That(
            usable.GetProperty("filter").GetRawText(),
            Is.EqualTo("{\"bool\":{\"filter\":[{\"exists\":{\"field\":\"query_norm\"}},{\"terms\":{\"surface\":[\"articles\",\"lectures\"]}},{\"range\":{\"result_count\":{\"gte\":0}}}]}}"));
    }

    [Test]
    public void The_request_counts_a_search_that_found_nothing_by_a_result_count_of_zero()
    {
        using var body = JsonDocument.Parse(SearchReportQuery.Body(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));
        var usable = body.RootElement.GetProperty("aggregations").GetProperty("in_period").GetProperty("aggs").GetProperty("usable").GetProperty("aggs");

        foreach (var surface in new[] { "articles", "lectures" })
        {
            Assert.That(usable.GetProperty("top_" + surface).GetProperty("filter").GetRawText(), Is.EqualTo($"{{\"term\":{{\"surface\":\"{surface}\"}}}}"));
            Assert.That(
                usable.GetProperty("top_" + surface).GetProperty("aggs").GetProperty("queries").GetProperty("aggs").GetProperty("none").GetProperty("filter").GetRawText(),
                Is.EqualTo("{\"term\":{\"result_count\":0}}"));
            Assert.That(
                usable.GetProperty("none_" + surface).GetProperty("filter").GetRawText(),
                Is.EqualTo($"{{\"bool\":{{\"filter\":[{{\"term\":{{\"surface\":\"{surface}\"}}}},{{\"term\":{{\"result_count\":0}}}}]}}}}"));
        }
    }

    [Test]
    public void The_request_reads_search_events_only()
    {
        using var body = JsonDocument.Parse(SearchReportQuery.Body(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));

        Assert.That(body.RootElement.GetProperty("query").GetRawText(), Is.EqualTo("{\"term\":{\"type\":\"search\"}}"));
        Assert.That(body.RootElement.GetProperty("size").GetInt32(), Is.Zero);
    }

    [Test]
    public void The_request_asks_for_50_queries_a_surface_ordered_by_count_then_key()
    {
        using var body = JsonDocument.Parse(SearchReportQuery.Body(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));

        var terms = body.RootElement.GetProperty("aggregations").GetProperty("in_period").GetProperty("aggs").GetProperty("usable")
            .GetProperty("aggs").GetProperty("top_lectures").GetProperty("aggs").GetProperty("queries").GetProperty("terms");

        Assert.That(terms.GetProperty("field").GetString(), Is.EqualTo("query_norm"));
        Assert.That(terms.GetProperty("size").GetInt32(), Is.EqualTo(50));
        Assert.That(terms.GetProperty("order").GetRawText(), Is.EqualTo("[{\"_count\":\"desc\"},{\"_key\":\"asc\"}]"));
    }

    [TestCase("\"timed_out\":true,\"_shards\":{\"total\":1,\"successful\":1,\"skipped\":0,\"failed\":0}")]
    [TestCase("\"timed_out\":false,\"_shards\":{\"total\":1,\"successful\":0,\"skipped\":0,\"failed\":1}")]
    public void A_partial_answer_is_a_failure(string head)
    {
        Assert.That(() => SearchReportQuery.Read(Answer(head: head)), Throws.TypeOf<SearchUnavailableException>());
    }

    [TestCase("not json")]
    [TestCase("{\"timed_out\":false,\"_shards\":{\"failed\":0}}")]
    public void An_answer_that_cannot_be_read_is_a_failure(string answer)
    {
        Assert.That(() => SearchReportQuery.Read(answer), Throws.TypeOf<SearchUnavailableException>());
    }

    [Test]
    public void Unusable_searches_are_counted_as_left_out()
    {
        var report = SearchReportQuery.Read(Answer(inPeriod: 10, usable: 7, noTime: 2));

        Assert.That(report.LeftOut, Is.EqualTo(5));
    }

    [Test]
    public async Task The_index_is_ensured_before_it_is_searched()
    {
        var index = new RecordingIndex(Answer());

        var report = await SearchReportQuery.ReadAsync(index, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), CancellationToken.None);

        Assert.That(index.Calls, Is.EqualTo(EnsureThenSearch));
        Assert.That(report.Top, Is.Empty);
    }

    private sealed class RecordingIndex(string answer) : ILibraryIndex
    {
        public List<string> Calls { get; } = [];

        public bool IsConfigured => true;

        public Task<string> SearchAsync(string index, string body, CancellationToken ct)
        {
            Calls.Add("search:" + index);
            return Task.FromResult(answer);
        }

        public Task<bool> EnsureIndexAsync(string index, string mappingJson, CancellationToken ct)
        {
            Calls.Add("ensure:" + index);
            return Task.FromResult(false);
        }

        public Task<IReadOnlyList<string>> ListIdsAsync(string index, CancellationToken ct) => throw new NotSupportedException();

        public Task BulkAsync(string ndjson, CancellationToken ct) => throw new NotSupportedException();
    }
}
