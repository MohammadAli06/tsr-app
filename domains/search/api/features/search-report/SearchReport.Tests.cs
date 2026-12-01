using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Tsr.Search.Api.Domain;

namespace Tsr.Search.Api.Features.SearchReport;

/// <summary>
/// SRCH-R26 to R31 through the part of the slice after the sign-in and permission guards (<see cref="SearchReportSlice.ReportAsync"/>): the guards need a real <c>Permissions</c> (a database), so
/// their order is proved by the Hurl file. The answer is executed into a response, so the bytes are the ones a client reads.
/// </summary>
[TestFixture]
internal sealed class SearchReportTests
{
    private sealed class FakeIndex(string answer) : ILibraryIndex
    {
        public int Searches { get; private set; }

        public bool IsConfigured => true;

        public Task<string> SearchAsync(string index, string body, CancellationToken ct)
        {
            Searches++;
            return answer.Length == 0 ? throw new SearchUnavailableException("down") : Task.FromResult(answer);
        }

        public Task<bool> EnsureIndexAsync(string index, string mappingJson, CancellationToken ct) => Task.FromResult(true);

        public Task<IReadOnlyList<string>> ListIdsAsync(string index, CancellationToken ct) => throw new NotSupportedException();

        public Task BulkAsync(string ndjson, CancellationToken ct) => throw new NotSupportedException();
    }

    private static readonly string[] TopFields = ["from", "to", "no_results", "top", "left_out"];

    private static readonly string[] NoResultFields = ["query", "surface", "searches"];

    private static readonly string[] TopRowFields = ["query", "surface", "searches", "no_results"];

    private const string Head = "\"timed_out\":false,\"_shards\":{\"total\":1,\"successful\":1,\"skipped\":0,\"failed\":0}";

    private static string Answer(string topArticles = "", string noneArticles = "", int inPeriod = 0, int usable = 0, int noTime = 0) =>
        "{\"took\":3," + Head + ",\"hits\":{\"hits\":[]},\"aggregations\":{"
        + $"\"no_time\":{{\"doc_count\":{noTime}}},"
        + $"\"in_period\":{{\"doc_count\":{inPeriod},\"usable\":{{\"doc_count\":{usable},"
        + $"\"top_articles\":{{\"doc_count\":0,\"queries\":{{\"buckets\":[{topArticles}]}}}},"
        + "\"top_lectures\":{\"doc_count\":0,\"queries\":{\"buckets\":[]}},"
        + $"\"none_articles\":{{\"doc_count\":0,\"queries\":{{\"buckets\":[{noneArticles}]}}}},"
        + "\"none_lectures\":{\"doc_count\":0,\"queries\":{\"buckets\":[]}}"
        + "}}}}";

    private static async Task<(int Status, string Body)> RunAsync(string? from, string? to, ILibraryIndex index)
    {
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();
        var result = await SearchReportSlice.ReportAsync(from, to, index, CancellationToken.None);
        await result.ExecuteAsync(context);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        return (context.Response.StatusCode, await reader.ReadToEndAsync());
    }

    private static string Detail(string body) => JsonElement.Parse(body).GetProperty("detail").GetString()!;

    private static IEnumerable<string> Names(JsonElement element) => element.EnumerateObject().Select(p => p.Name);

    // TC-SRCH-R26-01
    [Test]
    public async Task A_row_holds_only_a_query_a_surface_and_counts()
    {
        var index = new FakeIndex(Answer(
            topArticles: "{\"key\":\"ghadir\",\"doc_count\":9,\"none\":{\"doc_count\":4}}",
            noneArticles: "{\"key\":\"ghadir\",\"doc_count\":4}",
            inPeriod: 9,
            usable: 9));

        var (status, body) = await RunAsync("2026-11-01", "2026-11-30", index);

        Assert.That(status, Is.EqualTo(200));
        var root = JsonElement.Parse(body);
        Assert.That(Names(root), Is.EqualTo(TopFields));
        Assert.That(root.GetProperty("from").GetString(), Is.EqualTo("2026-11-01"));
        Assert.That(root.GetProperty("to").GetString(), Is.EqualTo("2026-11-30"));
        Assert.That(Names(root.GetProperty("no_results")[0]), Is.EqualTo(NoResultFields));
        Assert.That(Names(root.GetProperty("top")[0]), Is.EqualTo(TopRowFields));
        Assert.That(root.GetProperty("no_results")[0].GetProperty("searches").GetInt64(), Is.EqualTo(4));
        Assert.That(root.GetProperty("top")[0].GetProperty("searches").GetInt64(), Is.EqualTo(9));
        Assert.That(root.GetProperty("top")[0].GetProperty("no_results").GetInt64(), Is.EqualTo(4));
    }

    // TC-SRCH-R27-01
    [Test]
    public async Task A_period_with_no_search_answers_two_empty_lists()
    {
        var (status, body) = await RunAsync("2026-11-01", "2026-11-30", new FakeIndex(Answer()));

        Assert.That(status, Is.EqualTo(200));
        var root = JsonElement.Parse(body);
        Assert.That(root.GetProperty("no_results").GetArrayLength(), Is.Zero);
        Assert.That(root.GetProperty("top").GetArrayLength(), Is.Zero);
        Assert.That(root.GetProperty("left_out").GetInt64(), Is.Zero);
    }

    // TC-SRCH-R29-01
    [TestCase(null, "2026-11-30", "The first day is missing or is not a date")]
    [TestCase("x", "2026-11-30", "The first day is missing or is not a date")]
    [TestCase("2026-11-01", null, "The last day is missing or is not a date")]
    [TestCase("2026-11-01", "x", "The last day is missing or is not a date")]
    [TestCase("2026-11-30", "2026-11-01", "The last day is before the first day")]
    [TestCase("2026-01-01", "2026-04-01", "The period is longer than 90 days")]
    [TestCase("x", "2026-11-01", "The first day is missing or is not a date")]
    public async Task A_bad_period_names_the_first_cause_in_order(string? from, string? to, string reason)
    {
        var index = new FakeIndex(Answer());

        var (status, body) = await RunAsync(from, to, index);

        Assert.That(status, Is.EqualTo(422));
        Assert.That(Detail(body), Is.EqualTo(reason));
        Assert.That(index.Searches, Is.Zero, "a bad period is never read");
    }

    // TC-SRCH-R29-02
    [Test]
    public async Task Ninety_days_is_allowed()
    {
        var (status, _) = await RunAsync("2026-01-01", "2026-03-31", new FakeIndex(Answer()));

        Assert.That(status, Is.EqualTo(200));
    }

    // A day after today is allowed and holds no event, up to the last day a date can hold.
    [Test]
    public async Task A_period_far_in_the_future_answers_two_empty_lists()
    {
        var (status, body) = await RunAsync("9999-12-01", "9999-12-31", new FakeIndex(Answer()));

        Assert.That(status, Is.EqualTo(200));
        var root = JsonElement.Parse(body);
        Assert.That(root.GetProperty("to").GetString(), Is.EqualTo("9999-12-31"));
        Assert.That(root.GetProperty("no_results").GetArrayLength(), Is.Zero);
        Assert.That(root.GetProperty("top").GetArrayLength(), Is.Zero);
    }

    // TC-SRCH-R30-01
    [Test]
    public async Task An_unreadable_index_answers_503_and_no_list()
    {
        var (status, body) = await RunAsync("2026-11-01", "2026-11-30", new FakeIndex(string.Empty));

        Assert.That(status, Is.EqualTo(503));
        Assert.That(Detail(body), Is.EqualTo("The search report is unavailable"));
        Assert.That(JsonElement.Parse(body).TryGetProperty("top", out _), Is.False);
        Assert.That(JsonElement.Parse(body).TryGetProperty("no_results", out _), Is.False);
    }

    // TC-SRCH-R31-01
    [Test]
    public async Task A_report_with_searches_left_out_still_answers_its_lists()
    {
        var index = new FakeIndex(Answer(
            topArticles: "{\"key\":\"sabr\",\"doc_count\":2,\"none\":{\"doc_count\":0}}",
            inPeriod: 6,
            usable: 2,
            noTime: 1));

        var (status, body) = await RunAsync("2026-11-01", "2026-11-30", index);

        Assert.That(status, Is.EqualTo(200));
        var root = JsonElement.Parse(body);
        Assert.That(root.GetProperty("left_out").GetInt64(), Is.EqualTo(5));
        Assert.That(root.GetProperty("top").GetArrayLength(), Is.EqualTo(1));
    }
}
