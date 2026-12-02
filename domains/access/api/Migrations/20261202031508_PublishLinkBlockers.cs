using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    // Published for classes (the extra-student link, issue 169): one row per record that makes PHP refuse with unmovable_records, whatever its state.
    // A view is a contract, change one with its readers.
    /// <inheritdoc />
    public partial class PublishLinkBlockers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                create view access.v_link_blockers as
                select token, null::int as user_id, 'class_access_rules.token'::citext as source from access.class_access_rules
                union all
                select null::int, user_id, 'user_permissions.user_id'::citext from access.user_permissions;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view access.v_link_blockers;");
        }
    }
}
