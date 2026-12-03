using System.Globalization;
using System.Text.RegularExpressions;
using Npgsql;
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

/// <summary>The event written when a claim link is shared. It never holds the code.</summary>
internal sealed record StudentClaimShared(int ClaimId, int ExtraToken, int SharedBy);

/// <summary>The event written when a member's accept parks the claim for a super admin. It never holds the code.</summary>
internal sealed record StudentClaimWaiting(int ClaimId, int ExtraToken, int MemberToken);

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

    private static ClaimRow Read(DbRow row) =>
        new(row.Int("Id"), row.Text("Code"), row.Int("ExtraToken"), row.Int("CreatedBy"), row.Text("Status"), row.Instant("ExpiresAt"), row.IntOrNull("ClaimedByToken"));

    /// <summary>The extra student's newest claim (the highest id), or null.</summary>
    public static async Task<ClaimRow?> NewestAsync(DbTx tx, int extraToken, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""select id as "Id", code as "Code", extra_token as "ExtraToken", created_by as "CreatedBy", status as "Status", expires_at as "ExpiresAt", claimed_by_token as "ClaimedByToken" from classes.student_claims where extra_token = {extraToken} order by id desc limit 1""",
            Read,
            ct);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>The claim holding the code, or null for a malformed or unknown code (PHP <c>claimByCode</c>).</summary>
    public static async Task<ClaimRow?> ByCodeAsync(NpgsqlDataSource source, string code, CancellationToken ct)
    {
        if (!IsCode(code))
        {
            return null;
        }

        var rows = await source.ListAsync(
            $"""select id as "Id", code as "Code", extra_token as "ExtraToken", created_by as "CreatedBy", status as "Status", expires_at as "ExpiresAt", claimed_by_token as "ClaimedByToken" from classes.student_claims where code = {code}::citext limit 1""",
            Read,
            ct);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>The member number of a user id, or null when the user is gone (PHP <c>tokenOfUser</c> also answers null for a number of 0 or below: the accept checks that).</summary>
    public static async Task<int?> TokenOfUserAsync(NpgsqlDataSource source, int userId, CancellationToken ct)
    {
        var tokens = await source.ListAsync($"""select token as "Value" from identity.v_users where id = {userId} limit 1""", row => row.Int("Value"), ct);
        return tokens.Count == 0 ? null : tokens[0];
    }

    /// <summary>PHP <c>useClaim</c>: marks the claim used by the member, only while it is still valid and unexpired, for this extra student. True when one row changed. Runs in the move's transaction, under its locks.</summary>
    public static async Task<bool> UseAsync(DbTx tx, string code, int extraToken, int memberToken, DateTimeOffset now, CancellationToken ct) =>
        await tx.ExecuteAsync(
            $"update classes.student_claims set status = 'used', claimed_by_token = {memberToken}, updated_at = {now} where code = {code}::citext and extra_token = {extraToken} and status = 'valid' and expires_at > {now}",
            ct) == 1;

    /// <summary>PHP <c>wait</c>: the claim waits for a super admin, unless it stopped being valid meanwhile (then why it cannot be used is the answer). Its own short transaction, with its event.</summary>
    public static async Task<string> WaitAsync(NpgsqlDataSource source, string code, int memberToken, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (await TryParkAsync(source, code, memberToken, now, clock, ct))
        {
            return "waiting";
        }

        return await UnavailableStateAsync(source, code, now, ct);
    }

    private static async Task<bool> TryParkAsync(NpgsqlDataSource source, string code, int memberToken, DateTimeOffset now, TimeProvider clock, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var parked = await tx.ListAsync(
            $"""
                update classes.student_claims set status = 'waiting', claimed_by_token = {memberToken}, updated_at = {now}
                where code = {code}::citext and status = 'valid' and expires_at > {now}
                returning id as "Id", extra_token as "ExtraToken"
                """,
            row => new StudentClaimWaiting(row.Int("Id"), row.Int("ExtraToken"), memberToken),
            ct);
        if (parked.Count != 1)
        {
            return false;
        }

        await Outbox.WriteAsync(tx, "classes.student_claim_waiting", parked[0], ClassesJson.Default.StudentClaimWaiting, clock, ct);
        await tx.CommitAsync(ct);
        return true;
    }

    /// <summary>PHP <c>unavailableState</c>: why a claim could not be used, read after the attempt rolled back. Anything but expired, used, cancelled or waiting reads as expired.</summary>
    public static async Task<string> UnavailableStateAsync(NpgsqlDataSource source, string code, DateTimeOffset now, CancellationToken ct)
    {
        var row = await ByCodeAsync(source, code, ct);
        var state = row is null ? "expired" : StateOf(row.Status, row.ExpiresAt, now);
        return state is "expired" or "used" or "cancelled" or "waiting" ? state : "expired";
    }

    /// <summary>PHP <c>closeClaims</c>: an admin's link of the extra student ends every open claim of it, used by the member linked to (even over the member whose claim was waiting). Runs in the link's transaction.</summary>
    public static Task CloseAsync(DbTx tx, int extraToken, int memberToken, DateTimeOffset now, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"update classes.student_claims set status = 'used', claimed_by_token = {memberToken}, updated_at = {now} where extra_token = {extraToken} and status in ('valid', 'waiting')",
            ct);
}
