using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Cut-over check 3 (docs/specs/cutover/check-3-trace-permissions.md, sections 2 and 3): two answers that must equal PHP's.
/// GET /user/permissions counts the member's class_students rows as PHP does (PHP getEnrolmentStats: status 'A', no removed_at
/// and no class filter; the MCQ flag on any row). GET /admin/class-access/options offers a city once the way MariaDB's
/// utf8mb4_unicode_520_ci sees it (accents, case and trailing spaces ignored, blank dropped). Synthetic people 9164xx (see <see cref="LinkKit"/>).
/// </summary>
public sealed class PhpCountsTests
{
    private const int Student = 916450;
    private const int InactiveClass = 916404;
    private const int FlagClass = 916405;
    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task SeedAsync()
    {
        await LinkKit.SeedAsync();
        kit = new MembershipTestKit();
    }

    [TearDown]
    public void Stop() => kit.Dispose();

    [Test]
    public async Task User_permissions_counts_every_active_status_row_as_PHP_does()
    {
        await LinkKit.AddMemberAsync(Student, "Count Student", "Male");
        await LinkKit.AddClassAsync(InactiveClass, "LK-I", 1, status: "I");
        await LinkKit.AddClassAsync(FlagClass, "LK-F", 1);
        await LinkKit.EnrolAsync(LinkKit.ClassA, Student);                          // current: counted
        await LinkKit.EnrolAsync(LinkKit.ClassB, Student, removed: true);           // removed but still status 'A': counted
        await LinkKit.EnrolAsync(InactiveClass, Student);                           // class not active: counted
        await LinkKit.EnrolAsync(FlagClass, Student, status: "I", removed: true);   // not status 'A': not counted, but its MCQ flag counts
        await TestDatabase.ExecuteAsync($"update classes.class_students set mcq_admin = 1 where class_id = {FlagClass} and token_no = {Student}");

        var reply = await kit.SendAsync(Student, HttpMethod.Get, "/user/permissions");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["class_count"]!.GetValue<int>(), Is.EqualTo(3));
        Assert.That(reply.Json["enrolled"]!.GetValue<bool>(), Is.True);
        Assert.That(reply.Json["mcq_admin"]!.GetValue<bool>(), Is.True);
    }

    [Test]
    public async Task User_permissions_of_a_member_with_no_rows_is_zero_and_not_flagged()
    {
        await LinkKit.AddMemberAsync(Student, "Count Student", "Male");

        var reply = await kit.SendAsync(Student, HttpMethod.Get, "/user/permissions");

        Assert.That(reply.Json!["class_count"]!.GetValue<int>(), Is.EqualTo(0));
        Assert.That(reply.Json["enrolled"]!.GetValue<bool>(), Is.False);
        Assert.That(reply.Json["mcq_admin"]!.GetValue<bool>(), Is.False);
    }

    [Test]
    public async Task Offered_cities_and_countries_are_one_value_per_MariaDB_collation()
    {
        await LinkKit.SetCityAsync(LinkKit.ClassA, "Sao Paulo");
        await LinkKit.AddClassAsync(916406, "LK-D", 1);
        await LinkKit.SetCityAsync(916406, "São Paulo");               // accent only
        await LinkKit.AddClassAsync(916407, "LK-E", 1);
        await LinkKit.SetCityAsync(916407, "Pune");
        await LinkKit.AddClassAsync(916408, "LK-G", 1);
        await LinkKit.SetCityAsync(916408, "Pune ");                         // trailing space only
        await LinkKit.AddClassAsync(916409, "LK-H", 1);
        await LinkKit.SetCityAsync(916409, "   ");                          // blank
        await TestDatabase.ExecuteAsync("update classes.classes set country = 'Brasil' where id = 916401; update classes.classes set country = 'Bràsil ' where id = 916406; update classes.classes set country = ' ' where id = 916409");

        var reply = await kit.SendAsync(LinkKit.Admin, HttpMethod.Get, "/admin/class-access/options");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var cities = reply.Json!["cities"]!.AsArray().Select(c => c!.GetValue<string>().TrimEnd()).ToList();
        Assert.That(cities, Has.Count.EqualTo(2), reply.Body);
        Assert.That(cities, Does.Contain("Pune"));
        Assert.That(cities.Count(c => c.Replace("ã", "a", StringComparison.Ordinal) == "Sao Paulo"), Is.EqualTo(1));
        Assert.That(reply.Json["countries"]!.AsArray(), Has.Count.EqualTo(1), reply.Body);
    }
}
