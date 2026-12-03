using System.Data.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.AdminExtraStudentLink;

// Slice: POST /admin/extra-students/{token}/link/{member_token} {resolutions: [{kind, itemId, keep}]} -> moves the extra student's records to the member they really are and removes the extra student, in one transaction.
// Order (PHP routes/student_link.php route_admin_extra_student_link, models/studentlink.php link and linkLocked): no caller 401; students:link at any reach (403 "You do not have permission to do that", no code, the body is not read); the body
// (413, 422); the shape of the resolutions (422 invalid_resolutions, not logged, not counted); the admin audit row; 30 a hour per caller in the bucket student_link, the preview's too (429); an empty reach (403 code forbidden); at most 500
// resolutions of the five kinds (422 invalid_resolutions); the ids of both people; then one transaction: the advisory lock of each number (the enrolment's, 7200001, lowest first), the row lock of each user (identity's command), the check
// again (domain/StudentLink.cs; not_extra_student is 409 here), the conflicts again, the resolutions against them (records_changed with the fresh preview), the class ids, the losing side of each conflict, the moves of classes' own
// tables, the published commands (membership, assessment, notifications, membership, access, identity), the audit rows, the event classes.student_linked and the commit. A database failure is 500 "Nothing was changed": the transaction
// was not committed. A link cannot be undone. Search is sent nothing: its feed is a full reconcile (domains/search/CLAUDE.md). Contract: spec/api.yaml.

internal static partial class AdminExtraStudentLinkSlice
{
    private const string InvalidResolutions = "resolutions must be a list of kind, itemId and keep";

    private const string Changed = "The records changed. Check the new list and choose again.";

    internal sealed record LinkDone(bool Linked, int MemberToken, IReadOnlyList<int> ClassIds);

    internal sealed record LinkRefusedWithPreview(string Detail, string Code, LinkPreview.Preview Preview);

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

        var request = new LinkMove.Request(MemberLookup.TokenOf(token), MemberLookup.TokenOf(member_token), caller.Token, resolutions, reach, null);
        return await TryLinkAsync(source, request, clock, log, ct);
    }

    // A database failure anywhere, before or inside the transaction, is 500: the transaction was not committed, so nothing changed.
    private static async Task<IResult> TryLinkAsync(NpgsqlDataSource source, LinkMove.Request request, TimeProvider clock, ILogger<ClassesLog> log, CancellationToken ct)
    {
        try
        {
            var outcome = await LinkMove.RunAsync(source, request, clock, ct);
            if (outcome.Status == LinkStatus.RecordsChanged)
            {
                var changed = new LinkRefusedWithPreview(Changed, "records_changed", outcome.Preview!);
                return Results.Json(changed, ClassesJson.Answers.LinkRefusedWithPreview, statusCode: StatusCodes.Status409Conflict);
            }

            if (outcome.Status != LinkStatus.Ok)
            {
                return StudentLink.Refusal(outcome.Status, isLink: true);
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
}
