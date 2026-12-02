using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Identity.Api.Migrations
{
    /// <inheritdoc />
    public partial class PublishCompletedDeletions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Published for platform (the feedback review shows a completed deletion as "Former member"); a view is a contract, change one with its readers.
            migrationBuilder.Sql(
                """
                create view identity.v_completed_deletions as
                select distinct token from identity.account_deletion_requests where status::text = 'completed';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view identity.v_completed_deletions;");
        }
    }
}
