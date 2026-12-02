using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Identity.Api.Migrations
{
    /// <inheritdoc />
    public partial class TokenAliases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "token_aliases",
                schema: "identity",
                columns: table => new
                {
                    old_token = table.Column<int>(type: "integer", nullable: false),
                    member_token = table.Column<int>(type: "integer", nullable: false),
                    linked_by = table.Column<int>(type: "integer", nullable: false),
                    linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_token_aliases", x => x.old_token);
                });

            migrationBuilder.CreateIndex(
                name: "idx_token_aliases_member",
                schema: "identity",
                table: "token_aliases",
                column: "member_token");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "token_aliases",
                schema: "identity");
        }
    }
}
