using System.Net;
using Npgsql;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 177, the claim and the locks of the member (CLAIM-R7, R27). A test holds, in its own open transaction, the lock a share or an accept takes (the enrolment's, 7200001, on the extra student's number), starts
/// the call, asserts that it waits, then releases. The calls wait for the lock for 5 seconds at most (their <c>lock_timeout</c>), so a hold of about a second is well inside it.
/// </summary>
public sealed class ClaimRaceTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(1200);

    private ClaimKit claims = null!;

    [SetUp]
    public async Task StartAsync() => claims = await ClaimKit.StartAsync();

    [TearDown]
    public void Stop() => claims.Dispose();

    internal static async Task<NpgsqlTransaction> HoldAsync(NpgsqlConnection connection, string sql)
    {
        await connection.OpenAsync();
        var tx = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(sql, connection, tx);
        await command.ExecuteNonQueryAsync();
        return tx;
    }

    internal static Task AssertWaitsAsync(Task<MembershipTestKit.Reply> call) =>
        Assert.ThatAsync(() => call.WaitAsync(Wait), Throws.InstanceOf<TimeoutException>(), "the call waits for the member's lock");

    // TC-CLAIM-R7-01
    [Test]
    public async Task Two_shares_of_one_extra_student_wait_for_the_lock_and_then_take_turns()
    {
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await using var holder = await HoldAsync(connection, $"select pg_advisory_xact_lock(7200001, {ClaimKit.Extra})");

        var first = claims.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);
        var second = claims.ShareAsync(ClaimKit.Admin, ClaimKit.Extra);
        await AssertWaitsAsync(first);
        await AssertWaitsAsync(second);
        Assert.That(await ClaimKit.ClaimCountAsync(), Is.Zero, "nothing was written while the lock was held");
        await holder.CommitAsync();
        var both = await Task.WhenAll(first, second);

        Assert.That(both.Select(r => r.Status), Is.All.EqualTo(HttpStatusCode.OK), string.Join(" / ", both.Select(r => r.Body)));
        Assert.That(await ClaimKit.ClaimCountAsync("status = 'valid'"), Is.EqualTo(1));
        Assert.That(await ClaimKit.ClaimCountAsync("status = 'cancelled'"), Is.EqualTo(1));
    }
    public static IEnumerable<TestCaseData> Changes() =>
    [
        new TestCaseData("update classes.student_claims set status = 'cancelled', updated_at = now()", HttpStatusCode.Gone, "cancelled").SetName("cancelled meanwhile"),
        new TestCaseData($"update classes.student_claims set expires_at = timestamptz '{ClaimKit.Iso(ClaimKit.Start.AddDays(-1))}'", HttpStatusCode.Gone, "expired").SetName("expired meanwhile"),
        new TestCaseData($"update classes.student_claims set status = 'used', claimed_by_token = {ClaimKit.Other}", HttpStatusCode.Gone, "used").SetName("used meanwhile"),
        new TestCaseData($"update classes.student_claims set status = 'waiting', claimed_by_token = {ClaimKit.Other}", HttpStatusCode.OK, "waiting").SetName("parked for another meanwhile"),
    ];

    // TC-CLAIM-R27-01 (O8: a race answers waiting to a member whose claim is not waiting for them)
    [TestCaseSource(nameof(Changes))]
    public async Task An_accept_that_waited_for_the_lock_moves_nothing_on_a_claim_that_changed_meanwhile(string change, HttpStatusCode expected, string state)
    {
        await LinkKit.EnrolAsync(LinkKit.ClassA, ClaimKit.Extra);
        await ClaimKit.AddClaimAsync(ClaimKit.Code(1));
        var rows = await LinkKit.RowsAsync();
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await using var holder = await HoldAsync(connection, $"select pg_advisory_xact_lock(7200001, {ClaimKit.Extra})");

        var accept = claims.AcceptAsync(ClaimKit.Member, ClaimKit.Code(1));
        await AssertWaitsAsync(accept);
        await using (var command = new NpgsqlCommand(change, connection, holder))
        {
            await command.ExecuteNonQueryAsync();
        }

        await holder.CommitAsync();
        var reply = await accept;

        Assert.That(reply.Status, Is.EqualTo(expected), reply.Body);
        Assert.That(reply.Json!["state"]?.GetValue<string>() ?? reply.Json["code"]!.GetValue<string>(), Is.EqualTo(state));
        Assert.That(await LinkKit.RowsAsync(), Is.EqualTo(rows), "no record moved");
        Assert.That(await MembershipTestKit.CountAsync("identity.users", $"token = {ClaimKit.Extra}"), Is.EqualTo(1));
    }
}
