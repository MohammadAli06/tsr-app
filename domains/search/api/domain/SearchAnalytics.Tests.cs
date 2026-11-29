using System.Text.Json;
using Microsoft.Extensions.Logging;
using NUnit.Framework;

namespace Tsr.Search.Api.Domain;

/// <summary>
/// SRCH-R19 to SRCH-R22: the search event (the fields tsr-web writes, first page of a non-blank query only), the click event and its validation, and a write that can never reach the search answer.
/// </summary>
[TestFixture]
internal sealed class SearchAnalyticsTests
{
    private static readonly string[] SearchFields = ["ts", "type", "surface", "query", "query_norm", "result_count", "zero_results", "engine", "took_ms"];

    private static readonly string[] AllSearchFields = [.. SearchFields, "language", "category"];

    private static readonly string[] ClickFields = ["ts", "type", "surface", "query", "query_norm", "slug", "rank"];

    private static readonly string[] TwoActions = ["{\"index\":{\"_index\":\"tsr-analytics\"}}\n{\"a\":1}\n", "{\"index\":{\"_index\":\"tsr-analytics\"}}\n{\"a\":2}\n"];

    private static readonly DateTimeOffset Now = new(2026, 11, 29, 10, 30, 15, 123, TimeSpan.Zero);

    private sealed class FakeIndex(bool configured = true) : ILibraryIndex
    {
        public Func<Task>? OnEnsure { get; set; }

        public Func<Task>? OnBulk { get; set; }

        public int Ensures { get; private set; }

        public List<string> Bulks { get; } = [];

        public bool IsConfigured => configured;

        public Task<string> SearchAsync(string index, string body, CancellationToken ct) => throw new NotSupportedException();

        public async Task<bool> EnsureIndexAsync(string index, string mappingJson, CancellationToken ct)
        {
            Ensures++;
            Assert.That(index, Is.EqualTo("tsr-analytics"));
            Assert.That(JsonElement.Parse(mappingJson).GetProperty("mappings").GetProperty("properties").GetProperty("query_norm").GetProperty("type").GetString(), Is.EqualTo("keyword"));
            if (OnEnsure is not null)
            {
                await OnEnsure();
            }

            return true;
        }

        public Task<IReadOnlyList<string>> ListIdsAsync(string index, CancellationToken ct) => throw new NotSupportedException();

        public async Task BulkAsync(string ndjson, CancellationToken ct)
        {
            Bulks.Add(ndjson);
            if (OnBulk is not null)
            {
                await OnBulk();
            }
        }
    }

    private sealed class CapturingLogger : ILogger
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }

    private static SearchEvent Event(string query = "Patience", int offset = 0, int count = 3, string? language = null, string? category = null) =>
        new("articles", query, offset, count, "elasticsearch", 42, language, category);

    private static JsonElement Parse(string? json)
    {
        Assert.That(json, Is.Not.Null);
        return JsonElement.Parse(json!);
    }

    private static string[] Names(JsonElement element) => [.. element.EnumerateObject().Select(p => p.Name)];

    // TC-SRCH-R19-01
    [Test]
    public void A_search_event_has_tsr_webs_fields_and_no_more()
    {
        var doc = Parse(SearchAnalytics.SearchEventJson(Event(), Now));

        Assert.That(Names(doc), Is.EqualTo(SearchFields));
        Assert.That(doc.GetProperty("ts").GetString(), Is.EqualTo("2026-11-29T10:30:15.123Z"));
        Assert.That(doc.GetProperty("type").GetString(), Is.EqualTo("search"));
        Assert.That(doc.GetProperty("surface").GetString(), Is.EqualTo("articles"));
        Assert.That(doc.GetProperty("query").GetString(), Is.EqualTo("Patience"));
        Assert.That(doc.GetProperty("query_norm").GetString(), Is.EqualTo("patience"));
        Assert.That(doc.GetProperty("result_count").GetInt32(), Is.EqualTo(3));
        Assert.That(doc.GetProperty("zero_results").GetBoolean(), Is.False);
        Assert.That(doc.GetProperty("engine").GetString(), Is.EqualTo("elasticsearch"));
        Assert.That(doc.GetProperty("took_ms").GetInt64(), Is.EqualTo(42));
    }

    [Test]
    public void Language_and_category_are_written_only_when_set()
    {
        var both = Parse(SearchAnalytics.SearchEventJson(Event(language: "en", category: "Fiqh"), Now));
        var blank = Parse(SearchAnalytics.SearchEventJson(Event(language: "", category: ""), Now));

        Assert.That(both.GetProperty("language").GetString(), Is.EqualTo("en"));
        Assert.That(both.GetProperty("category").GetString(), Is.EqualTo("Fiqh"));
        Assert.That(blank.TryGetProperty("language", out _), Is.False);
        Assert.That(blank.TryGetProperty("category", out _), Is.False);
    }

    // TC-SRCH-R19-02
    [Test]
    public void The_query_is_cut_to_512_and_the_normal_form_is_trimmed_lowered_and_folded()
    {
        var long512 = new string('a', 600);
        var cut = Parse(SearchAnalytics.SearchEventJson(Event(query: long512), Now));
        var folded = Parse(SearchAnalytics.SearchEventJson(Event(query: "  Imam \t  MALIK \n al-Muwatta "), Now));

        Assert.That(cut.GetProperty("query").GetString(), Has.Length.EqualTo(512));
        Assert.That(cut.GetProperty("query_norm").GetString(), Has.Length.EqualTo(512));
        Assert.That(folded.GetProperty("query").GetString(), Is.EqualTo("Imam \t  MALIK \n al-Muwatta"));
        Assert.That(folded.GetProperty("query_norm").GetString(), Is.EqualTo("imam malik al-muwatta"));
    }

    [Test]
    public void A_cut_never_splits_a_surrogate_pair()
    {
        var text = new string('a', 511) + "\U0001F600";

        var doc = Parse(SearchAnalytics.SearchEventJson(Event(query: text), Now));

        Assert.That(doc.GetProperty("query").GetString(), Is.EqualTo(new string('a', 511)));
    }

    // TC-SRCH-R19-03
    [Test]
    public void No_results_is_a_zero_results_event()
    {
        var doc = Parse(SearchAnalytics.SearchEventJson(Event(count: 0), Now));

        Assert.That(doc.GetProperty("result_count").GetInt32(), Is.EqualTo(0));
        Assert.That(doc.GetProperty("zero_results").GetBoolean(), Is.True);
    }

    // TC-SRCH-R18-02
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("\t\n")]
    public void A_blank_query_writes_no_event(string query)
    {
        Assert.That(SearchAnalytics.SearchEventJson(Event(query: query), Now), Is.Null);
    }

    // TC-SRCH-R18-03
    [Test]
    public void Only_the_first_page_writes_an_event()
    {
        Assert.That(SearchAnalytics.SearchEventJson(Event(offset: 20), Now), Is.Null);
        Assert.That(SearchAnalytics.SearchEventJson(Event(offset: 0), Now), Is.Not.Null);
    }

    [Test]
    public void An_event_holds_no_address_cookie_or_agent_field()
    {
        var names = Names(Parse(SearchAnalytics.SearchEventJson(Event(language: "en", category: "x"), Now)));

        Assert.That(names, Is.SubsetOf(AllSearchFields));
    }

    // TC-SRCH-R20-01
    [Test]
    public void A_click_event_has_tsr_webs_fields()
    {
        var doc = Parse(SearchAnalytics.ClickEventJson(new ClickEvent("lectures", "  Sabr  ", "a-slug", 4), Now));

        Assert.That(Names(doc), Is.EqualTo(ClickFields));
        Assert.That(doc.GetProperty("type").GetString(), Is.EqualTo("search_click"));
        Assert.That(doc.GetProperty("surface").GetString(), Is.EqualTo("lectures"));
        Assert.That(doc.GetProperty("query").GetString(), Is.EqualTo("Sabr"));
        Assert.That(doc.GetProperty("query_norm").GetString(), Is.EqualTo("sabr"));
        Assert.That(doc.GetProperty("slug").GetString(), Is.EqualTo("a-slug"));
        Assert.That(doc.GetProperty("rank").GetInt32(), Is.EqualTo(4));
    }

    private static string Click(string type = "search_click", string surface = "articles", string query = "sabr", string slug = "s", string rank = "0") =>
        $$"""{"type":"{{type}}","surface":"{{surface}}","query":"{{query}}","slug":"{{slug}}","rank":{{rank}}}""";

    // TC-SRCH-R20-02
    [Test]
    public void A_valid_click_body_is_read()
    {
        Assert.That(ClickEvent.TryParse(Click(), out var click), Is.True);
        Assert.That(click, Is.EqualTo(new ClickEvent("articles", "sabr", "s", 0)));
    }

    [Test]
    public void A_whole_number_written_with_a_fraction_or_exponent_is_a_whole_number_as_in_javascript()
    {
        Assert.That(ClickEvent.TryParse(Click(rank: "5.0"), out var five), Is.True);
        Assert.That(five!.Rank, Is.EqualTo(5));
        Assert.That(ClickEvent.TryParse(Click(rank: "1e3"), out var thousand), Is.True);
        Assert.That(thousand!.Rank, Is.EqualTo(1000));
    }

    // TC-SRCH-R22-01
    [TestCase("""{"type":"search","surface":"articles","query":"q","slug":"s","rank":1}""", TestName = "wrong type")]
    [TestCase("""{"type":"search_click","surface":"videos","query":"q","slug":"s","rank":1}""", TestName = "unknown surface")]
    [TestCase("""{"type":"search_click","surface":"articles","query":"   ","slug":"s","rank":1}""", TestName = "blank query")]
    [TestCase("""{"type":"search_click","surface":"articles","query":"q","slug":"","rank":1}""", TestName = "empty slug")]
    [TestCase("""{"type":"search_click","surface":"articles","query":"q","slug":"s","rank":-1}""", TestName = "negative rank")]
    [TestCase("""{"type":"search_click","surface":"articles","query":"q","slug":"s","rank":1001}""", TestName = "rank over 1000")]
    [TestCase("""{"type":"search_click","surface":"articles","query":"q","slug":"s","rank":1.5}""", TestName = "fractional rank")]
    [TestCase("""{"type":"search_click","surface":"articles","query":"q","slug":"s","rank":"1"}""", TestName = "rank as text")]
    [TestCase("""{"type":"search_click","surface":"articles","query":"q","slug":"s"}""", TestName = "missing rank")]
    [TestCase("""{"type":"search_click","surface":"articles","query":5,"slug":"s","rank":1}""", TestName = "query not text")]
    [TestCase("""{"type":"search_click","surface":"articles","query":"\ud800","slug":"s","rank":1}""", TestName = "query with half a surrogate pair")]
    [TestCase("""{"type":"search_click","surface":"articles","query":"q","slug":"\udc00","rank":1}""", TestName = "slug with half a surrogate pair")]
    [TestCase("null", TestName = "null")]
    [TestCase("[]", TestName = "array")]
    [TestCase("7", TestName = "number")]
    [TestCase("not json", TestName = "not json")]
    [TestCase("", TestName = "empty body")]
    public void An_invalid_click_body_is_refused(string body)
    {
        Assert.That(ClickEvent.TryParse(body, out var click), Is.False);
        Assert.That(click, Is.Null);
    }

    [Test]
    public void The_text_limits_are_512_for_the_query_and_256_for_the_slug()
    {
        Assert.That(ClickEvent.TryParse(Click(query: new string('q', 512)), out _), Is.True);
        Assert.That(ClickEvent.TryParse(Click(query: new string('q', 513)), out _), Is.False);
        Assert.That(ClickEvent.TryParse(Click(slug: new string('s', 256)), out _), Is.True);
        Assert.That(ClickEvent.TryParse(Click(slug: new string('s', 257)), out _), Is.False);
    }

    // TC-SRCH-R21-01
    [Test]
    public async Task A_write_makes_the_index_once_and_sends_one_index_action_per_event()
    {
        var index = new FakeIndex();
        var analytics = new SearchAnalytics(index, new CapturingLogger());

        await analytics.WriteAsync("""{"a":1}""");
        await analytics.WriteAsync("""{"a":2}""");

        Assert.That(index.Ensures, Is.EqualTo(1));
        Assert.That(index.Bulks, Is.EqualTo(TwoActions));
    }

    // TC-SRCH-R18-01
    [Test]
    public async Task Recording_a_search_event_writes_it_in_the_background()
    {
        var index = new FakeIndex();
        var analytics = new SearchAnalytics(index, new CapturingLogger());

        analytics.RecordSearch(Event());
        await analytics.WaitForWritesAsync();

        Assert.That(index.Bulks, Has.Count.EqualTo(1));
        Assert.That(index.Bulks[0], Does.Contain("\"type\":\"search\""));
    }

    [Test]
    public async Task A_skipped_event_and_an_unconfigured_index_write_nothing()
    {
        var configured = new FakeIndex();
        var unconfigured = new FakeIndex(configured: false);
        var first = new SearchAnalytics(configured, new CapturingLogger());
        var second = new SearchAnalytics(unconfigured, new CapturingLogger());

        first.RecordSearch(Event(query: " "));
        first.RecordSearch(Event(offset: 20));
        second.RecordSearch(Event());
        await first.WaitForWritesAsync();
        await second.WaitForWritesAsync();

        Assert.That(configured.Bulks, Is.Empty);
        Assert.That(unconfigured.Ensures + unconfigured.Bulks.Count, Is.EqualTo(0));
    }

    // TC-SRCH-R21-02
    [Test]
    public async Task A_failing_write_never_throws_and_is_warned_once_without_the_query()
    {
        var logger = new CapturingLogger();
        var index = new FakeIndex { OnBulk = () => throw new SearchUnavailableException("Elasticsearch could not be reached: HttpRequestException") };
        var analytics = new SearchAnalytics(index, logger);

        Assert.DoesNotThrow(() => analytics.RecordSearch(Event(query: "secret words")));
        Assert.DoesNotThrow(() => analytics.RecordSearch(Event(query: "secret words")));
        await analytics.WaitForWritesAsync();

        Assert.That(logger.Warnings, Has.Count.EqualTo(1));
        Assert.That(logger.Warnings[0], Does.Not.Contain("secret"));
    }

    // TC-SRCH-R21-02
    [Test]
    public async Task A_failure_to_make_the_index_is_swallowed_and_the_next_event_tries_again()
    {
        var logger = new CapturingLogger();
        var fail = true;
        var index = new FakeIndex { OnEnsure = () => fail ? throw new SearchUnavailableException("down") : Task.CompletedTask };
        var analytics = new SearchAnalytics(index, logger);

        await analytics.WriteAsync("""{"a":1}""");
        fail = false;
        await analytics.WriteAsync("""{"a":2}""");

        Assert.That(index.Ensures, Is.EqualTo(2));
        Assert.That(index.Bulks, Has.Count.EqualTo(1));
        Assert.That(logger.Warnings, Has.Count.EqualTo(1));
    }

    // TC-SRCH-R21-03
    [Test]
    public void A_write_that_never_finishes_does_not_hold_the_caller()
    {
        var never = new TaskCompletionSource();
        var index = new FakeIndex { OnBulk = () => never.Task };
        var analytics = new SearchAnalytics(index, new CapturingLogger());

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        analytics.RecordSearch(Event());
        analytics.RecordClick(new ClickEvent("articles", "q", "s", 1));

        Assert.That(System.Diagnostics.Stopwatch.GetElapsedTime(started), Is.LessThan(TimeSpan.FromSeconds(1)));
        never.SetResult();
    }

    // TC-SRCH-R21-04
    [Test]
    public async Task Writes_in_flight_are_bounded()
    {
        var gate = new TaskCompletionSource();
        var index = new FakeIndex { OnBulk = () => gate.Task };
        var analytics = new SearchAnalytics(index, new CapturingLogger());

        for (var i = 0; i < SearchAnalytics.MaxInFlight + 20; i++)
        {
            analytics.RecordSearch(Event());
        }

        gate.SetResult();
        await analytics.WaitForWritesAsync();

        Assert.That(index.Bulks, Has.Count.EqualTo(SearchAnalytics.MaxInFlight));
    }
}
