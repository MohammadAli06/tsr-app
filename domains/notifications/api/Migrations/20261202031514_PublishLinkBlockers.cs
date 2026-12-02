using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Notifications.Api.Migrations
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
                create view notifications.v_link_blockers as
                select token, null::int as user_id, 'user_devices.token'::citext as source from notifications.user_devices
                union all
                select null::int, user_id, 'member_event_settings.user_id'::citext from notifications.member_event_settings;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view notifications.v_link_blockers;");
        }
    }
}
