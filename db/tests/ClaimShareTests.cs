using System.Net;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 177, the share (POST /admin/extra-students/{token}/claim-link) and the checks it shares with the state read: who may share (CLAIM-R1 to R4), the claim made (R5, R6), the limit and the admin record (R11, R12).
/// Synthetic people 9164xx and 9165xx (see <see cref="ClaimKit"/>).
/// </summary>
public sealed partial class ClaimShareTests
{
    private const string NotPermitted = "You do not have permission to do that";
    private const string NotExtra = "This student is not an extra student";
    private const string Throttled = "Too many lookups. Please wait a while and try again.";

    private static readonly string[] ShareKeys = ["code", "expiresAt", "url"];
    private static readonly string[] NotExtraTokens = ["abc", "0", "-5", "%20916401", "1234567890123456789", "916598", "916402", "916510", "916511", "916512", "916513"];

    private ClaimKit claims = null!;

    [SetUp]
    public async Task StartAsync() => claims = await ClaimKit.StartAsync();

    [TearDown]
    public void Stop() => claims.Dispose();

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex CodePattern();

    // TC-CLAIM-R1-01
    [Test]
    public async Task Nobody_is_401_and_a_member_without_the_permission_is_403_with_no_code_and_no_trace()
    {
        await ClaimKit.CallerAsync(916501, 0);

        var signedOut = await claims.Api.SendUnsignedAsync(HttpMethod.Post, ClaimKit.SharePath(ClaimKit.Extra));
        var signedOutState = await claims.Api.SendUnsignedAsync(HttpMethod.Get, ClaimKit.SharePath(ClaimKit.Extra));
        var share = await claims.ShareAsync(916501, ClaimKit.Extra);
        var state = await claims.StateAsync(916501, ClaimKit.Extra);

        Assert.That(signedOut.Status, Is.EqualTo(HttpStatusCode.Unauthorized), signedOut.Body);
        Assert.That(signedOut.Detail, Is.EqualTo("Not authenticated"));
        Assert.That(signedOutState.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        ClaimKit.AssertPlain(share, HttpStatusCode.Forbidden, NotPermitted);
        ClaimKit.AssertPlain(state, HttpStatusCode.Forbidden, NotPermitted);
        Assert.That(await ClaimKit.AdminRowsAsync(), Is.Zero, "nothing is logged");
        Assert.That(await ClaimKit.ClaimCountAsync(), Is.Zero);
    }

    // TC-CLAIM-R2-01 (also R11: the forbidden share counted; R12: one admin row each)
    [Test]
    public async Task A_coordinator_with_no_class_is_forbidden_with_a_code_and_the_share_counts_against_the_limit()
    {
        await ClaimKit.CallerAsync(916502, 5);

        var share = await claims.ShareAsync(916502, ClaimKit.Extra);
        var state = await claims.StateAsync(916502, ClaimKit.Extra);

        ClaimKit.AssertCoded(share, HttpStatusCode.Forbidden, NotPermitted, "forbidden");
        ClaimKit.AssertCoded(state, HttpStatusCode.Forbidden, NotPermitted, "forbidden");
        Assert.That(await ClaimKit.AdminRowsAsync(), Is.EqualTo(2), "one admin row each");
        Assert.That(await ClaimKit.ClaimCountAsync(), Is.Zero);

        for (var i = 0; i < 29; i++)
        {
            var again = await claims.ShareAsync(916502, ClaimKit.Extra);
            Assert.That(again.Status, Is.EqualTo(HttpStatusCode.Forbidden), "share " + (i + 2));
        }

        var limited = await claims.ShareAsync(916502, ClaimKit.Extra);
        ClaimKit.AssertPlain(limited, HttpStatusCode.TooManyRequests, Throttled);
    }

    public static IEnumerable<TestCaseData> NotExtraStudents() =>
        NotExtraTokens.Select(token => new TestCaseData(token).SetName("not_extra_" + token));

    // TC-CLAIM-R3-01
    [TestCaseSource(nameof(NotExtraStudents))]
    public async Task What_is_not_an_extra_student_is_404_for_the_share_and_the_state_and_makes_no_claim(string token)
    {
        await LinkKit.AddExtraAsync(916510, "Held Twice");
        await LinkKit.AddExtraAsync(916510, "Held Twice B", email: "held.twice.b@example.invalid");
        await LinkKit.AddExtraAsync(916511, "Signed In", signedIn: true);
        await LinkKit.AddExtraAsync(916512, "Real Email", email: "real.email@example.invalid");
        await LinkKit.AddExtraAsync(916513, "Has Identity", firebaseUid: "uid-916513");

        var share = await claims.ShareAsync(ClaimKit.Admin, token);
        var state = await claims.StateAsync(ClaimKit.Admin, token);

        ClaimKit.AssertCoded(share, HttpStatusCode.NotFound, NotExtra, "not_extra_student");
        ClaimKit.AssertCoded(state, HttpStatusCode.NotFound, NotExtra, "not_extra_student");
        Assert.That(await ClaimKit.ClaimCountAsync(), Is.Zero);
    }

    private const int Gadmin = 916510;
    private const int Ladmin = 916511;
    private const int Coord = 916512;
    private const int GentsExtra = 916520;
    private const int LadiesExtra = 916521;
    private const int NoGenderExtra = 916522;
    private const int ExtraInB = 916523;
    private const int ExtraRemovedFromA = 916524;
    private const int LadiesClass = 916404;

    private static async Task SeedReachAsync()
    {
        await LinkKit.AddClassAsync(LadiesClass, "LK-D", 2);
        await LinkKit.SetCityAsync(LinkKit.ClassA, "Pune");
        await ClaimKit.CallerAsync(Gadmin, 3);
        await ClaimKit.CallerAsync(Ladmin, 4);
        await ClaimKit.CallerAsync(Coord, 5);
        await LinkKit.AddCoordinatorRuleAsync(916001, Coord, 1, "Pune");
        await LinkKit.AddExtraAsync(GentsExtra, "Gents Extra", gender: "1");
        await LinkKit.AddExtraAsync(LadiesExtra, "Ladies Extra", gender: "2");
        await LinkKit.AddExtraAsync(NoGenderExtra, "No Gender Extra");
        await LinkKit.AddExtraAsync(ExtraInB, "B Extra", gender: "1");
        await LinkKit.AddExtraAsync(ExtraRemovedFromA, "Removed Extra", gender: "1");
        await LinkKit.EnrolAsync(LinkKit.ClassA, GentsExtra);
        await LinkKit.EnrolAsync(LadiesClass, LadiesExtra);
        await LinkKit.EnrolAsync(LinkKit.ClassA, NoGenderExtra);
        await LinkKit.EnrolAsync(LinkKit.ClassB, ExtraInB);
        await LinkKit.EnrolAsync(LinkKit.ClassA, ExtraRemovedFromA, "I", removed: true);
    }

    public static IEnumerable<TestCaseData> Reaches() =>
    [
        new TestCaseData(Gadmin, GentsExtra, HttpStatusCode.OK).SetName("gents admin: a gents extra"),
        new TestCaseData(Gadmin, LadiesExtra, HttpStatusCode.NotFound).SetName("gents admin: a ladies extra"),
        new TestCaseData(Gadmin, NoGenderExtra, HttpStatusCode.NotFound).SetName("gents admin: an extra with no gender"),
        new TestCaseData(Ladmin, LadiesExtra, HttpStatusCode.OK).SetName("ladies admin: a ladies extra"),
        new TestCaseData(Ladmin, GentsExtra, HttpStatusCode.NotFound).SetName("ladies admin: a gents extra"),
        new TestCaseData(Coord, GentsExtra, HttpStatusCode.OK).SetName("coordinator: an extra in class A"),
        new TestCaseData(Coord, ExtraInB, HttpStatusCode.NotFound).SetName("coordinator: an extra in class B"),
        new TestCaseData(Coord, ExtraRemovedFromA, HttpStatusCode.NotFound).SetName("coordinator: an extra removed from A"),
        new TestCaseData(Coord, NoGenderExtra, HttpStatusCode.NotFound).SetName("coordinator: an extra with no gender in A"),
        new TestCaseData(ClaimKit.Admin, NoGenderExtra, HttpStatusCode.OK).SetName("super admin: an extra with no gender"),
    ];

    // TC-CLAIM-R4-01
    [TestCaseSource(nameof(Reaches))]
    public async Task The_share_and_the_state_follow_the_operators_reach(int operatorToken, int extra, HttpStatusCode expected)
    {
        await SeedReachAsync();

        var share = await claims.ShareAsync(operatorToken, extra);
        var state = await claims.StateAsync(operatorToken, extra);

        Assert.That(share.Status, Is.EqualTo(expected), share.Body);
        Assert.That(state.Status, Is.EqualTo(expected), state.Body);
        if (expected == HttpStatusCode.NotFound)
        {
            ClaimKit.AssertCoded(share, expected, NotExtra, "not_extra_student");
            Assert.That(await ClaimKit.ClaimCountAsync(), Is.Zero);
        }
    }

    // TC-CLAIM-R5-01 (and R31: the link is the base, then /claim/, then the code)
    [Test]
    public async Task A_share_makes_a_valid_claim_and_answers_the_code_the_link_and_the_expiry()
    {
        var reply = await claims.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var body = reply.Json!.AsObject();
        Assert.That(body.Select(p => p.Key).Order(), Is.EqualTo(ShareKeys));
        var code = body["code"]!.GetValue<string>();
        Assert.That(code, Does.Match(CodePattern()));
        Assert.That(body["url"]!.GetValue<string>(), Is.EqualTo("https://account.example.invalid/claim/" + code));
        Assert.That(body["expiresAt"]!.GetValue<string>(), Is.EqualTo("2026-12-10T10:15:30"));
        var row = await TestDatabase.RowAsync(
            $"select status::text as status, extra_token, created_by, to_char(expires_at at time zone 'UTC', 'YYYY-MM-DD HH24:MI:SS') as expires, claimed_by_token from classes.student_claims where code = '{code}'");
        var adminId = await TestDatabase.ScalarAsync<int>($"select id from identity.users where token = {ClaimKit.Admin}", TestDatabase.OwnerConnection);
        Assert.That(row, Is.Not.Null);
        Assert.That(row!["status"], Is.EqualTo("valid"));
        Assert.That(row["extra_token"], Is.EqualTo(ClaimKit.Extra.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.That(row["created_by"], Is.EqualTo(adminId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.That(row["expires"], Is.EqualTo("2026-12-10 10:15:30"));
        Assert.That(row["claimed_by_token"], Is.Null);
    }

    // TC-CLAIM-R5-02
    [Test]
    public async Task Two_shares_make_two_different_codes()
    {
        var first = await claims.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);
        var second = await claims.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);

        Assert.That(first.Json!["code"]!.GetValue<string>(), Is.Not.EqualTo(second.Json!["code"]!.GetValue<string>()));
    }

    // TC-CLAIM-R6-01 (O3: a new share ends a waiting claim, and an expired claim becomes cancelled)
    [Test]
    public async Task A_new_share_cancels_every_open_claim_and_leaves_the_used_one()
    {
        var codes = new List<string> { ClaimKit.Code(1), ClaimKit.Code(2), ClaimKit.Code(3), ClaimKit.Code(4) };
        await ClaimKit.AddClaimAsync(codes[0]);
        await ClaimKit.AddClaimAsync(codes[1], "waiting", claimedBy: ClaimKit.Member);
        await ClaimKit.AddClaimAsync(codes[2], "used", claimedBy: ClaimKit.Other);
        await ClaimKit.AddClaimAsync(codes[3], expires: ClaimKit.Start.AddDays(-1));

        var reply = await claims.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await ClaimKit.ClaimAsync(codes[0]), Is.EqualTo("cancelled:-:true"));
        Assert.That(await ClaimKit.ClaimAsync(codes[1]), Is.EqualTo($"cancelled:{ClaimKit.Member}:true"));
        Assert.That(await ClaimKit.ClaimAsync(codes[2]), Is.EqualTo($"used:{ClaimKit.Other}:false"));
        Assert.That(await ClaimKit.ClaimAsync(codes[3]), Is.EqualTo("cancelled:-:true"));
        Assert.That(await ClaimKit.ClaimCountAsync("status in ('valid', 'waiting')"), Is.EqualTo(1), "exactly one claim is open");
        Assert.That(await ClaimKit.ClaimCountAsync("status = 'valid' and code = '" + reply.Json!["code"]!.GetValue<string>() + "'"), Is.EqualTo(1));
        var payloads = await TestDatabase.ScalarAsync<string>(
            "select coalesce(string_agg(payload::text, ' '), '') from platform.outbox where event_type = 'classes.student_claim_shared'", TestDatabase.OwnerConnection);
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "event_type = 'classes.student_claim_shared'"), Is.EqualTo(1));
        Assert.That(payloads, Does.Not.Contain(reply.Json!["code"]!.GetValue<string>()).And.Not.Contain("code"));
        var opened = await claims.OpenAsync(ClaimKit.Member, codes[3]);
        Assert.That(opened.Body, Is.EqualTo("""{"state":"cancelled","extra":null}"""));
    }

    // TC-CLAIM-R11-01 (and R12 and O5)
    [Test]
    public async Task The_share_allows_30_an_hour_per_user_apart_from_the_link_and_the_state_has_no_limit()
    {
        for (var i = 0; i < 30; i++)
        {
            var preview = await claims.Api.SendAsync(ClaimKit.Admin, HttpMethod.Get, LinkKit.Path(ClaimKit.Extra, ClaimKit.Member));
            Assert.That(preview.Status, Is.EqualTo(HttpStatusCode.OK), "preview " + (i + 1) + " " + preview.Body);
        }

        for (var i = 0; i < 30; i++)
        {
            var share = await claims.ShareAsync(ClaimKit.Admin, i < 10 ? "916598" : ClaimKit.Extra);
            Assert.That(share.Status, Is.EqualTo(i < 10 ? HttpStatusCode.NotFound : HttpStatusCode.OK), "share " + (i + 1) + " " + share.Body);
        }

        var claimsBefore = await ClaimKit.ClaimCountAsync();
        var rowsBefore = await ClaimKit.AdminRowsAsync();
        var limited = await claims.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);

        ClaimKit.AssertPlain(limited, HttpStatusCode.TooManyRequests, Throttled);
        Assert.That(await ClaimKit.ClaimCountAsync(), Is.EqualTo(claimsBefore), "no new claim");
        Assert.That(await ClaimKit.AdminRowsAsync(), Is.EqualTo(rowsBefore + 1), "the refused share is recorded");
        for (var i = 0; i < 31; i++)
        {
            var state = await claims.StateAsync(ClaimKit.Admin, ClaimKit.Extra);
            Assert.That(state.Status, Is.EqualTo(HttpStatusCode.OK), "state " + (i + 1) + " " + state.Body);
        }
    }

    // TC-CLAIM-R12-01
    [Test]
    public async Task The_share_and_the_state_each_write_an_admin_row_with_the_extra_students_path()
    {
        await claims.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);
        await claims.StateAsync(ClaimKit.Admin, ClaimKit.Extra);
        await claims.ShareAsync(ClaimKit.Admin, "916598");

        var pages = await TestDatabase.ScalarAsync<string>("select string_agg(page, ' ' order by id) from platform.admin_access_log", TestDatabase.OwnerConnection);
        Assert.That(pages, Is.EqualTo("/admin/extra-students/916401/claim-link /admin/extra-students/916401/claim-link /admin/extra-students/916598/claim-link"));
    }
}
