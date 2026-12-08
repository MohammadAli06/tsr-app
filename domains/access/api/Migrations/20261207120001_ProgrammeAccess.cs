using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tsr.Access.Api.Migrations;

[DbContext(typeof(AccessContext))]
[Migration("20261207120001_ProgrammeAccess")]
public sealed class ProgrammeAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        insert into access.permissions(name,description) values
        ('programme-attendance:record:all','Record attendance for every programme'),
        ('programme-attendance:record:gender','Record attendance for programmes in the assigned gender');
        insert into access.role_permissions(roleid,permission) values (1,'programme-attendance:record:all');
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        delete from access.role_permissions where permission like 'programme-attendance:record:%';
        delete from access.user_permissions where permission like 'programme-attendance:record:%';
        delete from access.permissions where name like 'programme-attendance:record:%';
        """);
}
