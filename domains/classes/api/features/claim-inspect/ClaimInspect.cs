using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ClaimInspect;

// Slice: GET /claims/{code} -> what a member sees when they open a claim link: the state, and for a valid claim only, and only to a member who could accept it, the extra student's name and every class they were ever in (at most 50, by code). Anyone else gets
// "refused" and nothing about the student. Changes nothing. The code in the link is the credential: any signed-in member may open one, and it is never logged or put in an error body.
// Order (PHP routes/student_claims.php route_claim_inspect, models/studentclaims.php inspect, studentlink.php mayAcceptClaim and claimView): no caller 401; 60 opens an hour per user in the bucket student_claim_inspect (429 "Too many tries..."; counted before the code is read);
// then, inside one try (a failure is 500 "Please try again" and student_claim.inspect_failed with the error type only): the claim by code (a code that is not 32 lower-case hex characters, or that no row holds, is {"state":"not_found","extra":null}); its state for this member
// (a waiting claim is "waiting" to the member who parked it and "used" to everyone else; a valid claim at or past its time is "expired", by the injected clock); any state but valid is shown alone; for a valid one the sharer's number and reach are read (a sharer who is gone, a reach
// that is empty, or a member number of 0 or below is "refused"; kept from PHP: the sharer's own number is not checked here, the accept checks it), then in a short read-only transaction the link's check of the extra student and this member (anything but ok, or a member with no known
// gender, is "refused"). The name is PHP's text cast (an empty name is the number 0). Contract: spec/api.yaml.

internal static partial class ClaimInspectSlice
{
    internal sealed record ClaimExtra(object Name, IReadOnlyList<StudentLink.ExtraClass> Classes);

    internal sealed record ClaimView(string State, ClaimExtra? Extra);

    [LoggerMessage(Level = LogLevel.Error, Message = "student_claim.inspect_failed error={ErrorType}")]
    private static partial void LogFailed(ILogger logger, string errorType);

    public static IEndpointRouteBuilder MapClaimInspect(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/claims/{code}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string code,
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

        if (!limit.Allow("student_claim_inspect", caller.UserId, 60, 3600))
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, "Too many tries. Please wait a while and try again.");
        }

        try
        {
            return Results.Json(await ViewAsync(source, permissions, caller, code, clock.GetUtcNow(), ct), ClassesJson.Answers.ClaimView);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(log, e.GetType().Name);
            return Problem.Detail(StatusCodes.Status500InternalServerError, "Please try again");
        }
    }

    private static async Task<ClaimView> ViewAsync(NpgsqlDataSource source, Permissions permissions, Caller caller, string code, DateTimeOffset now, CancellationToken ct)
    {
        var row = await StudentClaims.ByCodeAsync(source, code, ct);
        if (row is null)
        {
            return new ClaimView("not_found", null);
        }

        var state = StudentClaims.StateSeenBy(row, caller.Token, now);
        if (state != "valid")
        {
            return new ClaimView(state, null);
        }

        var extra = await ExtraSeenAsync(source, permissions, caller, row, ct);
        return extra is null ? new ClaimView("refused", null) : new ClaimView("valid", extra);
    }

    // PHP mayAcceptClaim then claimView: null when the member could not accept the claim.
    private static async Task<ClaimExtra?> ExtraSeenAsync(NpgsqlDataSource source, Permissions permissions, Caller member, ClaimRow row, CancellationToken ct)
    {
        var sharerToken = await StudentClaims.TokenOfUserAsync(source, row.CreatedBy, ct);
        if (sharerToken is null)
        {
            return null;
        }

        var reach = await LinkReaches.OfAsync(permissions, new Caller(row.CreatedBy, sharerToken.Value), ct);
        if (reach is null || member.Token <= 0)
        {
            return null;
        }

        await using var tx = await source.BeginAsync(ct);
        var check = await StudentLink.CheckAsync(tx, reach, row.ExtraToken, member.Token, ct);
        if (check.Status != LinkStatus.Ok || check.Member!.Gender is null)
        {
            return null;
        }

        return new ClaimExtra(PhpCast.Text(check.Extra!.Name), await StudentLink.ExtraClassesAsync(tx, row.ExtraToken, ct));
    }
}
