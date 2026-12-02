using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>The preview answer of the extra-student link (PHP <c>previewOf</c> and <c>api_student_link_preview_view</c>): the member's card, the extra student with their classes, and the conflicts.</summary>
internal static class LinkPreview
{
    internal sealed record Extra(int Token, object Name, IReadOnlyList<StudentLink.ExtraClass> Classes);

    internal sealed record Preview(MemberCard.Card Member, Extra Extra, IReadOnlyList<LinkConflicts.LinkConflict> Conflicts);

    /// <summary>Reads the card and the classes. <paramref name="check"/> is a passed check (both people present).</summary>
    public static async Task<Preview> BuildAsync(DbTx tx, LinkCheck check, IReadOnlyList<LinkConflicts.LinkConflict> conflicts, CancellationToken ct)
    {
        var extra = check.Extra!;
        var member = await MemberCard.ReadAsync(tx, check.Member!.Token, ct);
        var classes = await StudentLink.ExtraClassesAsync(tx, extra.Token, ct);
        return new Preview(member, new Extra(extra.Token, PhpCast.Text(extra.Name), classes), conflicts);
    }
}
