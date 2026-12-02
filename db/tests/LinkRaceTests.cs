using System.Net;
using Npgsql;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 169: the link and the writers that PHP serialises on the users row. Each test holds, in its own open transaction, the lock a writer takes first and one uncommitted record that blocks the link,
/// starts the link, and asserts that the link waits (it does not finish within <see cref="Wait"/>), then commits the record and asserts the link refuses with unmovable_records and changed nothing.
/// Locks: access 6001 (token), membership guardians 3001 (user id), classes 7200001 (token). Synthetic people 9164xx (see <see cref="LinkKit"/>).
/// </summary>
public sealed class LinkRaceTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(1500);

    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task SeedAsync()
    {
        await LinkKit.SeedAsync();
        kit = new MembershipTestKit();
    }

    [TearDown]
    public void TearDown() => kit.Dispose();

    private Task<MembershipTestKit.Reply> LinkAsync(int extra, int member) =>
        kit.SendAsync(LinkKit.Admin, HttpMethod.Post, LinkKit.Path(extra, member), "{\"resolutions\":[]}");

    private static Task<int> UserIdAsync(int token) => TestDatabase.ScalarAsync<int>($"select id from identity.users where token = {token}", TestDatabase.OwnerConnection);

    private static async Task<NpgsqlTransaction> HoldAsync(NpgsqlConnection connection, string sql)
    {
        await connection.OpenAsync();
        var tx = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(sql, connection, tx);
        await command.ExecuteNonQueryAsync();
        return tx;
    }

    internal static Task AssertWaitsAsync(Task<MembershipTestKit.Reply> link) =>
        Assert.ThatAsync(() => link.WaitAsync(Wait), Throws.InstanceOf<TimeoutException>(), "the link waits for the writer's lock");

    private static async Task AssertRefusedAfterWriterAsync(NpgsqlTransaction writer, Task<MembershipTestKit.Reply> link, string blockerTable, string where)
    {
        await AssertWaitsAsync(link);
        await writer.CommitAsync();
        var reply = await link;

        LinkKit.AssertCoded(reply, HttpStatusCode.UnprocessableEntity, "This extra student has records that cannot be moved. Ask an admin.", "unmovable_records");
        Assert.That(await MembershipTestKit.CountAsync(blockerTable, where), Is.EqualTo(1), "the record is not orphaned");
        Assert.That(await MembershipTestKit.CountAsync("identity.users", $"token = {LinkKit.Extra}"), Is.EqualTo(1), "the extra student is still there");
        Assert.That(await MembershipTestKit.CountAsync("identity.token_aliases", "true"), Is.Zero);
    }

    [Test]
    public async Task A_named_grant_being_written_makes_the_link_wait_and_then_refuse()
    {
        var extraId = await UserIdAsync(LinkKit.Extra);
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await using var writer = await HoldAsync(
            connection,
            $"select pg_advisory_xact_lock(6001, {LinkKit.Extra}); insert into access.user_permissions (user_id, permission, granted_by, granted_at, reason) values ({extraId}, 'donors:read:all', 1, now(), 'race')");

        var link = LinkAsync(LinkKit.Extra, LinkKit.Member);

        await AssertRefusedAfterWriterAsync(writer, link, "access.user_permissions", $"user_id = {extraId}");
    }

    [Test]
    public async Task A_class_access_rule_being_written_makes_the_link_wait_and_then_refuse()
    {
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await using var writer = await HoldAsync(
            connection,
            $"select pg_advisory_xact_lock(6001, {LinkKit.Extra}); insert into access.class_access_rules (token, gender, note, created_at, granted_by, reason) values ({LinkKit.Extra}, 1, 'race', now(), 1, 'race')");

        var link = LinkAsync(LinkKit.Extra, LinkKit.Member);

        await AssertRefusedAfterWriterAsync(writer, link, "access.class_access_rules", $"token = {LinkKit.Extra}");
    }

    [Test]
    public async Task A_guardian_link_being_written_makes_the_link_wait_and_then_refuse()
    {
        var extraId = await UserIdAsync(LinkKit.Extra);
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await using var writer = await HoldAsync(
            connection,
            $"select pg_advisory_xact_lock(3001, {extraId}); insert into membership.user_guardians (parent_token, child_token, relationship, status, source, created_by, created_at, activated_at) values ({LinkKit.Member}, {LinkKit.Extra}, 'father', 'active', 'token_entry', 1, now(), now())");

        var link = LinkAsync(LinkKit.Extra, LinkKit.Member);

        await AssertRefusedAfterWriterAsync(writer, link, "membership.user_guardians", $"child_token = {LinkKit.Extra}");
    }

    // TC-LINK-R13-02: a transaction holds the enrolment lock of the extra student; both links start and wait; once it is released they run one after the other.
    [Test]
    public async Task Two_links_of_one_extra_student_at_once_link_once()
    {
        const int member2 = 916403;
        await LinkKit.AddMemberAsync(member2, "Second Member", "1");
        await LinkKit.EnrolAsync(LinkKit.ClassA, LinkKit.Extra);
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await using var holder = await HoldAsync(connection, $"select pg_advisory_xact_lock(7200001, {LinkKit.Extra})");

        var first = LinkAsync(LinkKit.Extra, LinkKit.Member);
        var second = LinkAsync(LinkKit.Extra, member2);
        await AssertWaitsAsync(first);
        await AssertWaitsAsync(second);
        Assert.That(await MembershipTestKit.CountAsync("identity.token_aliases", "true"), Is.Zero, "nothing was linked while the lock was held");
        await holder.CommitAsync();
        var both = await Task.WhenAll(first, second);

        Assert.That(both.Select(r => r.Status).Order(), Is.EqualTo(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }), string.Join(" / ", both.Select(r => r.Body)));
        var loser = both.Single(r => r.Status == HttpStatusCode.Conflict);
        LinkKit.AssertCoded(loser, HttpStatusCode.Conflict, "This student is not an extra student", "not_extra_student");
        var winner = both.Single(r => r.Status == HttpStatusCode.OK).Json!["memberToken"]!.GetValue<int>();
        Assert.That(await MembershipTestKit.CountAsync("classes.class_students", $"token_no = {winner}"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_students", $"token_no = {LinkKit.Extra}"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("identity.token_aliases", $"old_token = {LinkKit.Extra}"), Is.EqualTo(1));
    }
}
