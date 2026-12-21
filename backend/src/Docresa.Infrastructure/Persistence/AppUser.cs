using Microsoft.AspNetCore.Identity;

namespace Docresa.Infrastructure.Persistence;

public sealed class AppUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
    public string AccountState { get; set; } = "active";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeletionRequestedAt { get; set; }
}
