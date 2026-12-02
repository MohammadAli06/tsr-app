using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class LinkAndDesktopAppPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // PHP's five link and desktop-app migrations as one; the texts are PHP's, letter for letter.
            migrationBuilder.Sql(
                """
                insert into access.permissions (name, description) values
                  ('students:link:all', 'Link an extra student to an existing member, moving their class records'),
                  ('students:link:gender', 'Link an extra student to a member of own gender, moving their class records'),
                  ('students:link:assigned', 'Link an extra student to a member of the gender of the assigned classes, moving their class records'),
                  ('desktop-app:read:all', 'Desktop app page in the menu');
                insert into access.role_permissions (roleid, permission) values
                  (1, 'students:link:all'), (3, 'students:link:gender'), (4, 'students:link:gender'), (5, 'students:link:assigned'),
                  (1, 'desktop-app:read:all'), (3, 'desktop-app:read:all'), (4, 'desktop-app:read:all'), (5, 'desktop-app:read:all');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                delete from access.role_permissions where permission in ('students:link:all', 'students:link:gender', 'students:link:assigned', 'desktop-app:read:all');
                delete from access.permissions where name in ('students:link:all', 'students:link:gender', 'students:link:assigned', 'desktop-app:read:all');
                """);
        }
    }
}
