using Tsr.Access.Api;

namespace Tsr.Classes.Api.Domain;

// Who the operator may link (PHP StudentLinkModel::reachOf). Issue 169: only the reach all. Issue 170 adds the gender and assigned branches here.
internal sealed record LinkReach(bool All);

internal static class LinkReaches
{
    /// <summary>The operator's reach for <c>students:link</c>, or null: may link no one (PHP <c>reachOf</c> returns null).</summary>
    public static async Task<LinkReach?> OfAsync(Permissions permissions, Caller caller, CancellationToken ct)
    {
        var reach = await permissions.ReachAsync(caller, "students:link", ct);
        return reach.All ? new LinkReach(true) : null;
    }

    // PHP mayLinkIn. Issue 170 adds the class id and gender parameters.
    public static bool MayLinkIn(LinkReach? reach) => reach is not null;
}
