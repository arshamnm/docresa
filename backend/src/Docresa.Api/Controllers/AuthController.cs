using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Docresa.Api.Controllers;

[ApiController]
[Route("auth")]
[Produces("application/json")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AuthController(
    IAntiforgery antiforgery,
    SignInManager<AppUser>? signInManager = null,
    UserManager<AppUser>? userManager = null) : ControllerBase
{
    [HttpGet("csrf")]
    [IgnoreAntiforgeryToken]
    [ProducesResponseType<CsrfBootstrapResponse>(StatusCodes.Status200OK)]
    public ActionResult<CsrfBootstrapResponse> GetCsrfToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return Ok(new CsrfBootstrapResponse(tokens.RequestToken ?? string.Empty));
    }

    [HttpPost("login")]
    [EnableRateLimiting("auth-login")]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request)
    {
        if (signInManager is null || userManager is null)
            return ProblemResponse("Authentication is unavailable.", "auth_unavailable", StatusCodes.Status503ServiceUnavailable);

        var email = request.Email.Trim();
        var user = await userManager.FindByEmailAsync(email);
        var result = user is null
            ? Microsoft.AspNetCore.Identity.SignInResult.Failed
            : await signInManager.PasswordSignInAsync(user, request.Password, isPersistent: false, lockoutOnFailure: true);

        if (!result.Succeeded)
            return ProblemResponse("ایمیل یا گذرواژه معتبر نیست.", "invalid_credentials", StatusCodes.Status401Unauthorized);

        return Ok(new LoginResponse(ReturnToPath.Normalize(request.ReturnTo)));
    }

    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> Logout()
    {
        if (signInManager is null)
            return ProblemResponse("Authentication is unavailable.", "auth_unavailable", StatusCodes.Status503ServiceUnavailable);

        await signInManager.SignOutAsync();
        return NoContent();
    }

    private ObjectResult ProblemResponse(string title, string code, int status) => new(Problem(title, code, status))
    {
        StatusCode = status,
        ContentTypes = { "application/problem+json" }
    };

    private DocresaProblemDetails Problem(string title, string code, int status) => new()
    {
        Type = "about:blank",
        Title = title,
        Status = status,
        Instance = Request.Path,
        Code = code,
        TraceId = HttpContext.TraceIdentifier
    };
}

public sealed record CsrfBootstrapResponse(string RequestToken);
public sealed record LoginRequest(string Email, string Password, string? ReturnTo);
public sealed record LoginResponse(string ReturnTo);
