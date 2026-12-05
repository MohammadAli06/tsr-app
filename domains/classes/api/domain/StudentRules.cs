namespace Tsr.Classes.Api.Domain;

/// <summary>PHP <c>MisModel::studentPerformance</c>'s arithmetic, <c>api_reports_student</c>'s rounding and the level and class pickers of <c>route_reports_students</c>.</summary>
internal static class StudentRules
{
    /// <summary>One student's sums in one class: attendance marks and present marks of the held sessions, the quizzes and questions the class published in the range, the quizzes the student answered and their right answers.</summary>
    internal sealed record Sums(int Sessions, long Present, int Quizzes, long Questions, int Responded, long Correct);

    internal sealed record Figures(int Attendance, int Attempted, int QuizPercent, int Performance, decimal PerformanceExact);

    internal sealed record Pick(string Class, string Level);

    // The three displayed parts are columns of their own: four decimals, rounded half up. The score is ONE nested SQL
    // expression: MariaDB truncates each inner quotient to 9 decimals and the outer "/ 3" to 18, then sends it at 8, rounded half up.
    public static Figures Of(Sums sums)
    {
        ArgumentNullException.ThrowIfNull(sums);
        var attendance = ReportFigures.Quotient(sums.Present, sums.Sessions);
        var attempted = ReportFigures.Quotient(sums.Responded, sums.Quizzes);
        var quiz = ReportFigures.Quotient(sums.Correct, sums.Questions);
        var inner = Truncated(sums.Present, sums.Sessions, 9) + Truncated(sums.Responded, sums.Quizzes, 9) + Truncated(sums.Correct, sums.Questions, 9);
        var score = Math.Round(Math.Truncate(inner / 3 * 1_000_000_000_000_000_000m) / 1_000_000_000_000_000_000m, 8, MidpointRounding.AwayFromZero);
        return new Figures(ReportFigures.WholePercent(attendance), ReportFigures.WholePercent(attempted), ReportFigures.WholePercent(quiz), ReportFigures.WholePercent(score), score);
    }

    private static decimal Truncated(decimal number, decimal divisor, int places)
    {
        if (divisor == 0)
        {
            return 0;
        }

        var scale = (decimal)Math.Pow(10, places);
        return Math.Truncate(number / divisor * scale) / scale;
    }

    /// <summary>PHP <c>round((float) $avg, 2)</c> of the recitation per session; 0 for no recitation.</summary>
    public static PhpFloat AverageRecitation(long total, int sessions) =>
        total == 0 ? new PhpFloat(0) : PhpFloat.Round((decimal)total / sessions, 2);

    /// <summary>The classes the pickers list (one per class code, the last student's level wins) ordered by the level's usual position (an unknown level is 99), then natural order of the code; and the levels in that order, once each.</summary>
    public static (List<string> Levels, List<Pick> Classes) Pickers(IEnumerable<Pick> students, IReadOnlyList<string> levelOrder)
    {
        ArgumentNullException.ThrowIfNull(students);
        ArgumentNullException.ThrowIfNull(levelOrder);
        var position = new Dictionary<string, int>();
        for (var i = 0; i < levelOrder.Count; i++)
        {
            position[levelOrder[i]] = i;
        }

        var byClass = new Dictionary<string, Pick>();
        foreach (var s in students)
        {
            byClass[s.Class] = s;
        }

        int Rank(Pick p) => position.GetValueOrDefault(p.Level, 99);
        var classes = byClass.Values.OrderBy(Rank).ThenBy(c => c.Class, Comparer<string>.Create(NaturalCompare.Compare)).ToList();
        return ([.. classes.Select(c => c.Level).Distinct()], classes);
    }
}
