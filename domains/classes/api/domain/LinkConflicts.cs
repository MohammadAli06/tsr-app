using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The conflicts of an extra-student link (PHP <c>StudentLinkModel::conflicts</c>): the items both people hold, per kind, with a label and what each side holds. The member's own duplicates never conflict (the join needs
/// both tokens). A table name cannot come from a variable (SQL takes values only), so each kind has its own three reads. Other domains: <c>membership.v_registrations</c>, <c>assessment.v_quiz_takings</c> and <c>v_quizzes</c>.
/// </summary>
internal static class LinkConflicts
{
    public const int MaxConflicts = 500;

    internal sealed record LinkConflict(string Kind, int ItemId, string? ClassCode, object Label, Dictionary<string, object?> Member, Dictionary<string, object?> Extra);

    private sealed record Label(int Id, string? Text, string? ClassCode);

    private sealed record Held(int Item, Dictionary<string, object?> Values);

    private sealed record KindReads(
        string Name,
        Func<DbTx, int, int, CancellationToken, Task<List<int>>> Shared,
        Func<DbTx, int[], CancellationToken, Task<List<Label>>> Labels,
        Func<DbTx, int, int[], CancellationToken, Task<List<Held>>> Side);

    // PHP KINDS, in order.
    private static readonly KindReads[] Kinds =
    [
        new("membership", SharedMembershipAsync, ClassLabelsAsync, MembershipSideAsync),
        new("attendance", SharedAttendanceAsync, SessionLabelsAsync, AttendanceSideAsync),
        new("registration", SharedRegistrationAsync, ClassLabelsAsync, RegistrationSideAsync),
        new("event", SharedEventAsync, EventLabelsAsync, EventSideAsync),
        new("quiz", SharedQuizAsync, QuizLabelsAsync, QuizSideAsync),
    ];

    /// <summary>True for the five kinds a conflict can have (PHP <c>KINDS</c>).</summary>
    public static bool IsKind(string name) => Kinds.Any(k => k.Name == name);

    /// <summary>Every conflict in kind order, or null when there are more than <see cref="MaxConflicts"/>.</summary>
    public static async Task<List<LinkConflict>?> ReadAsync(DbTx tx, int extraToken, int memberToken, CancellationToken ct)
    {
        var all = new List<LinkConflict>();
        foreach (var kind in Kinds)
        {
            var items = await kind.Shared(tx, extraToken, memberToken, ct);
            if (all.Count + items.Count > MaxConflicts)
            {
                return null;
            }

            if (items.Count == 0)
            {
                continue;
            }

            all.AddRange(await ConflictsOfAsync(tx, kind, items, extraToken, memberToken, ct));
        }

        return all;
    }

    private static async Task<List<LinkConflict>> ConflictsOfAsync(DbTx tx, KindReads kind, List<int> items, int extraToken, int memberToken, CancellationToken ct)
    {
        var ids = items.ToArray();
        var labels = (await kind.Labels(tx, ids, ct)).ToDictionary(l => l.Id);
        var extra = Latest(await kind.Side(tx, extraToken, ids, ct));
        var member = Latest(await kind.Side(tx, memberToken, ids, ct));
        return items.Select(item =>
        {
            labels.TryGetValue(item, out var label);
            return new LinkConflict(
                kind.Name,
                item,
                PhpCast.StrOrNull(label?.ClassCode),
                PhpCast.Text(label?.Text ?? string.Empty),
                member.GetValueOrDefault(item) ?? [],
                extra.GetValueOrDefault(item) ?? []);
        }).ToList();
    }

    // The rows come in id order, so the last row of an item is the latest and wins (PHP overwrites in id order).
    private static Dictionary<int, Dictionary<string, object?>> Latest(List<Held> rows)
    {
        var latest = new Dictionary<int, Dictionary<string, object?>>();
        foreach (var row in rows)
        {
            latest[row.Item] = row.Values;
        }

        return latest;
    }

    // PHP shown(): a date is yyyy-MM-dd (to_char in the query), a timestamp is UTC "yyyy-MM-dd HH:mm:ss"; null stays null.
    private static string? TimeText(DateTimeOffset? value) => value?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    // ---- membership

    private static Task<List<int>> SharedMembershipAsync(DbTx tx, int extraToken, int memberToken, CancellationToken ct) =>
        tx.ListAsync(
            $"""
                select distinct a.class_id as "Value" from classes.class_students a
                join classes.class_students b on b.class_id = a.class_id and b.token_no = {memberToken}
                where a.token_no = {extraToken} order by 1 limit {MaxConflicts + 1}
                """,
            row => row.Int("Value"),
            ct);

    private static Task<List<Label>> ClassLabelsAsync(DbTx tx, int[] items, CancellationToken ct) =>
        tx.ListAsync(
            $"""select c.id as "Id", c.code::text as "Text", c.code::text as "ClassCode" from classes.classes c where c.id = any({items})""",
            row => new Label(row.Int("Id"), row.TextOrNull("Text"), row.TextOrNull("ClassCode")),
            ct);

    private static Task<List<Held>> MembershipSideAsync(DbTx tx, int token, int[] items, CancellationToken ct) =>
        tx.ListAsync(
            $"""
                select class_id as "Item", status::text as "Status", to_char(joined_on, 'YYYY-MM-DD') as "JoinedOn", removed_at as "RemovedAt"
                from classes.class_students where token_no = {token} and class_id = any({items}) order by id
                """,
            row => new Held(
                row.Int("Item"),
                new Dictionary<string, object?>
                {
                    ["status"] = row.TextOrNull("Status"),
                    ["joinedOn"] = row.TextOrNull("JoinedOn"),
                    ["removedAt"] = TimeText(row.InstantOrNull("RemovedAt")),
                }),
            ct);

    // ---- attendance (a name-list row, extra_student = 1, is not the member's own attendance)

    private static Task<List<int>> SharedAttendanceAsync(DbTx tx, int extraToken, int memberToken, CancellationToken ct) =>
        tx.ListAsync(
            $"""
                select distinct a.session_id as "Value" from classes.class_attendance a
                join classes.class_attendance b on b.session_id = a.session_id and b.token = {memberToken} and b.extra_student = 0
                where a.token = {extraToken} and a.extra_student = 0 order by 1 limit {MaxConflicts + 1}
                """,
            row => row.Int("Value"),
            ct);

    private static Task<List<Label>> SessionLabelsAsync(DbTx tx, int[] items, CancellationToken ct) =>
        tx.ListAsync(
            $"""
                select s.id as "Id", to_char(s.conducted_on, 'YYYY-MM-DD') as "Text", c.code::text as "ClassCode"
                from classes.class_sessions s left join classes.classes c on c.id = s.class_id where s.id = any({items})
                """,
            row => new Label(row.Int("Id"), row.TextOrNull("Text"), row.TextOrNull("ClassCode")),
            ct);

    private static Task<List<Held>> AttendanceSideAsync(DbTx tx, int token, int[] items, CancellationToken ct) =>
        tx.ListAsync(
            $"""
                select session_id as "Item", present::int as "Present", recitation::int as "Recitation"
                from classes.class_attendance where token = {token} and extra_student = 0 and session_id = any({items}) order by id
                """,
            row => new Held(
                row.Int("Item"),
                new Dictionary<string, object?> { ["present"] = row.Int("Present"), ["recitation"] = row.Int("Recitation") }),
            ct);

    // ---- registration

    private static Task<List<int>> SharedRegistrationAsync(DbTx tx, int extraToken, int memberToken, CancellationToken ct) =>
        tx.ListAsync(
            $"""
                select distinct a.for_classid as "Value" from membership.v_registrations a
                join membership.v_registrations b on b.for_classid = a.for_classid and b.token = {memberToken}
                where a.token = {extraToken} order by 1 limit {MaxConflicts + 1}
                """,
            row => row.Int("Value"),
            ct);

    private static Task<List<Held>> RegistrationSideAsync(DbTx tx, int token, int[] items, CancellationToken ct) =>
        tx.ListAsync(
            $"""
                select for_classid as "Item", status::text as "Status", created_at as "CreatedAt"
                from membership.v_registrations where token = {token} and for_classid = any({items}) order by id
                """,
            row => new Held(
                row.Int("Item"),
                new Dictionary<string, object?> { ["status"] = row.TextOrNull("Status"), ["createdAt"] = TimeText(row.InstantOrNull("CreatedAt")) }),
            ct);

    // ---- event (a deleted registration is not held)

    private static Task<List<int>> SharedEventAsync(DbTx tx, int extraToken, int memberToken, CancellationToken ct) =>
        tx.ListAsync(
            $"""
                select distinct a.class_event_id as "Value" from classes.class_events_registration a
                join classes.class_events_registration b on b.class_event_id = a.class_event_id and b.token = {memberToken} and b.deleted_at is null
                where a.token = {extraToken} and a.deleted_at is null order by 1 limit {MaxConflicts + 1}
                """,
            row => row.Int("Value"),
            ct);

    private static Task<List<Label>> EventLabelsAsync(DbTx tx, int[] items, CancellationToken ct) =>
        tx.ListAsync(
            $"""select e.id as "Id", e.name::text as "Text", null::text as "ClassCode" from classes.class_events e where e.id = any({items})""",
            row => new Label(row.Int("Id"), row.TextOrNull("Text"), row.TextOrNull("ClassCode")),
            ct);

    private static Task<List<Held>> EventSideAsync(DbTx tx, int token, int[] items, CancellationToken ct) =>
        tx.ListAsync(
            $"""
                select class_event_id as "Item", status::text as "Status", completed as "Completed"
                from classes.class_events_registration where token = {token} and deleted_at is null and class_event_id = any({items}) order by id
                """,
            row => new Held(
                row.Int("Item"),
                new Dictionary<string, object?> { ["status"] = row.TextOrNull("Status"), ["completed"] = row.IntOrNull("Completed") }),
            ct);

    // ---- quiz (one takings row per quiz and token; a side with no row is still filled, PHP quizSide)

    private static Task<List<int>> SharedQuizAsync(DbTx tx, int extraToken, int memberToken, CancellationToken ct) =>
        tx.ListAsync(
            $"""
                select distinct a.quiz_id as "Value" from assessment.v_quiz_takings a
                join assessment.v_quiz_takings b on b.quiz_id = a.quiz_id and b.token = {memberToken}
                where a.token = {extraToken} order by 1 limit {MaxConflicts + 1}
                """,
            row => row.Int("Value"),
            ct);

    private static Task<List<Label>> QuizLabelsAsync(DbTx tx, int[] items, CancellationToken ct) =>
        tx.ListAsync(
            $"""
                select q.quiz_id as "Id", q.name::text as "Text", c.code::text as "ClassCode"
                from assessment.v_quizzes q left join classes.classes c on c.id = q.class_id where q.quiz_id = any({items})
                """,
            row => new Label(row.Int("Id"), row.TextOrNull("Text"), row.TextOrNull("ClassCode")),
            ct);

    private static async Task<List<Held>> QuizSideAsync(DbTx tx, int token, int[] items, CancellationToken ct)
    {
        var taken = await tx.ListAsync(
            $"""
                select quiz_id as "Item", answered as "Answered", correct as "Correct", submitted_at as "SubmittedAt"
                from assessment.v_quiz_takings where token = {token} and quiz_id = any({items})
                """,
            row => new Held(
                row.Int("Item"),
                new Dictionary<string, object?> { ["answered"] = row.Int("Answered"), ["correct"] = row.Int("Correct"), ["submittedAt"] = TimeText(row.InstantOrNull("SubmittedAt")) }),
            ct);
        var byItem = taken.ToDictionary(h => h.Item);
        return items.Select(item => byItem.TryGetValue(item, out var held)
            ? held
            : new Held(item, new Dictionary<string, object?> { ["answered"] = 0, ["correct"] = 0, ["submittedAt"] = null })).ToList();
    }
}
