using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Docresa.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BatchesAndArtifacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GenerationHealthCode",
                table: "WorkerHeartbeat",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "not_started");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_DocumentRevision_OwnerId_Id",
                table: "DocumentRevision",
                columns: new[] { "OwnerId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_DatasetRevision_OwnerId_Id",
                table: "DatasetRevision",
                columns: new[] { "OwnerId", "Id" });

            migrationBuilder.CreateTable(
                name: "Batch",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    DatasetRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    SelectedRowsJson = table.Column<string>(type: "jsonb", nullable: false),
                    BindingsJson = table.Column<string>(type: "jsonb", nullable: false),
                    OutputOptionsJson = table.Column<string>(type: "jsonb", nullable: false),
                    FontReleaseId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RendererReleaseId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RequestedCount = table.Column<int>(type: "integer", nullable: false),
                    SucceededCount = table.Column<int>(type: "integer", nullable: false),
                    FailedCount = table.Column<int>(type: "integer", nullable: false),
                    CanceledCount = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CancelRequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TerminalErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    LeaseToken = table.Column<Guid>(type: "uuid", nullable: true),
                    LeaseOwner = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    LeaseExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AcquisitionCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RetainUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Batch", x => x.Id);
                    table.UniqueConstraint("AK_Batch_OwnerId_Id", x => new { x.OwnerId, x.Id });
                    table.CheckConstraint("CK_Batch_Counts", "\"RequestedCount\" >= 0 AND \"SucceededCount\" >= 0 AND \"FailedCount\" >= 0 AND \"CanceledCount\" >= 0 AND \"SucceededCount\" + \"FailedCount\" + \"CanceledCount\" <= \"RequestedCount\"");
                    table.CheckConstraint("CK_Batch_Lease", "(\"Status\" = 'running' AND \"LeaseToken\" IS NOT NULL AND \"LeaseOwner\" IS NOT NULL AND \"LeaseExpiresAt\" IS NOT NULL) OR (\"Status\" <> 'running' AND \"LeaseToken\" IS NULL AND \"LeaseOwner\" IS NULL AND \"LeaseExpiresAt\" IS NULL)");
                    table.CheckConstraint("CK_Batch_State", "\"Status\" IN ('queued', 'running', 'completed', 'partially_completed', 'failed', 'canceled')");
                    table.CheckConstraint("CK_Batch_Version", "\"Version\" > 0 AND \"AcquisitionCount\" >= 0");
                    table.ForeignKey(
                        name: "FK_Batch_AspNetUsers_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Batch_DatasetRevision_OwnerId_DatasetRevisionId",
                        columns: x => new { x.OwnerId, x.DatasetRevisionId },
                        principalTable: "DatasetRevision",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Batch_DocumentRevision_OwnerId_DocumentRevisionId",
                        columns: x => new { x.OwnerId, x.DocumentRevisionId },
                        principalTable: "DocumentRevision",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Artifact",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    StorageKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    MediaType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ByteSize = table.Column<long>(type: "bigint", nullable: false),
                    Checksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Artifact", x => x.Id);
                    table.UniqueConstraint("AK_Artifact_OwnerId_Id", x => new { x.OwnerId, x.Id });
                    table.CheckConstraint("CK_Artifact_ByteSize", "\"ByteSize\" > 0");
                    table.CheckConstraint("CK_Artifact_Checksum", "\"Checksum\" ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("CK_Artifact_MediaType", "\"MediaType\" = 'application/zip'");
                    table.ForeignKey(
                        name: "FK_Artifact_Batch_OwnerId_BatchId",
                        columns: x => new { x.OwnerId, x.BatchId },
                        principalTable: "Batch",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BatchItem",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    RowIndex = table.Column<int>(type: "integer", nullable: false),
                    OutputName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    AttemptCount = table.Column<int>(type: "integer", nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    TemporaryOutputKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ByteSize = table.Column<long>(type: "bigint", nullable: true),
                    Checksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BatchItem", x => x.Id);
                    table.UniqueConstraint("AK_BatchItem_OwnerId_Id", x => new { x.OwnerId, x.Id });
                    table.CheckConstraint("CK_BatchItem_Checksum", "\"Checksum\" IS NULL OR \"Checksum\" ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("CK_BatchItem_Counts", "\"RowIndex\" >= 0 AND \"AttemptCount\" >= 0 AND (\"ByteSize\" IS NULL OR \"ByteSize\" > 0)");
                    table.CheckConstraint("CK_BatchItem_State", "\"Status\" IN ('pending', 'running', 'succeeded', 'failed', 'canceled')");
                    table.ForeignKey(
                        name: "FK_BatchItem_Batch_OwnerId_BatchId",
                        columns: x => new { x.OwnerId, x.BatchId },
                        principalTable: "Batch",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BatchSubmission",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    IdempotencyKey = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    PayloadFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BatchSubmission", x => x.Id);
                    table.CheckConstraint("CK_BatchSubmission_Fingerprint", "\"PayloadFingerprint\" ~ '^[0-9a-f]{64}$'");
                    table.ForeignKey(
                        name: "FK_BatchSubmission_AspNetUsers_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BatchSubmission_Batch_OwnerId_BatchId",
                        columns: x => new { x.OwnerId, x.BatchId },
                        principalTable: "Batch",
                        principalColumns: new[] { "OwnerId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkerHeartbeat_GenerationHealthCode",
                table: "WorkerHeartbeat",
                sql: "length(\"GenerationHealthCode\") BETWEEN 1 AND 64");

            migrationBuilder.CreateIndex(
                name: "IX_Artifact_BatchId",
                table: "Artifact",
                column: "BatchId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Artifact_ExpiresAt_DeletedAt",
                table: "Artifact",
                columns: new[] { "ExpiresAt", "DeletedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Artifact_OwnerId_BatchId",
                table: "Artifact",
                columns: new[] { "OwnerId", "BatchId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Artifact_StorageKey",
                table: "Artifact",
                column: "StorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Batch_OneActivePerOwner",
                table: "Batch",
                column: "OwnerId",
                unique: true,
                filter: "\"Status\" IN ('queued', 'running')");

            migrationBuilder.CreateIndex(
                name: "IX_Batch_OwnerId_DatasetRevisionId",
                table: "Batch",
                columns: new[] { "OwnerId", "DatasetRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Batch_OwnerId_DocumentRevisionId",
                table: "Batch",
                columns: new[] { "OwnerId", "DocumentRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Batch_OwnerId_UpdatedAt",
                table: "Batch",
                columns: new[] { "OwnerId", "UpdatedAt" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_Batch_Status_LeaseExpiresAt_CreatedAt",
                table: "Batch",
                columns: new[] { "Status", "LeaseExpiresAt", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_BatchItem_BatchId_OutputName",
                table: "BatchItem",
                columns: new[] { "BatchId", "OutputName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BatchItem_BatchId_RowIndex",
                table: "BatchItem",
                columns: new[] { "BatchId", "RowIndex" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BatchItem_BatchId_Status",
                table: "BatchItem",
                columns: new[] { "BatchId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_BatchItem_OwnerId_BatchId",
                table: "BatchItem",
                columns: new[] { "OwnerId", "BatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_BatchSubmission_BatchId",
                table: "BatchSubmission",
                column: "BatchId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BatchSubmission_OwnerId_BatchId",
                table: "BatchSubmission",
                columns: new[] { "OwnerId", "BatchId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BatchSubmission_OwnerId_IdempotencyKey",
                table: "BatchSubmission",
                columns: new[] { "OwnerId", "IdempotencyKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Artifact");

            migrationBuilder.DropTable(
                name: "BatchItem");

            migrationBuilder.DropTable(
                name: "BatchSubmission");

            migrationBuilder.DropTable(
                name: "Batch");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkerHeartbeat_GenerationHealthCode",
                table: "WorkerHeartbeat");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_DocumentRevision_OwnerId_Id",
                table: "DocumentRevision");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_DatasetRevision_OwnerId_Id",
                table: "DatasetRevision");

            migrationBuilder.DropColumn(
                name: "GenerationHealthCode",
                table: "WorkerHeartbeat");
        }
    }
}
