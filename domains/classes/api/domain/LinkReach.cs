using Tsr.Access.Api;

namespace Tsr.Classes.Api.Domain;

// Who the operator may link (PHP StudentLinkModel::reachOf): all; or the genders the operator manages; and, for a coordinator, the assigned class ids.
internal sealed record LinkReach(bool All, IReadOnlyList<int> Genders, IReadOnlyList<int>? ClassIds);

internal static class LinkReaches
{
    /// <summary>The operator's reach for <c>students:link</c>, or null: may link no one (PHP <c>reachOf</c> returns null). Both reads come from the one resolution <c>Permissions</c> holds for the request.</summary>
    public static async Task<LinkReach?> OfAsync(Permissions permissions, Caller caller, CancellationToken ct)
    {
        var reach = await permissions.ReachAsync(caller, "students:link", ct);
        var access = await permissions.ForUserAsync(caller, ct);
        return From(reach, access.Scopes.AssignedGenders);
    }

    // PHP reachOf, the first rule that matches: all; the gender the operator manages (it wins over assigned); no assigned class (null); the assigned classes and their known genders.
    internal static LinkReach? From(Reach reach, IReadOnlyList<int> assignedGenders)
    {
        if (reach.All)
        {
            return new LinkReach(true, [], null);
        }

        if (reach.Gender is int gender)
        {
            return new LinkReach(false, [gender], null);
        }

        if (reach.ClassIds.Count == 0)
        {
            return null;
        }

        // PHP gendersOfClasses: only the known genders, 1 and 2.
        return new LinkReach(false, [.. assignedGenders.Where(g => g is 1 or 2).Distinct()], [.. reach.ClassIds.Distinct()]);
    }

    // PHP mayLinkIn: whether the operator may link in one class. A class gender counts only when it is 1 or 2 (PHP genderOf on an integer).
    public static bool MayLinkIn(LinkReach? reach, int classId, int? classGender)
    {
        if (reach is null)
        {
            return false;
        }

        if (reach.All)
        {
            return true;
        }

        if (reach.ClassIds is not null)
        {
            return reach.ClassIds.Contains(classId);
        }

        return classGender is 1 or 2 && reach.Genders.Contains(classGender.Value);
    }

    // PHP memberOutsideReach: true when the member is outside the reach (no gender, not the extra student's gender, or not a gender the operator reaches).
    internal static bool MemberOutside(LinkReach reach, int? extraGender, int? memberGender)
    {
        if (reach.All)
        {
            return false;
        }

        return memberGender is null || memberGender != extraGender || !reach.Genders.Contains(memberGender.Value);
    }
}
