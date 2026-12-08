using System.Text.Json.Serialization;
using Tsr.Programmes.Api.Domain;

namespace Tsr.Programmes.Api;

internal sealed record NamedItem(int Id, string Name);
internal sealed record RosterItem(int Id, string Name, int ProgrammeId);
internal sealed record MemberItem(int Token, string Name, string ClassNumber);
internal sealed record Catalogue(List<NamedItem> Programmes, List<RosterItem> Rosters);
internal sealed record RosterDetails(List<MemberItem> Members, List<AttendanceSession> Sessions);
internal sealed record NameInput(string? Name);
internal sealed record MembersInput(int[]? Tokens, int[]? Previous);
internal sealed record SessionInput(DateOnly Date);
internal sealed record ConfirmInput(Guid PreviewId, int[]? Skipped);
internal sealed record PreviewResult(Guid Id, IReadOnlyList<AttendancePreviewRow> Rows);
internal sealed record SavedResult(int Saved, int Skipped);
internal sealed record HistoryItem(string Programme, string Roster, DateOnly Date, AttendanceMark Mark);
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Catalogue))]
[JsonSerializable(typeof(List<MemberItem>))]
[JsonSerializable(typeof(RosterDetails))]
[JsonSerializable(typeof(NamedItem))]
[JsonSerializable(typeof(PreviewResult))]
[JsonSerializable(typeof(SavedResult))]
[JsonSerializable(typeof(List<HistoryItem>))]
[JsonSerializable(typeof(NameInput))]
[JsonSerializable(typeof(MembersInput))]
[JsonSerializable(typeof(SessionInput))]
[JsonSerializable(typeof(ConfirmInput))]
[JsonSerializable(typeof(AttendancePreviewRow[]))]
internal sealed partial class ProgrammeJson : JsonSerializerContext;
