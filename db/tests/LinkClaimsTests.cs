using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 177, LINK-R28: an admin's link of an extra student closes the student's open claims, in the link's own transaction. Synthetic people 9164xx (see <see cref="LinkKit"/>): the extra student 916401, the members 916402 and 916403, the admin 916400.
/// </summary>
public sealed class LinkClaimsTests
{
    private const int Other = 916403;
    private const string Cancelled = "cdb00000000000000000000000000001";
    private const string Used = "cdb00000000000000000000000000002";
    private const string Valid = "cdb00000000000000000000000000003";

    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task SeedAsync()
    {
        await LinkKit.SeedAsync();
        await LinkKit.AddMemberAsync(Other, "Other Member", "1");
        kit = new MembershipTestKit();
    }

    [TearDown]
    public void TearDown() => kit.Dispose();

    private static Task AddClaimAsync(string code, string status, int? claimedBy = null) => TestDatabase.ExecuteAsync(
        "insert into classes.student_claims (code, extra_token, created_by, status, expires_at, claimed_by_token, created_at, updated_at) "
        + $"values ('{code}', {LinkKit.Extra}, (select id from identity.users where token = {LinkKit.Admin}), '{status}', now() + interval '3 days', "
        + $"{(claimedBy is int by ? by.ToString(System.Globalization.CultureInfo.InvariantCulture) : "null")}, timestamptz '2026-01-01 00:00:00+00', timestamptz '2026-01-01 00:00:00+00')");

    private static Task<string> ClaimAsync(string code) => TestDatabase.ScalarAsync<string>(
        $"select status::text || ':' || coalesce(claimed_by_token::text, '-') || ':' || (updated_at > timestamptz '2026-01-01 00:00:00+00')::text from classes.student_claims where code = '{code}'",
        TestDatabase.OwnerConnection);

    private Task<MembershipTestKit.Reply> LinkAsync(string json) =>
        kit.SendAsync(LinkKit.Admin, HttpMethod.Post, LinkKit.Path(LinkKit.Extra, LinkKit.Member), json);

    // TC-LINK-R28-01
    [Test]
    public async Task A_link_marks_the_valid_claim_used_by_the_member_and_leaves_the_closed_ones()
    {
        await AddClaimAsync(Cancelled, "cancelled");
        await AddClaimAsync(Used, "used", Other);
        await AddClaimAsync(Valid, "valid");

        var reply = await LinkAsync("""{"resolutions":[]}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await ClaimAsync(Valid), Is.EqualTo($"used:{LinkKit.Member}:true"));
        Assert.That(await ClaimAsync(Cancelled), Is.EqualTo("cancelled:-:false"));
        Assert.That(await ClaimAsync(Used), Is.EqualTo($"used:{Other}:false"));
    }

    // TC-LINK-R28-02
    [Test]
    public async Task A_link_credits_the_member_linked_to_over_the_member_whose_claim_was_waiting()
    {
        await AddClaimAsync(Valid, "waiting", Other);

        var reply = await LinkAsync("""{"resolutions":[]}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await ClaimAsync(Valid), Is.EqualTo($"used:{LinkKit.Member}:true"));
    }

    // TC-LINK-R28-03: a guard. A refused link rolls back, so the claim is untouched.
    [Test]
    public async Task A_link_refused_for_changed_records_leaves_the_claim_as_it_was()
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Member, joinedOn: "2026-02-02");
        await AddClaimAsync(Valid, "valid");

        var reply = await LinkAsync("""{"resolutions":[]}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Conflict), reply.Body);
        Assert.That(reply.Body, Does.Contain("records_changed"));
        Assert.That(await ClaimAsync(Valid), Is.EqualTo("valid:-:false"));
    }
}
