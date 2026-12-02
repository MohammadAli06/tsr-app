using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Identity.Api.Migrations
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
                create view identity.v_link_blockers as
                select token, null::int as user_id, 'account_deletion_requests.token'::citext as source
                from identity.account_deletion_requests where token is not null;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view identity.v_link_blockers;");
        }
    }
}
