using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    // Published for classes (the extra-student link, issue 169): the blocker view (one row per record that makes PHP refuse with
    // unmovable_records, whatever its state), the quizzes a member holds anything for with the numbers PHP's preview shows, and the quiz name.
    // A view is a contract, change one with its readers.
    /// <inheritdoc />
    public partial class PublishLinkBlockers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                create view assessment.v_link_blockers as
                select null::int as token, userid as user_id, 'quiz_registrations.userid'::citext as source from assessment.quiz_registrations where userid is not null
                union all
                select null::int, userid, 'quiz_responses.userid'::citext from assessment.quiz_responses where userid is not null;
                """);
            migrationBuilder.Sql(
                """
                create view assessment.v_quiz_takings as
                select t.quiz_id, t.token, coalesce(r.answered, 0) as answered, coalesce(r.correct, 0) as correct, s.submitted_at
                from (select spot_quiz_id as quiz_id, token from assessment.spot_quiz_submissions
                      union
                      select spot_quiz_id, token from assessment.spot_quiz_responses) t
                left join (select spot_quiz_id, token, count(*)::int as answered,
                                  sum(case when is_correct = 1 then 1 else 0 end)::int as correct
                           from assessment.spot_quiz_responses group by spot_quiz_id, token) r
                  on r.spot_quiz_id = t.quiz_id and r.token = t.token
                left join (select spot_quiz_id, token, max(created_at) as submitted_at
                           from assessment.spot_quiz_submissions group by spot_quiz_id, token) s
                  on s.spot_quiz_id = t.quiz_id and s.token = t.token;
                """);
            migrationBuilder.Sql(
                """
                create or replace view assessment.v_quizzes as
                select q.id as quiz_id, q.class_id, q.topic as topic, q.published_at,
                       (select count(*) from assessment.spot_quiz_questions qq where qq.spot_quiz_id = q.id)::int as max_marks,
                       q.name
                from assessment.spot_quizzes q;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view assessment.v_quiz_takings;");
            migrationBuilder.Sql("drop view assessment.v_link_blockers;");
            migrationBuilder.Sql("drop view assessment.v_quizzes;");
            migrationBuilder.Sql(
                """
                create view assessment.v_quizzes as
                select q.id as quiz_id, q.class_id, q.topic as topic, q.published_at,
                       (select count(*) from assessment.spot_quiz_questions qq where qq.spot_quiz_id = q.id)::int as max_marks
                from assessment.spot_quizzes q;
                """);
        }
    }
}
