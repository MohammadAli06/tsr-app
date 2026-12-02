using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Membership.Api.Migrations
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
                create view membership.v_link_blockers as
                select child_token as token, null::int as user_id, 'user_guardians.child_token'::citext as source from membership.user_guardians
                union all
                select parent_token, null::int, 'user_guardians.parent_token'::citext from membership.user_guardians where parent_token is not null
                union all
                select token, null::int, 'student_interests.token'::citext from membership.student_interests
                union all
                select token, null::int, 'class_registrations_languages.token'::citext from membership.class_registrations_languages where token is not null
                union all
                select token_no, null::int, 'students.token_no'::citext from membership.students;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view membership.v_link_blockers;");
        }
    }
}
