using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class QuizSuperAdminRoleGrant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // PHP migration 2026_12_05_quiz_super_admin_role_grant: the super admin role (1), and no other, holds quiz admin and quiz reset.
            migrationBuilder.Sql(
                """
                insert into access.role_permissions (roleid, permission)
                select 1, p.name from access.permissions p
                where p.name in ('quiz:admin:all', 'quiz:reset:all')
                  and not exists (select 1 from access.role_permissions r where r.roleid = 1 and r.permission = p.name);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("delete from access.role_permissions where roleid = 1 and permission in ('quiz:admin:all', 'quiz:reset:all');");
        }
    }
}
