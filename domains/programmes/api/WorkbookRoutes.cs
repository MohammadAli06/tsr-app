using System.Buffers;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Npgsql;
using Tsr.Platform.Api;
using Tsr.Programmes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Programmes.Api;

internal static class WorkbookRoutes
{
    private static async Task<AttendanceRoster?> LoadAsync(DbTx tx, int gender, int rosterId, CancellationToken ct)
    {
        var programme = await ProgrammeSetup.LockAsync(tx, gender, rosterId, ct);
        if (programme is null) return null;
        var sessions = await ProgrammeSetup.SessionsAsync(tx, rosterId, ct);
        var rows = await tx.ListAsync($"""
            select a.session_id,a.token,a.mark,m.name,coalesce(c.code,'') as code
            from programmes.sessions s join programmes.attendance a on a.session_id=s.id
            join lateral (select coalesce(v.name::text,v.token::text) as name from membership.v_members v
                where v.token=a.token and v.gender::text={gender}::text order by v.user_id limit 1) m on true
            left join lateral (select cl.code::text as code from classes.v_enrolments e join classes.v_classes cl on cl.id=e.class_id
                where e.token_no=a.token and e.removed_at is null and cl.gender={gender} order by cl.code,cl.id limit 1) c on true
            where s.roster_id={rosterId} order by m.name,a.token,s.id
            """, r => (Token: r.Int("token"), Name: r.Text("name"), Code: r.Text("code"), Session: r.Int("session_id"), Mark: (AttendanceMark?)r.IntOrNull("mark")), ct);
        var members = rows.GroupBy(row => row.Token).Select(group => new AttendanceMember(group.Key, group.First().Code, group.First().Name,
            group.ToDictionary(row => row.Session, row => row.Mark))).ToArray();
        return new AttendanceRoster(programme.Value, rosterId, sessions, members);
    }

    internal static async Task<IResult> DownloadAsync(int gender, int rosterId, NpgsqlDataSource db, ReportExport export, CancellationToken ct)
    {
        await using var tx = await db.BeginAsync(ct);
        var roster = await LoadAsync(tx, gender, rosterId, ct);
        if (roster is null) return ProgrammeSetup.Missing();
        if (roster.Sessions.Count == 0) return ProgrammeSetup.Invalid("Schedule a session first.");
        return await export.DownloadAsync(ReportFormat.Xlsx, AttendanceWorkbook.Title, [AttendanceWorkbook.Template(roster)], $"attendance-{rosterId}", ct);
    }

    private static async Task<byte[]?> UploadAsync(Stream body, CancellationToken ct)
    {
        using var output = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            int read;
            while ((read = await body.ReadAsync(buffer.AsMemory(), ct)) > 0)
            {
                if (output.Length + read > AttendanceSheet.MaxUploadBytes) return null;
                output.Write(buffer, 0, read);
            }
            return output.ToArray();
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }

    internal static async Task<IResult> PreviewAsync(int gender, int rosterId, HttpContext http, NpgsqlDataSource db, CancellationToken ct)
    {
        if (http.Request.ContentLength > AttendanceSheet.MaxUploadBytes)
            return ProgrammeSetup.Invalid("The workbook exceeds 4 MiB.");
        // Only workbook uploads need more than the host's default JSON body limit.
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = AttendanceSheet.MaxUploadBytes;
        var bytes = await UploadAsync(http.Request.Body, ct);
        if (bytes is null) return ProgrammeSetup.Invalid("The workbook exceeds 4 MiB.");
        await using var tx = await db.BeginAsync(ct);
        var roster = await LoadAsync(tx, gender, rosterId, ct);
        if (roster is null) return ProgrammeSetup.Missing();
        var preview = AttendanceWorkbook.Preview(bytes, roster);
        if (!preview.IsSuccess) return ProgrammeSetup.Invalid(preview.Error!);
        var id = Guid.NewGuid();
        var json = JsonSerializer.Serialize(preview.Value!.ToArray(), ProgrammeJson.Default.AttendancePreviewRowArray);
        var user = http.GetCaller()!.UserId;
        await tx.ExecuteAsync($"delete from programmes.previews where expires<=now() or (user_id={user} and roster_id={rosterId} and saved is null)", ct);
        await tx.ExecuteAsync($"insert into programmes.previews(id,roster_id,user_id,expires,rows) values({id},{rosterId},{user},now()+interval '30 minutes',{json}::jsonb)", ct);
        await tx.CommitAsync(ct);
        return Results.Json(new PreviewResult(id, preview.Value!), ProgrammeJson.Default.PreviewResult);
    }

    internal static async Task<IResult> ConfirmAsync(int gender, int rosterId, ConfirmInput input, HttpContext http, NpgsqlDataSource db, CancellationToken ct)
    {
        await using var tx = await db.BeginAsync(ct);
        if (await ProgrammeSetup.LockAsync(tx, gender, rosterId, ct) is null) return ProgrammeSetup.Missing();
        var records = await tx.ListAsync($"select rows::text as rows,saved from programmes.previews where id={input.PreviewId} and roster_id={rosterId} and user_id={http.GetCaller()!.UserId} and expires>now() for update",
            r => (Rows: r.Text("rows"), Saved: r.IntOrNull("saved")), ct);
        if (records.Count == 0) return Problem.Detail(409, "Preview expired. Upload the workbook again.");
        var record = records[0];
        var rows = JsonSerializer.Deserialize(record.Rows, ProgrammeJson.Default.AttendancePreviewRowArray)!;
        var skipped = input.Skipped?.Order().ToArray() ?? [];
        if (!skipped.SequenceEqual(rows.Where(row => row.Error is not null).Select(row => row.Row).Order()))
            return ProgrammeSetup.Invalid("Explicitly skip each flagged row or upload a corrected workbook.");
        if (record.Saved is int saved)
            return Results.Json(new SavedResult(saved, skipped.Length), ProgrammeJson.Default.SavedResult);
        int expected = rows.Where(row => row.Error is null).Sum(row => row.Changes.Count);
        int written = await tx.ExecuteAsync($"""
            with changes as (
                select (item->>'memberReference')::int as token,(c->>'sessionId')::int as session_id,
                       (c->>'mark')::int as mark,(c->>'previous')::int as previous
                from jsonb_array_elements({record.Rows}::jsonb) item cross join lateral jsonb_array_elements(item->'changes') c
                where item->>'error' is null
            )
            update programmes.attendance a set mark=c.mark from changes c, programmes.sessions s
            where a.session_id=c.session_id and a.token=c.token and s.id=a.session_id and s.roster_id={rosterId}
              and a.mark is not distinct from c.previous
              and exists(select 1 from membership.v_members m where m.token=a.token and m.gender::text={gender}::text)
            """, ct);
        if (written != expected) return Problem.Detail(409, "Attendance changed since preview. Upload again to review the current marks.");
        await tx.ExecuteAsync($"update programmes.previews set saved={written} where id={input.PreviewId}", ct);
        await tx.CommitAsync(ct);
        return Results.Json(new SavedResult(written, skipped.Length), ProgrammeJson.Default.SavedResult);
    }
}
