using Microsoft.AspNetCore.Http;
using Npgsql;
using Tsr.Programmes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Programmes.Api;

internal static class ProgrammeSetup
{
    internal static IResult Missing() => Problem.Detail(404, "Programme or roster not found.");
    internal static IResult Invalid(string message) => Problem.Detail(422, message);

    internal static async Task<IResult> ListAsync(int gender, NpgsqlDataSource db, CancellationToken ct)
    {
        var programmes = await db.ListAsync($"select id,name from programmes.programmes where gender={gender} order by name,id", r => new NamedItem(r.Int("id"), r.Text("name")), ct);
        var rosters = await db.ListAsync($"select r.id,r.name,r.programme_id from programmes.rosters r join programmes.programmes p on p.id=r.programme_id where p.gender={gender} order by r.name,r.id", r => new RosterItem(r.Int("id"), r.Text("name"), r.Int("programme_id")), ct);
        return Results.Json(new Catalogue(programmes, rosters), ProgrammeJson.Default.Catalogue);
    }
    internal static async Task<IResult> CreateAsync(int gender, NameInput input, NpgsqlDataSource db, CancellationToken ct)
    {
        if (input.Name?.Trim() is not { Length: > 0 and <= 120 } name) return Invalid("Enter a programme name (1–120 characters).");
        int id = (await db.ScalarAsync<int>($"insert into programmes.programmes(name,gender) values({name},{gender}) returning id", ct))!.Value;
        return Results.Json(new NamedItem(id, name), ProgrammeJson.Default.NamedItem);
    }
    internal static async Task<IResult> CreateRosterAsync(int gender, int programmeId, NameInput input, NpgsqlDataSource db, CancellationToken ct)
    {
        if (input.Name?.Trim() is not { Length: > 0 and <= 120 } name) return Invalid("Enter a roster name (1–120 characters).");
        var id = await db.ScalarAsync<int>($"insert into programmes.rosters(name,programme_id) select {name},id from programmes.programmes where id={programmeId} and gender={gender} returning id", ct);
        return id is null ? Missing() : Results.Json(new NamedItem(id.Value, name), ProgrammeJson.Default.NamedItem);
    }
    internal static async Task<IResult> SearchAsync(int gender, string? q, NpgsqlDataSource db, CancellationToken ct)
    {
        var query = q?.Trim();
        if (query is not { Length: >= 2 and <= 100 }) return Invalid("Enter at least two characters of a name or token.");
        var members = await db.ListAsync($"""
            select distinct on(m.token) m.token,m.name::text as name,coalesce(c.code::text,'') as code
            from membership.v_members m left join classes.v_enrolments e on e.token_no=m.token and e.removed_at is null
            left join classes.v_classes c on c.id=e.class_id and c.gender={gender}
            where m.gender::text={gender}::text and m.token>0 and m.name is not null and
                (strpos(lower(m.name::text),lower({query}))>0 or m.token::text={query})
            order by m.token,c.code nulls last,m.user_id limit 50
            """, Member, ct);
        return Results.Json(members, ProgrammeJson.Default.ListMemberItem);
    }
    internal static MemberItem Member(DbRow r) => new(r.Int("token"), r.Text("name"), r.Text("code"));

    // Every operation that writes or reads a multi-query snapshot takes the same roster lock.
    internal static Task<int?> LockAsync(DbTx tx, int gender, int rosterId, CancellationToken ct) =>
        tx.ScalarAsync<int>($"select r.programme_id from programmes.rosters r join programmes.programmes p on p.id=r.programme_id where r.id={rosterId} and p.gender={gender} for update of r", ct);

    internal static async Task<IResult> ReplaceMembersAsync(int gender, int rosterId, MembersInput input, NpgsqlDataSource db, CancellationToken ct)
    {
        if (input.Tokens is not { Length: <= AttendanceWorkbook.MaxMembers } tokens || tokens.Distinct().Count() != tokens.Length)
            return Invalid("Select up to 1,000 distinct members.");
        await using var tx = await db.BeginAsync(ct);
        if (await LockAsync(tx, gender, rosterId, ct) is null) return Missing();
        var current = await tx.ListAsync($"select m.token from programmes.members m where m.roster_id={rosterId} and exists(select 1 from membership.v_members v where v.token=m.token and v.gender::text={gender}::text) order by m.token", r => r.Int("token"), ct);
        if (input.Previous is null || !current.SequenceEqual(input.Previous.Order())) return Problem.Detail(409, "Roster changed. Reload before editing.");
        var valid = await tx.ScalarAsync<int>($"select count(distinct token)::int from membership.v_members where gender::text={gender}::text and token>0 and token=any({tokens}) and name is not null", ct);
        if (valid != tokens.Length) return Invalid("One or more members are outside this programme.");
        await tx.ExecuteAsync($"delete from programmes.members where roster_id={rosterId}", ct);
        await tx.ExecuteAsync($"insert into programmes.members select {rosterId},unnest({tokens}::int[])", ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }
    internal static async Task<IResult> SessionAsync(int gender, int rosterId, SessionInput input, NpgsqlDataSource db, CancellationToken ct)
    {
        if (input.Date == default) return Invalid("Choose a session date.");
        await using var tx = await db.BeginAsync(ct);
        if (await LockAsync(tx, gender, rosterId, ct) is null) return Missing();
        var count = await tx.ScalarAsync<int>($"select count(*)::int from programmes.sessions where roster_id={rosterId}", ct);
        if (count >= AttendanceWorkbook.MaxSessions) return Invalid("This roster already has 50 sessions.");
        var id = await tx.ScalarAsync<int>($"insert into programmes.sessions(roster_id,held_on) values({rosterId},{input.Date}) returning id", ct);
        var copied = await tx.ExecuteAsync($"insert into programmes.attendance(session_id,token) select {id},m.token from programmes.members m where m.roster_id={rosterId} and exists(select 1 from membership.v_members v where v.token=m.token and v.gender::text={gender}::text)", ct);
        if (copied == 0) return Invalid("Add eligible members before scheduling a session.");
        var total = await tx.ScalarAsync<int>($"select count(distinct a.token)::int from programmes.attendance a join programmes.sessions s on s.id=a.session_id where s.roster_id={rosterId}", ct);
        if (total > AttendanceWorkbook.MaxMembers) return Invalid("Start a new roster for this session. The workbook holds 1,000 distinct members.");
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }
    internal static async Task<IResult> DetailsAsync(int gender, int rosterId, NpgsqlDataSource db, CancellationToken ct)
    {
        await using var tx = await db.BeginAsync(ct);
        if (await LockAsync(tx, gender, rosterId, ct) is null) return Missing();
        var members = await tx.ListAsync($"select distinct on(m.token) m.token,coalesce(v.name::text,m.token::text) as name,'' as code from programmes.members m join membership.v_members v on v.token=m.token and v.gender::text={gender}::text where m.roster_id={rosterId} order by m.token,v.user_id", Member, ct);
        return Results.Json(new RosterDetails(members, await SessionsAsync(tx, rosterId, ct)), ProgrammeJson.Default.RosterDetails);
    }
    internal static Task<List<AttendanceSession>> SessionsAsync(DbTx tx, int rosterId, CancellationToken ct) =>
        tx.ListAsync($"select id,held_on from programmes.sessions where roster_id={rosterId} order by held_on,id", r => new AttendanceSession(r.Int("id"), r.Date("held_on")), ct);

    internal static async Task<IResult> HistoryAsync(int gender, int token, NpgsqlDataSource db, CancellationToken ct)
    {
        var rows = await db.ListAsync($"""
            select p.name as programme,r.name as roster,s.held_on,a.mark from programmes.attendance a
            join programmes.sessions s on s.id=a.session_id join programmes.rosters r on r.id=s.roster_id
            join programmes.programmes p on p.id=r.programme_id where p.gender={gender} and a.token={token} and a.mark is not null
            order by s.held_on desc,s.id desc
            """, r => new HistoryItem(r.Text("programme"), r.Text("roster"), r.Date("held_on"), (AttendanceMark)r.Int("mark")), ct);
        return Results.Json(rows, ProgrammeJson.Default.ListHistoryItem);
    }
}
