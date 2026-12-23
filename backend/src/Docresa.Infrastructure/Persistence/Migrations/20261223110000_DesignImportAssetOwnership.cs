using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Docresa.Infrastructure.Persistence.Migrations;

[DbContext(typeof(DocresaDbContext))]
[Migration("20261223110000_DesignImportAssetOwnership")]
public sealed class DesignImportAssetOwnership : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(name: "DesignImportId", table: "Asset", type: "uuid", nullable: true);
        migrationBuilder.CreateIndex(name: "IX_Asset_DesignImportId", table: "Asset", column: "DesignImportId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_Asset_DesignImportId", table: "Asset");
        migrationBuilder.DropColumn(name: "DesignImportId", table: "Asset");
    }
}
