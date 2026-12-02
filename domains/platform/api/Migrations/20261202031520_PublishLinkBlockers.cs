using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Platform.Api.Migrations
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
                create view platform.v_link_blockers as
                select null::int as token, user_id, 'feedback.user_id'::citext as source from platform.feedback where user_id is not null;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view platform.v_link_blockers;");
        }
    }
}
