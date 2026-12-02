using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// A member's card as <c>GET /admin/members/{token}</c> and the link preview show it (PHP <c>api_member_enrol_view(memberCard(...))</c>): details with contact, the class asked for, the classes they are in and
/// the ones they left. The reads are <see cref="MemberLookup"/>; the caller has already checked that exactly one member holds the token.
/// </summary>
internal static class MemberCard
{
    internal sealed record Requested(int Id, string Code, object Name);

    internal sealed record Current(int Id, string Code, object Name, string? Level);

    internal sealed record Left(int Id, string Code, object Name, string? LeftOn);

    internal sealed record Card(
        int Token,
        object Name,
        int? Gender,
        string? Email,
        string? Mobile,
        string? City,
        string? Country,
        string? RegisteredOn,
        Requested? RequestedClass,
        IReadOnlyList<Current> ClassesNow,
        IReadOnlyList<Left> ClassesLeft);

    public static async Task<Card> ReadAsync(DbTx tx, int token, CancellationToken ct)
    {
        var row = (await MemberLookup.RowAsync(tx, token, ct))!;
        var requested = await MemberLookup.RequestedClassAsync(tx, token, ct);
        var now = await MemberLookup.ClassesNowAsync(tx, token, ct);
        var left = await MemberLookup.ClassesLeftAsync(tx, token, ct);
        return new Card(
            token,
            PhpCast.Text(row.Name),
            EnrolmentRules.GenderOf(row.Gender),
            PhpCast.StrOrNull(row.Email),
            PhpCast.StrOrNull(row.Mobile),
            PhpCast.TextOrNull(row.City),
            PhpCast.TextOrNull(row.Country),
            row.CreatedOn?.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            requested is null ? null : new Requested(requested.ForClassId!.Value, requested.Code!, PhpCast.Text(requested.Name)),
            now.Select(c => new Current(c.Id, c.Code, PhpCast.Text(c.Name), PhpCast.TextOrNull(c.Level))).ToList(),
            left.Select(c => new Left(c.Id, c.Code, PhpCast.Text(c.Name), c.RemovedAt?.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))).ToList());
    }
}
