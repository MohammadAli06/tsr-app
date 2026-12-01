using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tsr.Access.Api;
using Tsr.Search.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Search.Api.Features.SearchReport;

// Slice: GET /search/report?from=&to= -> what people searched for in the Library over a period (up to 90 days, UTC days): the queries that found nothing and the most searched, up to 50 each, and how many
// searches could not be counted (issue 159, SRCH-R23 to R31). Contract: spec/api.yaml. New in this API, PHP has no such route.
// Guards in domains rule 4's order: sign-in with member creation (401), search-report:read (403), then the period (422), then the read; an index that cannot be read is 503.
// The two guards need `Permissions` (a database), so the rest is `ReportAsync`, which the unit tests call.

internal static class SearchReportSlice
{
    public const int MaxDays = 90;

    internal sealed record Body(
        DateOnly From,
        DateOnly To,
        [property: JsonPropertyName("no_results")] IReadOnlyList<NoResult> NoResults,
        IReadOnlyList<Top> Top,
        [property: JsonPropertyName("left_out")] long LeftOut);

    internal sealed record NoResult(string Query, string Surface, long Searches);

    internal sealed record Top(string Query, string Surface, long Searches, [property: JsonPropertyName("no_results")] long NoResults);

    public static IEndpointRouteBuilder MapSearchReport(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/search/report", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, Permissions permissions, ILibraryIndex index, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        if (!await permissions.CanAsync(caller, "search-report:read", AccessTarget.None, ct))
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, "You do not have permission to do that");
        }

        return await ReportAsync(context.Request.Query["from"].LastOrDefault(), context.Request.Query["to"].LastOrDefault(), index, ct);
    }

    internal static async Task<IResult> ReportAsync(string? fromText, string? toText, ILibraryIndex index, CancellationToken ct)
    {
        var period = ParsePeriod(fromText, toText);
        if (!period.IsSuccess)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, period.Error!);
        }

        var (from, to) = period.Value;
        SearchReportData data;
        try
        {
            data = await SearchReportQuery.ReadAsync(index, from, to, ct);
        }
        catch (SearchUnavailableException)
        {
            return Problem.Detail(StatusCodes.Status503ServiceUnavailable, "The search report is unavailable");
        }

        var body = new Body(
            from,
            to,
            data.NoResults.Select(row => new NoResult(row.Query, row.Surface, row.Searches)).ToList(),
            data.Top.Select(row => new Top(row.Query, row.Surface, row.Searches, row.NoResults)).ToList(),
            data.LeftOut);
        return Results.Json(body, SearchJson.Answers.SearchReportBody);
    }

    // The first cause in the order of SRCH-R29; the length counts both days.
    private static Result<(DateOnly From, DateOnly To)> ParsePeriod(string? fromText, string? toText)
    {
        if (!TryDay(fromText, out var from))
        {
            return Result.Fail<(DateOnly From, DateOnly To)>("The first day is missing or is not a date");
        }

        if (!TryDay(toText, out var to))
        {
            return Result.Fail<(DateOnly From, DateOnly To)>("The last day is missing or is not a date");
        }

        if (to < from)
        {
            return Result.Fail<(DateOnly From, DateOnly To)>("The last day is before the first day");
        }

        if (to.DayNumber - from.DayNumber + 1 > MaxDays)
        {
            return Result.Fail<(DateOnly From, DateOnly To)>($"The period is longer than {MaxDays} days");
        }

        return Result.Ok((From: from, To: to));
    }

    private static bool TryDay(string? text, out DateOnly day) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
}
