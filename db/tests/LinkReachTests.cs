using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 170: a gender admin (roles 3 and 4) and a class coordinator (role 5) preview and link within their reach, answering as PHP's StudentLinkModel does.
/// Synthetic people 9164xx (see <see cref="LinkKit"/>). Class A and B are gents, class D ladies; a coordinator's rule reaches A (city LkCity), and D (city LkOther) when it is the second rule.
/// </summary>
public sealed class LinkReachTests
{
    private const string NotExtra = "This student is not an extra student";
    private const string NoMember = "No registered member has this token";
    private const string Forbidden = "You do not have permission to do that";
    private const string NoBody = """{"resolutions": []}""";
    private const int Operator = 916410;
    private const int LadiesAdmin = 916411;
    private const int ClassD = 916404;
    private const int Extra2 = 916461;
    private const int Extra3 = 916462;

    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task SeedAsync()
    {
        await LinkKit.SeedAsync();
        await LinkKit.AddClassAsync(ClassD, "LK-D", 2);
        kit = new MembershipTestKit();
    }

    [TearDown]
    public void Stop() => kit.Dispose();

    public static IEnumerable<TestCaseData> Reaches() =>
    [
        new TestCaseData(3, "1", "B", "1", HttpStatusCode.OK, "").SetName("allowed_gents_admin_gents_pair_in_B"),
        new TestCaseData(4, "2", "D", "2", HttpStatusCode.OK, "").SetName("allowed_ladies_admin_ladies_pair_in_D"),
        new TestCaseData(5, "1", "A", "1", HttpStatusCode.OK, "").SetName("allowed_coordinator_extra_in_A"),
        new TestCaseData(5, "1", "A-inactive", "1", HttpStatusCode.OK, "").SetName("allowed_coordinator_extra_with_an_inactive_row_in_A"),
        new TestCaseData(3, "2", "D", "2", HttpStatusCode.NotFound, "not_extra_student").SetName("gents_admin_ladies_extra"),
        new TestCaseData(4, "1", "B", "1", HttpStatusCode.NotFound, "not_extra_student").SetName("ladies_admin_gents_extra"),
        new TestCaseData(3, null, "B", "1", HttpStatusCode.NotFound, "not_extra_student").SetName("gents_admin_extra_without_gender"),
        new TestCaseData(5, "1", "B", "1", HttpStatusCode.NotFound, "not_extra_student").SetName("coordinator_extra_in_B"),
        new TestCaseData(5, "1", "A-removed", "1", HttpStatusCode.NotFound, "not_extra_student").SetName("coordinator_extra_removed_from_A"),
        new TestCaseData(5, null, "A", "1", HttpStatusCode.NotFound, "not_extra_student").SetName("coordinator_extra_without_gender_in_A"),
        new TestCaseData(3, "1", "B", "2", HttpStatusCode.NotFound, "member_not_found").SetName("gents_admin_ladies_member"),
        new TestCaseData(3, "1", "B", null, HttpStatusCode.NotFound, "member_not_found").SetName("gents_admin_member_without_gender"),
        new TestCaseData(4, "2", "D", "1", HttpStatusCode.NotFound, "member_not_found").SetName("ladies_admin_gents_member"),
        new TestCaseData(4, "2", "D", null, HttpStatusCode.NotFound, "member_not_found").SetName("ladies_admin_member_without_gender"),
        new TestCaseData(5, "1", "A", null, HttpStatusCode.NotFound, "member_not_found").SetName("coordinator_member_without_gender"),
        new TestCaseData(5, "1", "A", "2", HttpStatusCode.NotFound, "member_not_found").SetName("coordinator_ladies_member"),
        new TestCaseData(5, "2", "A", "2", HttpStatusCode.NotFound, "member_not_found").SetName("coordinator_ladies_extra_in_A_to_ladies_member"),
    ];

    private static int ClassOf(string place) => place switch
    {
        "A" or "A-removed" or "A-inactive" => LinkKit.ClassA,
        "B" => LinkKit.ClassB,
        _ => ClassD,
    };

    private static async Task AddCallerAsync(int role)
    {
        await LinkKit.CallerAsync(Operator, role);
        if (role == 5)
        {
            await LinkKit.SetCityAsync(LinkKit.ClassA, "LkCity");
            await LinkKit.AddCoordinatorRuleAsync(1, Operator, 1, "LkCity");
        }
    }

    // TC-LINK-R19-04, R20, R21, R22, R23: each reach allows inside and refuses outside as PHP does; a refusal changes nothing.
    [TestCaseSource(nameof(Reaches))]
    public async Task Each_reach_allows_inside_and_refuses_outside_as_PHP(int role, string? extraGender, string place, string? memberGender, HttpStatusCode status, string code)
    {
        await AddCallerAsync(role);
        await LinkKit.SetGenderAsync(LinkKit.Extra, extraGender);
        await LinkKit.SetGenderAsync(LinkKit.Member, memberGender);
        await LinkKit.EnrolAsync(ClassOf(place), LinkKit.Extra, status: place == "A-inactive" ? "I" : "A", removed: place == "A-removed");
        var before = await LinkKit.SnapshotAsync();

        var preview = await kit.SendAsync(Operator, HttpMethod.Get, LinkKit.Path(LinkKit.Extra, LinkKit.Member));

        if (status == HttpStatusCode.OK)
        {
            Assert.That(preview.Status, Is.EqualTo(HttpStatusCode.OK), preview.Body);
            Assert.That(await LinkKit.SnapshotAsync(), Is.EqualTo(before));
            return;
        }

        var link = await kit.SendAsync(Operator, HttpMethod.Post, LinkKit.Path(LinkKit.Extra, LinkKit.Member), NoBody);
        if (code == "not_extra_student")
        {
            LinkKit.AssertCoded(preview, HttpStatusCode.NotFound, NotExtra, code);
            LinkKit.AssertCoded(link, HttpStatusCode.Conflict, NotExtra, code);
        }
        else
        {
            LinkKit.AssertCoded(preview, HttpStatusCode.NotFound, NoMember, code);
            LinkKit.AssertCoded(link, HttpStatusCode.NotFound, NoMember, code);
        }

        Assert.That(await LinkKit.SnapshotAsync(), Is.EqualTo(before));
    }

    private static async Task AddTwoRulesAsync()
    {
        await LinkKit.CallerAsync(Operator, 5);
        await LinkKit.SetCityAsync(LinkKit.ClassA, "LkCity");
        await LinkKit.SetCityAsync(ClassD, "LkOther");
        await LinkKit.AddCoordinatorRuleAsync(1, Operator, 1, "LkCity");
        await LinkKit.AddCoordinatorRuleAsync(2, Operator, 2, "LkOther");
    }

    // TC-LINK-R20-06
    [Test]
    public async Task A_coordinator_of_both_genders_links_each_gender_only_to_its_own()
    {
        await AddTwoRulesAsync();
        await LinkKit.SetGenderAsync(LinkKit.Member, "2");
        await LinkKit.SetGenderAsync(LinkKit.Extra, "2");
        await LinkKit.EnrolAsync(ClassD, LinkKit.Extra);
        await LinkKit.AddExtraAsync(Extra2, "Extra Two", gender: "1");
        await LinkKit.EnrolAsync(LinkKit.ClassA, Extra2);
        await LinkKit.AddExtraAsync(Extra3, "Extra Three", gender: "2");
        await LinkKit.EnrolAsync(LinkKit.ClassA, Extra3);

        var ladiesToLadies = await kit.SendAsync(Operator, HttpMethod.Get, LinkKit.Path(LinkKit.Extra, LinkKit.Member));
        var gentsToLadies = await kit.SendAsync(Operator, HttpMethod.Get, LinkKit.Path(Extra2, LinkKit.Member));
        var ladiesInGents = await kit.SendAsync(Operator, HttpMethod.Get, LinkKit.Path(Extra3, LinkKit.Member));

        Assert.That(ladiesToLadies.Status, Is.EqualTo(HttpStatusCode.OK), ladiesToLadies.Body);
        LinkKit.AssertCoded(gentsToLadies, HttpStatusCode.NotFound, NoMember, "member_not_found");
        LinkKit.AssertCoded(ladiesInGents, HttpStatusCode.UnprocessableEntity, "The member and the extra student's classes are for different genders", "other_gender");
    }

    // TC-LINK-R21-05, D11: the reach is checked where PHP checks it.
    [Test]
    public async Task The_reach_is_checked_where_PHP_checks_it()
    {
        await LinkKit.CallerAsync(Operator, 3);
        await LinkKit.CallerAsync(LadiesAdmin, 4);
        await LinkKit.SetGenderAsync(LinkKit.Extra, "1");
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        await LinkKit.AddExtraAsync(Extra2, "Extra Two", gender: "2");
        await LinkKit.SetGenderAsync(LinkKit.Member, "2");
        var x = LinkKit.Extra;

        var ladiesAdminSame = await kit.SendAsync(LadiesAdmin, HttpMethod.Get, LinkKit.Path(x, x));
        var toExtra = await kit.SendAsync(Operator, HttpMethod.Get, LinkKit.Path(x, Extra2));
        await TestDatabase.ExecuteAsync($"insert into membership.students (token_no) values ({x})");
        var withBlocker = await kit.SendAsync(Operator, HttpMethod.Get, LinkKit.Path(x, LinkKit.Member));
        var toGuest = await kit.SendAsync(Operator, HttpMethod.Get, LinkKit.Path(x, 0));

        LinkKit.AssertCoded(ladiesAdminSame, HttpStatusCode.NotFound, NotExtra, "not_extra_student");
        LinkKit.AssertCoded(toExtra, HttpStatusCode.NotFound, NoMember, "member_not_found");
        LinkKit.AssertCoded(withBlocker, HttpStatusCode.NotFound, NoMember, "member_not_found");
        LinkKit.AssertCoded(toGuest, HttpStatusCode.UnprocessableEntity, "That token belongs to a guest, who never finished registering", "member_is_guest");
    }

    // TC-LINK-R24-01: the reach lost between the preview and the link refuses and changes nothing.
    [TestCase("coordinator_row_removed", 5, HttpStatusCode.Conflict, "not_extra_student")]
    [TestCase("member_gender_changed", 3, HttpStatusCode.NotFound, "member_not_found")]
    [TestCase("extra_gender_cleared", 3, HttpStatusCode.Conflict, "not_extra_student")]
    [TestCase("rule_revoked", 5, HttpStatusCode.Forbidden, "forbidden")]
    public async Task Reach_lost_between_preview_and_link_refuses_and_changes_nothing(string change, int role, HttpStatusCode status, string code)
    {
        await AddCallerAsync(role);
        await LinkKit.SetGenderAsync(LinkKit.Extra, "1");
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        var path = LinkKit.Path(LinkKit.Extra, LinkKit.Member);
        var preview = await kit.SendAsync(Operator, HttpMethod.Get, path);
        Assert.That(preview.Status, Is.EqualTo(HttpStatusCode.OK), preview.Body);

        await TestDatabase.ExecuteAsync(change switch
        {
            "coordinator_row_removed" => $"update classes.class_students set removed_at = now() where token_no = {LinkKit.Extra}",
            "member_gender_changed" => $"update membership.member_profiles set gender = '2' where user_id = (select id from identity.users where token = {LinkKit.Member})",
            "extra_gender_cleared" => $"update membership.member_profiles set gender = null where user_id = (select id from identity.users where token = {LinkKit.Extra})",
            _ => "update access.class_access_rules set revoked_at = now()",
        });
        var before = await LinkKit.SnapshotAsync();

        var link = await kit.SendAsync(Operator, HttpMethod.Post, path, NoBody);

        var detail = code switch
        {
            "forbidden" => Forbidden,
            "member_not_found" => NoMember,
            _ => NotExtra,
        };
        LinkKit.AssertCoded(link, status, detail, code);
        Assert.That(await LinkKit.SnapshotAsync(), Is.EqualTo(before));
    }
}
