using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Domain;

internal sealed record FeedbackSender(string Name, int? Token);

internal sealed record FeedbackReviewItem(int Id, string Text, string CreatedAt, bool IsHandled, string? HandledAt, int? HandledBy, FeedbackSender Sender);

internal sealed record FeedbackCounts(int Unhandled, int Handled);

internal sealed record FeedbackPage(IReadOnlyList<FeedbackReviewItem> Items, FeedbackCounts Counts, long Page, int PageSize);

internal sealed record FeedbackItemAnswer(FeedbackReviewItem Item);

/// <summary>
/// The feedback review queue (GET /admin/feedback and the two marks). PHP: models/feedback.php (listPage, markHandled, markUnhandled, formatItem) and routes/feedback_admin.php.
/// </summary>
internal static partial class FeedbackReview
{
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 100;

    public const int CallsPerHour = 120;

    public const int WindowSeconds = 3600;

    public const string ListBucket = "feedback_list";

    public const string MarkBucket = "feedback_toggle";

    public const string NotFound = "Feedback item not found";

    public const string Throttled = "Too many requests. Please wait a while and try again.";

    public const string Failed = "Something went wrong. Try again.";

    public const string FormerMember = "Former member";

    // PHP: max(1, (int) ($_GET["page"] ?? 1)) and min(100, max(1, (int) ($_GET["pageSize"] ?? 50))). An empty pageSize is (int) "" = 0, so 1.
    public static (long Page, int PageSize) PagingOf(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var page = Math.Max(1, QueryInt(context, "page", 1));
        var size = (int)Math.Min(MaxPageSize, Math.Max(1, QueryInt(context, "pageSize", DefaultPageSize)));
        return (page, size);
    }

    // The offset cannot overflow (PHP's would become a float and fail; here a page so large is simply empty).
    public static long OffsetOf(long page, int pageSize) => (long)Math.Min((decimal)(page - 1) * pageSize, long.MaxValue);

    private static long QueryInt(HttpContext context, string name, long fallback)
    {
        var values = context.Request.Query[name];
        return values.Count == 0 ? fallback : PhpValue.IntOfText(values[^1] ?? string.Empty);
    }

    // PHP: preg_match('/^\d{1,18}$/', $id) === 1 && (int) $id > 0. ASCII digits only (.NET's \d matches other scripts); $ keeps PHP's meaning (before one final newline).
    public static long? IdOf(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        if (!IdPattern().IsMatch(raw))
        {
            return null;
        }

        var id = PhpValue.IntOfText(raw);
        return id > 0 ? id : null;
    }

    [GeneratedRegex("^[0-9]{1,18}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    // PHP formatItem: no user, no token, a blank name (after PHP's trim) or a completed deletion of the token.
    public static bool IsFormerMember(int? userId, int? token, string? name, bool deleted) =>
        userId is null or 0 || token is null or 0 || PhpText.Trim(name ?? string.Empty).Length == 0 || deleted;

    // PHP api_cast 'datetime': Y-m-d\TH:i:s, no zone (stored times are UTC).
    private static string? Stamp(DateTimeOffset? value) => value?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    // PHP formatItem and api_feedback_format_item: the text is HTML-decoded (the 'text' cast), handledByName is not sent, a former member is checked on the raw name and then decoded.
    public static FeedbackReviewItem ItemOf(DbRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var token = row.IntOrNull("member_token");
        var name = row.TextOrNull("member_name");
        var former = IsFormerMember(row.IntOrNull("user_id"), token, name, row.Bool("member_deleted"));
        var sender = former ? new FeedbackSender(FormerMember, null) : new FeedbackSender(PhpText.HtmlDecode(name!), token);
        var handledAt = row.InstantOrNull("handled_at");
        return new FeedbackReviewItem(
            row.Int("id"),
            PhpText.HtmlDecode(row.Text("message")),
            Stamp(row.Instant("created_at"))!,
            handledAt is not null,
            Stamp(handledAt),
            row.IntOrNull("handled_by"),
            sender);
    }

    // PHP's ORDER BY, whole: unhandled first (newest sent first), then handled (newest handled first), then newest sent, then the higher id.
    public static async Task<IReadOnlyList<FeedbackReviewItem>> PageAsync(NpgsqlDataSource source, long offset, int limit, CancellationToken ct) =>
        await source.ListAsync(
            $"""
            select f.id, f.message::text as message, f.created_at, f.handled_at, f.handled_by, f.user_id,
                   m.token as member_token, m.name::text as member_name,
                   exists (select 1 from identity.v_completed_deletions d where d.token = m.token) as member_deleted
            from platform.feedback f
            left join membership.v_members m on m.user_id = f.user_id
            order by case when f.handled_at is null then 0 else 1 end,
                     case when f.handled_at is null then f.created_at end desc nulls last,
                     f.handled_at desc nulls last,
                     f.created_at desc,
                     f.id desc
            limit {limit} offset {offset}
            """,
            ItemOf,
            ct);

    public static async Task<FeedbackReviewItem?> ItemAsync(DbTx tx, long id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        var rows = await tx.ListAsync(
            $"""
            select f.id, f.message::text as message, f.created_at, f.handled_at, f.handled_by, f.user_id,
                   m.token as member_token, m.name::text as member_name,
                   exists (select 1 from identity.v_completed_deletions d where d.token = m.token) as member_deleted
            from platform.feedback f
            left join membership.v_members m on m.user_id = f.user_id
            where f.id = {id}
            limit 1
            """,
            ItemOf,
            ct);
        return rows.Count == 0 ? null : rows[0];
    }

    public static async Task<FeedbackCounts> CountsAsync(NpgsqlDataSource source, CancellationToken ct)
    {
        var rows = await source.ListAsync(
            $"select count(*)::int as total, count(f.handled_at)::int as handled from platform.feedback f",
            row => (Total: row.Int("total"), Handled: row.Int("handled")),
            ct);
        var (total, handled) = rows.Single();
        return new FeedbackCounts(total - handled, handled);
    }
}

/// <summary>The log category of the feedback review slices (a static class cannot be a logger's type argument).</summary>
internal sealed class FeedbackReviewLog;
