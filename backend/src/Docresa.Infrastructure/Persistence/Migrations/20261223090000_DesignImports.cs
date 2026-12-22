using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Docresa.Infrastructure.Persistence.Migrations;

[DbContext(typeof(DocresaDbContext))]
[Migration("20261223090000_DesignImports")]
public sealed class DesignImports : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
        name: "DesignImport",
        columns: table => new
        {
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
            SourceAssetId = table.Column<Guid>(type: "uuid", nullable: false),
            DetectedFormat = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
            State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
            NormalizedDraftJson = table.Column<string>(type: "jsonb", nullable: true),
            ReportJson = table.Column<string>(type: "jsonb", nullable: false),
            ResultingDocumentId = table.Column<Guid>(type: "uuid", nullable: true),
            ErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
            Version = table.Column<long>(type: "bigint", nullable: false),
            LeaseToken = table.Column<Guid>(type: "uuid", nullable: true),
            LeaseOwner = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
            LeaseExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
            AcquisitionCount = table.Column<int>(type: "integer", nullable: false),
            CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
            ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
        },
        constraints: table =>
        {
            table.PrimaryKey("PK_DesignImport", x => x.Id);
            table.UniqueConstraint("AK_DesignImport_OwnerId_Id", x => new { x.OwnerId, x.Id });
            table.CheckConstraint("CK_DesignImport_State", "\"State\" IN ('queued', 'running', 'needs_review', 'failed', 'committed', 'canceled')");
            table.CheckConstraint("CK_DesignImport_Version", "\"Version\" > 0 AND \"AcquisitionCount\" >= 0");
            table.CheckConstraint("CK_DesignImport_Lease", "(\"State\" = 'running' AND \"LeaseToken\" IS NOT NULL AND \"LeaseOwner\" IS NOT NULL AND \"LeaseExpiresAt\" IS NOT NULL) OR (\"State\" <> 'running' AND \"LeaseToken\" IS NULL AND \"LeaseOwner\" IS NULL AND \"LeaseExpiresAt\" IS NULL)");
            table.ForeignKey("FK_DesignImport_AspNetUsers_OwnerId", x => x.OwnerId, "AspNetUsers", "Id", onDelete: ReferentialAction.Restrict);
            table.ForeignKey("FK_DesignImport_Asset_OwnerId_SourceAssetId", x => new { x.OwnerId, x.SourceAssetId }, "Asset", new[] { "OwnerId", "Id" }, onDelete: ReferentialAction.Restrict);
            table.ForeignKey("FK_DesignImport_Document_OwnerId_ResultingDocumentId", x => new { x.OwnerId, x.ResultingDocumentId }, "Document", new[] { "OwnerId", "Id" }, onDelete: ReferentialAction.Restrict);
        });
        migrationBuilder.CreateIndex("IX_DesignImport_OwnerId_UpdatedAt", "DesignImport", new[] { "OwnerId", "UpdatedAt" }, descending: new[] { false, true });
        migrationBuilder.CreateIndex("IX_DesignImport_State_LeaseExpiresAt_CreatedAt", "DesignImport", new[] { "State", "LeaseExpiresAt", "CreatedAt" });
        migrationBuilder.CreateIndex("IX_DesignImport_OwnerId_SourceAssetId", "DesignImport", new[] { "OwnerId", "SourceAssetId" });
        migrationBuilder.CreateIndex("IX_DesignImport_OwnerId_ResultingDocumentId", "DesignImport", new[] { "OwnerId", "ResultingDocumentId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("DesignImport");
}
