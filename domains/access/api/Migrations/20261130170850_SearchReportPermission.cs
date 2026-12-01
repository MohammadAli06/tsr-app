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
                insert into access.permissions (name, description) values ('search-report:read:all', 'Read the search report');
                insert into access.role_permissions (roleid, permission) values (1, 'search-report:read:all');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                delete from access.role_permissions where roleid = 1 and permission = 'search-report:read:all';
                delete from access.permissions where name = 'search-report:read:all';
                """);
        }
    }
}
