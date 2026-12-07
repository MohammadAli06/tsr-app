using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Tsr.Platform.Api;

namespace Tsr.Programmes.Api.Domain;

internal sealed class AttendanceWorkbookTests
{
    private static readonly int[] OriginalOrder = [91, 92];
    private static readonly int[] EditedOrder = [92, 91];
    internal static readonly AttendanceRoster Roster = new(14, 22,
        [new(31, new(2026, 12, 7)), new(32, new(2026, 12, 7))],
        [new(91, "001", "Example Member", new Dictionary<int, AttendanceMark?> { [31] = AttendanceMark.Online, [32] = null }),
         new(92, "001", "Example Member", new Dictionary<int, AttendanceMark?> { [31] = null, [32] = null })]);

    internal static async Task<byte[]> ExportAsync()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["TSR_GOTENBERG_URL"] = "http://localhost" }).Build());
        services.AddLogging().AddPlatform();
        await using var provider = services.BuildServiceProvider();
        var export = provider.GetRequiredService<ReportExport>();
        var download = await export.DownloadAsync(ReportFormat.Xlsx, AttendanceWorkbook.Title,
            [AttendanceWorkbook.Template(Roster)], "programme-attendance", CancellationToken.None);
        var http = new DefaultHttpContext();
        using var body = new MemoryStream();
        http.Response.Body = body;
        await download.ExecuteAsync(http);
        return body.ToArray();
    }

    private static async Task<byte[]> EditAsync(Action<IXLWorksheet> edit)
    {
        using var input = new MemoryStream(await ExportAsync());
        using var workbook = new XLWorkbook(input);
        edit(workbook.Worksheet(1));
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    [Test]
    public async Task Original_template_preserves_all_marks()
    {
        var result = AttendanceWorkbook.Preview(await ExportAsync(), Roster);
        Assert.That(result.IsSuccess, Is.True, result.Error);
        Assert.That(result.Value!.Select(row => row.MemberReference), Is.EqualTo(OriginalOrder));
        Assert.That(result.Value!.All(row => row.Error is null && row.Changes.Count == 0), Is.True);
    }

    [Test]
    public async Task Editor_resave_preserves_identity_after_rows_and_same_day_sessions_are_reordered()
    {
        var bytes = await EditAsync(sheet =>
        {
            sheet.Cell("A5").Value = "M92";
            sheet.Cell("A6").Value = "M91";
            (sheet.Cell("D4").Value, sheet.Cell("E4").Value) = (sheet.Cell("E4").Value, sheet.Cell("D4").Value);
            sheet.Cell("D5").Value = " p ";
            sheet.Cell("E5").Value = "O";
            sheet.Cell("D6").Value = "-";
            sheet.Cell("E6").Clear();
        });
        var result = AttendanceWorkbook.Preview(bytes, Roster);
        Assert.That(result.IsSuccess, Is.True, result.Error);
        var rows = result.Value!;
        Assert.That(rows.Select(row => row.MemberReference), Is.EqualTo(EditedOrder));
        Assert.That(rows[0].Changes, Is.EquivalentTo(new AttendanceChange[] {
            new(32, null, AttendanceMark.InPerson), new(31, null, AttendanceMark.Online) }));
        Assert.That(rows[1].Changes, Is.EqualTo(new AttendanceChange[] { new(32, null, AttendanceMark.Absent) }));
    }

    [TestCase("M91", 2)]
    [TestCase("missing", 1)]
    [TestCase("", 1)]
    public async Task Ambiguous_or_unknown_references_never_propose_changes(string secondReference, int errors)
    {
        var bytes = await EditAsync(sheet =>
        {
            sheet.Cell("A6").Value = secondReference;
            sheet.Cell("D5").Value = "P";
            sheet.Cell("D6").Value = "P";
        });
        var result = AttendanceWorkbook.Preview(bytes, Roster);
        Assert.That(result.IsSuccess, Is.True, result.Error);
        var refused = result.Value!.Where(row => row.Error is not null).ToArray();
        Assert.That(refused, Has.Length.EqualTo(errors));
        Assert.That(refused.All(row => row.Changes.Count == 0), Is.True);
    }

    [TestCase("E5", "typo")]
    [TestCase("F5", "P")]
    public async Task One_bad_cell_refuses_the_whole_row(string address, string value)
    {
        var bytes = await EditAsync(sheet =>
        {
            sheet.Cell("D5").Value = "P";
            sheet.Cell(address).Value = value;
        });
        var result = AttendanceWorkbook.Preview(bytes, Roster);
        Assert.That(result.Value![0].Error, Is.Not.Null);
        Assert.That(result.Value![0].Changes, Is.Empty);
    }

    [Test]
    public async Task A_mark_outside_the_session_roster_is_refused()
    {
        var roster = Roster with { Members = [Roster.Members[0] with { Sessions = new Dictionary<int, AttendanceMark?>() }] };
        var result = AttendanceWorkbook.Preview(await ExportAsync(), roster);
        Assert.That(result.Value![0].Error, Does.Contain("outside the roster"));
        Assert.That(result.Value![0].Changes, Is.Empty);
    }

    [Test]
    public async Task A_different_target_or_changed_session_set_is_refused()
    {
        var bytes = await ExportAsync();
        Assert.That(AttendanceWorkbook.Preview(bytes, Roster with { ProgrammeId = 23 }).IsSuccess, Is.False);
        Assert.That(AttendanceWorkbook.Preview(bytes, Roster with { RosterId = 44 }).IsSuccess, Is.False);
        Assert.That(AttendanceWorkbook.Preview(bytes, Roster with { Sessions = [Roster.Sessions[0]] }).IsSuccess, Is.False);
    }

    [Test]
    public async Task Formulas_are_refused_even_if_the_editor_saved_a_cached_value()
    {
        var bytes = await EditAsync(sheet => sheet.Cell("D5").FormulaA1 = "\"P\"");
        Assert.That(AttendanceWorkbook.Preview(bytes, Roster).IsSuccess, Is.False);
    }

    [Test]
    public void Invalid_or_oversized_files_are_refused()
    {
        Assert.That(AttendanceWorkbook.Preview([1, 2, 3], Roster).IsSuccess, Is.False);
        Assert.That(AttendanceWorkbook.Preview(new byte[4 * 1024 * 1024 + 1], Roster).IsSuccess, Is.False);
    }
}
