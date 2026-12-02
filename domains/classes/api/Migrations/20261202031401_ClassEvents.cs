using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Classes.Api.Migrations
{
    /// <inheritdoc />
    public partial class ClassEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "class_events",
                schema: "classes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "citext", maxLength: 255, nullable: false),
                    start_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    registration_start_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    registration_end_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    disallowed_levels = table.Column<string>(type: "citext", maxLength: 100, nullable: true),
                    total = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    created_by = table.Column<int>(type: "integer", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<int>(type: "integer", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_class_events", x => x.id);
                    table.CheckConstraint("ck_class_events_disallowed_levels_length", "char_length(\"disallowed_levels\") <= 100");
                    table.CheckConstraint("ck_class_events_name_length", "char_length(\"name\") <= 255");
                });

            migrationBuilder.CreateTable(
                name: "class_events_registration",
                schema: "classes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    class_event_id = table.Column<int>(type: "integer", nullable: false),
                    class_id = table.Column<int>(type: "integer", nullable: false),
                    token = table.Column<int>(type: "integer", nullable: true),
                    name = table.Column<string>(type: "citext", maxLength: 255, nullable: true),
                    status = table.Column<string>(type: "citext", maxLength: 1, nullable: false, defaultValue: "A"),
                    completed = table.Column<int>(type: "integer", nullable: true),
                    completion_details = table.Column<string>(type: "citext", maxLength: 3000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    created_by = table.Column<int>(type: "integer", nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<int>(type: "integer", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_class_events_registration", x => x.id);
                    table.CheckConstraint("ck_class_events_registration_completion_details_length", "char_length(\"completion_details\") <= 3000");
                    table.CheckConstraint("ck_class_events_registration_name_length", "char_length(\"name\") <= 255");
                    table.CheckConstraint("ck_class_events_registration_status_length", "char_length(\"status\") <= 1");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "class_events",
                schema: "classes");

            migrationBuilder.DropTable(
                name: "class_events_registration",
                schema: "classes");
        }
    }
}
