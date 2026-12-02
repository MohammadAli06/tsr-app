using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Identity.Api.Migrations
{
    /// <inheritdoc />
    public partial class TrimFirebaseLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // PHP trims the uid before testing it (studentlink.php isExtraStudent): a sign-in identity of white space only is none. The list is PHP trim's, without NUL.
            migrationBuilder.Sql(
                """
                create or replace view identity.v_users as
                select id, token, email, createdon as created_on,
                       (btrim(coalesce(firebase_uid::text, ''), E' \t\n\r\x0B') <> '') as has_firebase_link,
                       (lastlogin is not null) as has_signed_in
                from identity.users;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                create or replace view identity.v_users as
                select id, token, email, createdon as created_on,
                       (firebase_uid is not null and firebase_uid <> '') as has_firebase_link,
                       (lastlogin is not null) as has_signed_in
                from identity.users;
                """);
        }
    }
}
