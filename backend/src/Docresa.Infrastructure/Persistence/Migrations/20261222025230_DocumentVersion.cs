using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Docresa.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DocumentVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DocumentVersion",
                table: "DocumentRevision",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DocumentRevision_DocumentVersion",
                table: "DocumentRevision",
                sql: "\"DocumentVersion\" > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DocumentRevision_DocumentVersion",
                table: "DocumentRevision");

            migrationBuilder.DropColumn(
                name: "DocumentVersion",
                table: "DocumentRevision");
        }
    }
}
