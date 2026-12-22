using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Docresa.Infrastructure.Persistence;
using Docresa.Infrastructure.Configuration;
using Docresa.Api.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/account")]
[Produces("application/json")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AccountController(
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    DocresaDbContext database,
    DocresaOptions configuration) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<AccountProfileResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AccountProfileResponse>> Get(CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(cancellationToken);
        return user is null ? NotFound() : Ok(ToResponse(user));
    }

    [HttpPut]
    [ProducesResponseType<AccountProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<AccountProfileResponse>> Update(AccountProfileRequest request, CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(cancellationToken);
        if (user is null) return NotFound();
        user.DisplayName = request.DisplayName.Trim();
        var result = await users.UpdateAsync(user);
        return result.Succeeded ? Ok(ToResponse(user)) : Problem("ذخیرهٔ نام نمایشی انجام نشد.", statusCode: 400);
    }

    [HttpPost("password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(cancellationToken);
        if (user is null) return NotFound();
        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
            return ProblemResponse("گذرواژهٔ فعلی معتبر نیست یا گذرواژهٔ تازه شرایط لازم را ندارد.", "password_change_failed", 400);
        await signIn.RefreshSignInAsync(user);
        return NoContent();
    }

    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> RequestDeletion(DeleteAccountRequest request, CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(cancellationToken);
        if (user is null) return NotFound();
        if (!await users.CheckPasswordAsync(user, request.Password))
            return ProblemResponse("گذرواژه معتبر نیست.", "invalid_credentials", 400);

        user.AccountState = "deletion_pending";
        user.DeletionRequestedAt = DateTimeOffset.UtcNow;
        await users.UpdateSecurityStampAsync(user);
        await users.UpdateAsync(user);
        await signIn.SignOutAsync();
        return Accepted(new AccountDeletionResponse(user.DeletionRequestedAt.Value.AddHours(configuration.Retention.AccountPurgeHours)));
    }

    private async Task<AppUser?> CurrentUserAsync(CancellationToken cancellationToken)
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(id, out var userId)) return null;
        return await database.Users.SingleOrDefaultAsync(user => user.Id == userId && user.AccountState == "active", cancellationToken);
    }

    private static AccountProfileResponse ToResponse(AppUser user) =>
        new(user.Email ?? string.Empty, user.DisplayName, user.EmailConfirmed);

    private ObjectResult ProblemResponse(string title, string code, int status) => StatusCode(status, new DocresaProblemDetails
    {
        Type = "about:blank", Title = title, Status = status, Instance = Request.Path,
        Code = code, TraceId = HttpContext.TraceIdentifier
    });
}

public sealed record AccountProfileResponse(string Email, string DisplayName, bool EmailConfirmed);

public sealed class AccountProfileRequest
{
    [Required, StringLength(100, MinimumLength = 1)]
    public string DisplayName { get; init; } = string.Empty;
}

public sealed class ChangePasswordRequest
{
    [Required, StringLength(128, MinimumLength = 12)]
    public string CurrentPassword { get; init; } = string.Empty;
    [Required, StringLength(128, MinimumLength = 12)]
    public string NewPassword { get; init; } = string.Empty;
}

public sealed class DeleteAccountRequest
{
    [Required, StringLength(128, MinimumLength = 12)]
    public string Password { get; init; } = string.Empty;
}

public sealed record AccountDeletionResponse(DateTimeOffset PurgeAfter);
