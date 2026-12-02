using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>One choice of the extra-student link: for the conflict of <paramref name="Kind"/> and <paramref name="ItemId"/>, whose side is kept.</summary>
internal sealed record Resolution(string Kind, long ItemId, bool KeepMember);

/// <summary>
/// The choices a link request carries (PHP <c>api_student_link_resolutions</c>, student_link.php:75-90; <c>assertValidResolutions</c> and <c>resolvesExactly</c>, studentlink.php:595-620).
/// </summary>
internal static class LinkResolutions
{
    public const int MaxResolutions = LinkConflicts.MaxConflicts;

    /// <summary>
    /// The route's shape check. A missing or null <c>resolutions</c> is an empty list; a JSON array is a list; a JSON object is a list only when its keys are exactly "0", "1", ... in order (PHP <c>array_is_list</c>);
    /// anything else fails. Each item must be an object with <c>kind</c> a string, <c>itemId</c> a whole JSON integer and <c>keep</c> exactly "member" or "extra".
    /// </summary>
    public static bool TryRead(JsonBody body, out List<Resolution> resolutions)
    {
        ArgumentNullException.ThrowIfNull(body);
        resolutions = [];
        var value = body.Get("resolutions");
        if (value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return true;
        }

        if (!IsList(value))
        {
            return false;
        }

        foreach (var item in JsonBody.Entries(value))
        {
            if (!TryReadItem(item.Value, out var resolution))
            {
                return false;
            }

            resolutions.Add(resolution);
        }

        return true;
    }

    private static bool IsList(JsonElement value)
    {
        if (value.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
        {
            return false;
        }

        var entries = JsonBody.Entries(value);
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Key != i.ToString(System.Globalization.CultureInfo.InvariantCulture))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryReadItem(JsonElement item, out Resolution resolution)
    {
        resolution = null!;
        if (item.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var fields = JsonBody.Entries(item).ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal);
        if (!fields.TryGetValue("kind", out var kind) || kind.ValueKind != JsonValueKind.String
            || !fields.TryGetValue("itemId", out var itemId) || !PhpValue.IsInt(itemId, out var id)
            || !fields.TryGetValue("keep", out var keep) || keep.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var side = keep.GetString();
        if (side is not ("member" or "extra"))
        {
            return false;
        }

        resolution = new Resolution(kind.GetString()!, id, side == "member");
        return true;
    }

    /// <summary>The model's check (PHP <c>assertValidResolutions</c>): at most 500, each of one of the five kinds.</summary>
    public static bool WithinModel(IReadOnlyList<Resolution> resolutions)
    {
        ArgumentNullException.ThrowIfNull(resolutions);
        return resolutions.Count <= MaxResolutions && resolutions.All(r => LinkConflicts.IsKind(r.Kind));
    }

    /// <summary>True when the resolutions name exactly the conflicts, once each (PHP <c>resolvesExactly</c>: both lists of <c>kind:itemId</c> sorted, then equal). A duplicate fails.</summary>
    public static bool ResolvesExactly(IReadOnlyList<LinkConflicts.LinkConflict> conflicts, IReadOnlyList<Resolution> resolutions)
    {
        ArgumentNullException.ThrowIfNull(conflicts);
        ArgumentNullException.ThrowIfNull(resolutions);
        var wanted = conflicts.Select(c => Key(c.Kind, c.ItemId)).Order(StringComparer.Ordinal);
        var given = resolutions.Select(r => Key(r.Kind, r.ItemId)).Order(StringComparer.Ordinal);
        return wanted.SequenceEqual(given, StringComparer.Ordinal);
    }

    private static string Key(string kind, long itemId) => kind + ":" + itemId.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
