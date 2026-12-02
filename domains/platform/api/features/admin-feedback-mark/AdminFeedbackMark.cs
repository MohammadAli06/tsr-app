using System.Data.Common;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Features.AdminFeedbackMark;

// Slice: POST /admin/feedback/{id}/handle and /unhandle -> {item}: mark one feedback item handled or unhandled. One slice for both, as PHP shares api_feedback_set_handled. Permission feedback:review. Contract: spec/api.yaml.
// PHP: routes/feedback_admin.php api_feedback_set_handled, models/feedback.php markHandled and markUnhandled. Order as PHP: sign-in, feedback:review (403), the id (404 "Feedback item not found" for anything but 1 to 18 ASCII digits above 0, before the audit row and
// the count), the admin audit row, 120 marks an hour per reviewer across both routes (429), then one transaction. A well-formed id of no item is 404 after the audit row and the count. A repeat of the mark changes nothing and logs nothing.
// Not PHP: the row is locked (select ... for update) so two reviewers cannot both log a change, and the handled time is the API's clock. A database failure rolls back and is 500 "Something went wrong. Try again.".

internal static partial class AdminFeedbackMarkSlice
{
    /// <summary>What the transaction found: the item as it stands (null: no such item) and, when this call changed it, the values it replaced.</summary>
    private sealed record Marked(FeedbackReviewItem? Item, bool Changed, int? PreviousHandler, DateTimeOffset? PreviousHandledAt);

    [LoggerMessage(Level = LogLevel.Information, Message = "feedback.handled {FeedbackId} {Operator}")]
    private static partial void LogHandled(ILogger logger, long feedbackId, int @operator);

    [LoggerMessage(Level = LogLevel.Information, Message = "feedback.unhandled {FeedbackId} {Operator} {PreviousHandler} {PreviousHandledAt}")]
    private static partial void LogUnhandled(ILogger logger, long feedbackId, int @operator, int? previousHandler, string? previousHandledAt);

    [LoggerMessage(Level = LogLevel.Error, Message = "feedback.update_failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    public static IEndpointRouteBuilder MapAdminFeedbackMark(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/feedback/{id}/handle", HandleAsync).RequireMember();
        routes.MapPost("/admin/feedback/{id}/unhandle", UnhandleAsync).RequireMember();
        return routes;
    }

    private static Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, TimeProvider clock, ILogger<FeedbackReviewLog> log, CancellationToken ct) =>
        MarkAsync(true, id, context, source, permissions, limit, clock, log, ct);

    private static Task<IResult> UnhandleAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, TimeProvider clock, ILogger<FeedbackReviewLog> log, CancellationToken ct) =>
        MarkAsync(false, id, context, source, permissions, limit, clock, log, ct);

    private static async Task<IResult> MarkAsync(bool handled, string rawId, HttpContext context, NpgsqlDataSource source, Permissions permissions, MemberRateLimit limit, TimeProvider clock, ILogger<FeedbackReviewLog> log, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        if (!await permissions.CanAsync(caller, "feedback:review", AccessTarget.None, ct))
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, "You do not have permission to do that");
        }

        var id = FeedbackReview.IdOf(rawId);
        if (id is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, FeedbackReview.NotFound);
        }

        await PlatformCommands.RecordAdminAccessAsync(context, caller.UserId, caller.Token, await permissions.RoleIdAsync(caller, ct), ct);

        // The limiter's parameter is called token; PHP keys this bucket by the user id, so that is what it is given.
        if (!limit.Allow(FeedbackReview.MarkBucket, caller.UserId, FeedbackReview.CallsPerHour, FeedbackReview.WindowSeconds))
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, FeedbackReview.Throttled);
        }

        Marked marked;
        try
        {
            marked = await SetAsync(source, clock, id.Value, caller.UserId, handled, ct);
        }
        catch (Exception e) when (e is DbException or TimeoutException)
        {
            LogFailed(log, e);
            return Problem.Detail(StatusCodes.Status500InternalServerError, FeedbackReview.Failed);
        }

        if (marked.Item is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, FeedbackReview.NotFound);
        }

        LogChange(log, handled, marked, id.Value, caller.UserId);
        return Results.Json(new FeedbackItemAnswer(marked.Item), PlatformJson.Answers.FeedbackItemAnswer);
    }

    private static async Task<Marked> SetAsync(NpgsqlDataSource source, TimeProvider clock, long id, int reviewer, bool handled, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var locked = await tx.ListAsync(
            $"select handled_at, handled_by from platform.feedback where id = {id} for update",
            row => (At: row.InstantOrNull("handled_at"), By: row.IntOrNull("handled_by")),
            ct);
        if (locked.Count == 0)
        {
            return new Marked(null, false, null, null);
        }

        var (previousAt, previousBy) = locked[0];
        var changed = (previousAt is not null) != handled;
        if (changed)
        {
            await WriteAsync(tx, clock, id, reviewer, handled, ct);
        }

        var item = await FeedbackReview.ItemAsync(tx, id, ct);
        await tx.CommitAsync(ct);
        return new Marked(item, changed, previousBy, previousAt);
    }

    private static async Task WriteAsync(DbTx tx, TimeProvider clock, long id, int reviewer, bool handled, CancellationToken ct)
    {
        if (handled)
        {
            await tx.ExecuteAsync($"update platform.feedback set handled_at = {clock.GetUtcNow()}, handled_by = {reviewer} where id = {id}", ct);
            return;
        }

        await tx.ExecuteAsync($"update platform.feedback set handled_at = null, handled_by = null where id = {id}", ct);
    }

    // The events carry ids and times only, never the message text. The previous handler is a users.id, as PHP logs it; the previous time is ISO 8601 in UTC.
    private static void LogChange(ILogger<FeedbackReviewLog> log, bool handled, Marked marked, long id, int reviewer)
    {
        if (!marked.Changed)
        {
            return;
        }

        if (handled)
        {
            LogHandled(log, id, reviewer);
            return;
        }

        var previousAt = marked.PreviousHandledAt?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        LogUnhandled(log, id, reviewer, marked.PreviousHandler, previousAt);
    }
}
