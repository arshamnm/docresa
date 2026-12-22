using Docresa.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class DocumentPersistenceTests
{
    [Fact]
    public async Task Deferred_current_revision_and_composite_ownership_constraints_are_enforced()
    {
        var connectionString = Environment.GetEnvironmentVariable("DOCRESA_TEST_CONNECTION_STRING");
        Assert.False(string.IsNullOrWhiteSpace(connectionString),
            "Set DOCRESA_TEST_CONNECTION_STRING to an isolated PostgreSQL 17 database before running integration tests.");
        var schema = $"docresa_documents_{Guid.NewGuid():N}";
        var admin = new NpgsqlConnectionStringBuilder(connectionString!);
        await using (var connection = new NpgsqlConnection(admin.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE SCHEMA \"{schema}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        try
        {
            var scopedConnection = new NpgsqlConnectionStringBuilder(connectionString!) { SearchPath = schema }.ConnectionString;
            var options = new DbContextOptionsBuilder<DocresaDbContext>().UseNpgsql(scopedConnection).Options;
            await using var database = new DocresaDbContext(options);
            await database.Database.MigrateAsync();

            var ownerId = Guid.NewGuid();
            var otherOwnerId = Guid.NewGuid();
            database.Users.AddRange(User(ownerId, "owner@example.test"), User(otherOwnerId, "other@example.test"));
            await database.SaveChangesAsync();

            var documentId = Guid.NewGuid();
            var revisionId = Guid.NewGuid();
            var assetId = Guid.NewGuid();
            await using (var transaction = await database.Database.BeginTransactionAsync())
            {
                database.Documents.Add(new Document
                {
                    Id = documentId,
                    OwnerId = ownerId,
                    Title = "آزمون",
                    CurrentRevisionId = revisionId,
                    Version = 1,
                    CreatedAt = DateTimeOffset.UtcNow,
                    UpdatedAt = DateTimeOffset.UtcNow
                });
                await database.SaveChangesAsync();
                database.DocumentRevisions.Add(new DocumentRevision
                {
                    Id = revisionId,
                    OwnerId = ownerId,
                    DocumentId = documentId,
                    RevisionNumber = 1,
                    SchemaVersion = "1",
                    DesignJson = "{}",
                    SerializedBytes = 2,
                    ContentChecksum = new string('a', 64),
                    CreatedAt = DateTimeOffset.UtcNow
                });
                database.Assets.Add(new Asset
                {
                    Id = assetId,
                    OwnerId = ownerId,
                    StorageKey = Guid.NewGuid().ToString("N"),
                    MediaType = "image/png",
                    ByteSize = 8,
                    Checksum = new string('b', 64),
                    State = "ready",
                    CreatedAt = DateTimeOffset.UtcNow
                });
                await database.SaveChangesAsync();
                database.DocumentRevisionAssets.Add(new DocumentRevisionAsset
                {
                    OwnerId = ownerId,
                    DocumentId = documentId,
                    RevisionId = revisionId,
                    AssetId = assetId
                });
                await database.SaveChangesAsync();
                await transaction.CommitAsync();
            }

            var ownership = new DocumentOwnershipService(database);
            Assert.NotNull(await ownership.FindActiveDocumentAsync(ownerId, documentId));
            Assert.NotNull(await ownership.FindRevisionAsync(ownerId, documentId, revisionId));
            Assert.NotNull(await ownership.FindAssetAsync(ownerId, assetId));
            Assert.Null(await ownership.FindActiveDocumentAsync(otherOwnerId, documentId));
            Assert.Null(await ownership.FindRevisionAsync(otherOwnerId, documentId, revisionId));
            Assert.Null(await ownership.FindAssetAsync(otherOwnerId, assetId));

            await using var invalid = new DocresaDbContext(options);
            invalid.DocumentRevisionAssets.Add(new DocumentRevisionAsset
            {
                OwnerId = otherOwnerId,
                DocumentId = documentId,
                RevisionId = revisionId,
                AssetId = assetId
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => invalid.SaveChangesAsync());
        }
        finally
        {
            await using var connection = new NpgsqlConnection(admin.ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE", connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    private static AppUser User(Guid id, string email) => new()
    {
        Id = id,
        UserName = email,
        NormalizedUserName = email.ToUpperInvariant(),
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        DisplayName = "Test",
        AccountState = "active",
        CreatedAt = DateTimeOffset.UtcNow
    };
}
