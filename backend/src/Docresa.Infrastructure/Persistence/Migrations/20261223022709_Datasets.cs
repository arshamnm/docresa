using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Docresa.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Datasets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Dataset",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SourceDocumentId = table.Column<Guid>(type: "uuid", nullable: true),
                    CurrentRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Dataset", x => x.Id);
                    table.UniqueConstraint("AK_Dataset_OwnerId_Id", x => new { x.OwnerId, x.Id });
                    table.CheckConstraint("CK_Dataset_Name", "length(btrim(\"Name\")) BETWEEN 1 AND 200");
                    table.CheckConstraint("CK_Dataset_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_Dataset_AspNetUsers_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Dataset_Document_Source",
                        columns: x => new { x.OwnerId, x.SourceDocumentId },
                        principalTable: "Document",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DatasetRevision",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    DatasetId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionNumber = table.Column<int>(type: "integer", nullable: false),
                    DatasetVersion = table.Column<long>(type: "bigint", nullable: false),
                    DataJson = table.Column<string>(type: "jsonb", nullable: false),
                    ColumnCount = table.Column<int>(type: "integer", nullable: false),
                    RowCount = table.Column<int>(type: "integer", nullable: false),
                    SerializedBytes = table.Column<long>(type: "bigint", nullable: false),
                    ContentChecksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ClientSaveId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DatasetRevision", x => x.Id);
                    table.UniqueConstraint("AK_DatasetRevision_OwnerId_DatasetId_Id", x => new { x.OwnerId, x.DatasetId, x.Id });
                    table.CheckConstraint("CK_DatasetRevision_Bytes", "\"SerializedBytes\" > 0");
                    table.CheckConstraint("CK_DatasetRevision_Checksum", "\"ContentChecksum\" ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("CK_DatasetRevision_Counts", "\"ColumnCount\" >= 0 AND \"RowCount\" >= 0");
                    table.CheckConstraint("CK_DatasetRevision_DatasetVersion", "\"DatasetVersion\" > 0");
                    table.CheckConstraint("CK_DatasetRevision_Number", "\"RevisionNumber\" > 0");
                    table.ForeignKey(
                        name: "FK_DatasetRevision_Dataset_OwnerId_DatasetId",
                        columns: x => new { x.OwnerId, x.DatasetId },
                        principalTable: "Dataset",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DatasetImport",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceAssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    MediaType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    SourceBytes = table.Column<long>(type: "bigint", nullable: false),
                    WorksheetDescriptorsJson = table.Column<string>(type: "jsonb", nullable: false),
                    SelectedWorksheetName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    SelectedDelimiter = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    ParsedDataJson = table.Column<string>(type: "jsonb", nullable: true),
                    ReportJson = table.Column<string>(type: "jsonb", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResultingDatasetId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResultingRevisionId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DatasetImport", x => x.Id);
                    table.UniqueConstraint("AK_DatasetImport_OwnerId_Id", x => new { x.OwnerId, x.Id });
                    table.CheckConstraint("CK_DatasetImport_SourceBytes", "\"SourceBytes\" > 0");
                    table.CheckConstraint("CK_DatasetImport_State", "\"State\" IN ('inspected', 'parsed', 'committed', 'canceled', 'failed')");
                    table.CheckConstraint("CK_DatasetImport_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_DatasetImport_AspNetUsers_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DatasetImport_Asset_OwnerId_SourceAssetId",
                        columns: x => new { x.OwnerId, x.SourceAssetId },
                        principalTable: "Asset",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DatasetImport_DatasetRevision_OwnerId_ResultingDatasetId_Re~",
                        columns: x => new { x.OwnerId, x.ResultingDatasetId, x.ResultingRevisionId },
                        principalTable: "DatasetRevision",
                        principalColumns: new[] { "OwnerId", "DatasetId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DatasetImport_Dataset_OwnerId_ResultingDatasetId",
                        columns: x => new { x.OwnerId, x.ResultingDatasetId },
                        principalTable: "Dataset",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Dataset_Owner_Updated",
                table: "Dataset",
                columns: new[] { "OwnerId", "UpdatedAt" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_Dataset_OwnerId_Id_CurrentRevisionId",
                table: "Dataset",
                columns: new[] { "OwnerId", "Id", "CurrentRevisionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Dataset_OwnerId_SourceDocumentId",
                table: "Dataset",
                columns: new[] { "OwnerId", "SourceDocumentId" });

            migrationBuilder.CreateIndex(
                name: "IX_DatasetImport_OwnerId_ResultingDatasetId_ResultingRevisionId",
                table: "DatasetImport",
                columns: new[] { "OwnerId", "ResultingDatasetId", "ResultingRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_DatasetImport_OwnerId_SourceAssetId",
                table: "DatasetImport",
                columns: new[] { "OwnerId", "SourceAssetId" });

            migrationBuilder.CreateIndex(
                name: "IX_DatasetImport_OwnerId_UpdatedAt",
                table: "DatasetImport",
                columns: new[] { "OwnerId", "UpdatedAt" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_DatasetImport_State_ExpiresAt_CreatedAt",
                table: "DatasetImport",
                columns: new[] { "State", "ExpiresAt", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DatasetRevision_DatasetId_ClientSaveId",
                table: "DatasetRevision",
                columns: new[] { "DatasetId", "ClientSaveId" },
                unique: true,
                filter: "\"ClientSaveId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DatasetRevision_DatasetId_RevisionNumber",
                table: "DatasetRevision",
                columns: new[] { "DatasetId", "RevisionNumber" },
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE "Dataset"
                ADD CONSTRAINT "FK_Dataset_CurrentRevision"
                FOREIGN KEY ("OwnerId", "Id", "CurrentRevisionId")
                REFERENCES "DatasetRevision" ("OwnerId", "DatasetId", "Id")
                ON DELETE RESTRICT
                DEFERRABLE INITIALLY DEFERRED;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Dataset_CurrentRevision",
                table: "Dataset");

            migrationBuilder.DropTable(
                name: "DatasetImport");

            migrationBuilder.DropTable(
                name: "DatasetRevision");

            migrationBuilder.DropTable(
                name: "Dataset");
        }
    }
}
