namespace Docresa.Infrastructure.Persistence;

public sealed class WorkerHeartbeat
{
    public string WorkerId { get; set; } = string.Empty;
    public string ReleaseVersion { get; set; } = string.Empty;
    public string ConfigVersion { get; set; } = string.Empty;
    public DateTimeOffset LastHeartbeatAt { get; set; }
    public string HealthCode { get; set; } = "healthy";
    public string GenerationHealthCode { get; set; } = "not_started";
}
