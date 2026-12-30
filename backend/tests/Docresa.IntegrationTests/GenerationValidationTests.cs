extern alias BatchWorker;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Docresa.Infrastructure.Storage;
using Docresa.Api.Controllers;
using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using WorkerBatchPublicationService = BatchWorker::Docresa.Worker.BatchPublicationService;

namespace Docresa.IntegrationTests;

public sealed class GenerationValidationTests
{
    [Fact]
    public async Task Validation_checks_all_selected_rows_and_stable_id_bindings_without_creating_a_batch()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IExceptionHandler>();
                services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
            }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"generation-{Guid.NewGuid():N}@example.test";
        using (var register = await SendAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(register.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.Created or HttpStatusCode.OK, await register.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        var variableId = Guid.NewGuid();
        var columnId = Guid.NewGuid();
        using var createDocument = await SendAsync(client, "/api/v1/documents", new CreateDocumentRequest("کارت", 210, 297, "#ffffff"), csrf);
        Assert.Equal(HttpStatusCode.Created, createDocument.StatusCode);
        var document = await createDocument.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(document);
        var design = JsonDocument.Parse(Design(variableId)).RootElement;
        using var saveDocument = await SendAsync(client, $"/api/v1/documents/{document.Id}/revisions",
            new SaveDocumentRevisionRequest(Guid.NewGuid(), design), csrf, document.ETag);
        Assert.Equal(HttpStatusCode.OK, saveDocument.StatusCode);
        var savedDocument = await saveDocument.Content.ReadFromJsonAsync<DocumentSaveResponse>();
        Assert.NotNull(savedDocument);

        using var createDataset = await SendAsync(client, "/api/v1/datasets", new CreateDatasetRequest("گیرندگان"), csrf);
        Assert.Equal(HttpStatusCode.Created, createDataset.StatusCode);
        var dataset = await createDataset.Content.ReadFromJsonAsync<DatasetResponse>();
        Assert.NotNull(dataset);
        using var data = JsonDocument.Parse(Dataset(columnId));
        using var saveDataset = await SendAsync(client, $"/api/v1/datasets/{dataset.Id}/revisions",
            new SaveDatasetRevisionRequest(Guid.NewGuid(), data.RootElement), csrf, dataset.ETag);
        Assert.Equal(HttpStatusCode.OK, saveDataset.StatusCode);
        var savedDataset = await saveDataset.Content.ReadFromJsonAsync<DatasetSaveResponse>();
        Assert.NotNull(savedDataset);

        var request = new
        {
            documentRevisionId = savedDocument.RevisionId,
            datasetRevisionId = savedDataset.RevisionId,
            rowSelection = new { kind = "all" },
            bindings = new[] { new { variableId, source = "column", columnId } },
            output = new { format = "pdf", dpi = (int?)null, jpegBackground = (string?)null, filenameColumnId = (string?)null },
            acknowledgedWarningCodes = Array.Empty<string>()
        };
        using var response = await SendAsync(client, "/api/v1/generation/validate", request, csrf);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var validation = await response.Content.ReadFromJsonAsync<GenerationValidationResponse>();
        Assert.NotNull(validation);
        Assert.False(validation.CanGenerate);
        Assert.Equal(2, validation.SelectedRows);
        Assert.Contains(validation.Diagnostics, item => item.Code == "missing_required_value" && item.RowIndex == 1 && item.VariableId == variableId);
        Assert.Contains("unused_column", validation.WarningCodes);

        using var selected = await SendAsync(client, "/api/v1/generation/validate", new
        {
            documentRevisionId = savedDocument.RevisionId,
            datasetRevisionId = savedDataset.RevisionId,
            rowSelection = new { kind = "indices", indices = new[] { 0 } },
            bindings = request.bindings,
            output = request.output,
            acknowledgedWarningCodes = Array.Empty<string>()
        }, csrf);
        var selectedValidation = await selected.Content.ReadFromJsonAsync<GenerationValidationResponse>();
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        Assert.True(selectedValidation?.CanGenerate);
        Assert.Equal(1, selectedValidation?.ValidRows);

        var filenameOutput = new
        {
            format = "pdf", dpi = (int?)null, jpegBackground = (string?)null, filenameColumnId = (string?)null,
            filenameTemplate = new[] { new FilenameTemplatePartV1("گواهی ", null), new FilenameTemplatePartV1(null, variableId) }
        };
        using (var invalidTemplate = await SendAsync(client, "/api/v1/generation/validate", new
        {
            documentRevisionId = savedDocument.RevisionId, datasetRevisionId = savedDataset.RevisionId,
            rowSelection = new { kind = "indices", indices = new[] { 0 } }, bindings = request.bindings,
            output = new { format = "pdf", dpi = (int?)null, jpegBackground = (string?)null, filenameColumnId = (string?)null,
                filenameTemplate = new[] { new FilenameTemplatePartV1(null, Guid.NewGuid()) } },
            acknowledgedWarningCodes = Array.Empty<string>()
        }, csrf))
        {
            var invalid = await invalidTemplate.Content.ReadFromJsonAsync<GenerationValidationResponse>();
            Assert.False(invalid?.CanGenerate);
            Assert.Contains(invalid!.Diagnostics, item => item.Code == "invalid_output_options");
        }

        var batchRequest = new
        {
            documentRevisionId = savedDocument.RevisionId,
            datasetRevisionId = savedDataset.RevisionId,
            rowSelection = new { kind = "indices", indices = new[] { 0 } },
            bindings = request.bindings,
            output = filenameOutput,
            acknowledgedWarningCodes = new[] { "unused_column" }
        };
        using (var missingAcknowledgement = await SendBatchAsync(client, new
        {
            documentRevisionId = savedDocument.RevisionId,
            datasetRevisionId = savedDataset.RevisionId,
            rowSelection = new { kind = "indices", indices = new[] { 0 } },
            bindings = request.bindings,
            output = request.output,
            acknowledgedWarningCodes = Array.Empty<string>()
        }, csrf, Guid.NewGuid().ToString("D")))
            Assert.Equal(HttpStatusCode.UnprocessableEntity, missingAcknowledgement.StatusCode);
        using (var workerScope = factory.Services.CreateScope())
        {
            var workerDatabase = workerScope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            var configured = workerScope.ServiceProvider.GetRequiredService<DocresaOptions>();
            workerDatabase.WorkerHeartbeats.Add(new WorkerHeartbeat
            {
                WorkerId = $"generation-capable-{Guid.NewGuid():N}", ReleaseVersion = "integration-test",
                ConfigVersion = configured.ConfigVersion, HealthCode = "healthy", GenerationHealthCode = "healthy",
                LastHeartbeatAt = DateTimeOffset.UtcNow
            });
            await workerDatabase.SaveChangesAsync();
        }
        var key = Guid.NewGuid().ToString("D");
        var submissions = await Task.WhenAll(
            SendBatchAsync(client, batchRequest, csrf, key),
            SendBatchAsync(client, batchRequest, csrf, key));
        Assert.Contains(submissions.Select(response => response.StatusCode), status => status == HttpStatusCode.Accepted);
        Assert.Contains(submissions.Select(response => response.StatusCode), status => status == HttpStatusCode.OK);
        var submitted = await Task.WhenAll(submissions.Select(response => response.Content.ReadFromJsonAsync<BatchSubmissionResponse>()));
        Assert.NotNull(submitted[0]);
        Assert.NotNull(submitted[1]);
        var submittedBatch = submitted[0]!;
        var duplicateBatch = submitted[1]!;
        var createdBatchId = submittedBatch.Id;
        Assert.Equal(createdBatchId, duplicateBatch.Id);
        Assert.Equal(1, submittedBatch.RequestedCount);
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<DocresaDbContext>();
        var staleLeaseExpiry = DateTimeOffset.UtcNow.AddSeconds(-1);
        await database.Batches.Where(row => row.Id == createdBatchId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.RendererReleaseId, "integration-renderer")
                .SetProperty(row => row.LeaseExpiresAt,
                    row => row.Status == "running" ? staleLeaseExpiry : (DateTimeOffset?)null)
                .SetProperty(row => row.AcquisitionCount,
                    row => row.Status == "running" ? 0 : row.AcquisitionCount));
        foreach (var submissionResponse in submissions) submissionResponse.Dispose();

        using (var reused = await SendBatchAsync(client, new
        {
            documentRevisionId = savedDocument.RevisionId,
            datasetRevisionId = savedDataset.RevisionId,
            rowSelection = new { kind = "indices", indices = new[] { 1 } },
            bindings = request.bindings,
            output = request.output,
            acknowledgedWarningCodes = new[] { "unused_column" }
        }, csrf, key))
            Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);

        using (var competing = await SendBatchAsync(client, batchRequest, csrf, Guid.NewGuid().ToString("D")))
            Assert.Equal(HttpStatusCode.TooManyRequests, competing.StatusCode);

        var createdBatch = await database.Batches.SingleAsync(row => row.Id == createdBatchId);
        Assert.Equal(1, await database.Batches.CountAsync(row => row.Id == createdBatch.Id));
        Assert.Equal(1, await database.BatchSubmissions.CountAsync(row => row.BatchId == createdBatch.Id));
        Assert.Equal(1, await database.BatchItems.CountAsync(row => row.BatchId == createdBatch.Id));
        var options = scope.ServiceProvider.GetRequiredService<DocresaOptions>();
        var usage = await database.UserStorageUsages.SingleAsync(row => row.OwnerId == createdBatch.OwnerId);
        Assert.Equal((long)options.Limits.MaxArtifactMiB * 1024 * 1024, usage.ReservedBytes);
        var batchItem = await database.BatchItems.SingleAsync(row => row.BatchId == createdBatch.Id);
        Assert.Equal("گواهی_آناهیتا_0001.pdf", batchItem.OutputName);
        Assert.Contains(createdBatch.Status, new[] { "queued", "running" });
        Assert.Equal("integration-renderer", createdBatch.RendererReleaseId);
        Assert.Equal("docresa-fonts-1", createdBatch.FontReleaseId);
        async Task<BatchLease?> CompetingClaimAsync(string workerId)
        {
            using var workerScope = factory.Services.CreateScope();
            var workerDatabase = workerScope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            return await new BatchLeaseService(workerDatabase).ClaimNextAsync(workerId, "integration-renderer", "docresa-fonts-1",
                TimeSpan.FromSeconds(60), CancellationToken.None);
        }
        var competingClaims = await Task.WhenAll(CompetingClaimAsync("integration-worker-1"), CompetingClaimAsync("integration-worker-racer"));
        var firstLease = Assert.IsType<BatchLease>(Assert.Single(competingClaims, lease => lease is not null));
        Assert.Null(Assert.Single(competingClaims, lease => lease is null));
        Assert.NotNull(firstLease);
        Assert.Equal(createdBatch.Id, firstLease.BatchId);
        var batchLeases = new BatchLeaseService(database);
        var item = await database.BatchItems.SingleAsync(row => row.BatchId == createdBatch.Id);
        Assert.True(await batchLeases.BeginItemAsync(createdBatch.Id, firstLease.LeaseToken, item.Id, CancellationToken.None));
        var privateFiles = scope.ServiceProvider.GetRequiredService<IPrivateFileStore>();
        var abandonedRenderedBytes = Encoding.UTF8.GetBytes("rendered before worker interruption");
        var abandonedRenderedOutput = await privateFiles.StageAsync(new MemoryStream(abandonedRenderedBytes), PrivateStorageArea.BatchScratch,
            createdBatch.OwnerId, item.Id, 1024);
        await database.Batches.Where(row => row.OwnerId == createdBatch.OwnerId && row.Id == createdBatch.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.LeaseExpiresAt, DateTimeOffset.UtcNow.AddSeconds(-1)));
        database.Entry(createdBatch).State = EntityState.Detached;
        var recoveredLease = await batchLeases.ClaimNextAsync("integration-worker-2", "integration-renderer", "docresa-fonts-1",
            TimeSpan.FromSeconds(60), CancellationToken.None);
        Assert.NotNull(recoveredLease);
        Assert.NotEqual(firstLease.LeaseToken, recoveredLease.LeaseToken);
        Assert.False(await batchLeases.CompleteItemAsync(createdBatch.Id, firstLease.LeaseToken, item.Id,
            abandonedRenderedOutput.Value, abandonedRenderedBytes.LongLength,
            Convert.ToHexStringLower(SHA256.HashData(abandonedRenderedBytes)), CancellationToken.None));
        await privateFiles.RemoveAsync(abandonedRenderedOutput);
        Assert.True(await batchLeases.BeginItemAsync(createdBatch.Id, recoveredLease.LeaseToken, item.Id, CancellationToken.None));
        using var unavailableArtifact = await client.GetAsync($"/api/v1/batches/{createdBatch.Id:D}/artifact");
        Assert.Equal(HttpStatusCode.NotFound, unavailableArtifact.StatusCode);
        var renderedBytes = Encoding.UTF8.GetBytes("verified row output");
        var stagedOutput = await privateFiles.StageAsync(new MemoryStream(renderedBytes), PrivateStorageArea.BatchScratch,
            createdBatch.OwnerId, item.Id, 1024);
        var checksum = Convert.ToHexStringLower(SHA256.HashData(renderedBytes));
        Assert.True(await batchLeases.CompleteItemAsync(createdBatch.Id, recoveredLease.LeaseToken, item.Id,
            stagedOutput.Value, renderedBytes.LongLength, checksum, CancellationToken.None));
        var promoteFailureStore = new RecordingPromotionFileStore(privateFiles, failPromotion: true);
        await Assert.ThrowsAsync<IOException>(() => new WorkerBatchPublicationService(database, promoteFailureStore, options)
            .PublishAsync(recoveredLease, CancellationToken.None));
        Assert.NotNull(promoteFailureStore.LastStagedKey);
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await privateFiles.OpenReadAsync(promoteFailureStore.LastStagedKey!.Value));
        Assert.False(await database.Artifacts.AnyAsync(row => row.BatchId == createdBatch.Id));
        var publishFailureStore = new RecordingPromotionFileStore(privateFiles);
        var functionName = $"reject_artifact_{Guid.NewGuid():N}";
        var triggerName = $"reject_artifact_insert_{Guid.NewGuid():N}";
#pragma warning disable EF1002 // DDL identifiers are generated only from Guid's lowercase hexadecimal N format.
        await database.Database.ExecuteSqlRawAsync($"CREATE FUNCTION \"{functionName}\"() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected publication commit failure'; END; $$");
        await database.Database.ExecuteSqlRawAsync($"CREATE TRIGGER \"{triggerName}\" BEFORE INSERT ON \"Artifact\" FOR EACH ROW EXECUTE FUNCTION \"{functionName}\"()");
#pragma warning restore EF1002
        var injectedFailure = await Assert.ThrowsAsync<DbUpdateException>(() => new WorkerBatchPublicationService(database, publishFailureStore, options)
            .PublishAsync(recoveredLease, CancellationToken.None));
        Assert.IsType<PostgresException>(injectedFailure.InnerException);
        Assert.False(await database.Artifacts.AnyAsync(row => row.BatchId == createdBatch.Id));
        Assert.NotNull(publishFailureStore.LastPromotedKey);
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await privateFiles.OpenReadAsync(publishFailureStore.LastPromotedKey!.Value));
#pragma warning disable EF1002 // DDL identifiers are the same generated lowercase hexadecimal values.
        await database.Database.ExecuteSqlRawAsync($"DROP TRIGGER \"{triggerName}\" ON \"Artifact\"");
        await database.Database.ExecuteSqlRawAsync($"DROP FUNCTION \"{functionName}\"()");
#pragma warning restore EF1002
        database.ChangeTracker.Clear();
        await database.Batches.Where(row => row.OwnerId == createdBatch.OwnerId && row.Id == createdBatch.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.LeaseExpiresAt, DateTimeOffset.UtcNow.AddSeconds(-1)));
        var staleLeaseStore = new RecordingPromotionFileStore(privateFiles);
        Assert.False(await new WorkerBatchPublicationService(database, staleLeaseStore, options)
            .PublishAsync(recoveredLease, CancellationToken.None));
        Assert.NotNull(staleLeaseStore.LastPromotedKey);
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await privateFiles.OpenReadAsync(staleLeaseStore.LastPromotedKey!.Value));
        database.ChangeTracker.Clear();
        var retryLease = await batchLeases.ClaimNextAsync("integration-worker-3", "integration-renderer", "docresa-fonts-1",
            TimeSpan.FromSeconds(60), CancellationToken.None);
        Assert.NotNull(retryLease);
        Assert.True(await new WorkerBatchPublicationService(database, privateFiles, options)
            .PublishAsync(retryLease, CancellationToken.None));
        var artifact = await database.Artifacts.SingleAsync(row => row.BatchId == createdBatch.Id);
        Assert.Equal("application/zip", artifact.MediaType);
        Assert.Equal(0, (await database.UserStorageUsages.SingleAsync(row => row.OwnerId == createdBatch.OwnerId)).ReservedBytes);
        using (var download = await client.GetAsync($"/api/v1/batches/{createdBatch.Id:D}/artifact"))
        {
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal("application/zip", download.Content.Headers.ContentType?.MediaType);
            var archiveBytes = await download.Content.ReadAsByteArrayAsync();
            using var archiveStream = new MemoryStream(archiveBytes);
            using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read);
            Assert.Contains(archive.Entries, entry => entry.FullName == "گواهی_آناهیتا_0001.pdf");
            var manifestEntry = Assert.Single(archive.Entries, entry => entry.FullName == "_docresa_manifest.json");
            using var manifestStream = manifestEntry.Open();
            using var manifest = await JsonDocument.ParseAsync(manifestStream);
            Assert.Equal(1, manifest.RootElement.GetProperty("succeededCount").GetInt32());
        }
        using var otherClient = factory.CreateClient();
        var otherCsrf = await BootstrapAsync(otherClient);
        var otherEmail = $"generation-other-{Guid.NewGuid():N}@example.test";
        using (var registerOther = await SendAsync(otherClient, "/auth/register",
            new RegisterRequest(otherEmail, "InitialPassword123", "آزمایش دوم", "/workspace"), otherCsrf))
            Assert.True(registerOther.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.Created or HttpStatusCode.OK,
                await registerOther.Content.ReadAsStringAsync());
        otherCsrf = await BootstrapAsync(otherClient);
        using (var loginOther = await SendAsync(otherClient, "/auth/login",
            new LoginRequest(otherEmail, "InitialPassword123", "/workspace"), otherCsrf))
            Assert.Equal(HttpStatusCode.OK, loginOther.StatusCode);
        using var crossOwnerDownload = await otherClient.GetAsync($"/api/v1/batches/{createdBatch.Id:D}/artifact");
        Assert.Equal(HttpStatusCode.NotFound, crossOwnerDownload.StatusCode);
        using (var rerunSetup = await client.GetAsync($"/api/v1/batches/{createdBatch.Id:D}/rerun-setup"))
        {
            Assert.True(rerunSetup.StatusCode == HttpStatusCode.OK, await rerunSetup.Content.ReadAsStringAsync());
            var setup = await rerunSetup.Content.ReadFromJsonAsync<BatchRerunSetupResponse>();
            Assert.Equal(createdBatch.DocumentRevisionId, setup?.DocumentRevisionId);
            Assert.Equal(createdBatch.DatasetRevisionId, setup?.DatasetRevisionId);
            Assert.Equal(new[] { 0 }, setup?.SelectedRows);
            Assert.Equal("pdf", setup?.Output.Format);
            Assert.Equal(filenameOutput.filenameTemplate, setup?.Output.FilenameTemplate);
        }
        artifact.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        await database.SaveChangesAsync();
        using (var expiredDownload = await client.GetAsync($"/api/v1/batches/{createdBatch.Id:D}/artifact"))
            Assert.Equal(HttpStatusCode.Gone, expiredDownload.StatusCode);

        using var secondSubmission = await SendBatchAsync(client, batchRequest, csrf, Guid.NewGuid().ToString("D"));
        Assert.Equal(HttpStatusCode.Accepted, secondSubmission.StatusCode);
        var secondBatch = await secondSubmission.Content.ReadFromJsonAsync<BatchSubmissionResponse>();
        Assert.NotNull(secondBatch);
        using (var status = await client.GetAsync($"/api/v1/batches/{secondBatch.Id:D}"))
        {
            Assert.Equal(HttpStatusCode.OK, status.StatusCode);
            var snapshot = await status.Content.ReadFromJsonAsync<BatchStatusResponse>();
            Assert.Equal("queued", snapshot?.Status);
            Assert.Equal(1, snapshot?.PendingCount);
        }
        using (var canceled = await SendAsync(client, $"/api/v1/batches/{secondBatch.Id:D}/cancel", new { }, csrf))
        {
            Assert.Equal(HttpStatusCode.OK, canceled.StatusCode);
            var snapshot = (await canceled.Content.ReadFromJsonAsync<BatchStatusResponse>())!;
            if (snapshot.Status == "running") Assert.True(snapshot.CancellationRequested);
            for (var attempt = 0; (snapshot.Status is "queued" or "running") && attempt < 120; attempt++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250));
                using var refreshed = await client.GetAsync($"/api/v1/batches/{secondBatch.Id:D}");
                snapshot = (await refreshed.Content.ReadFromJsonAsync<BatchStatusResponse>())!;
            }
            Assert.Contains(snapshot.Status, new[] { "canceled", "partially_completed" });
            Assert.Equal(1, snapshot.SucceededCount + snapshot.CanceledCount + snapshot.FailedCount);
        }
        Assert.Equal(0, (await database.UserStorageUsages.SingleAsync(row => row.OwnerId == createdBatch.OwnerId)).ReservedBytes);
        using (var itemList = await client.GetAsync($"/api/v1/batches/{secondBatch.Id:D}/items"))
        {
            Assert.Equal(HttpStatusCode.OK, itemList.StatusCode);
            var canceledItems = await itemList.Content.ReadFromJsonAsync<BatchItemResponse[]>();
            Assert.Contains(Assert.Single(canceledItems!).Status, new[] { "canceled", "succeeded" });
        }
        using var batchList = await client.GetAsync("/api/v1/batches?limit=10");
        Assert.Equal(HttpStatusCode.OK, batchList.StatusCode);
        Assert.Contains((await batchList.Content.ReadFromJsonAsync<BatchStatusResponse[]>())!, row => row.Id == secondBatch.Id);

        using var thirdSubmission = await SendBatchAsync(client, batchRequest, csrf, Guid.NewGuid().ToString("D"));
        var thirdBatch = await thirdSubmission.Content.ReadFromJsonAsync<BatchSubmissionResponse>();
        Assert.NotNull(thirdBatch);
        BatchLease runningLease;
        using (var claimScope = factory.Services.CreateScope())
        {
            var claimDb = claimScope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            runningLease = (await new BatchLeaseService(claimDb).ClaimNextAsync("integration-worker-cancel", "renderer-v1",
                "docresa-fonts-1", TimeSpan.FromSeconds(60), CancellationToken.None))!;
            Assert.Equal(thirdBatch.Id, runningLease.BatchId);
        }
        using (var cancellation = await SendAsync(client, $"/api/v1/batches/{thirdBatch.Id:D}/cancel", new { }, csrf))
        {
            Assert.Equal(HttpStatusCode.OK, cancellation.StatusCode);
            Assert.True((await cancellation.Content.ReadFromJsonAsync<BatchStatusResponse>())?.CancellationRequested);
        }
        using (var finalizeScope = factory.Services.CreateScope())
        {
            var finalizeDb = finalizeScope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            var finalizeFiles = finalizeScope.ServiceProvider.GetRequiredService<IPrivateFileStore>();
            var configured = finalizeScope.ServiceProvider.GetRequiredService<DocresaOptions>();
            Assert.True(await new WorkerBatchPublicationService(finalizeDb, finalizeFiles, configured)
                .PublishAsync(runningLease, CancellationToken.None));
            Assert.Equal("canceled", (await finalizeDb.Batches.SingleAsync(row => row.Id == thirdBatch.Id)).Status);
            Assert.Equal(0, (await finalizeDb.UserStorageUsages.SingleAsync(row => row.OwnerId == createdBatch.OwnerId)).ReservedBytes);
        }

        using var partialSubmission = await SendBatchAsync(client, batchRequest, csrf, Guid.NewGuid().ToString("D"));
        var partialBatch = await partialSubmission.Content.ReadFromJsonAsync<BatchSubmissionResponse>();
        Assert.NotNull(partialBatch);
        using (var partialScope = factory.Services.CreateScope())
        {
            var partialDb = partialScope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            var partialFiles = partialScope.ServiceProvider.GetRequiredService<IPrivateFileStore>();
            var configured = partialScope.ServiceProvider.GetRequiredService<DocresaOptions>();
            var batchRow = await partialDb.Batches.SingleAsync(row => row.Id == partialBatch.Id);
            batchRow.RequestedCount = 2;
            batchRow.SelectedRowsJson = "[0,1]";
            var failedItem = new BatchItem
            {
                Id = Guid.NewGuid(), OwnerId = batchRow.OwnerId, BatchId = batchRow.Id, RowIndex = 1,
                OutputName = "row_0002.pdf", Status = "failed", ErrorCode = "missing_required_value",
                CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
            };
            partialDb.BatchItems.Add(failedItem);
            await partialDb.SaveChangesAsync();
            var leases = new BatchLeaseService(partialDb);
            var lease = (await leases.ClaimNextAsync("integration-worker-partial", "renderer-v1", "docresa-fonts-1",
                TimeSpan.FromSeconds(60), CancellationToken.None))!;
            var successfulItem = await partialDb.BatchItems.SingleAsync(row => row.BatchId == partialBatch.Id && row.RowIndex == 0);
            Assert.True(await leases.BeginItemAsync(lease.BatchId, lease.LeaseToken, successfulItem.Id, CancellationToken.None));
            var bytes = Encoding.UTF8.GetBytes("partial batch successful row");
            var stagedKey = await partialFiles.StageAsync(new MemoryStream(bytes), PrivateStorageArea.BatchScratch, batchRow.OwnerId,
                successfulItem.Id, 1024);
            Assert.True(await leases.CompleteItemAsync(lease.BatchId, lease.LeaseToken, successfulItem.Id, stagedKey.Value,
                bytes.LongLength, Convert.ToHexStringLower(SHA256.HashData(bytes)), CancellationToken.None));
            Assert.True(await new WorkerBatchPublicationService(partialDb, partialFiles, configured).PublishAsync(lease, CancellationToken.None));
            var final = await partialDb.Batches.AsNoTracking().SingleAsync(row => row.Id == partialBatch.Id);
            Assert.Equal("partially_completed", final.Status);
            Assert.Equal(1, final.SucceededCount);
            Assert.Equal(1, final.FailedCount);
            Assert.True(await partialDb.Artifacts.AnyAsync(row => row.BatchId == partialBatch.Id));
        }

        using var failedSubmission = await SendBatchAsync(client, batchRequest, csrf, Guid.NewGuid().ToString("D"));
        var failedBatch = await failedSubmission.Content.ReadFromJsonAsync<BatchSubmissionResponse>();
        Assert.NotNull(failedBatch);
        using (var failedScope = factory.Services.CreateScope())
        {
            var failedDb = failedScope.ServiceProvider.GetRequiredService<DocresaDbContext>();
            var failedFiles = failedScope.ServiceProvider.GetRequiredService<IPrivateFileStore>();
            var configured = failedScope.ServiceProvider.GetRequiredService<DocresaOptions>();
            var leases = new BatchLeaseService(failedDb);
            var lease = (await leases.ClaimNextAsync("integration-worker-all-failed", "renderer-v1", "docresa-fonts-1",
                TimeSpan.FromSeconds(60), CancellationToken.None))!;
            var failedItem = await failedDb.BatchItems.SingleAsync(row => row.BatchId == failedBatch.Id);
            Assert.True(await leases.BeginItemAsync(lease.BatchId, lease.LeaseToken, failedItem.Id, CancellationToken.None));
            Assert.True(await leases.FailItemAsync(lease.BatchId, lease.LeaseToken, failedItem.Id, "missing_required_value", false,
                CancellationToken.None));
            Assert.True(await new WorkerBatchPublicationService(failedDb, failedFiles, configured).PublishAsync(lease, CancellationToken.None));
            var final = await failedDb.Batches.AsNoTracking().SingleAsync(row => row.Id == failedBatch.Id);
            Assert.Equal("failed", final.Status);
            Assert.Equal(1, final.FailedCount);
            Assert.False(await failedDb.Artifacts.AnyAsync(row => row.BatchId == failedBatch.Id));
            Assert.Equal(0, (await failedDb.UserStorageUsages.SingleAsync(row => row.OwnerId == final.OwnerId)).ReservedBytes);
        }

        var terminalBatch = await database.Batches.SingleAsync(row => row.Id == thirdBatch.Id);
        terminalBatch.RetainUntil = DateTimeOffset.UtcNow.AddDays(-1);
        terminalBatch.ReservedBytes = 23;
        var usageToReconcile = await database.UserStorageUsages.SingleAsync(row => row.OwnerId == createdBatch.OwnerId);
        usageToReconcile.ReservedBytes = 23;
        usageToReconcile.UsedBytes = 987654;
        var oldestDocumentRevision = new DocumentRevision
        {
            Id = Guid.NewGuid(), OwnerId = createdBatch.OwnerId, DocumentId = document.Id, RevisionNumber = 90,
            DesignJson = "{}", SerializedBytes = 2, ContentChecksum = new string('a', 64), CreatedAt = DateTimeOffset.UtcNow.AddDays(-30)
        };
        var newestDocumentRevision = new DocumentRevision
        {
            Id = Guid.NewGuid(), OwnerId = createdBatch.OwnerId, DocumentId = document.Id, RevisionNumber = 91,
            DesignJson = "{}", SerializedBytes = 2, ContentChecksum = new string('b', 64), CreatedAt = DateTimeOffset.UtcNow.AddDays(-20)
        };
        var oldestDatasetRevision = new DatasetRevision
        {
            Id = Guid.NewGuid(), OwnerId = createdBatch.OwnerId, DatasetId = dataset.Id, RevisionNumber = 90,
            DataJson = "{}", SerializedBytes = 2, ContentChecksum = new string('c', 64), CreatedAt = DateTimeOffset.UtcNow.AddDays(-30)
        };
        var newestDatasetRevision = new DatasetRevision
        {
            Id = Guid.NewGuid(), OwnerId = createdBatch.OwnerId, DatasetId = dataset.Id, RevisionNumber = 91,
            DataJson = "{}", SerializedBytes = 2, ContentChecksum = new string('d', 64), CreatedAt = DateTimeOffset.UtcNow.AddDays(-20)
        };
        database.DocumentRevisions.AddRange(oldestDocumentRevision, newestDocumentRevision);
        database.DatasetRevisions.AddRange(oldestDatasetRevision, newestDatasetRevision);
        await database.SaveChangesAsync();
        options.Retention.KeepRecentUnpinnedRevisions = 1;
        using (var cleanupScope = factory.Services.CreateScope())
        {
            var services = cleanupScope.ServiceProvider;
            var cleanup = new Docresa.Api.Services.AccountPurgeService(services.GetRequiredService<IServiceScopeFactory>(),
                services.GetRequiredService<DocresaOptions>(),
                services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Docresa.Api.Services.AccountPurgeService>>());
            await cleanup.RunOnceAsync(CancellationToken.None);
        }
        database.ChangeTracker.Clear();
        Assert.False(await database.Batches.AnyAsync(row => row.Id == thirdBatch.Id));
        var remainingArtifactBytes = await database.Artifacts.AsNoTracking().Where(row => row.OwnerId == createdBatch.OwnerId
            && row.DeletedAt == null).SumAsync(row => (long?)row.ByteSize) ?? 0;
        var reconciled = await database.UserStorageUsages.AsNoTracking().SingleAsync(row => row.OwnerId == createdBatch.OwnerId);
        Assert.Equal(remainingArtifactBytes, reconciled.UsedBytes);
        Assert.Equal(0, reconciled.ReservedBytes);
        Assert.False(await database.DocumentRevisions.AnyAsync(row => row.Id == oldestDocumentRevision.Id));
        Assert.True(await database.DocumentRevisions.AnyAsync(row => row.Id == newestDocumentRevision.Id));
        Assert.False(await database.DatasetRevisions.AnyAsync(row => row.Id == oldestDatasetRevision.Id));
        Assert.True(await database.DatasetRevisions.AnyAsync(row => row.Id == newestDatasetRevision.Id));
        var expiredArtifact = await database.Artifacts.AsNoTracking().SingleAsync(row => row.BatchId == createdBatch.Id);
        Assert.NotNull(expiredArtifact.DeletedAt);
        await Assert.ThrowsAsync<FileNotFoundException>(async () => await privateFiles.OpenReadAsync(new PrivateFileKey(expiredArtifact.StorageKey)));
        using var cleanedDownload = await client.GetAsync($"/api/v1/batches/{createdBatch.Id:D}/artifact");
        Assert.Equal(HttpStatusCode.Gone, cleanedDownload.StatusCode);
    }

    private static string Design(Guid variableId) => JsonSerializer.Serialize(new
    {
        schemaVersion = 1,
        page = new { width = 210, height = 297, unit = "mm", background = new { kind = "color", color = "#ffffff" } },
        elements = new[] { new
        {
            kind = "text", id = Guid.NewGuid(), name = "نام", visible = true, locked = false, opacity = 1,
            width = 100, height = 24, transform = new[] { 1, 0, 0, 1, 0, 0 },
            segments = new[] { new { kind = "variable", variableId } }, fontId = "vazirmatn", fontSize = 18,
            fontWeight = 400, color = "#000000", alignment = "start", direction = "rtl", lineHeight = 1.2, wrap = "word", overflow = "error"
        } },
        variables = new[] { new { id = variableId, key = "name", label = "نام", required = true, defaultValue = (string?)null } },
        guides = Array.Empty<object>()
    });

    private static string Dataset(Guid columnId) => JsonSerializer.Serialize(new
    {
        schemaVersion = 1,
        columns = new[] { new { id = columnId, header = "name" }, new { id = Guid.NewGuid(), header = "unused" } },
        rows = new[] { new[] { "آناهیتا", "x" }, new[] { "", "y" } }
    });

    private sealed class RecordingPromotionFileStore(IPrivateFileStore inner, bool failPromotion = false) : IPrivateFileStore
    {
        public PrivateFileKey? LastStagedKey { get; private set; }
        public PrivateFileKey? LastPromotedKey { get; private set; }

        public Task<PrivateFileKey> StageAsync(Stream source, PrivateStorageArea area, Guid ownerId, Guid resourceId,
            long maximumBytes, CancellationToken cancellationToken = default) =>
            inner.StageAsync(source, area, ownerId, resourceId, maximumBytes, cancellationToken);

        public async Task<(PrivateFileKey Key, Stream Stream)> CreateStagedWriteAsync(Guid ownerId, Guid resourceId,
            long maximumBytes, CancellationToken cancellationToken = default)
        {
            var target = await inner.CreateStagedWriteAsync(ownerId, resourceId, maximumBytes, cancellationToken);
            LastStagedKey = target.Key;
            return target;
        }

        public Task<Stream> OpenReadAsync(PrivateFileKey key, CancellationToken cancellationToken = default) =>
            inner.OpenReadAsync(key, cancellationToken);

        public async Task<PrivateFileKey> PromoteAsync(PrivateFileKey stagedKey, PrivateStorageArea destination,
            CancellationToken cancellationToken = default)
        {
            if (failPromotion) throw new IOException("injected artifact promotion failure");
            LastPromotedKey = await inner.PromoteAsync(stagedKey, destination, cancellationToken);
            return LastPromotedKey.Value;
        }

        public Task RemoveAsync(PrivateFileKey key, CancellationToken cancellationToken = default) => inner.RemoveAsync(key, cancellationToken);
        public Task<long> GetSizeAsync(PrivateFileKey key, CancellationToken cancellationToken = default) => inner.GetSizeAsync(key, cancellationToken);
        public long GetAvailableBytes(PrivateStorageArea area) => inner.GetAvailableBytes(area);
        public Task<bool> CheckWritableAsync(CancellationToken cancellationToken = default) => inner.CheckWritableAsync(cancellationToken);
    }

    private static async Task<string> BootstrapAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/auth/csrf");
        return (await response.Content.ReadFromJsonAsync<CsrfBootstrapResponse>())!.RequestToken;
    }

    private static async Task<HttpResponseMessage> SendBatchAsync<T>(HttpClient client, T value, string csrf, string idempotencyKey)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/batches") { Content = JsonContent.Create(value) };
        request.Headers.Add("Origin", "https://docresa.example");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendAsync<T>(HttpClient client, string path, T value, string csrf, string? etag = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(value) };
        request.Headers.Add("Origin", "https://docresa.example");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        if (etag is not null) request.Headers.TryAddWithoutValidation("If-Match", etag);
        return await client.SendAsync(request);
    }
}
