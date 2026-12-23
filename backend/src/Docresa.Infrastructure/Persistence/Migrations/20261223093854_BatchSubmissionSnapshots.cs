using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Docresa.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BatchSubmissionSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DatasetNameSnapshot",
                table: "Batch",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "DocumentTitleSnapshot",
                table: "Batch",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "ReservedBytes",
                table: "Batch",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Batch_Reservation",
                table: "Batch",
                sql: "\"ReservedBytes\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Batch_Reservation",
                table: "Batch");

            migrationBuilder.DropColumn(
                name: "DatasetNameSnapshot",
                table: "Batch");

            migrationBuilder.DropColumn(
                name: "DocumentTitleSnapshot",
                table: "Batch");

            migrationBuilder.DropColumn(
                name: "ReservedBytes",
                table: "Batch");
        }
    }
}
