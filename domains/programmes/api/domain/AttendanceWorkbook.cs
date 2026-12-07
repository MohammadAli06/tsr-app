using System.Globalization;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Programmes.Api.Domain;

internal enum AttendanceMark { InPerson, Online, Absent }

internal sealed record AttendanceSession(int Id, DateOnly Date)
{
    public string Header => FormattableString.Invariant($"{Date:yyyy-MM-dd} [S{Id}]");
}

// The keys capture eligibility for each session. A null mark is an eligible, unmarked cell.
internal sealed record AttendanceMember(int Reference, string ClassNumber, string Name,
    IReadOnlyDictionary<int, AttendanceMark?> Sessions);

internal sealed record AttendanceRoster(int ProgrammeId, int RosterId,
    IReadOnlyList<AttendanceSession> Sessions, IReadOnlyList<AttendanceMember> Members);

internal sealed record AttendanceChange(int SessionId, AttendanceMark? Previous, AttendanceMark Mark);
internal sealed record AttendancePreviewRow(int Row, int? MemberReference, string? Error, IReadOnlyList<AttendanceChange> Changes);

internal static class AttendanceWorkbook
{
    internal const string Title = "Programme attendance";
    internal const int HeaderRow = 4;
    internal const int MaxMembers = 1000;
    internal const int MaxSessions = 50;
    private static readonly string[] MemberHeaders = ["Row reference", "Class number", "Member name"];

    private static string Heading(AttendanceRoster roster) => FormattableString.Invariant(
        $"Programme {roster.ProgrammeId} / Roster {roster.RosterId} | P = in person, O = online, - = absent, blank = keep");

    private static string Reference(AttendanceMember member) => $"M{member.Reference.ToString(CultureInfo.InvariantCulture)}";

    internal static ReportSection Template(AttendanceRoster roster)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(roster.Members.Count, MaxMembers);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(roster.Sessions.Count, MaxSessions);
        var headers = MemberHeaders.Concat(roster.Sessions.Select(session => session.Header)).ToArray();
        var rows = roster.Members.Select(member => (IReadOnlyList<object?>)[
            Reference(member), member.ClassNumber, member.Name,
            .. roster.Sessions.Select(session => Label(member.Sessions.GetValueOrDefault(session.Id)))
        ]).ToArray();
        return new ReportSection(Heading(roster), headers, rows);
    }

    private static string? Label(AttendanceMark? mark) => mark switch
    {
        AttendanceMark.InPerson => "P",
        AttendanceMark.Online => "O",
        AttendanceMark.Absent => "-",
        null => null,
        _ => throw new ArgumentOutOfRangeException(nameof(mark)),
    };

    internal static Result<IReadOnlyList<AttendancePreviewRow>> Preview(byte[] bytes, AttendanceRoster roster)
    {
        var sheet = AttendanceSheet.Read(bytes);
        if (!sheet.IsSuccess)
            return Result.Fail<IReadOnlyList<AttendancePreviewRow>>(sheet.Error!);

        var rows = sheet.Value!;
        if (rows.GetValueOrDefault(1)?.GetValueOrDefault(1) != Title ||
            rows.GetValueOrDefault(3)?.GetValueOrDefault(1) != Heading(roster))
            return Result.Fail<IReadOnlyList<AttendancePreviewRow>>("Choose the workbook for this programme and roster.");

        var columns = SessionColumns(rows.GetValueOrDefault(HeaderRow), roster);
        if (columns is null)
            return Result.Fail<IReadOnlyList<AttendancePreviewRow>>("The column headings or sessions changed. Download a fresh template.");

        var members = roster.Members.ToDictionary(Reference, StringComparer.Ordinal);
        var data = rows.Where(row => row.Key > HeaderRow && row.Value.Count != 0).ToArray();
        var duplicates = data.GroupBy(row => row.Value.GetValueOrDefault(1)).Where(group => group.Count() > 1)
            .Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        var preview = new List<AttendancePreviewRow>(data.Length);
        foreach (var (number, cells) in data)
        {
            var reference = cells.GetValueOrDefault(1);
            if (reference is null || !members.TryGetValue(reference, out var member))
                preview.Add(new(number, null, "Missing or unknown row reference.", []));
            else if (duplicates.Contains(reference))
                preview.Add(new(number, member.Reference, "Duplicate row reference.", []));
            else
                preview.Add(ReadMarks(number, cells, member, columns));
        }
        return Result.Ok<IReadOnlyList<AttendancePreviewRow>>(preview);
    }

    private static Dictionary<int, int>? SessionColumns(Dictionary<int, string>? headers, AttendanceRoster roster)
    {
        if (headers is null || headers.Count != MemberHeaders.Length + roster.Sessions.Count)
            return null;
        for (int i = 0; i < MemberHeaders.Length; i++)
            if (headers.GetValueOrDefault(i + 1) != MemberHeaders[i])
                return null;

        var sessions = roster.Sessions.ToDictionary(session => session.Header, session => session.Id);
        var columns = new Dictionary<int, int>();
        for (int column = MemberHeaders.Length + 1; column <= headers.Count; column++)
        {
            if (!headers.TryGetValue(column, out var header) || !sessions.Remove(header, out var id))
                return null;
            columns.Add(column, id);
        }
        return columns;
    }

    private static AttendancePreviewRow ReadMarks(int row, Dictionary<int, string> cells, AttendanceMember member,
        Dictionary<int, int> columns)
    {
        var changes = new List<AttendanceChange>();
        foreach (var (column, value) in cells.Where(cell => cell.Key > MemberHeaders.Length))
        {
            if (!columns.TryGetValue(column, out var session))
                return new(row, member.Reference, "Unexpected data beyond the session columns.", []);
            if (!member.Sessions.TryGetValue(session, out var previous))
                return new(row, member.Reference, $"Member was outside the roster for session {session}.", []);
            AttendanceMark? mark = value.Trim().ToUpperInvariant() switch
            {
                "P" => AttendanceMark.InPerson,
                "O" => AttendanceMark.Online,
                "-" => AttendanceMark.Absent,
                _ => null,
            };
            if (mark is null)
                return new(row, member.Reference, $"Use P, O, a dash or a blank for session {session}.", []);
            if (mark != previous)
                changes.Add(new(session, previous, mark.Value));
        }
        return new(row, member.Reference, null, changes);
    }
}
