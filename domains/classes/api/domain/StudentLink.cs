using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

internal enum LinkStatus
{
    Ok,
    NotExtraStudent,
    SameStudent,
    MemberIsGuest,
    MemberNotFound,
    MemberIsExtraStudent,
    UnmovableRecords,
    OtherGender,
    TooManyConflicts,
    RecordsChanged,
    ClaimUnavailable,
    MemberGenderUnknown,
}

internal sealed record LinkPerson(int UserId, int Token, string? Name, string? Email, int? Gender, bool HasFirebaseLink, bool HasSignedIn);

internal sealed record LinkCheck(LinkStatus Status, LinkPerson? Extra, LinkPerson? Member);

/// <summary>
/// The extra-student link's people and checks (PHP <c>StudentLinkModel</c>: userByToken, check, extraClasses, and routes/student_link.php api_student_link_refuse). Used by the preview and by the link.
/// Other domains are read through their views only: <c>identity.v_users</c>, <c>v_token_aliases</c>, <c>membership.v_members</c> and the six <c>v_link_blockers</c>.
/// </summary>
internal static class StudentLink
{
    private const int MaxClasses = 50;

    private const int MaxGenders = 10;

    internal sealed record ExtraClass(int Id, string Code, object Name, bool Current);

    private sealed record RawPerson(int UserId, int Token, string? Name, string? Email, string? Gender, bool HasFirebaseLink, bool HasSignedIn);

    /// <summary>PHP <c>userByToken</c>: the one person holding the token; null when the token is not positive or none or several hold it.</summary>
    public static async Task<LinkPerson?> PersonAsync(DbTx tx, int token, CancellationToken ct)
    {
        if (token <= 0)
        {
            return null;
        }

        var rows = await tx.ListAsync(
            $"""
                select u.id as "UserId", u.token as "Token", m.name as "Name", u.email as "Email", m.gender::text as "Gender",
                       u.has_firebase_link as "HasFirebaseLink", u.has_signed_in as "HasSignedIn"
                from identity.v_users u left join membership.v_members m on m.user_id = u.id
                where u.token = {token} limit 2
                """,
            row => new RawPerson(
                row.Int("UserId"),
                row.Int("Token"),
                row.TextOrNull("Name"),
                row.TextOrNull("Email"),
                row.TextOrNull("Gender"),
                row.Bool("HasFirebaseLink"),
                row.Bool("HasSignedIn")),
            ct);
        if (rows.Count != 1)
        {
            return null;
        }

        var p = rows[0];
        return new LinkPerson(p.UserId, p.Token, p.Name, p.Email, EnrolmentRules.GenderOf(p.Gender), p.HasFirebaseLink, p.HasSignedIn);
    }

    /// <summary>PHP <c>check</c>: the first rule that fails is the answer. An extra student or a member outside the operator's reach is refused as one who does not exist. Too many conflicts and changed records are decided by the caller.</summary>
    public static async Task<LinkCheck> CheckAsync(DbTx tx, LinkReach reach, int extraToken, int memberToken, CancellationToken ct)
    {
        var extra = await PersonAsync(tx, extraToken, ct);
        if (extra is null || !IsExtra(extra) || await ExtraOutsideReachAsync(tx, reach, extra, ct))
        {
            return Refused(LinkStatus.NotExtraStudent);
        }

        if (memberToken == extraToken)
        {
            return Refused(LinkStatus.SameStudent);
        }

        if (memberToken <= 0)
        {
            return Refused(LinkStatus.MemberIsGuest);
        }

        var member = await PersonAsync(tx, memberToken, ct);
        if (member is null || await IsAliasedAsync(tx, memberToken, ct) || LinkReaches.MemberOutside(reach, extra.Gender, member.Gender))
        {
            return Refused(LinkStatus.MemberNotFound);
        }

        if (IsExtra(member))
        {
            return Refused(LinkStatus.MemberIsExtraStudent);
        }

        if (await HasUnmovableRecordsAsync(tx, extra, ct))
        {
            return Refused(LinkStatus.UnmovableRecords);
        }

        if (await IsOtherGenderAsync(tx, extraToken, member, ct))
        {
            return Refused(LinkStatus.OtherGender);
        }

        return new LinkCheck(LinkStatus.Ok, extra, member);
    }

    /// <summary>PHP <c>claimAccess</c> (after the reach is known): may the operator share a claim link for this person. False for a member, an unknown token, a token two accounts hold and an extra student outside the reach.</summary>
    public static async Task<bool> ClaimAccessAsync(DbTx tx, LinkReach reach, int extraToken, CancellationToken ct)
    {
        var extra = await PersonAsync(tx, extraToken, ct);
        return extra is not null && IsExtra(extra) && !await ExtraOutsideReachAsync(tx, reach, extra, ct);
    }

    // PHP extraOutsideReach: true when the extra student is outside the reach. No gender is outside every reach but all; a gender reach looks at the gender, a coordinator's at the classes the student is in now.
    private static async Task<bool> ExtraOutsideReachAsync(DbTx tx, LinkReach reach, LinkPerson extra, CancellationToken ct)
    {
        if (reach.All)
        {
            return false;
        }

        if (extra.Gender is not int gender)
        {
            return true;
        }

        if (reach.ClassIds is null)
        {
            return !reach.Genders.Contains(gender);
        }

        return !await IsInAnyClassAsync(tx, extra.Token, reach.ClassIds, ct);
    }

    // PHP isInAnyClass: a row with removed_at null in one of the classes; the row's status is not read.
    private static async Task<bool> IsInAnyClassAsync(DbTx tx, int token, IReadOnlyList<int> classIds, CancellationToken ct)
    {
        var ids = classIds.ToArray();
        var rows = await tx.ListAsync(
            $"""
                select 1 as "Value" from classes.class_students
                where token_no = {token} and removed_at is null and class_id = any({ids}) limit 1
                """,
            row => row.Int("Value"),
            ct);
        return rows.Count > 0;
    }

    private static LinkCheck Refused(LinkStatus status) => new(status, null, null);

    private static bool IsExtra(LinkPerson p) => ExtraStudent.Is(p.Token, p.Email, p.HasFirebaseLink, p.HasSignedIn);

    private static async Task<bool> IsAliasedAsync(DbTx tx, int token, CancellationToken ct) =>
        (await tx.ListAsync($"""select 1 as "Value" from identity.v_token_aliases where old_token = {token} limit 1""", row => row.Int("Value"), ct)).Count > 0;

    // Every record that would still point at the extra student: PHP UNMOVABLE_BY_TOKEN and UNMOVABLE_BY_ID, whatever its state.
    private static async Task<bool> HasUnmovableRecordsAsync(DbTx tx, LinkPerson extra, CancellationToken ct)
    {
        var t = extra.Token;
        var id = extra.UserId;
        var rows = await tx.ListAsync(
            $"""
                select 1 as "Value" from (
                  select 1 from identity.v_link_blockers where token = {t} or user_id = {id}
                  union all select 1 from membership.v_link_blockers where token = {t} or user_id = {id}
                  union all select 1 from access.v_link_blockers where token = {t} or user_id = {id}
                  union all select 1 from notifications.v_link_blockers where token = {t} or user_id = {id}
                  union all select 1 from platform.v_link_blockers where token = {t} or user_id = {id}
                  union all select 1 from assessment.v_link_blockers where token = {t} or user_id = {id}
                  union all select 1 from classes.teachers where token = {t}
                  union all select 1 from classes.classes where teacher = {t}) b
                limit 1
                """,
            row => row.Int("Value"),
            ct);
        return rows.Count > 0;
    }

    // A member with a known gender may not take on a student who was ever in a class of the other known gender (removed rows count).
    private static async Task<bool> IsOtherGenderAsync(DbTx tx, int extraToken, LinkPerson member, CancellationToken ct)
    {
        if (member.Gender is null)
        {
            return false;
        }

        var genders = await tx.ListAsync(
            $"""
                select distinct c.gender as "Value" from classes.class_students cs join classes.classes c on c.id = cs.class_id
                where cs.token_no = {extraToken} limit {MaxGenders}
                """,
            row => row.IntOrNull("Value"),
            ct);
        return genders.Any(g => (g is 1 or 2) && g != member.Gender);
    }

    /// <summary>PHP <c>extraClasses</c>: every class the extra student was ever in, by code, with whether they are in it now (at most 50).</summary>
    public static async Task<List<ExtraClass>> ExtraClassesAsync(DbTx tx, int token, CancellationToken ct) =>
        await tx.ListAsync(
            $"""
                select c.id as "Id", c.code::text as "Code", c.name as "Name",
                       max(case when cs.removed_at is null and cs.status = 'A' and c.status = 'A' then 1 else 0 end) as "IsCurrent"
                from classes.class_students cs join classes.classes c on c.id = cs.class_id
                where cs.token_no = {token}
                group by c.id, c.code, c.name
                order by c.code::text limit {MaxClasses}
                """,
            row => new ExtraClass(row.Int("Id"), row.Text("Code"), PhpCast.Text(row.TextOrNull("Name")), row.Int("IsCurrent") == 1),
            ct);

    /// <summary>PHP <c>api_student_link_refuse</c> for every status that is not success. <paramref name="isLink"/> tells the two routes apart where they differ (not_extra_student).</summary>
    public static IResult Refusal(LinkStatus status, bool isLink) => status switch
    {
        LinkStatus.NotExtraStudent => MemberLookup.Refusal(isLink ? StatusCodes.Status409Conflict : StatusCodes.Status404NotFound, "This student is not an extra student", "not_extra_student"),
        LinkStatus.MemberNotFound => MemberLookup.Refusal(StatusCodes.Status404NotFound, MemberLookup.NotFound, "member_not_found"),
        LinkStatus.SameStudent => Unprocessable("The member must be a different person from the extra student", "same_student"),
        LinkStatus.MemberIsGuest => Unprocessable("That token belongs to a guest, who never finished registering", "member_is_guest"),
        LinkStatus.MemberIsExtraStudent => Unprocessable("That token belongs to another extra student, not a member", "member_is_extra_student"),
        LinkStatus.UnmovableRecords => Unprocessable("This extra student has records that cannot be moved. Ask an admin.", "unmovable_records"),
        LinkStatus.OtherGender => Unprocessable("The member and the extra student's classes are for different genders", "other_gender"),
        LinkStatus.TooManyConflicts => Unprocessable("There are too many conflicting records to choose between", "too_many_conflicts"),
        _ => throw new InvalidOperationException("A link status that is not a refusal."),
    };

    private static IResult Unprocessable(string detail, string code) => MemberLookup.Refusal(StatusCodes.Status422UnprocessableEntity, detail, code);
}
