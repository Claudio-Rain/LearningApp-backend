using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SyncChangeTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "LearningItems",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "clock_timestamp()");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "ExcludedItems",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "clock_timestamp()");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "Collections",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "clock_timestamp()");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "Categories",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "clock_timestamp()");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "CardProgress",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "clock_timestamp()");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "AttemptLogs",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "clock_timestamp()");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "AppSettings",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "clock_timestamp()");

            migrationBuilder.CreateTable(
                name: "Deletions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TableName = table.Column<string>(type: "text", nullable: false),
                    RowId = table.Column<string>(type: "text", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Deletions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LearningItems_UpdatedAt",
                table: "LearningItems",
                column: "UpdatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ExcludedItems_UpdatedAt",
                table: "ExcludedItems",
                column: "UpdatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Collections_UpdatedAt",
                table: "Collections",
                column: "UpdatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Categories_UpdatedAt",
                table: "Categories",
                column: "UpdatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_CardProgress_UpdatedAt",
                table: "CardProgress",
                column: "UpdatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_AttemptLogs_UpdatedAt",
                table: "AttemptLogs",
                column: "UpdatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_AppSettings_UpdatedAt",
                table: "AppSettings",
                column: "UpdatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Deletions_DeletedAt",
                table: "Deletions",
                column: "DeletedAt");

            // Triggers, not EF: rows are also written by ExecuteDelete and by the
            // content tool's psql scripts, which EF never sees.
            // clock_timestamp() rather than now() (the transaction's start), so
            // the stamp is as close as it can be to when the change becomes visible.
            migrationBuilder.Sql("""
                CREATE FUNCTION sync_touch() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    NEW."UpdatedAt" := clock_timestamp();
                    RETURN NEW;
                END $$;

                -- TG_ARGV[0]: the row's key column ("Id", or "Key" for AppSettings).
                CREATE FUNCTION sync_log_delete() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    INSERT INTO "Deletions" ("TableName", "RowId")
                    VALUES (TG_TABLE_NAME, to_jsonb(OLD) ->> TG_ARGV[0]);
                    RETURN OLD;
                END $$;
                """);
            foreach (var (table, key) in SyncedTables)
            {
                migrationBuilder.Sql($"""
                    CREATE TRIGGER sync_touch BEFORE INSERT OR UPDATE ON "{table}"
                        FOR EACH ROW EXECUTE FUNCTION sync_touch();
                    CREATE TRIGGER sync_log_delete AFTER DELETE ON "{table}"
                        FOR EACH ROW EXECUTE FUNCTION sync_log_delete('{key}');
                    """);
            }
        }

        private static readonly (string Table, string Key)[] SyncedTables =
        [
            ("Categories", "Id"), ("Collections", "Id"), ("LearningItems", "Id"), ("CardProgress", "Id"),
            ("AttemptLogs", "Id"), ("ExcludedItems", "Id"), ("AppSettings", "Key"),
        ];

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (table, _) in SyncedTables)
            {
                migrationBuilder.Sql($"""
                    DROP TRIGGER sync_touch ON "{table}";
                    DROP TRIGGER sync_log_delete ON "{table}";
                    """);
            }
            migrationBuilder.Sql("DROP FUNCTION sync_touch(); DROP FUNCTION sync_log_delete();");

            migrationBuilder.DropTable(
                name: "Deletions");

            migrationBuilder.DropIndex(
                name: "IX_LearningItems_UpdatedAt",
                table: "LearningItems");

            migrationBuilder.DropIndex(
                name: "IX_ExcludedItems_UpdatedAt",
                table: "ExcludedItems");

            migrationBuilder.DropIndex(
                name: "IX_Collections_UpdatedAt",
                table: "Collections");

            migrationBuilder.DropIndex(
                name: "IX_Categories_UpdatedAt",
                table: "Categories");

            migrationBuilder.DropIndex(
                name: "IX_CardProgress_UpdatedAt",
                table: "CardProgress");

            migrationBuilder.DropIndex(
                name: "IX_AttemptLogs_UpdatedAt",
                table: "AttemptLogs");

            migrationBuilder.DropIndex(
                name: "IX_AppSettings_UpdatedAt",
                table: "AppSettings");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "LearningItems");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "ExcludedItems");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Collections");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "CardProgress");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "AttemptLogs");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "AppSettings");
        }
    }
}
