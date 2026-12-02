using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ReportStudentMatrix;

// Slice: GET /reports/student-matrix?months=3|6|12 -> {from, to, months, rows[{token, name, level, class, teacher, attendance, mcqAttempted, mcqScore, conduction, teaches}]}: one row per brother per active Abuzar or Salman class in the caller's reach.
// Contract: spec/api.yaml. PHP: routes/reports.php route_reports_student_matrix (:608). The guard, the period and the rows are domain/StudentMatrix.cs (shared with the download). Writes nothing.

internal static class ReportStudentMatrixSlice
{
    internal sealed record Answer(string From, string To, int Months, IReadOnlyList<StudentMatrix.Row> Rows);

    public static IEndpointRouteBuilder MapReportStudentMatrix(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/student-matrix", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context, NpgsqlDataSource db, Permissions permissions, TimeProvider clock, ILogger<ClassesLog> log, CancellationToken ct)
    {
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

        return Results.Json(new Answer(report!.From, report.To, report.Months, report.Rows), ClassesJson.Answers.ReportStudentMatrix);
    }
}
