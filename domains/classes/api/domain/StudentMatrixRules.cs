using System.Text;
using Tsr.Access.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The pure rules of the Student Matrix (PHP: models/studentmatrix.php, routes/reports.php api_student_matrix_months): the three periods, today in the site's time (+05:30, PHP's TIME_OFFSET on the parity stack),
/// the period start, whole percents rounded half up, the Teaches list (levels told apart by their place, the last written wins) and the row order (level place, natural class code, then PHP strcmp on the name's bytes).
/// </summary>
internal static class StudentMatrixRules
{
    internal sealed record FiledRow(int Token, string Level, int SortOrder, int Filed, int Held);

    internal sealed record LeadRow(int Token, string Level, int SortOrder);

    internal sealed record Teaching(string Teaches, int Filed, int Held);

    internal sealed record SortKey(int SortOrder, string Class, string Name);

    /// <summary>What the reach limits the classes to: every class, the gender's classes, or the listed ids (the union of what is set).</summary>
    internal sealed record ReachFilter(bool All, bool HasGender, int Gender, int[] Ids);

    private static readonly TimeSpan SiteOffset = TimeSpan.FromMinutes(330);

    /// <summary>PHP api_student_matrix_months: absent is 12; else exactly "3", "6" or "12" (no trim, no other digits); null when refused.</summary>
    public static int? TryMonths(string? raw) => raw switch
    {
        null => 12,
        "3" => 3,
        "6" => 6,
        "12" => 12,
        _ => null,
    };

    public static DateOnly Today(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(SiteOffset).DateTime);
    }

    /// <summary>PHP from(): the first of today's month less the months, then today's day, or that month's last day when it has none.</summary>
    public static DateOnly PeriodStart(DateOnly today, int months)
    {
        var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-months);
        return new DateOnly(month.Year, month.Month, Math.Min(today.Day, DateTime.DaysInMonth(month.Year, month.Month)));
    }

    /// <summary>PHP percent(): intdiv(200 * part + whole, 2 * whole), blank when there is nothing to divide by.</summary>
    public static int? Percent(int part, int whole) => whole == 0 ? null : (200 * part + whole) / (2 * whole);

    /// <summary>
    /// PHP teaching(): per token, the level of each class he filed a session in or leads, keyed by the level's place (the last write wins: filed rows first, then leads), listed in place order;
    /// filed and held are summed over the filed rows. A token in neither is absent.
    /// </summary>
    public static IReadOnlyDictionary<int, Teaching> Teaches(IReadOnlyList<FiledRow> filed, IReadOnlyList<LeadRow> leads)
    {
        ArgumentNullException.ThrowIfNull(filed);
        ArgumentNullException.ThrowIfNull(leads);
        var levels = new Dictionary<int, SortedDictionary<int, string>>();
        var counts = new Dictionary<int, (int Filed, int Held)>();
        foreach (var row in filed.OrderBy(r => r.SortOrder).ThenBy(r => r.Level, StringComparer.Ordinal))
        {
            Write(levels, row.Token, row.SortOrder, row.Level);
            var (f, h) = counts.GetValueOrDefault(row.Token);
            counts[row.Token] = (f + row.Filed, h + row.Held);
        }

        foreach (var row in leads.OrderBy(r => r.SortOrder).ThenBy(r => r.Level, StringComparer.Ordinal))
        {
            Write(levels, row.Token, row.SortOrder, row.Level);
        }

        return levels.ToDictionary(
            l => l.Key,
            l => new Teaching(string.Join(", ", l.Value.Values), counts.GetValueOrDefault(l.Key).Filed, counts.GetValueOrDefault(l.Key).Held));
    }

    /// <summary>PHP usort: level place, strnatcmp on the class code, strcmp on the name (UTF-8 bytes: capitals before small letters).</summary>
    public static int Compare(SortKey a, SortKey b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var bySort = a.SortOrder.CompareTo(b.SortOrder);
        if (bySort != 0)
        {
            return bySort;
        }

        var byClass = NaturalCompare.Compare(a.Class, b.Class);
        return byClass != 0 ? byClass : Encoding.UTF8.GetBytes(a.Name).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(b.Name));
    }

    /// <summary>PHP reachSql: null when the reach holds no class at all (nothing is queried).</summary>
    public static ReachFilter? ReachFilterOf(Reach reach)
    {
        ArgumentNullException.ThrowIfNull(reach);
        if (!reach.All && reach.Gender is null && reach.ClassIds.Count == 0)
        {
            return null;
        }

        return new ReachFilter(reach.All, reach.Gender is not null, reach.Gender ?? 0, [.. reach.ClassIds]);
    }

    private static void Write(Dictionary<int, SortedDictionary<int, string>> levels, int token, int sortOrder, string name)
    {
        if (!levels.TryGetValue(token, out var byOrder))
        {
            byOrder = [];
            levels[token] = byOrder;
        }

        byOrder[sortOrder] = name;
    }
}
