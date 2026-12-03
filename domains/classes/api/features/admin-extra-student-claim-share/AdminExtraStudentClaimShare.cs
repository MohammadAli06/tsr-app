using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.AdminExtraStudentClaimShare;

// Slice: POST /admin/extra-students/{token}/claim-link -> a new claim link for one extra student, cancelling every valid or waiting claim they had. The member the student really is opens the link in the app (claim-inspect, claim-accept).
// Order (PHP routes/student_claims.php route_admin_extra_student_claim_share, models/studentclaims.php share): no caller 401; students:link at any reach (403 "You do not have permission to do that", no code; nothing logged, nothing counted); the admin audit row
// (platform's command swallows its own failure); 30 shares an hour per user in the bucket student_claim (429 "Too many lookups..."; PHP's words; a share that is refused later still counted); then, inside one try (any failure is 500 "Nothing was changed" and
// student_claim.share_failed with the error type only): the operator's reach (an empty one is 403 with code forbidden), the extra student read in a short transaction (not a member, unknown, held by two accounts or outside the reach: 404 not_extra_student), the public web
// base (TSR_PUBLIC_WEB_BASE, as the guides read it; none is 500 and student_claim.unexpected_result), then one transaction: the member lock of the extra student (7200001, as the link takes it), the open claims cancelled, the claim inserted, the event
// classes.student_claim_shared (never the code) and the commit. The answer is the code (32 lower-case hex characters, 128 random bits), the link (base, /claim/, code) and the expiry (seven days, a whole second, UTC, no zone). The code is a bearer secret: never logged.
// Kept from PHP: the access check runs before the lock, so a share racing a link can leave a claim for a number just retired (accepting it is refused). Contract: spec/api.yaml.

internal static partial class AdminExtraStudentClaimShareSlice
{
    internal sealed record Shared(string Code, string Url, string ExpiresAt);

    [LoggerMessage(Level = LogLevel.Error, Message = "student_claim.share_failed error={ErrorType}")]
    private static partial void LogFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Error, Message = "student_claim.unexpected_result")]
    private static partial void LogUnexpected(ILogger logger);

    public static IEndpointRouteBuilder MapAdminExtraStudentClaimShare(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/extra-students/{token}/claim-link", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string token,
        HttpContext context,
        NpgsqlDataSource source,
        Permissions permissions,
        MemberRateLimit limit,
        IConfiguration configuration,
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
        if (!limit.Allow("student_claim", caller.UserId, 30, 3600))
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, MemberLookup.Throttled);
        }

        try
        {
            return await ShareAsync(source, permissions, caller, MemberLookup.TokenOf(token), (configuration["TSR_PUBLIC_WEB_BASE"] ?? string.Empty).TrimEnd('/'), clock, log, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(log, e.GetType().Name);
            return Problem.Detail(StatusCodes.Status500InternalServerError, "Nothing was changed");
        }
    }

    private static async Task<IResult> ShareAsync(
        NpgsqlDataSource source,
        Permissions permissions,
        Caller caller,
        int extraToken,
        string publicBase,
        TimeProvider clock,
        ILogger<ClassesLog> log,
        CancellationToken ct)
    {
        var reach = await LinkReaches.OfAsync(permissions, caller, ct);
        if (reach is null)
        {
            return MemberLookup.Refusal(StatusCodes.Status403Forbidden, "You do not have permission to do that", "forbidden");
        }

        if (!await MayShareAsync(source, reach, extraToken, ct))
        {
            return MemberLookup.Refusal(StatusCodes.Status404NotFound, "This student is not an extra student", "not_extra_student");
        }

        if (publicBase.Length == 0)
        {
            LogUnexpected(log);
            return Problem.Detail(StatusCodes.Status500InternalServerError, "Nothing was changed");
        }

        var code = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        var now = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds());
        var expires = StudentClaims.ExpiryOf(now);
        await WriteAsync(source, caller, extraToken, code, now, expires, clock, ct);
        return Results.Json(new Shared(code, publicBase + "/claim/" + code, StudentClaims.Stamp(expires)), ClassesJson.Answers.ClaimShared);
    }

    private static async Task<bool> MayShareAsync(NpgsqlDataSource source, LinkReach reach, int extraToken, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        return await StudentLink.ClaimAccessAsync(tx, reach, extraToken, ct);
    }

    // One transaction: the lock first, so two shares (or a share and an accept or a link) take turns; a failure anywhere rolls the cancel back.
    private static async Task WriteAsync(NpgsqlDataSource source, Caller caller, int extraToken, string code, DateTimeOffset now, DateTimeOffset expires, TimeProvider clock, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await MemberLock.TakeAsync(tx, extraToken, ct);
        await tx.ExecuteAsync(
            $"update classes.student_claims set status = 'cancelled', updated_at = {now} where extra_token = {extraToken} and status in ('valid', 'waiting')",
            ct);
        var ids = await tx.ListAsync(
            $"""
                insert into classes.student_claims (code, extra_token, created_by, status, expires_at)
                values ({code}, {extraToken}, {caller.UserId}, 'valid', {expires})
                returning id as "Value"
                """,
            row => row.Int("Value"),
            ct);
        await Outbox.WriteAsync(tx, "classes.student_claim_shared", new StudentClaimShared(ids[0], extraToken, caller.Token), ClassesJson.Default.StudentClaimShared, clock, ct);
        await tx.CommitAsync(ct);
    }
}
