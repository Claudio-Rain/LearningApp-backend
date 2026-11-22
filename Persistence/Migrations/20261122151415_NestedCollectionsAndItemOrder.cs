using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NestedCollectionsAndItemOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "Position",
                table: "LearningItems",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Order",
                table: "Collections",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ParentId",
                table: "Collections",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Collections_ParentId",
                table: "Collections",
                column: "ParentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Collections_ParentId",
                table: "Collections");

            migrationBuilder.DropColumn(
                name: "Position",
                table: "LearningItems");

            migrationBuilder.DropColumn(
                name: "Order",
                table: "Collections");

            migrationBuilder.DropColumn(
                name: "ParentId",
                table: "Collections");
        }
    }
}
