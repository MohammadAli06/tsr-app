using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Tsr.Access.Api;
using Tsr.Search.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 169, part 4: what search shows after a link, for what this API controls (LINK-R16): the feed's source holds no document for the extra student and one for the member in the new class, and the query-time
/// re-check drops a stale hit of the extra student. Nothing is sent to the index (it is a full reconcile every 10 minutes).
/// </summary>
public sealed class LinkSearchTests
{
    private sealed class StaleIndex : ISearchIndex
    {
        public Task<IReadOnlyList<SearchHit>> SearchAsync(string kind, string text, SearchScope scope, int size, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<SearchHit>>([new SearchHit(LinkKit.Extra, "Extra Student"), new SearchHit(LinkKit.Member, "Real Member")]);
    }

    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task SeedAsync()
    {
        await LinkKit.SeedAsync();
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        kit = new MembershipTestKit();
    }

    [TearDown]
    public async Task StopAsync()
    {
        kit.Dispose();
        await TestDatabase.ExecuteAsync("truncate identity.token_aliases");
    }

    private static async Task<List<SearchDocument>> DocumentsAsync()
    {
        await using var run = await new SearchDocumentSource(new DbSettings(TestDatabase.AppConnection)).TryOpenAsync(CancellationToken.None) ?? throw new AssertionException("the lock was held");
        var documents = new List<SearchDocument>();
        await foreach (var document in run.DocumentsAsync(CancellationToken.None))
        {
            documents.Add(document);
        }

        return documents;
    }

    // TC-LINK-R16-01
    [Test]
    public async Task After_a_link_search_drops_the_extra_student_and_shows_the_member_in_the_new_class()
    {
        var before = await DocumentsAsync();
        Assert.That(before.Any(d => d.Token == LinkKit.Extra), Is.True, "the extra student is in the feed before the link");

        var reply = await kit.SendAsync(LinkKit.Admin, HttpMethod.Post, LinkKit.Path(LinkKit.Extra, LinkKit.Member), """{"resolutions":[]}""");
        Assert.That(reply.Status, Is.EqualTo(System.Net.HttpStatusCode.OK), reply.Body);

        var documents = await DocumentsAsync();
        Assert.That(documents.Any(d => d.Token == LinkKit.Extra), Is.False);
        var member = documents.Single(d => d.Token == LinkKit.Member);
        Assert.That(member.ClassIds, Is.EqualTo(new List<long> { LinkKit.ClassA }));
        var engine = new SearchEngine(new StaleIndex(), new SearchFacts(new DbSettings(TestDatabase.AppConnection)));
        var all = new Reach(true, null, [], null, null, new SearchReach(true, null, [], null));
        var answer = await engine.SearchAsync(new SearchAccess(all, new SearchReach(false, null, [], null), []), "real", [SearchPlans.StudentKind], CancellationToken.None);
        var results = answer.Groups.Single().Results;
        Assert.That(results.Select(r => r.Id), Is.EqualTo(new long[] { LinkKit.Member }));
        Assert.That(results.Single().Subtitle, Is.EqualTo("LK-A"));
    }
}
