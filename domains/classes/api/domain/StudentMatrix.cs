using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The Student Matrix as data, for the screen (GET /reports/student-matrix) and the download (its /download): one row per brother per active Abuzar or Salman class in the caller's reach, with attendance, MCQs and what he teaches.
/// PHP: routes/reports.php api_require_student_matrix (:581), models/studentmatrix.php; the rules are <see cref="StudentMatrixRules"/>. Guard order as PHP: sign-in (the slice), reports:read (no target), months, then the load.
/// Copied: the reach is PHP's managedReach (every class, the caller's gender, or the assigned classes; no gender parameter, no gender lock, the demo class AYD1 included); a member number held by two accounts, or a class teacher
/// number held by two, doubles the rows; the membership's status is not read; teaching counts sessions in any class, from the period start; a name-list attendance row whose place equals the number counts.
/// Deliberate differences: a class teacher number of 0 and a membership number of 0 join no account (PHP joins every guest account); a months[] key is refused; ties are in account id order; a failed load logs the exception type only.
/// The roster is read once; every later read takes its rows as arrays (so all figures see one set of memberships) and the whole answer is bounded to 20000 rows.
/// </summary>
internal static partial class StudentMatrix
{
    private const int MaxRows = 20000;
    private static readonly int[] LevelIds = [1, 2];

    internal sealed record Row(string Token, string Name, string Level, string Class, string? Teacher, int? Attendance, int? McqAttempted, int? McqScore, int? Conduction, string? Teaches);

    internal sealed record Report(string From, string To, int Months, IReadOnlyList<Row> Rows);

    private sealed record Person(int EnrolId, int ClassId, int Token, string ClassCode, string Level, int SortOrder, DateOnly WinStart, string? Name, string? Teacher);

    private sealed record Counts(int A, int B);

    private sealed record Enrolments(int[] Ids, int[] ClassIds, int[] Tokens, string[] WinStarts);

    private sealed class StudentMatrixTooLarge() : Exception("The Student Matrix has more rows than it can load");

    [LoggerMessage(Level = LogLevel.Error, Message = "[student-matrix] load failed: {ErrorType}")]
    private static partial void LogFailed(ILogger logger, string errorType);

    public static async Task<(Report? Report, IResult? Refusal)> OpenAsync(
        HttpContext context, NpgsqlDataSource db, Permissions permissions, Caller caller, TimeProvider clock, ILogger log, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(permissions);
        ArgumentNullException.ThrowIfNull(caller);
        if (!await permissions.CanAsync(caller, "reports:read", AccessTarget.None, ct))
        {
            return (null, Refusals.NotPermitted());
        }

        // MATRIX-D7: PHP reads months[] or months[x] as an array; here such a key is refused whatever follows it.
        var asArray = context.Request.Query.Keys.Any(key => key.StartsWith("months[", StringComparison.Ordinal) && key.EndsWith(']'));
        var months = asArray ? null : StudentMatrixRules.TryMonths(ReportMonths.Param(context, "months"));
        if (months is null)
        {
            return (null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, "months must be 3, 6 or 12"));
        }

        var filter = StudentMatrixRules.ReachFilterOf(await permissions.ReachAsync(caller, "reports:read", ct));
        var to = StudentMatrixRules.Today(clock);
        var from = StudentMatrixRules.PeriodStart(to, months.Value);
        try
        {
            var rows = filter is null ? [] : await LoadAsync(db, filter, from, to, ct);
            return (new Report(Text(from), Text(to), months.Value, rows), null);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(log, e.GetType().Name);
            return (null, Problem.Detail(StatusCodes.Status500InternalServerError, "The Student Matrix could not be loaded. Try again."));
        }
    }

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static async Task<IReadOnlyList<Row>> LoadAsync(NpgsqlDataSource db, StudentMatrixRules.ReachFilter filter, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var people = await PeopleAsync(db, filter, from, ct);
        if (people.Count > MaxRows)
        {
            throw new StudentMatrixTooLarge();
        }

        var roster = people.DistinctBy(p => p.EnrolId).ToList();
        var enrolments = new Enrolments(
            [.. roster.Select(p => p.EnrolId)], [.. roster.Select(p => p.ClassId)], [.. roster.Select(p => p.Token)], [.. roster.Select(p => Text(p.WinStart))]);
        var tokens = enrolments.Tokens.Distinct().ToArray();
        var attendance = await AttendanceAsync(db, enrolments, to, ct);
        var quizzes = await QuizzesAsync(db, enrolments, to, ct);
        var answers = await AnswersAsync(db, enrolments, to, ct);
        var teaching = StudentMatrixRules.Teaches(await FiledAsync(db, tokens, from, to, ct), await LeadsAsync(db, tokens, ct));
        var rows = people
            .Select(p => (Key: new StudentMatrixRules.SortKey(p.SortOrder, p.ClassCode, p.Name ?? string.Empty), Row: ToRow(p, attendance, quizzes, answers, teaching)))
            .OrderBy(r => r.Key, Comparer<StudentMatrixRules.SortKey>.Create(StudentMatrixRules.Compare))
            .Select(r => r.Row);
        return [.. rows];
    }

    private static Row ToRow(
        Person p, Dictionary<int, Counts> attendance, Dictionary<int, Counts> quizzes, Dictionary<int, Counts> answers, IReadOnlyDictionary<int, StudentMatrixRules.Teaching> teaching)
    {
        var held = attendance.GetValueOrDefault(p.EnrolId) ?? new Counts(0, 0);
        var quiz = quizzes.GetValueOrDefault(p.EnrolId) ?? new Counts(0, 0);
        var answer = answers.GetValueOrDefault(p.EnrolId) ?? new Counts(0, 0);
        teaching.TryGetValue(p.Token, out var teaches);
        return new Row(
            p.Token.ToString(CultureInfo.InvariantCulture),
            p.Name ?? string.Empty,
            p.Level,
            p.ClassCode,
            string.IsNullOrEmpty(p.Teacher) ? null : p.Teacher,
            StudentMatrixRules.Percent(held.B, held.A),
            quiz.A == 0 ? null : StudentMatrixRules.Percent(answer.A, quiz.A),
            quiz.A == 0 ? null : StudentMatrixRules.Percent(answer.B, quiz.B),
            teaches is null ? null : StudentMatrixRules.Percent(teaches.Held, teaches.Filed),
            teaches?.Teaches);
    }

    // PHP rosterSql and peopleSql: one row per brother per class (joining day = the earliest of the memberships not removed), joined to every account holding his number and every account holding the class teacher's.
    private static Task<List<Person>> PeopleAsync(NpgsqlDataSource db, StudentMatrixRules.ReachFilter filter, DateOnly from, CancellationToken ct) =>
        db.ListAsync(
            $"""
            with roster as (
              select min(cs.id) as enrol_id, cs.class_id, cs.token_no, c.code::text as class_code, c.teacher as class_teacher, cl.name::text as level_name, cl.sort_order,
                     case when min(cs.joined_on) > {from} then min(cs.joined_on) else {from} end as win_start
              from classes.class_students cs
              join classes.classes c on c.id = cs.class_id
              join classes.class_levels cl on cl.id = c.class_level_id
              where cs.removed_at is null and cs.token_no <> 0 and c.status = 'A' and c.class_level_id = any({LevelIds})
                and ({filter.All} or ({filter.HasGender} and c.gender = {filter.Gender}) or c.id = any({filter.Ids}))
              group by cs.class_id, cs.token_no, c.code, c.teacher, cl.name, cl.sort_order)
            select r.enrol_id, r.class_id, r.token_no, r.class_code, r.level_name, r.sort_order, r.win_start, m.name::text as name, t.name::text as teacher_name
            from roster r
            join membership.v_members m on m.token = r.token_no
            left join membership.v_members t on t.token = r.class_teacher and r.class_teacher <> 0
            order by r.enrol_id, m.user_id, t.user_id
            limit {MaxRows + 1}
            """,
            r => new Person(r.Int("enrol_id"), r.Int("class_id"), r.Int("token_no"), r.Text("class_code"), r.Text("level_name"), r.Int("sort_order"), r.Date("win_start"), r.TextOrNull("name"), r.TextOrNull("teacher_name")),
            ct);

    // PHP attendanceSql: the held sessions of his class in his window, and those among them with an attendance row of his number marked present (a name-list row counts too).
    private static async Task<Dictionary<int, Counts>> AttendanceAsync(NpgsqlDataSource db, Enrolments e, DateOnly to, CancellationToken ct) =>
        (await db.ListAsync(
            $"""
            select r.enrol_id, count(distinct s.id)::int as sessions, count(distinct a.session_id)::int as present
            from unnest({e.Ids}, {e.ClassIds}, {e.Tokens}, {e.WinStarts}) as r(enrol_id, class_id, token_no, win_start)
            left join classes.class_sessions s on s.class_id = r.class_id and s.conducted = 1 and s.deleted_at is null
              and s.conducted_on >= r.win_start::date and s.conducted_on <= {to}
            left join classes.class_attendance a on a.session_id = s.id and a.token = r.token_no and a.present = 1
            group by r.enrol_id
            """,
            r => (Id: r.Int("enrol_id"), Counts: new Counts(r.Int("sessions"), r.Int("present"))),
            ct)).ToDictionary(x => x.Id, x => x.Counts);

    // PHP quizSql: the live quizzes of his class published in his window (a quiz published today counts) and their questions.
    private static async Task<Dictionary<int, Counts>> QuizzesAsync(NpgsqlDataSource db, Enrolments e, DateOnly to, CancellationToken ct)
    {
        var end = DayEnd(to);
        return (await db.ListAsync(
            $"""
            select r.enrol_id, count(*)::int as quizzes, coalesce(sum(q.max_marks), 0)::int as questions
            from unnest({e.Ids}, {e.ClassIds}, {e.Tokens}, {e.WinStarts}) as r(enrol_id, class_id, token_no, win_start)
            join assessment.v_quizzes q on q.class_id = r.class_id and q.deactivated_at is null
              and q.published_at >= (r.win_start::date)::timestamp at time zone 'UTC' and q.published_at < {end}
            group by r.enrol_id
            """,
            r => (Id: r.Int("enrol_id"), Counts: new Counts(r.Int("quizzes"), r.Int("questions"))),
            ct)).ToDictionary(x => x.Id, x => x.Counts);
    }

    // PHP answerSql: of those quizzes, the ones he answered at least one question of (attempted) and his right answers (correct).
    private static async Task<Dictionary<int, Counts>> AnswersAsync(NpgsqlDataSource db, Enrolments e, DateOnly to, CancellationToken ct)
    {
        var end = DayEnd(to);
        return (await db.ListAsync(
            $"""
            select r.enrol_id, count(*)::int as attempted, coalesce(sum(x.correct), 0)::int as correct
            from unnest({e.Ids}, {e.ClassIds}, {e.Tokens}, {e.WinStarts}) as r(enrol_id, class_id, token_no, win_start)
            join assessment.v_quizzes q on q.class_id = r.class_id and q.deactivated_at is null
              and q.published_at >= (r.win_start::date)::timestamp at time zone 'UTC' and q.published_at < {end}
            join assessment.v_quiz_takings x on x.quiz_id = q.quiz_id and x.token = r.token_no and x.answered > 0
            group by r.enrol_id
            """,
            r => (Id: r.Int("enrol_id"), Counts: new Counts(r.Int("attempted"), r.Int("correct"))),
            ct)).ToDictionary(x => x.Id, x => x.Counts);
    }

    // PHP teaching(), the sessions he filed from the period start in any class (the class row must exist), with how many were held.
    private static Task<List<StudentMatrixRules.FiledRow>> FiledAsync(NpgsqlDataSource db, int[] tokens, DateOnly from, DateOnly to, CancellationToken ct) =>
        db.ListAsync(
            $"""
            select s.teacher, cl.name::text as level_name, cl.sort_order, count(s.id)::int as filed, sum(case when s.conducted = 1 then 1 else 0 end)::int as held
            from classes.class_sessions s
            join classes.classes c on c.id = s.class_id
            join classes.class_levels cl on cl.id = c.class_level_id
            where s.deleted_at is null and s.conducted_on >= {from} and s.conducted_on <= {to} and s.teacher = any({tokens})
            group by s.teacher, cl.name, cl.sort_order
            """,
            r => new StudentMatrixRules.FiledRow(r.Int("teacher"), r.Text("level_name"), r.Int("sort_order"), r.Int("filed"), r.Int("held")),
            ct);

    // PHP teaching(), the levels of the active classes he leads today.
    private static Task<List<StudentMatrixRules.LeadRow>> LeadsAsync(NpgsqlDataSource db, int[] tokens, CancellationToken ct) =>
        db.ListAsync(
            $"""
            select c.teacher, cl.name::text as level_name, cl.sort_order
            from classes.classes c
            join classes.class_levels cl on cl.id = c.class_level_id
            where c.status = 'A' and c.teacher = any({tokens})
            group by c.teacher, cl.name, cl.sort_order
            """,
            r => new StudentMatrixRules.LeadRow(r.Int("teacher"), r.Text("level_name"), r.Int("sort_order")),
            ct);

    // PHP dayAfter(): a quiz published today has a time, so the bound is the start of the next day; a day is a timestamptz at 00:00 UTC (the data move keeps PHP's wall times labelled UTC).
    private static DateTimeOffset DayEnd(DateOnly day) => new(day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
}
