using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ClaimAccept;

// Slice: POST /claims/{code}/accept -> the member takes over the extra student's history: the link's whole move (domain/LinkMove.cs), made as the class admin who shared the claim, with the claim used in the same transaction. A clash of records changes nothing and parks the
// claim for a super admin ("waiting"). Any signed-in member may accept; the code is the credential, and the sharer's reach is what limits the move. The code is never logged or put in an error body.
// Order (PHP routes/student_claims.php route_claim_accept, models/studentclaims.php accept and outcomeOf): no caller 401; 20 accepts an hour per user in the bucket student_claim_accept (429 "Too many tries..."); then, inside one try (a failure is 500 "Nothing was changed" and
// student_claim.accept_failed with the error type only): a member number of 0 or below is not_registered (422, before the code is read); the claim by code (none: not_found 404); its state for this member (anything but valid is the answer: waiting, the member's own, is a success;
// the others are refusals); the sharer's number (gone, or 0 or below: refused 409) and reach (empty: refused); the move with the claim code, whose outcome is linked (200), a clash or too many conflicts (the claim is parked: waiting 200, or why it could not be), a claim that stopped being
// valid while the accept waited for the locks (its state) or anything else (refused). Answers: 200 {"state"} for linked and waiting; otherwise {"detail","code"} with the status of domain/StudentClaims.cs AcceptRefusal. The move logs student_link.linked classCount as the link does. Contract: spec/api.yaml.

internal static partial class ClaimAcceptSlice
{
    internal sealed record ClaimOutcome(string State);

    [LoggerMessage(Level = LogLevel.Error, Message = "student_claim.accept_failed error={ErrorType}")]
    private static partial void LogFailed(ILogger logger, string errorType);

    [LoggerMessage(Level = LogLevel.Information, Message = "student_link.linked classCount={ClassCount}")]
    private static partial void LogLinked(ILogger logger, int classCount);

    public static IEndpointRouteBuilder MapClaimAccept(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/claims/{code}/accept", HandleAsync).RequireMember(createsMember: true);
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

        if (!limit.Allow("student_claim_accept", caller.UserId, 20, 3600))
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, "Too many tries. Please wait a while and try again.");
        }

        try
        {
            return Answer(await AcceptAsync(source, permissions, caller, code, clock, log, ct));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(log, e.GetType().Name);
            return Problem.Detail(StatusCodes.Status500InternalServerError, "Nothing was changed");
        }
    }

    private static IResult Answer(string state)
    {
        if (state is "linked" or "waiting")
        {
            return Results.Json(new ClaimOutcome(state), ClassesJson.Answers.ClaimOutcome);
        }

        var refusal = StudentClaims.AcceptRefusal(state);
        return MemberLookup.Refusal(refusal.Status, refusal.Detail, state);
    }

    private static async Task<string> AcceptAsync(NpgsqlDataSource source, Permissions permissions, Caller member, string code, TimeProvider clock, ILogger<ClassesLog> log, CancellationToken ct)
    {
        if (member.Token <= 0)
        {
            return "not_registered";
        }

        var row = await StudentClaims.ByCodeAsync(source, code, ct);
        if (row is null)
        {
            return "not_found";
        }

        var state = StudentClaims.StateSeenBy(row, member.Token, clock.GetUtcNow());
        if (state != "valid")
        {
            return state;
        }

        var sharerToken = await StudentClaims.TokenOfUserAsync(source, row.CreatedBy, ct);
        if (sharerToken is not int sharer || sharer <= 0)
        {
            return "refused";
        }

        var reach = await LinkReaches.OfAsync(permissions, new Caller(row.CreatedBy, sharer), ct);
        if (reach is null)
        {
            return "refused";
        }

        var outcome = await LinkMove.RunAsync(source, new LinkMove.Request(row.ExtraToken, member.Token, sharer, [], reach, row.Code), clock, ct);
        return await StepAsync(source, row, member.Token, outcome, clock, log, ct);
    }

    private static async Task<string> StepAsync(NpgsqlDataSource source, ClaimRow row, int memberToken, LinkMove.Outcome outcome, TimeProvider clock, ILogger<ClassesLog> log, CancellationToken ct)
    {
        switch (StudentClaims.OutcomeOf(outcome.Status))
        {
            case ClaimStep.Linked:
                LogLinked(log, outcome.ClassIds.Count);
                return "linked";
            case ClaimStep.Wait:
                return await StudentClaims.WaitAsync(source, row.Code, memberToken, clock, ct);
            case ClaimStep.Unavailable:
                return await StudentClaims.UnavailableStateAsync(source, row.Code, clock.GetUtcNow(), ct);
            default:
                return "refused";
        }
    }
}
