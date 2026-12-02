using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Identity.Api.Migrations
{
    /// <inheritdoc />
    public partial class PublishTokenAliases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Published for classes (part 3 of issue 169): an old number's member, and whether a member ever signed in. A view is a contract, change one with its readers.
            migrationBuilder.Sql(
                """
                create view identity.v_token_aliases as select old_token, member_token from identity.token_aliases;
                create or replace view identity.v_users as
                select id, token, email, createdon as created_on,
                       (firebase_uid is not null and firebase_uid <> '') as has_firebase_link,
                       (lastlogin is not null) as has_signed_in
                from identity.users;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // has_signed_in stays on v_users: membership.v_members is built on it, so the view cannot be dropped, and create or replace cannot remove a column. The extra column breaks no reader.
            migrationBuilder.Sql("drop view identity.v_token_aliases;");
        }
    }
}
