using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class SearchReportPermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                insert into access.permissions (name, description) values ('searchreport:read:all', 'Read the search report');
                insert into access.role_permissions (roleid, permission) values (1, 'searchreport:read:all');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                delete from access.role_permissions where roleid = 1 and permission = 'searchreport:read:all';
                delete from access.permissions where name = 'searchreport:read:all';
                """);
        }
    }
}
