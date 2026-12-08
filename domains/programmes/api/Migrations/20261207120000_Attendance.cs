using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tsr.Programmes.Api.Migrations;

[DbContext(typeof(ProgrammesContext))]
[Migration("20261207120000_Attendance")]
public sealed class Attendance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        create schema if not exists programmes;
        create table programmes.programmes(id int generated always as identity primary key, name text not null, gender int not null check(gender in (1,2)));
        create table programmes.rosters(id int generated always as identity primary key, programme_id int not null references programmes.programmes, name text not null);
        create table programmes.members(roster_id int references programmes.rosters, token int, primary key(roster_id,token));
        create table programmes.sessions(id int generated always as identity primary key, roster_id int not null references programmes.rosters, held_on date not null);
        create table programmes.attendance(session_id int references programmes.sessions, token int, mark int check(mark between 0 and 2), primary key(session_id,token));
        create index attendance_member on programmes.attendance(token);
        create table programmes.previews(id uuid primary key, roster_id int not null references programmes.rosters, user_id int not null,
            expires timestamptz not null, rows jsonb not null, saved int);
        create index previews_expiry on programmes.previews(expires);
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        drop table programmes.previews, programmes.attendance, programmes.sessions, programmes.members, programmes.rosters, programmes.programmes;
        """);
}
