using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Docresa.Worker.Rendering;
using Microsoft.Playwright;
using Xunit;
using Xunit.Abstractions;

namespace Docresa.RenderingTests;

[CollectionDefinition("Renderer benchmark", DisableParallelization = true)]
public sealed class RendererBenchmarkCollection { }

[Collection("Renderer benchmark")]
public sealed class RendererBenchmarkTests(ITestOutputHelper output)
{
    [RendererBenchmarkFact]
    public async Task MeasuresOneHundredAndFiveHundredCaptureCheckpointsForEveryFormat()
    {
        var apiBase = Environment.GetEnvironmentVariable("DOCRESA_BENCH_API") ?? "http://127.0.0.1:5080";
        using var api = new HttpClient { BaseAddress = new Uri(apiBase), Timeout = TimeSpan.FromSeconds(3) };
        var apiLatencies = new List<double>();
        using var stop = new CancellationTokenSource();
        var treeSampler = SampleProcessTreeAsync(stop.Token);
        var scratchSampler = SampleScratchAsync(stop.Token);
        var apiProbe = ProbeApiAsync(api, apiLatencies, stop.Token);
        var results = new List<object>();
        var capture = new WorkerRenderCapture();
        string browserVersion;
        using (var playwright = await Playwright.CreateAsync())
        await using (var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true, ChromiumSandbox = true }))
            browserVersion = browser.Version;

        try
        {
            foreach (var format in new[] { RenderOutputFormat.Png, RenderOutputFormat.Jpeg, RenderOutputFormat.Pdf })
            {
                var durations = new List<double>(500);
                var distinctOutputHashes = new HashSet<string>(StringComparer.Ordinal);
                long artifactBytes = 0;
                var serializedFixtureBytes = 0;
                var batchClock = Stopwatch.StartNew();
                foreach (var count in new[] { 1, 100, 500 })
                {
                    var startIndex = durations.Count;
                    for (var row = startIndex; row < count; row++)
                    {
                        using var design = CreateDocument(row);
                        serializedFixtureBytes = JsonSerializer.SerializeToUtf8Bytes(design.RootElement).Length;
                        var request = new RenderCaptureRequest(design.RootElement, new Dictionary<string, string>(),
                            new Dictionary<string, OwnedRenderAsset>(), format, 150);
                        var rowClock = Stopwatch.StartNew();
                        var rendered = await capture.CaptureAsync(request);
                        rowClock.Stop();
                        durations.Add(rowClock.Elapsed.TotalMilliseconds);
                        Assert.True(rendered.Bytes.LongLength <= request.MaxOutputBytes, $"{format}_row_{row}_artifact_limit_exceeded:{rendered.Bytes.LongLength}");
                        var outputHash = Convert.ToHexStringLower(SHA256.HashData(rendered.Bytes));
                        Assert.True(distinctOutputHashes.Add(outputHash), $"{format}_row_{row}_duplicate_output");
                        if (row is 0 or 49 or 99)
                        {
                            var sampleRoot = Environment.GetEnvironmentVariable("DOCRESA_BENCH_TMPDIR");
                            if (!string.IsNullOrWhiteSpace(sampleRoot))
                            {
                                var extension = format switch { RenderOutputFormat.Png => "png", RenderOutputFormat.Jpeg => "jpg", _ => "pdf" };
                                var samplePath = Path.Combine(sampleRoot, "samples", format.ToString().ToLowerInvariant(), $"row_{row + 1:D4}.{extension}");
                                Directory.CreateDirectory(Path.GetDirectoryName(samplePath)!);
                                await File.WriteAllBytesAsync(samplePath, rendered.Bytes);
                            }
                        }
                        artifactBytes += rendered.Bytes.LongLength;
                    }
                    var checkpoint = new
                    {
                        format = format.ToString().ToLowerInvariant(),
                        rows = count,
                        coldStartMs = Math.Round(durations[0], 2),
                        checkpointTotalSeconds = Math.Round(batchClock.Elapsed.TotalSeconds, 2),
                        itemsPerSecond = Math.Round(count / batchClock.Elapsed.TotalSeconds, 3),
                        p50ItemMs = Math.Round(Percentile(durations, 0.50), 2),
                        p95ItemMs = Math.Round(Percentile(durations, 0.95), 2),
                        distinctOutputCount = distinctOutputHashes.Count,
                        warmItemsPerSecond = count > 1 ? (double?)Math.Round((count - 1) / (durations.Skip(1).Sum() / 1000), 3) : null,
                        fixtureBytes = serializedFixtureBytes,
                        cumulativeArtifactBytes = artifactBytes,
                    };
                    results.Add(checkpoint);
                    output.WriteLine(JsonSerializer.Serialize(checkpoint));
                    if (count == 100) Assert.True(batchClock.Elapsed <= TimeSpan.FromMinutes(10), $"{format}_100_row_budget_exceeded:{batchClock.Elapsed}");
                    if (count == 500) Assert.True(batchClock.Elapsed <= TimeSpan.FromMinutes(45), $"{format}_500_row_budget_exceeded:{batchClock.Elapsed}");
                }
            }

            using var nearLimit = CreatePageOnlyDocument(5000, 5000);
            var large = await capture.CaptureAsync(new RenderCaptureRequest(nearLimit.RootElement, new Dictionary<string, string>(),
                new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Png, 96));
            Assert.Equal((5000, 5000), (large.PixelWidth, large.PixelHeight));
            using var overLimit = CreatePageOnlyDocument(5100, 5000);
            await Assert.ThrowsAsync<InvalidOperationException>(() => capture.CaptureAsync(new RenderCaptureRequest(overLimit.RootElement,
                new Dictionary<string, string>(), new Dictionary<string, OwnedRenderAsset>(), RenderOutputFormat.Png, 96)));
        }
        finally
        {
            stop.Cancel();
        }

        var processTreePeakKb = await treeSampler;
        var scratchPeakBytes = await scratchSampler;
        await apiProbe;
        var apiP95Ms = Percentile(apiLatencies, 0.95);
        var report = new
        {
            machine = new
            {
                cpuCount = Environment.ProcessorCount,
                totalMemoryBytes = ReadTotalMemoryBytes(),
                memoryLimitBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,
                os = RuntimeInformation.OSDescription,
                framework = RuntimeInformation.FrameworkDescription,
                browserVersion,
                scratchPath = Path.GetTempPath(),
            },
            checkpoints = results,
            maximumPixelProbe = new { accepted = "5000x5000 PNG at 96 DPI", rejected = "5100x5000 PNG at 96 DPI" },
            peakProcessTreeRssKb = processTreePeakKb,
            peakScratchBytes = scratchPeakBytes,
            apiProbe = new { requestsPerSecond = 5, requestCount = apiLatencies.Count, p95Ms = Math.Round(apiP95Ms, 2), paths = new[] { "/health/live", "/api/v1/capabilities" } },
        };
        var reportJson = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        output.WriteLine("DOCRESA_RENDER_BENCHMARK=" + reportJson);
        var reportPath = Environment.GetEnvironmentVariable("DOCRESA_BENCH_REPORT_PATH");
        if (!string.IsNullOrWhiteSpace(reportPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
            await File.WriteAllTextAsync(reportPath, reportJson);
        }
        Assert.True(processTreePeakKb > 0, "process_tree_rss_sampler_did_not_observe_test_host");
        Assert.True(processTreePeakKb <= 2 * 1024 * 1024, $"process_tree_rss_budget_exceeded_kb:{processTreePeakKb}");
        Assert.True(apiLatencies.Count >= 20, $"api_probe_sample_count_too_small:{apiLatencies.Count}");
        Assert.True(apiP95Ms < 500, $"api_probe_p95_budget_exceeded_ms:{apiP95Ms}");
    }

    private static JsonDocument CreateDocument(int row)
    {
        var content = $$"""
        {
          "schemaVersion": 1,
          "page": { "width": 210, "height": 297, "unit": "mm", "background": { "kind": "color", "color": "#ffffff" } },
          "elements": [
            { "kind": "rectangle", "id": "10000000-0000-4000-a000-000000000004", "name": "Certificate field", "visible": true, "locked": false, "opacity": 1, "width": 170, "height": 34, "transform": [1,0,0,1,20,28], "fill": "#f2f7f6", "stroke": "#0e5962", "strokeWidth": 1, "cornerRadius": 6 },
            { "kind": "text", "id": "10000000-0000-4000-a000-000000000005", "name": "Mixed bidi benchmark", "visible": true, "locked": false, "opacity": 1, "width": 160, "height": 26, "transform": [1,0,0,1,25,32], "segments": [{ "kind": "literal", "text": "گواهی DOC-2026-{{row:D5}} · سارا Smith" }], "fontId": "vazirmatn", "fontSize": 14, "fontWeight": 700, "color": "#163f46", "alignment": "center", "direction": "auto", "lineHeight": 1.3, "wrap": "word", "overflow": "clip" }
          ], "variables": [], "guides": []
        }
        """;
        return JsonDocument.Parse(content);
    }

    private static JsonDocument CreatePageOnlyDocument(int width, int height) => JsonDocument.Parse($$"""
    { "schemaVersion": 1, "page": { "width": {{width}}, "height": {{height}}, "unit": "px", "background": { "kind": "transparent" } }, "elements": [], "variables": [], "guides": [] }
    """);

    private static async Task ProbeApiAsync(HttpClient client, List<double> durations, CancellationToken cancellationToken)
    {
        try
        {
            var watch = Stopwatch.StartNew();
            var index = 0;
            while (!cancellationToken.IsCancellationRequested)
            {
                var path = index++ % 2 == 0 ? "/health/live" : "/api/v1/capabilities";
                var requestClock = Stopwatch.StartNew();
                using var response = await client.GetAsync(path, cancellationToken);
                requestClock.Stop();
                response.EnsureSuccessStatusCode();
                lock (durations) durations.Add(requestClock.Elapsed.TotalMilliseconds);
                var targetTicks = index * TimeSpan.FromMilliseconds(200).Ticks;
                var remaining = targetTicks - watch.Elapsed.Ticks;
                if (remaining > 0) await Task.Delay(TimeSpan.FromTicks(remaining), cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    private static async Task<long> SampleProcessTreeAsync(CancellationToken cancellationToken)
    {
        long peak = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            peak = Math.Max(peak, ReadProcessTreeRssKb(Environment.ProcessId));
            await Task.Delay(200, cancellationToken).ContinueWith(_ => { }, TaskScheduler.Default);
        }
        return peak;
    }

    private static async Task<long> SampleScratchAsync(CancellationToken cancellationToken)
    {
        long peak = 0;
        var root = Path.GetTempPath();
        while (!cancellationToken.IsCancellationRequested)
        {
            peak = Math.Max(peak, DirectoryBytes(root));
            await Task.Delay(500, cancellationToken).ContinueWith(_ => { }, TaskScheduler.Default);
        }
        return peak;
    }

    private static long ReadProcessTreeRssKb(int rootPid)
    {
        try
        {
            var parents = new Dictionary<int, int>();
            foreach (var directory in Directory.EnumerateDirectories("/proc"))
            {
                if (!int.TryParse(Path.GetFileName(directory), out var pid)) continue;
                var stat = File.ReadAllText(Path.Combine(directory, "stat"));
                var close = stat.LastIndexOf(')');
                var fields = stat[(close + 2)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length > 1 && int.TryParse(fields[1], out var parent)) parents[pid] = parent;
            }
            var tree = new HashSet<int> { rootPid };
            var changed = true;
            while (changed)
            {
                changed = false;
                foreach (var (pid, parent) in parents)
                    if (tree.Contains(parent) && tree.Add(pid)) changed = true;
            }
            return tree.Sum(pid => ReadRssKb(pid));
        }
        catch (IOException) { return 0; }
        catch (UnauthorizedAccessException) { return 0; }
    }

    private static long ReadRssKb(int pid)
    {
        try
        {
            var line = File.ReadLines($"/proc/{pid}/status").FirstOrDefault(value => value.StartsWith("VmRSS:", StringComparison.Ordinal));
            return line is null ? 0 : long.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], CultureInfo.InvariantCulture);
        }
        catch (IOException) { return 0; }
        catch (UnauthorizedAccessException) { return 0; }
    }

    private static long DirectoryBytes(string path)
    {
        long size = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                try { size += new FileInfo(file).Length; } catch (IOException) { }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return size;
    }

    private static double Percentile(IReadOnlyCollection<double> samples, double percentile)
    {
        if (samples.Count == 0) return 0;
        var ordered = samples.Order().ToArray();
        return ordered[(int)Math.Ceiling(percentile * ordered.Length) - 1];
    }

    private static long ReadTotalMemoryBytes()
    {
        try
        {
            var line = File.ReadLines("/proc/meminfo").First(value => value.StartsWith("MemTotal:", StringComparison.Ordinal));
            var kilobytes = long.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], CultureInfo.InvariantCulture);
            return kilobytes * 1024;
        }
        catch (IOException) { return GC.GetGCMemoryInfo().TotalAvailableMemoryBytes; }
        catch (InvalidOperationException) { return GC.GetGCMemoryInfo().TotalAvailableMemoryBytes; }
    }
}

public sealed class RendererBenchmarkFactAttribute : FactAttribute
{
    public RendererBenchmarkFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("DOCRESA_RUN_RENDER_BENCHMARKS") != "1")
            Skip = "Set DOCRESA_RUN_RENDER_BENCHMARKS=1 on the pinned hosted runner after the API is ready.";
    }
}
