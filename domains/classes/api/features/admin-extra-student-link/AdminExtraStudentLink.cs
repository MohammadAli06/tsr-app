using System.Data.Common;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Identity.Api;
using Tsr.Membership.Api;
using Tsr.Notifications.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.AdminExtraStudentLink;

// Slice: POST /admin/extra-students/{token}/link/{member_token} {resolutions: [{kind, itemId, keep}]} -> moves the extra student's records to the member they really are and removes the extra student, in one transaction.
// Order (PHP routes/student_link.php route_admin_extra_student_link, models/studentlink.php link and linkLocked): no caller 401; students:link at any reach (403 "You do not have permission to do that", no code, the body is not read); the body
// (413, 422); the shape of the resolutions (422 invalid_resolutions, not logged, not counted); the admin audit row; 30 a hour per caller in the bucket student_link, the preview's too (429); an empty reach (403 code forbidden); at most 500
// resolutions of the five kinds (422 invalid_resolutions); the ids of both people; then one transaction: the advisory lock of each number (the enrolment's, 7200001, lowest first), the row lock of each user (identity's command), the check
// again (domain/StudentLink.cs; not_extra_student is 409 here), the conflicts again, the resolutions against them (records_changed with the fresh preview), the class ids, the losing side of each conflict, the moves of classes' own
// tables, the published commands (membership, assessment, notifications, membership, access, identity), the audit rows, the event classes.student_linked and the commit. A database failure is 500 "Nothing was changed": the transaction
// was not committed. A link cannot be undone. The claims of issue 1136 are not built (the two hook points are marked). Search is sent nothing: its feed is a full reconcile (domains/search/CLAUDE.md). Contract: spec/api.yaml.

internal static partial class AdminExtraStudentLinkSlice
{
    private const string InvalidResolutions = "resolutions must be a list of kind, itemId and keep";

    private const string Changed = "The records changed. Check the new list and choose again.";

    internal sealed record LinkDone(bool Linked, int MemberToken, IReadOnlyList<int> ClassIds);

    internal sealed record LinkRefusedWithPreview(string Detail, string Code, LinkPreview.Preview Preview);

    internal sealed record LinkAudit(string Change, int FromToken, int ToToken);

    internal sealed record StudentLinked(int FromToken, int ToToken, IReadOnlyList<int> ClassIds, int LinkedBy);

    private sealed record Request(int ExtraToken, int MemberToken, int OperatorToken, IReadOnlyList<int> UserIds, IReadOnlyList<Resolution> Resolutions, LinkReach Reach);

    private sealed record Prepared(IResult? Refusal, LinkPerson? Extra);

    private sealed record Outcome(IResult? Refusal, IReadOnlyList<int> ClassIds);

    // The registrations and the quizzes to drop on each side: the published commands delete them (membership's and assessment's tables).
    private sealed class Drops
    {
        public List<int> RegistrationsFrom { get; } = [];

        public List<int> RegistrationsTo { get; } = [];

        public List<int> QuizzesFrom { get; } = [];

        public List<int> QuizzesTo { get; } = [];
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "student_link.failed error={ErrorType}")]
    private static partial void LogFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Information, Message = "student_link.linked classCount={ClassCount}")]
    private static partial void LogLinked(ILogger logger, int classCount);

    public static IEndpointRouteBuilder MapAdminExtraStudentLink(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/extra-students/{token}/link/{member_token}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string token,
        string member_token,
        HttpContext context,
        NpgsqlDataSource source,
        Permissions permissions,
        MemberRateLimit limit,
        TimeProvider clock,
        ILogger<ClassesLog> log,
        CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        if (!await permissions.CanAsync(caller, "students:link", AccessTarget.None, ct))
        {
            return Refusals.NotPermitted();
        }

        var (body, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        if (!LinkResolutions.TryRead(body!, out var resolutions))
        {
            return InvalidResolutionsAnswer();
        }

        await ClassGuards.LogAdminAccessAsync(context, permissions, caller, ct);
        if (!limit.Allow("student_link", caller.Token, 30, 3600))
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, MemberLookup.Throttled);
        }

        var reach = await LinkReaches.OfAsync(permissions, caller, ct);
        if (reach is null)
        {
            return MemberLookup.Refusal(StatusCodes.Status403Forbidden, "You do not have permission to do that", "forbidden");
        }

        if (!LinkResolutions.WithinModel(resolutions))
        {
            return InvalidResolutionsAnswer();
        }

        var request = new Request(MemberLookup.TokenOf(token), MemberLookup.TokenOf(member_token), caller.Token, [], resolutions, reach);
        return await TryLinkAsync(source, request, clock, log, ct);
    }

    // A database failure anywhere, before or inside the transaction, is 500: the transaction was not committed, so nothing changed.
    private static async Task<IResult> TryLinkAsync(NpgsqlDataSource source, Request request, TimeProvider clock, ILogger<ClassesLog> log, CancellationToken ct)
    {
        try
        {
            var outcome = await LinkAsync(source, request with { UserIds = await UserIdsAsync(source, request, ct) }, clock, ct);
            if (outcome.Refusal is not null)
            {
                return outcome.Refusal;
            }

            LogLinked(log, outcome.ClassIds.Count);
            return Results.Json(new LinkDone(true, request.MemberToken, outcome.ClassIds), ClassesJson.Answers.LinkDone);
        }
        catch (Exception e) when (e is DbException or InvalidOperationException or ArgumentException)
        {
            LogFailed(log, e.GetType().Name);
            return Problem.Detail(StatusCodes.Status500InternalServerError, "Nothing was changed");
        }
    }

    private static IResult InvalidResolutionsAnswer() => MemberLookup.Refusal(StatusCodes.Status422UnprocessableEntity, InvalidResolutions, "invalid_resolutions");

    // PHP userIds: the ids of both people, read before the transaction so the row locks can be taken lowest first.
    private static Task<List<int>> UserIdsAsync(NpgsqlDataSource source, Request request, CancellationToken ct) =>
        source.ListAsync(
            $"""select id as "Value" from identity.v_users where token in ({request.ExtraToken}, {request.MemberToken}) order by id limit {IdentityCommands.MaxLockedUsers}""",
            row => row.Int("Value"),
            ct);

    private static async Task<Outcome> LinkAsync(NpgsqlDataSource source, Request request, TimeProvider clock, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var prepared = await PrepareAsync(tx, request, ct);
        if (prepared.Refusal is not null)
        {
            return new Outcome(prepared.Refusal, []);
        }

        var classIds = await ApplyAsync(tx, request, prepared.Extra!, clock, ct);
        await tx.CommitAsync(ct);
        return new Outcome(null, classIds);
    }

    // The locks and the checks, all under the locks (PHP linkLocked up to resolvesExactly). A refusal here changes nothing.
    private static async Task<Prepared> PrepareAsync(DbTx tx, Request request, CancellationToken ct)
    {
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        var tokens = new[] { request.ExtraToken, request.MemberToken }.Where(t => t > 0).Distinct().Order().ToList();

        // One fixed order, lowest number first within each lock: the writers of each domain's records (access, then membership's guardian links, then classes' enrolments), then the row locks.
        foreach (var token in tokens)
        {
            await AccessCommands.LockMemberAsync(tx, token, ct);
        }

        foreach (var userId in request.UserIds.Order())
        {
            await MembershipCommands.LockGuardianLinksAsync(tx, userId, ct);
        }

        foreach (var token in tokens)
        {
            await MemberLock.TakeAsync(tx, token, ct);
        }

        await IdentityCommands.LockUsersAsync(tx, request.UserIds, ct);

        // Issue 1136 hooks in here: useClaim, before the checks (studentlink.php:234-237).
        var check = await StudentLink.CheckAsync(tx, request.Reach, request.ExtraToken, request.MemberToken, ct);
        if (check.Status != LinkStatus.Ok)
        {
            return new Prepared(StudentLink.Refusal(check.Status, isLink: true), null);
        }

        var conflicts = await LinkConflicts.ReadAsync(tx, request.ExtraToken, request.MemberToken, ct);
        if (conflicts is null)
        {
            return new Prepared(StudentLink.Refusal(LinkStatus.TooManyConflicts, isLink: true), null);
        }

        if (!LinkResolutions.ResolvesExactly(conflicts, request.Resolutions))
        {
            var preview = await LinkPreview.BuildAsync(tx, check, conflicts, ct);
            var changed = new LinkRefusedWithPreview(Changed, "records_changed", preview);
            return new Prepared(Results.Json(changed, ClassesJson.Answers.LinkRefusedWithPreview, statusCode: StatusCodes.Status409Conflict), null);
        }

        return new Prepared(null, check.Extra);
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

        // Issue 1136 hooks in here: closeClaims when no claim code was given (studentlink.php:268-270).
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
