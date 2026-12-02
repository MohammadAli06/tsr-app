using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ReportStudentMatrixDownload;

// Slice: GET /reports/student-matrix/download?format=xlsx|pdf&months=3|6|12 -> the Student Matrix as a file, the rows of the screen (a blank is an empty cell). Contract: spec/api.yaml.
// PHP: routes/reports.php route_reports_student_matrix_download (:618). Order as PHP: format (422, before the sign-in), sign-in, reports:read, months, then the same rows as the screen (domain/StudentMatrix.cs); a failed load sends no file.
// Title "Student Matrix: <from> to <to>", file "Student-matrix-<from>-to-<to>.<format>". Writes nothing.

internal static class ReportStudentMatrixDownloadSlice
{
    // Teaches comes before Conduction here, unlike the JSON (PHP reports.php:632).
    private static readonly string[] Headers =
        ["Token", "Name", "Level", "Class", "Teacher", "Attendance %", "MCQs attempted %", "MCQ score %", "Teaches", "Conduction %"];

    public static IEndpointRouteBuilder MapReportStudentMatrixDownload(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/student-matrix/download", HandleAsync).RequireMember(createsMember: true, precheck: ReportExport.FormatRefusal);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context, NpgsqlDataSource db, Permissions permissions, ReportExport export, TimeProvider clock, ILogger<ClassesLog> log, CancellationToken ct)
    {
        if (!ReportExport.TryGetFormat(context, out var format))
        {
            return ReportExport.FormatRefusal(context)!;
        }

        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var (report, refusal) = await StudentMatrix.OpenAsync(context, db, permissions, caller, clock, log, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var period = report!.From + " to " + report.To;
        IReadOnlyList<IReadOnlyList<object?>> rows =
        [
            .. report.Rows.Select(s => (IReadOnlyList<object?>)[s.Token, s.Name, s.Level, s.Class, s.Teacher, s.Attendance, s.McqAttempted, s.McqScore, s.Teaches, s.Conduction]),
        ];
        return await export.DownloadAsync(format, "Student Matrix: " + period, [new ReportSection(period, Headers, rows)], $"Student-matrix-{report.From}-to-{report.To}", ct);
    }
}
