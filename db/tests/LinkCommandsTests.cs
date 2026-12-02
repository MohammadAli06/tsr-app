using Npgsql;
using NUnit.Framework;
using Tsr.Access.Api;
using Tsr.Assessment.Api;
using Tsr.Identity.Api;
using Tsr.Membership.Api;
using Tsr.Notifications.Api;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 169, part 4 (TC-LINK-R7-03): the seven published commands the link runs on its own transaction. Each changes only the named token's or id's rows, writes nothing outside the transaction, and refuses
/// a token or id of 0. Synthetic people 9166xx.
/// </summary>
public sealed class LinkCommandsTests
{
    private const int From = 916601;
    private const int To = 916602;
    private const int Operator = 916603;

    private NpgsqlDataSource source = null!;
    private int fromId;
    private int toId;

    [SetUp]
    public async Task SeedAsync()
    {
        await LinkKit.ResetAsync();
        source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        fromId = await LinkKit.AddExtraAsync(From, "From Extra");
        toId = await MembershipTestKit.AddMemberAsync(To, "To Member", "1");
    }

    [TearDown]
    public async Task StopAsync()
    {
        await source.DisposeAsync();
        await TestDatabase.ExecuteAsync("truncate identity.token_aliases");
    }

    private async Task InTransactionAsync(Func<DbTx, Task> run)
    {
        await using var tx = await source.BeginAsync(CancellationToken.None);
        await run(tx);
        await tx.CommitAsync(CancellationToken.None);
    }

    private static Task<long> CountAsync(string table, string where) => MembershipTestKit.CountAsync(table, where);

    [Test]
    public async Task LockUsers_holds_the_rows_of_the_given_ids_until_the_transaction_ends()
    {
        await using var tx = await source.BeginAsync(CancellationToken.None);
        await IdentityCommands.LockUsersAsync(tx, [toId, fromId], CancellationToken.None);

        await using var other = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await other.OpenAsync();
        await using var attempt = new NpgsqlCommand($"select id from identity.users where id = {fromId} for update nowait", other);
        var held = await Assert.ThrowsAsync<PostgresException>(async () => await attempt.ExecuteScalarAsync());
        Assert.That(held.SqlState, Is.EqualTo(PostgresErrorCodes.LockNotAvailable));
        await using var free = new NpgsqlCommand($"select id from identity.users where id <> {fromId} and id <> {toId} for update nowait", other);
        await Assert.DoesNotThrowAsync(async () => await free.ExecuteScalarAsync());
    }

    [Test]
    public async Task LockUsers_refuses_an_id_of_0_and_no_transaction()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
        {
            await using var tx = await source.BeginAsync(CancellationToken.None);
            await IdentityCommands.LockUsersAsync(tx, [fromId, 0], CancellationToken.None);
        });
        await Assert.ThrowsAsync<ArgumentNullException>(async () => await IdentityCommands.LockUsersAsync(null!, [fromId], CancellationToken.None));
    }

    [Test]
    public async Task RetireMember_deletes_the_user_and_keeps_the_old_number_as_a_pointer()
    {
        await InTransactionAsync(tx => IdentityCommands.RetireMemberAsync(tx, fromId, From, To, Operator, CancellationToken.None));

        Assert.That(await CountAsync("identity.users", $"id = {fromId}"), Is.Zero);
        Assert.That(await CountAsync("identity.users", $"id = {toId}"), Is.EqualTo(1));
        Assert.That(await CountAsync("identity.token_aliases", $"old_token = {From} and member_token = {To} and linked_by = {Operator} and linked_at is not null"), Is.EqualTo(1));
    }

    [Test]
    public async Task RetireMember_throws_and_writes_no_pointer_when_no_row_holds_that_id_and_token()
    {
        await using (var tx = await source.BeginAsync(CancellationToken.None))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await IdentityCommands.RetireMemberAsync(tx, fromId, To, To, Operator, CancellationToken.None));
        }

        Assert.That(await CountAsync("identity.users", "true"), Is.EqualTo(2));
        Assert.That(await CountAsync("identity.token_aliases", "true"), Is.Zero);
        foreach (var (id, old, member, by) in new[] { (0, From, To, Operator), (fromId, 0, To, Operator), (fromId, From, 0, Operator), (fromId, From, To, 0) })
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            {
                await using var tx = await source.BeginAsync(CancellationToken.None);
                await IdentityCommands.RetireMemberAsync(tx, id, old, member, by, CancellationToken.None);
            });
        }
    }

    [Test]
    public async Task MoveRegistrations_drops_the_listed_classes_of_each_side_then_moves_the_rest()
    {
        await TestDatabase.ExecuteAsync(
            "insert into membership.class_registrations (token, for_classid, status) values "
            + $"({From}, 1, 'Pending'), ({From}, 2, 'Pending'), ({From}, 3, 'Pending'), ({To}, 1, 'Accepted'), ({To}, 2, 'Accepted'), (916699, 1, 'Pending')");

        await InTransactionAsync(tx => MembershipCommands.MoveRegistrationsAsync(tx, From, To, [1], [2], CancellationToken.None));

        Assert.That(await CountAsync("membership.class_registrations", $"token = {From}"), Is.Zero);
        Assert.That(await CountAsync("membership.class_registrations", $"token = {To} and for_classid = 1 and status = 'Accepted'"), Is.EqualTo(1), "class 1: the extra's row went, the member's stays");
        Assert.That(await CountAsync("membership.class_registrations", $"token = {To} and for_classid = 2 and status = 'Pending'"), Is.EqualTo(1), "class 2: the member's row went, the extra's moved");
        Assert.That(await CountAsync("membership.class_registrations", $"token = {To} and for_classid = 3"), Is.EqualTo(1));
        Assert.That(await CountAsync("membership.class_registrations", "token = 916699"), Is.EqualTo(1), "another token is untouched");
    }

    [Test]
    public async Task MoveRegistrations_refuses_a_token_of_0_or_no_transaction()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await InTransactionAsync(tx => MembershipCommands.MoveRegistrationsAsync(tx, 0, To, [], [], CancellationToken.None)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await InTransactionAsync(tx => MembershipCommands.MoveRegistrationsAsync(tx, From, 0, [], [], CancellationToken.None)));
        await Assert.ThrowsAsync<ArgumentNullException>(async () => await MembershipCommands.MoveRegistrationsAsync(null!, From, To, [], [], CancellationToken.None));
    }

    [Test]
    public async Task RemoveProfile_deletes_the_profile_of_that_user_only()
    {
        await InTransactionAsync(tx => MembershipCommands.RemoveProfileAsync(tx, fromId, CancellationToken.None));

        Assert.That(await CountAsync("membership.member_profiles", $"user_id = {fromId}"), Is.Zero);
        Assert.That(await CountAsync("membership.member_profiles", $"user_id = {toId}"), Is.EqualTo(1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await InTransactionAsync(tx => MembershipCommands.RemoveProfileAsync(tx, 0, CancellationToken.None)));
    }

    [Test]
    public async Task MoveQuizRecords_drops_the_listed_quizzes_of_each_side_then_moves_the_rest()
    {
        foreach (var quiz in new[] { 916651, 916652, 916653 })
        {
            await TestDatabase.ExecuteAsync(
                "insert into assessment.spot_quizzes (id, code, name, topic, class_id, published_at, created_by) "
                + $"values ({quiz}, 'LKC{quiz}', 'Quiz {quiz}', 'topic', 1, now(), 1); "
                + $"insert into assessment.spot_quiz_questions (id, spot_quiz_id, is_arabic, question, option1, option2, answer) values ({quiz}, {quiz}, false, 'q', 'a', 'b', 1)");
        }

        await TestDatabase.ExecuteAsync(
            "insert into assessment.spot_quiz_submissions (spot_quiz_id, token, created_at) values "
            + $"(916651, {From}, now()), (916652, {From}, now()), (916653, {From}, now()), (916651, {To}, now()), (916652, {To}, now()), (916651, 916699, now()); "
            + "insert into assessment.spot_quiz_responses (spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct) values "
            + $"(916651, 916651, {From}, 'a', 'a', 1), (916653, 916653, {From}, 'a', 'a', 1), (916652, 916652, {To}, 'a', 'a', 1)");

        await InTransactionAsync(tx => AssessmentCommands.MoveQuizRecordsAsync(tx, From, To, [916651], [916652], CancellationToken.None));

        Assert.That(await CountAsync("assessment.spot_quiz_submissions", $"token = {From}"), Is.Zero);
        Assert.That(await CountAsync("assessment.spot_quiz_responses", $"token = {From}"), Is.Zero);
        Assert.That(await CountAsync("assessment.spot_quiz_submissions", $"token = {To} and spot_quiz_id = 916651"), Is.EqualTo(1), "quiz 916651: the extra's submission is dropped, the member's stays");
        Assert.That(await CountAsync("assessment.spot_quiz_responses", $"token = {To} and spot_quiz_id = 916651"), Is.Zero, "the extra's response is dropped with it");
        Assert.That(await CountAsync("assessment.spot_quiz_submissions", $"token = {To} and spot_quiz_id = 916652"), Is.EqualTo(1), "quiz 916652: the member's submission is dropped, the extra's moved");
        Assert.That(await CountAsync("assessment.spot_quiz_responses", $"token = {To} and spot_quiz_id = 916652"), Is.Zero, "the member's response is dropped");
        Assert.That(await CountAsync("assessment.spot_quiz_submissions", $"token = {To} and spot_quiz_id = 916653"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.spot_quiz_responses", $"token = {To} and spot_quiz_id = 916653"), Is.EqualTo(1));
        Assert.That(await CountAsync("assessment.spot_quiz_submissions", "token = 916699"), Is.EqualTo(1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await InTransactionAsync(tx => AssessmentCommands.MoveQuizRecordsAsync(tx, 0, To, [], [], CancellationToken.None)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await InTransactionAsync(tx => AssessmentCommands.MoveQuizRecordsAsync(tx, From, 0, [], [], CancellationToken.None)));
    }

    [Test]
    public async Task DeleteInbox_deletes_one_tokens_notifications_and_counts_them()
    {
        await TestDatabase.ExecuteAsync(
            "insert into notifications.notifications (notification_id, title, body, target_audience_criteria, created_by) values (1, 't', 'b', '{}', 0), (2, 't2', 'b2', '{}', 0); "
            + $"insert into notifications.user_notifications (notification_id, user_token, is_read) values (1, {From}, 0), (2, {From}, 1), (1, {To}, 0)");
        var deleted = 0;

        await InTransactionAsync(async tx => deleted = await NotificationsCommands.DeleteInboxAsync(tx, From, CancellationToken.None));

        Assert.That(deleted, Is.EqualTo(2));
        Assert.That(await CountAsync("notifications.user_notifications", $"user_token = {From}"), Is.Zero);
        Assert.That(await CountAsync("notifications.user_notifications", $"user_token = {To}"), Is.EqualTo(1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await InTransactionAsync(tx => NotificationsCommands.DeleteInboxAsync(tx, 0, CancellationToken.None)));
    }

    [Test]
    public async Task RemoveRole_deletes_the_role_of_that_user_only()
    {
        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({fromId}, 7), ({toId}, 7)");

        await InTransactionAsync(tx => AccessCommands.RemoveRoleAsync(tx, fromId, CancellationToken.None));

        Assert.That(await CountAsync("access.user_roles", $"user_id = {fromId}"), Is.Zero);
        Assert.That(await CountAsync("access.user_roles", $"user_id = {toId}"), Is.EqualTo(1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await InTransactionAsync(tx => AccessCommands.RemoveRoleAsync(tx, 0, CancellationToken.None)));
    }
}
