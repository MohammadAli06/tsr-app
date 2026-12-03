using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.AdminExtraStudentClaimState;

// Slice: GET /admin/extra-students/{token}/claim-link -> the extra student's newest claim as Edit student shows it: none, valid (with its expiry), expired or waiting (with the number of the member who parked it). A used or cancelled newest claim reads as none. Changes nothing.
// Order (PHP routes/student_claims.php route_admin_extra_student_claim_state, models/studentclaims.php stateFor): no caller 401; students:link at any reach (403, no code); the admin audit row; no limit; then, inside one try (a failure is 500 "Nothing was changed" and
// student_claim.state_failed, PHP's words): the operator's reach (empty: 403 code forbidden), then in one read-only transaction the access check (404 not_extra_student) and the newest claim (the highest id). A valid claim at or past its time is expired (the injected
// clock decides, never the database's). A waiting claim never expires. The answer always has the three keys; the two that do not apply are null. Contract: spec/api.yaml.

internal static partial class AdminExtraStudentClaimStateSlice
{
    internal sealed record ClaimState(string State, string? ExpiresAt, int? ClaimedByToken);

    [LoggerMessage(Level = LogLevel.Error, Message = "student_claim.state_failed error={ErrorType}")]
    private static partial void LogFailed(ILogger logger, string errorType);

    public static IEndpointRouteBuilder MapAdminExtraStudentClaimState(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/extra-students/{token}/claim-link", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string token,
        HttpContext context,
        NpgsqlDataSource source,
        Permissions permissions,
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

        await ClassGuards.LogAdminAccessAsync(context, permissions, caller, ct);
        try
        {
            return await ReadAsync(source, permissions, caller, MemberLookup.TokenOf(token), clock.GetUtcNow(), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(log, e.GetType().Name);
            return Problem.Detail(StatusCodes.Status500InternalServerError, "Nothing was changed");
        }
    }

    private static async Task<IResult> ReadAsync(NpgsqlDataSource source, Permissions permissions, Caller caller, int extraToken, DateTimeOffset now, CancellationToken ct)
    {
        var reach = await LinkReaches.OfAsync(permissions, caller, ct);
        if (reach is null)
        {
            return MemberLookup.Refusal(StatusCodes.Status403Forbidden, "You do not have permission to do that", "forbidden");
        }

        await using var tx = await source.BeginAsync(ct);
        if (!await StudentLink.ClaimAccessAsync(tx, reach, extraToken, ct))
        {
            return MemberLookup.Refusal(StatusCodes.Status404NotFound, "This student is not an extra student", "not_extra_student");
        }

        var row = await StudentClaims.NewestAsync(tx, extraToken, ct);
        var state = StudentClaims.AdminState(row, now);
        var expiresAt = state == "valid" ? StudentClaims.Stamp(row!.ExpiresAt) : null;
        var claimedBy = state == "waiting" ? row!.ClaimedByToken : null;
        return Results.Json(new ClaimState(state, expiresAt, claimedBy), ClassesJson.Answers.ClaimState);
    }
}
