using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Classes.Api.Migrations
{
    /// <inheritdoc />
    public partial class StudentClaims : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "student_claims",
                schema: "classes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code = table.Column<string>(type: "citext", maxLength: 32, nullable: false),
                    extra_token = table.Column<int>(type: "integer", nullable: false),
                    created_by = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "citext", maxLength: 9, nullable: false, defaultValue: "valid"),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    claimed_by_token = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_student_claims", x => x.id);
                    table.CheckConstraint("ck_student_claims_code_length", "char_length(\"code\") <= 32");
                    table.CheckConstraint("ck_student_claims_status", "status in ('valid', 'used', 'cancelled', 'waiting')");
                    table.CheckConstraint("ck_student_claims_status_length", "char_length(\"status\") <= 9");
                });

            migrationBuilder.CreateIndex(
                name: "idx_student_claims_extra",
                schema: "classes",
                table: "student_claims",
                column: "extra_token");

            migrationBuilder.CreateIndex(
                name: "uq_student_claims_code",
                schema: "classes",
                table: "student_claims",
                column: "code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "student_claims",
                schema: "classes");
        }
    }
}
