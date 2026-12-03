using System.Data.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.AdminExtraStudentLinkPreview;

// Slice: GET /admin/extra-students/{token}/link/{member_token} -> what linking an extra student to the member they really are would do: the member's card, the extra student's classes and every conflict. Changes nothing.
// Order (PHP routes/student_link.php route_admin_extra_student_link_preview): no caller 401; students:link at any reach (403 "You do not have permission to do that", no code); the admin audit row; 30 previews an hour per caller
// (429, the bucket student_link is the link's too; a preview the check refuses still counts); an empty reach (403 with code forbidden); then, in one read-only transaction, the check in PHP's order (domain/StudentLink.cs), the conflicts
// (at most 500, domain/LinkConflicts.cs) and the answer (domain/LinkPreview.cs). A database failure is 500 "Nothing was changed". Reach: all, a gender or the assigned classes (domain/LinkReach.cs); a person outside it answers as one who does not exist. Contract: spec/api.yaml.

internal static partial class AdminExtraStudentLinkPreviewSlice
{
    [LoggerMessage(Level = LogLevel.Error, Message = "student_link.preview_failed error={ErrorType}")]
    private static partial void LogFailed(ILogger logger, string errorType);

    public static IEndpointRouteBuilder MapAdminExtraStudentLinkPreview(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/extra-students/{token}/link/{member_token}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string token,
        string member_token,
        HttpContext context,
        NpgsqlDataSource source,
        Permissions permissions,
        MemberRateLimit limit,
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

        try
        {
            return await PreviewAsync(source, reach, MemberLookup.TokenOf(token), MemberLookup.TokenOf(member_token), ct);
        }
        catch (Exception e) when (e is DbException or InvalidOperationException)
        {
            LogFailed(log, e.GetType().Name);
            return Problem.Detail(StatusCodes.Status500InternalServerError, "Nothing was changed");
        }
    }

    private static async Task<IResult> PreviewAsync(NpgsqlDataSource source, LinkReach reach, int extraToken, int memberToken, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var check = await StudentLink.CheckAsync(tx, reach, extraToken, memberToken, ct);
        if (check.Status != LinkStatus.Ok)
        {
            return StudentLink.Refusal(check.Status, isLink: false);
        }

        var conflicts = await LinkConflicts.ReadAsync(tx, extraToken, memberToken, ct);
        if (conflicts is null)
        {
            return StudentLink.Refusal(LinkStatus.TooManyConflicts, isLink: false);
        }

        return Results.Json(await LinkPreview.BuildAsync(tx, check, conflicts, ct), ClassesJson.Answers.LinkPreview);
    }
}
