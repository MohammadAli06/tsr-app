using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Tsr.Search.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Search.Api.Features.V1Events;

/// <summary>
/// SRCH-R18, R20 to R22 through the real routes: the three Library routes on a real Kestrel (loopback, port 0) with the host's body limit, a fake index and the real <see cref="SearchAnalytics"/>.
/// What these catch that the unit tests cannot: a slice that stops writing its event, writes a wrong count, or answers a body the server refuses with a 500.
/// </summary>
[TestFixture]
internal sealed class V1EventsRouteTests
{
    private const string ClickBody = """{"type":"search_click","surface":"articles","query":"sabr","slug":"s","rank":1}""";

    private sealed class RecordingIndex : ILibraryIndex
    {
        public bool FailBulk { get; set; }

        public List<string> Bulks { get; } = [];

        public bool IsConfigured => true;

        // Articles: the engine is "down", so the (empty) fallback answers. Lectures: five lectures exist, one is on the page.
        public Task<string> SearchAsync(string index, string body, CancellationToken ct) =>
            index == "tsr-lectures"
                ? Task.FromResult("""{"hits":{"total":{"value":5},"hits":[{"_score":1,"_source":{"slug":"a","title":"T a","url":"https://v/a"}}]}}""")
                : throw new SearchUnavailableException("down");

        public Task<bool> EnsureIndexAsync(string index, string mappingJson, CancellationToken ct) => Task.FromResult(true);

        public Task<IReadOnlyList<string>> ListIdsAsync(string index, CancellationToken ct) => throw new NotSupportedException();

        public Task BulkAsync(string ndjson, CancellationToken ct)
        {
            Bulks.Add(ndjson);
            return FailBulk ? throw new SearchUnavailableException("down") : Task.CompletedTask;
        }
    }

    private sealed class EmptyFallback : IArticleFallback
    {
        public Task<IReadOnlyList<ArticleResult>> SearchAsync(ArticleSearchRequest request, CancellationToken ct) => Task.FromResult<IReadOnlyList<ArticleResult>>([]);
    }

    private sealed class Host : IAsyncDisposable
    {
        private readonly WebApplication app;

        private Host(WebApplication app, RecordingIndex index, SearchAnalytics analytics, HttpClient client)
        {
            this.app = app;
            Index = index;
            Analytics = analytics;
            Client = client;
        }

        public RecordingIndex Index { get; }

        public SearchAnalytics Analytics { get; }

        public HttpClient Client { get; }

        public static async Task<Host> StartAsync()
        {
            var index = new RecordingIndex();
            var analytics = new SearchAnalytics(index, NullLogger.Instance);
            var builder = WebApplication.CreateSlimBuilder();
            // The host's own limit (hosts/api/Program.cs); Kestrel enforces it, which no in-memory test server does.
            builder.WebHost.ConfigureKestrel(options =>
            {
                options.Limits.MaxRequestBodySize = 2L * RequestBodies.MaxBytes;
                options.Listen(IPAddress.Loopback, 0);
            });
            builder.Services.AddSingleton(TimeProvider.System);
            builder.Services.AddSingleton(new MemberRateLimit(TimeProvider.System));
            builder.Services.AddSingleton<ILibraryIndex>(index);
            builder.Services.AddSingleton<IArticleFallback>(new EmptyFallback());
            builder.Services.AddSingleton<IQueryEmbedder>(NoQueryEmbedder.Instance);
            builder.Services.AddSingleton(new LectureSettings(null, 0, null));
            builder.Services.AddSingleton(analytics);
            var app = builder.Build();
            app.MapV1Events();
            Tsr.Search.Api.Features.V1Search.V1SearchSlice.MapV1Search(app);
            Tsr.Search.Api.Features.V1LectureSearch.V1LectureSearchSlice.MapV1LectureSearch(app);
            await app.StartAsync();
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            return new Host(app, index, analytics, new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(30) });
        }

        public Task<HttpResponseMessage> PostAsync(HttpContent content) => Client.PostAsync("/api/v1/events", content);

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.DisposeAsync();
        }
    }

    private static StringContent Text(string body) => new(body, Encoding.UTF8, "text/plain");

    private static JsonElement Event(RecordingIndex index, int at = 0) =>
        JsonElement.Parse(index.Bulks[at].Split('\n')[1]);

    // TC-SRCH-R20-03
    [Test]
    public async Task A_valid_click_answers_204_and_writes_the_click_event()
    {
        await using var host = await Host.StartAsync();

        using var response = await host.PostAsync(Text(ClickBody));
        await host.Analytics.WaitForWritesAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(host.Index.Bulks, Has.Count.EqualTo(1));
        Assert.That(Event(host.Index).GetProperty("type").GetString(), Is.EqualTo("search_click"));
        Assert.That(Event(host.Index).GetProperty("slug").GetString(), Is.EqualTo("s"));
    }

    // TC-SRCH-R22-04
    [Test]
    public async Task A_body_over_16_KB_answers_400_with_no_body_and_records_nothing()
    {
        await using var host = await Host.StartAsync();

        using var response = await host.PostAsync(Text(new string(' ', V1EventsSlice.MaxBodyBytes + 1)));
        await host.Analytics.WaitForWritesAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.Empty);
        Assert.That(host.Index.Bulks, Is.Empty);
    }

    // TC-SRCH-R22-05
    [Test]
    public async Task A_body_over_the_servers_limit_answers_400_with_no_body_and_records_nothing()
    {
        await using var host = await Host.StartAsync();

        // Only the headers and a byte are sent: the server refuses on the declared length at its first read, so no large upload races with the answer.
        var head = $"POST /api/v1/events HTTP/1.1\r\nHost: x\r\nContent-Type: text/plain\r\nContent-Length: {(2 * RequestBodies.MaxBytes) + 1}\r\nConnection: close\r\n\r\n ";
        using var socket = new System.Net.Sockets.TcpClient();
        await socket.ConnectAsync(host.Client.BaseAddress!.Host, host.Client.BaseAddress.Port);
        var stream = socket.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
        using var reader = new StreamReader(stream, Encoding.ASCII);
        var answer = await reader.ReadToEndAsync();
        await host.Analytics.WaitForWritesAsync();

        Assert.That(answer, Does.StartWith("HTTP/1.1 400"));
        Assert.That(answer, Does.EndWith("\r\n\r\n"), "no body");
        Assert.That(host.Index.Bulks, Is.Empty);
    }

    // TC-SRCH-R22-03
    [Test]
    public async Task The_121st_click_in_a_minute_answers_429_with_Retry_After_and_no_body()
    {
        await using var host = await Host.StartAsync();

        for (var i = 0; i < V1EventsSlice.MaxRequests; i++)
        {
            using var accepted = await host.PostAsync(Text(ClickBody));
            Assert.That(accepted.StatusCode, Is.EqualTo(HttpStatusCode.NoContent), "request " + (i + 1));
        }

        using var refused = await host.PostAsync(Text(ClickBody));

        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(refused.Headers.RetryAfter, Is.Not.Null);
        Assert.That(await refused.Content.ReadAsStringAsync(), Is.Empty);
    }

    // TC-SRCH-R18-04
    [Test]
    public async Task An_article_search_writes_one_articles_event_with_the_query_and_category()
    {
        await using var host = await Host.StartAsync();

        using var response = await host.Client.GetAsync("/api/v1/search?q=Sabr&category=fiqh");
        await host.Analytics.WaitForWritesAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(host.Index.Bulks, Has.Count.EqualTo(1));
        var written = Event(host.Index);
        Assert.That(written.GetProperty("type").GetString(), Is.EqualTo("search"));
        Assert.That(written.GetProperty("surface").GetString(), Is.EqualTo("articles"));
        Assert.That(written.GetProperty("query").GetString(), Is.EqualTo("Sabr"));
        Assert.That(written.GetProperty("category").GetString(), Is.EqualTo("fiqh"));
    }

    // TC-SRCH-R18-05
    [Test]
    public async Task A_lecture_search_writes_one_lectures_event_whose_result_count_is_the_total_not_the_page()
    {
        await using var host = await Host.StartAsync();

        using var response = await host.Client.GetAsync("/api/v1/lectures/search?q=sabr&language=en&limit=1");
        await host.Analytics.WaitForWritesAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(host.Index.Bulks, Has.Count.EqualTo(1));
        var written = Event(host.Index);
        Assert.That(written.GetProperty("surface").GetString(), Is.EqualTo("lectures"));
        Assert.That(written.GetProperty("result_count").GetInt32(), Is.EqualTo(5));
        Assert.That(written.GetProperty("language").GetString(), Is.EqualTo("en"));
    }

    // TC-SRCH-R21-05
    [Test]
    public async Task A_search_answers_the_same_when_the_analytics_write_fails()
    {
        await using var healthy = await Host.StartAsync();
        await using var failing = await Host.StartAsync();
        failing.Index.FailBulk = true;

        var good = await Answer(healthy);
        var bad = await Answer(failing);

        Assert.That(failing.Index.Bulks, Has.Count.EqualTo(1), "the write was tried");
        Assert.That(bad.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(bad.Results, Is.EqualTo(good.Results));
        Assert.That(bad.Pagination, Is.EqualTo(good.Pagination));
    }

    private static async Task<(HttpStatusCode Status, string Results, string Pagination)> Answer(Host host)
    {
        using var response = await host.Client.GetAsync("/api/v1/lectures/search?q=sabr&limit=1");
        await host.Analytics.WaitForWritesAsync();
        var root = JsonElement.Parse(await response.Content.ReadAsStringAsync());
        return (response.StatusCode, root.GetProperty("data").ToString(), root.GetProperty("pagination").ToString());
    }
}
