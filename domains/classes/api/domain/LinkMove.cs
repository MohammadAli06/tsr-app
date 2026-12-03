using System.Text.Json;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api;
using Tsr.Identity.Api;
using Tsr.Membership.Api;
using Tsr.Notifications.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The extra-student link's move (PHP <c>StudentLinkModel::linkLocked</c>): the locks, the checks, the conflicts and the writes, in one transaction. Shared by the link slice and the claim's accept (domains/CLAUDE.md rule 1: a slice never calls a slice). With a claim code (the accept) the claim is used under the locks before anything is checked, a member with no known gender is refused, no preview is built and the claim is not closed again.
/// A status other than Ok changes nothing: the transaction is rolled back.
/// </summary>
internal static class LinkMove
{
    internal sealed record Request(int ExtraToken, int MemberToken, int OperatorToken, IReadOnlyList<Resolution> Resolutions, LinkReach Reach, string? Claim);

    internal sealed record Outcome(LinkStatus Status, LinkPreview.Preview? Preview, IReadOnlyList<int> ClassIds);

    internal sealed record LinkAudit(string Change, int FromToken, int ToToken);

    internal sealed record StudentLinked(int FromToken, int ToToken, IReadOnlyList<int> ClassIds, int LinkedBy);

    private sealed record Prepared(LinkStatus Status, LinkPreview.Preview? Preview, LinkPerson? Extra);

    // The registrations and the quizzes to drop on each side: the published commands delete them (membership's and assessment's tables).
    private sealed class Drops
    {
        public List<int> RegistrationsFrom { get; } = [];

        public List<int> RegistrationsTo { get; } = [];

        public List<int> QuizzesFrom { get; } = [];

        public List<int> QuizzesTo { get; } = [];
    }

    /// <summary>Runs the move. A database failure throws: the transaction was not committed, so nothing changed.</summary>
    public static async Task<Outcome> RunAsync(NpgsqlDataSource source, Request request, TimeProvider clock, CancellationToken ct)
    {
        var userIds = await UserIdsAsync(source, request, ct);
        await using var tx = await source.BeginAsync(ct);
        var prepared = await PrepareAsync(tx, request, userIds, clock, ct);
        if (prepared.Status != LinkStatus.Ok)
        {
            return new Outcome(prepared.Status, prepared.Preview, []);
        }

        var classIds = await ApplyAsync(tx, request, prepared.Extra!, clock, ct);
        await tx.CommitAsync(ct);
        return new Outcome(LinkStatus.Ok, null, classIds);
    }

    // PHP userIds: the ids of both people, read before the transaction so the row locks can be taken lowest first.
    private static Task<List<int>> UserIdsAsync(NpgsqlDataSource source, Request request, CancellationToken ct) =>
        source.ListAsync(
            $"""select id as "Value" from identity.v_users where token in ({request.ExtraToken}, {request.MemberToken}) order by id limit {IdentityCommands.MaxLockedUsers}""",
            row => row.Int("Value"),
            ct);

    // The locks and the checks, all under the locks (PHP linkLocked up to resolvesExactly). A refusal here changes nothing.
    private static async Task<Prepared> PrepareAsync(DbTx tx, Request request, IReadOnlyList<int> userIds, TimeProvider clock, CancellationToken ct)
    {
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        var tokens = new[] { request.ExtraToken, request.MemberToken }.Where(t => t > 0).Distinct().Order().ToList();

        // One fixed order, lowest number first within each lock: the writers of each domain's records (access, then membership's guardian links, then classes' enrolments), then the row locks.
        foreach (var token in tokens)
        {
            await AccessCommands.LockMemberAsync(tx, token, ct);
        }

        foreach (var userId in userIds.Order())
        {
            await MembershipCommands.LockGuardianLinksAsync(tx, userId, ct);
        }

        foreach (var token in tokens)
        {
            await MemberLock.TakeAsync(tx, token, ct);
        }

        await IdentityCommands.LockUsersAsync(tx, userIds, ct);

        // PHP linkLocked: first, so a claim that was cancelled or expired meanwhile stops everything.
        if (request.Claim is not null && !await StudentClaims.UseAsync(tx, request.Claim, request.ExtraToken, request.MemberToken, clock.GetUtcNow(), ct))
        {
            return new Prepared(LinkStatus.ClaimUnavailable, null, null);
        }

        var check = await StudentLink.CheckAsync(tx, request.Reach, request.ExtraToken, request.MemberToken, ct);
        if (check.Status != LinkStatus.Ok)
        {
            return new Prepared(check.Status, null, null);
        }

        if (request.Claim is not null && check.Member!.Gender is null)
        {
            return new Prepared(LinkStatus.MemberGenderUnknown, null, null);
        }

        var conflicts = await LinkConflicts.ReadAsync(tx, request.ExtraToken, request.MemberToken, ct);
        if (conflicts is null)
        {
            return new Prepared(LinkStatus.TooManyConflicts, null, null);
        }

        if (!LinkResolutions.ResolvesExactly(conflicts, request.Resolutions))
        {
            var preview = request.Claim is null ? await LinkPreview.BuildAsync(tx, check, conflicts, ct) : null;
            return new Prepared(LinkStatus.RecordsChanged, preview, null);
        }

        return new Prepared(LinkStatus.Ok, null, check.Extra);
    }

    // The writes, in PHP's order (linkLocked): the losing side of each conflict, the moves, the other owners' commands, then the audit rows and the event.
    private static async Task<IReadOnlyList<int>> ApplyAsync(DbTx tx, Request request, LinkPerson extra, TimeProvider clock, CancellationToken ct)
    {
        var (from, to) = (request.ExtraToken, request.MemberToken);
        var classIds = await tx.ListAsync(
            $"""select distinct class_id as "Value" from classes.class_students where token_no = {from} and class_id is not null order by class_id limit 200""",
            row => row.Int("Value"),
            ct);
        var drops = await DeleteLosersAsync(tx, request, ct);
        await MoveOwnRowsAsync(tx, from, to, ct);
        await MembershipCommands.MoveRegistrationsAsync(tx, from, to, drops.RegistrationsFrom, drops.RegistrationsTo, ct);
        await AssessmentCommands.MoveQuizRecordsAsync(tx, from, to, drops.QuizzesFrom, drops.QuizzesTo, ct);
        _ = await NotificationsCommands.DeleteInboxAsync(tx, from, ct);
        await MembershipCommands.RemoveProfileAsync(tx, extra.UserId, ct);
        await AccessCommands.RemoveRoleAsync(tx, extra.UserId, ct);
        await IdentityCommands.RetireMemberAsync(tx, extra.UserId, from, to, request.OperatorToken, ct);
        await WriteAuditAsync(tx, classIds, from, to, request.OperatorToken, ct);

        if (request.Claim is null)
        {
            await StudentClaims.CloseAsync(tx, from, to, clock.GetUtcNow(), ct);
        }

        var linked = new StudentLinked(from, to, classIds, request.OperatorToken);
        await Outbox.WriteAsync(tx, "classes.student_linked", linked, ClassesJson.Default.StudentLinked, clock, ct);
        return classIds;
    }

    // The loser of a conflict is the extra student when the member's side is kept, else the member. Classes' own kinds are deleted here; the registrations and the quizzes are collected for their owners' commands.
    private static async Task<Drops> DeleteLosersAsync(DbTx tx, Request request, CancellationToken ct)
    {
        var drops = new Drops();
        foreach (var resolution in request.Resolutions)
        {
            var extraLoses = resolution.KeepMember;
            var loser = extraLoses ? request.ExtraToken : request.MemberToken;
            var item = (int)resolution.ItemId;
            switch (resolution.Kind)
            {
                case "membership":
                    await tx.ExecuteAsync($"delete from classes.class_students where token_no = {loser} and class_id = {item}", ct);
                    break;
                case "attendance":
                    await tx.ExecuteAsync($"delete from classes.class_attendance where token = {loser} and session_id = {item} and extra_student = 0", ct);
                    break;
                case "event":
                    await tx.ExecuteAsync($"delete from classes.class_events_registration where token = {loser} and class_event_id = {item} and deleted_at is null", ct);
                    break;
                case "registration":
                    (extraLoses ? drops.RegistrationsFrom : drops.RegistrationsTo).Add(item);
                    break;
                default:
                    (extraLoses ? drops.QuizzesFrom : drops.QuizzesTo).Add(item);
                    break;
            }
        }

        return drops;
    }

    // PHP MOVES for classes' own tables, in its order. A name-list attendance row (extra_student = 1) holds a position in its token column and stays; the event rows move deleted ones too.
    private static async Task MoveOwnRowsAsync(DbTx tx, int from, int to, CancellationToken ct)
    {
        await tx.ExecuteAsync($"update classes.class_students set token_no = {to} where token_no = {from}", ct);
        await tx.ExecuteAsync($"update classes.class_attendance set token = {to} where token = {from} and extra_student = 0", ct);
        await tx.ExecuteAsync($"update classes.class_events_registration set token = {to} where token = {from}", ct);
        await tx.ExecuteAsync($"update classes.student_transfers set token_no = {to} where token_no = {from}", ct);
    }

    // PHP writeAudit: one row for each class the extra student was ever in.
    private static async Task WriteAuditAsync(DbTx tx, IReadOnlyList<int> classIds, int from, int to, int operatorToken, CancellationToken ct)
    {
        var details = JsonSerializer.Serialize(new LinkAudit("student_linked", from, to), ClassesJson.Default.LinkAudit);
        foreach (var classId in classIds)
        {
            await tx.ExecuteAsync(
                $"insert into classes.class_audit_log (class_id, action, details, performed_by) values ({classId}, 'updated', {details}, {operatorToken})",
                ct);
        }
    }
}
