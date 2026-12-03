using System.Globalization;
using System.Text.RegularExpressions;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>What the accept does with the outcome of the move (PHP <c>outcomeOf</c>).</summary>
internal enum ClaimStep
{
    Linked,
    Wait,
    Unavailable,
    Refused,
}

/// <summary>A claim row as the routes read it.</summary>
internal sealed record ClaimRow(int Id, string Code, int ExtraToken, int CreatedBy, string Status, DateTimeOffset ExpiresAt, int? ClaimedByToken);

/// <summary>An accept that does not end in a link or a wait: PHP's status and text (routes/student_claims.php).</summary>
internal sealed record ClaimRefusal(int Status, string Detail);

/// <summary>The claim's rules (PHP <c>StudentClaimsModel</c>). The comparison time is always the injected clock, never the database's, so a test can reach "expiry equals now".</summary>
internal static partial class StudentClaims
{
    private const int ValidDays = 7;

    [GeneratedRegex(@"^[0-9a-f]{32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    /// <summary>PHP <c>CODE_PATTERN</c>: 32 lower-case hex characters. PHP's <c>$</c> also let a trailing newline through, but no row holds such a code, so the answer is the same.</summary>
    public static bool IsCode(string code) => CodePattern().IsMatch(code);

    /// <summary>The expiry of a claim shared now: whole seconds plus seven days (<c>studentclaims.php:19, 48</c>).</summary>
    public static DateTimeOffset ExpiryOf(DateTimeOffset now) =>
        DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds()).AddDays(ValidDays);

    /// <summary>PHP's <c>datetime</c> cast: a local date and time with a T and no zone, in UTC.</summary>
    public static string Stamp(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>The stored status, except that a valid claim at or past its time is expired. A waiting claim never expires.</summary>
    public static string StateOf(string status, DateTimeOffset expiresAt, DateTimeOffset now) =>
        status == "valid" && expiresAt <= now ? "expired" : status;

    /// <summary>The state for this member: a waiting claim belongs to the member who parked it, and is spent for anyone else.</summary>
    public static string StateSeenBy(ClaimRow row, int memberToken, DateTimeOffset now)
    {
        var state = StateOf(row.Status, row.ExpiresAt, now);
        return state == "waiting" && row.ClaimedByToken != memberToken ? "used" : state;
    }

    /// <summary>What an admin sees of an extra student's newest claim: none when there is no claim, or it is used or cancelled.</summary>
    public static string AdminState(ClaimRow? row, DateTimeOffset now)
    {
        if (row is null)
        {
            return "none";
        }

        var state = StateOf(row.Status, row.ExpiresAt, now);
        return state is "used" or "cancelled" ? "none" : state;
    }

    /// <summary>The status and text of an accept that ends in one of the states below (routes/student_claims.php).</summary>
    public static ClaimRefusal AcceptRefusal(string state) => state switch
    {
        "not_found" => new ClaimRefusal(404, "This link was not found"),
        "expired" => new ClaimRefusal(410, "This link has expired. Ask for a new one."),
        "used" => new ClaimRefusal(410, "This link has already been used"),
        "cancelled" => new ClaimRefusal(410, "This link was cancelled. Ask for a new one."),
        "refused" => new ClaimRefusal(409, "This link can no longer be accepted. Ask for a new one."),
        "not_registered" => new ClaimRefusal(422, "Finish registering before you accept this link"),
        _ => throw new ArgumentOutOfRangeException(nameof(state), "A state with no refusal text."),
    };

    /// <summary>PHP <c>outcomeOf</c>: a link is linked; a clash of records parks the claim; a claim that stopped being valid is read again; anything else is refused.</summary>
    public static ClaimStep OutcomeOf(LinkStatus status) => status switch
    {
        LinkStatus.Ok => ClaimStep.Linked,
        LinkStatus.TooManyConflicts or LinkStatus.RecordsChanged => ClaimStep.Wait,
        LinkStatus.ClaimUnavailable => ClaimStep.Unavailable,
        _ => ClaimStep.Refused,
    };

    /// <summary>PHP <c>closeClaims</c>: an admin's link of the extra student ends every open claim of it, used by the member linked to (even over the member whose claim was waiting). Runs in the link's transaction.</summary>
    public static Task CloseAsync(DbTx tx, int extraToken, int memberToken, DateTimeOffset now, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"update classes.student_claims set status = 'used', claimed_by_token = {memberToken}, updated_at = {now} where extra_token = {extraToken} and status in ('valid', 'waiting')",
            ct);
}
