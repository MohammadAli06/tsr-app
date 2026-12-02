using System.Data.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Features.AdminFeedbackList;

// Slice: GET /admin/feedback?page=&pageSize= -> {items, counts, page, pageSize}: one page of the feedback queue, unhandled first, with the size of the whole queue. Permission feedback:review. Contract: spec/api.yaml.
// PHP: routes/feedback_admin.php route_admin_feedback_list, models/feedback.php listPage. Order as PHP: sign-in, feedback:review (403), the admin audit row, 120 calls an hour per reviewer (429), paging, the reads.
// Not createsMember: PHP's api_authenticate() has no true. A database failure is 500 "Something went wrong. Try again."; the log line carries the exception and no request values. The rules and reads are domain/FeedbackReview.cs.

internal static partial class AdminFeedbackListSlice
{
    [LoggerMessage(Level = LogLevel.Error, Message = "feedback.list_failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    public static IEndpointRouteBuilder MapAdminFeedbackList(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/feedback", HandleAsync).RequireMember();
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context,
        NpgsqlDataSource source,
        Permissions permissions,
        MemberRateLimit limit,
        ILogger<FeedbackReviewLog> log,
        CancellationToken ct)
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

        await PlatformCommands.RecordAdminAccessAsync(context, caller.UserId, caller.Token, await permissions.RoleIdAsync(caller, ct), ct);

        // The limiter's parameter is called token; PHP keys this bucket by the user id, so that is what it is given.
        if (!limit.Allow(FeedbackReview.ListBucket, caller.UserId, FeedbackReview.CallsPerHour, FeedbackReview.WindowSeconds))
        {
            return Problem.Detail(StatusCodes.Status429TooManyRequests, FeedbackReview.Throttled);
        }

        var (page, pageSize) = FeedbackReview.PagingOf(context);
        try
        {
            var items = await FeedbackReview.PageAsync(source, FeedbackReview.OffsetOf(page, pageSize), pageSize, ct);
            var counts = await FeedbackReview.CountsAsync(source, ct);
            return Results.Json(new FeedbackPage(items, counts, page, pageSize), PlatformJson.Answers.FeedbackPage);
        }
        catch (Exception e) when (e is DbException or TimeoutException)
        {
            LogFailed(log, e);
            return Problem.Detail(StatusCodes.Status500InternalServerError, FeedbackReview.Failed);
        }
    }
}
