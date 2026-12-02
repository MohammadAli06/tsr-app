using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    // Published for classes (the Student Matrix, issue 176): assessment.v_quizzes gains deactivated_at, last, so the matrix can leave deactivated quizzes out.
    // The earlier columns are unchanged and in order. A view is a contract, change one with its readers.
    /// <inheritdoc />
    public partial class QuizzesDeactivatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                create or replace view assessment.v_quizzes as
                select q.id as quiz_id, q.class_id, q.topic as topic, q.published_at,
                       (select count(*) from assessment.spot_quiz_questions qq where qq.spot_quiz_id = q.id)::int as max_marks,
                       q.name, q.deactivated_at
                from assessment.spot_quizzes q;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view assessment.v_quizzes;");
            migrationBuilder.Sql(
                """
                create view assessment.v_quizzes as
                select q.id as quiz_id, q.class_id, q.topic as topic, q.published_at,
                       (select count(*) from assessment.spot_quiz_questions qq where qq.spot_quiz_id = q.id)::int as max_marks,
                       q.name
                from assessment.spot_quizzes q;
                """);
        }
    }
}
