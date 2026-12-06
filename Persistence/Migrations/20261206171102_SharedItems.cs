using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SharedItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SharedItems",
                columns: table => new
                {
                    Token = table.Column<string>(type: "text", nullable: false),
                    LearningItemId = table.Column<string>(type: "text", nullable: false),
                    DateCreated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CoverImage = table.Column<byte[]>(type: "bytea", nullable: true),
                    CoverMimeType = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SharedItems", x => x.Token);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SharedItems_LearningItemId",
                table: "SharedItems",
                column: "LearningItemId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SharedItems");
        }
    }
}
