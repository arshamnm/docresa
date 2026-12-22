using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Docresa.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase1AccountsDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Asset",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    StorageKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    MediaType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ByteSize = table.Column<long>(type: "bigint", nullable: false),
                    Checksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Width = table.Column<int>(type: "integer", nullable: true),
                    Height = table.Column<int>(type: "integer", nullable: true),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Asset", x => x.Id);
                    table.UniqueConstraint("AK_Asset_OwnerId_Id", x => new { x.OwnerId, x.Id });
                    table.CheckConstraint("CK_Asset_ByteSize", "\"ByteSize\" > 0");
                    table.CheckConstraint("CK_Asset_Checksum", "\"Checksum\" ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("CK_Asset_Dimensions", "(\"Width\" IS NULL AND \"Height\" IS NULL) OR (\"Width\" > 0 AND \"Height\" > 0)");
                    table.CheckConstraint("CK_Asset_State", "\"State\" IN ('staging', 'ready', 'deletion_pending')");
                    table.ForeignKey(
                        name: "FK_Asset_AspNetUsers_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserStorageUsage",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    UsedBytes = table.Column<long>(type: "bigint", nullable: false),
                    ReservedBytes = table.Column<long>(type: "bigint", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserStorageUsage", x => x.OwnerId);
                    table.CheckConstraint("CK_UserStorageUsage_Nonnegative", "\"UsedBytes\" >= 0 AND \"ReservedBytes\" >= 0");
                    table.CheckConstraint("CK_UserStorageUsage_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_UserStorageUsage_AspNetUsers_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Document",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CurrentRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Document", x => x.Id);
                    table.UniqueConstraint("AK_Document_OwnerId_Id", x => new { x.OwnerId, x.Id });
                    table.CheckConstraint("CK_Document_Title", "length(btrim(\"Title\")) BETWEEN 1 AND 200");
                    table.CheckConstraint("CK_Document_Version", "\"Version\" > 0");
                    table.ForeignKey(
                        name: "FK_Document_AspNetUsers_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DocumentRevision",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionNumber = table.Column<int>(type: "integer", nullable: false),
                    SchemaVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DesignJson = table.Column<string>(type: "jsonb", nullable: false),
                    SerializedBytes = table.Column<long>(type: "bigint", nullable: false),
                    ContentChecksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ClientSaveId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentRevision", x => x.Id);
                    table.UniqueConstraint("AK_DocumentRevision_OwnerId_DocumentId_Id", x => new { x.OwnerId, x.DocumentId, x.Id });
                    table.CheckConstraint("CK_DocumentRevision_Bytes", "\"SerializedBytes\" > 0");
                    table.CheckConstraint("CK_DocumentRevision_Checksum", "\"ContentChecksum\" ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("CK_DocumentRevision_Number", "\"RevisionNumber\" > 0");
                    table.ForeignKey(
                        name: "FK_DocumentRevision_Document_OwnerId_DocumentId",
                        columns: x => new { x.OwnerId, x.DocumentId },
                        principalTable: "Document",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DocumentRevisionAsset",
                columns: table => new
                {
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentRevisionAsset", x => new { x.OwnerId, x.DocumentId, x.RevisionId, x.AssetId });
                    table.ForeignKey(
                        name: "FK_DocumentRevisionAsset_Asset_OwnerId_AssetId",
                        columns: x => new { x.OwnerId, x.AssetId },
                        principalTable: "Asset",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocumentRevisionAsset_DocumentRevision_OwnerId_DocumentId_R~",
                        columns: x => new { x.OwnerId, x.DocumentId, x.RevisionId },
                        principalTable: "DocumentRevision",
                        principalColumns: new[] { "OwnerId", "DocumentId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Asset_OwnerId_CreatedAt",
                table: "Asset",
                columns: new[] { "OwnerId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Asset_StorageKey",
                table: "Asset",
                column: "StorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Document_Owner_Updated",
                table: "Document",
                columns: new[] { "OwnerId", "UpdatedAt" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_Document_OwnerId_Id_CurrentRevisionId",
                table: "Document",
                columns: new[] { "OwnerId", "Id", "CurrentRevisionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentRevision_DocumentId_ClientSaveId",
                table: "DocumentRevision",
                columns: new[] { "DocumentId", "ClientSaveId" },
                unique: true,
                filter: "\"ClientSaveId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentRevision_DocumentId_RevisionNumber",
                table: "DocumentRevision",
                columns: new[] { "DocumentId", "RevisionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentRevisionAsset_OwnerId_AssetId",
                table: "DocumentRevisionAsset",
                columns: new[] { "OwnerId", "AssetId" });

            migrationBuilder.Sql("""
                ALTER TABLE "Document"
                ADD CONSTRAINT "FK_Document_CurrentRevision"
                FOREIGN KEY ("OwnerId", "Id", "CurrentRevisionId")
                REFERENCES "DocumentRevision" ("OwnerId", "DocumentId", "Id")
                ON DELETE RESTRICT
                DEFERRABLE INITIALLY DEFERRED;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Document_CurrentRevision",
                table: "Document");

            migrationBuilder.DropTable(
                name: "DocumentRevisionAsset");

            migrationBuilder.DropTable(
                name: "UserStorageUsage");

            migrationBuilder.DropTable(
                name: "Asset");

            migrationBuilder.DropTable(
                name: "DocumentRevision");

            migrationBuilder.DropTable(
                name: "Document");
        }
    }
}
