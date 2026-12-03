using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 169, part 3: <c>extraStudent</c> on every student row of the class roster and <c>can.link</c> on the manage payload. Synthetic people 9164xx (see <see cref="LinkKit"/>).
/// </summary>
public sealed class LinkRosterTests
{
    private const int GentsAdmin = 916420;
    private const int Coordinator = 916421;

    private static readonly bool[] BothTrue = [true, true];

    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task SeedAsync()
    {
        await LinkKit.SeedAsync();
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Member);
        kit = new MembershipTestKit();
    }

    [TearDown]
    public void Stop() => kit.Dispose();

    private static string? Flag(MembershipTestKit.Reply reply, int token) =>
        reply.Json!["students"]!.AsArray().Single(s => s!["token"]!.GetValue<int>() == token)!["extraStudent"]?.ToJsonString();

    [Test]
    public async Task The_manage_payload_flags_extra_students_and_offers_the_link_to_the_super_admin()
    {
        var reply = await kit.SendAsync(LinkKit.Admin, HttpMethod.Get, $"/classes/{LinkKit.ClassA}/manage");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(Flag(reply, LinkKit.Extra), Is.EqualTo("true"));
        Assert.That(Flag(reply, LinkKit.Member), Is.EqualTo("false"));
        var keys = reply.Json!["students"]![0]!.AsObject().Select(p => p.Key).ToList();
        Assert.That(keys.IndexOf("extraStudent"), Is.EqualTo(keys.IndexOf("mcqAdmin") + 1), "after mcqAdmin");
        var can = reply.Json["can"]!.AsObject();
        Assert.That(can["link"]!.GetValue<bool>(), Is.True);
        Assert.That(can.Last().Key, Is.EqualTo("link"));
    }

    // TC-LINK-R26-03: a gender admin, or a coordinator whose rule reaches the class, is offered the link there.
    [TestCase(3)]
    [TestCase(5)]
    public async Task A_gender_admin_or_coordinator_is_offered_the_link_in_a_class_they_reach(int role)
    {
        var caller = await LinkKit.CallerAsync(GentsAdmin, role);
        if (role == 5)
        {
            await TestDatabase.ExecuteAsync(
                $"insert into access.class_access_rules (id, token, gender, note) values (1, {GentsAdmin}, 1, 'link level 3'); "
                + "insert into access.class_access_rule_conditions (rule_id, field, negate, level_id) values (1, 'level', false, 3)");
        }

        var reply = await kit.SendAsync(GentsAdmin, HttpMethod.Get, $"/classes/{LinkKit.ClassA}/manage");

        Assert.That(caller, Is.GreaterThan(0));
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["can"]!["link"]!.GetValue<bool>(), Is.True);
    }

    [Test]
    public async Task The_students_list_carries_the_flag_even_with_the_email_hidden()
    {
        // Two accounts hold one number and both look like extra students: PHP flags each row by itself, with no one-holder rule.
        await LinkKit.AddExtraAsync(916430, "Shared one");
        await LinkKit.AddExtraAsync(916430, "Shared two");
        await LinkKit.EnrolAsync(LinkKit.ClassA, 916430);

        var reply = await kit.SendAsync(LinkKit.Teacher, HttpMethod.Get, $"/classes/{LinkKit.ClassA}/students");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var extra = reply.Json!["students"]!.AsArray().Single(s => s!["token"]!.GetValue<int>() == LinkKit.Extra)!;
        Assert.That(extra["email"], Is.Null);
        Assert.That(extra["extraStudent"]!.GetValue<bool>(), Is.True);
        var shared = reply.Json["students"]!.AsArray().Where(s => s!["token"]!.GetValue<int>() == 916430).ToList();
        Assert.That(shared.Select(s => s!["extraStudent"]!.GetValue<bool>()), Is.EqualTo(BothTrue));
    }
}
