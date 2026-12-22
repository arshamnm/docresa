using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Configuration;
using Docresa.Infrastructure.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.ComponentModel.DataAnnotations;

namespace Docresa.Api.Controllers;

[ApiController]
[Route("auth")]
[Produces("application/json")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AuthController(
    IAntiforgery antiforgery,
    DocresaOptions configuration,
    IAccountEmailSender emailSender,
    ILogger<AuthController> logger,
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
        if (user is { AccountState: not "active" })
            return ProblemResponse("ایمیل یا گذرواژه معتبر نیست.", "invalid_credentials", StatusCodes.Status401Unauthorized);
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

    [HttpPost("register")]
    [EnableRateLimiting("auth-account")]
    [ProducesResponseType<RegisterResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<RegisterResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<RegisterResponse>> Register(RegisterRequest request)
    {
        if (!configuration.Accounts.RegistrationEnabled)
            return CapabilityDisabled("ثبت‌نام در حال حاضر فعال نیست.", "registration_disabled");
        if (userManager is null || signInManager is null)
            return ProblemResponse("خدمات حساب کاربری در دسترس نیست.", "auth_unavailable", StatusCodes.Status503ServiceUnavailable);

        var email = request.Email.Trim();
        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
            return Accepted(new RegisterResponse("اگر بتوانیم حساب را ایجاد کنیم، راهنمای ادامه برای شما فرستاده می‌شود.", ReturnToPath.Normalize(request.ReturnTo), configuration.Accounts.RequireConfirmedEmail));

        var user = new AppUser
        {
            UserName = email,
            Email = email,
            DisplayName = request.DisplayName?.Trim() ?? string.Empty,
            CreatedAt = DateTimeOffset.UtcNow
        };
        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
                return Accepted(new RegisterResponse("اگر بتوانیم حساب را ایجاد کنیم، راهنمای ادامه برای شما فرستاده می‌شود.", ReturnToPath.Normalize(request.ReturnTo), configuration.Accounts.RequireConfirmedEmail));
            return ProblemResponse("اطلاعات حساب معتبر نیست.", "invalid_registration", StatusCodes.Status400BadRequest);
        }

        if (configuration.Accounts.RequireConfirmedEmail)
        {
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            await TrySendConfirmationAsync(user, token, HttpContext.RequestAborted);
            return Accepted(new RegisterResponse("اگر بتوانیم حساب را ایجاد کنیم، راهنمای ادامه برای شما فرستاده می‌شود.", ReturnToPath.Normalize(request.ReturnTo), true));
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        return Ok(new RegisterResponse("حساب کاربری آماده است.", ReturnToPath.Normalize(request.ReturnTo), false));
    }

    [HttpPost("confirmation/request")]
    [EnableRateLimiting("auth-account")]
    [ProducesResponseType<AccountActionResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<AccountActionResponse>> RequestConfirmation(EmailRequest request)
    {
        if (!configuration.Accounts.RequireConfirmedEmail)
            return CapabilityDisabled("تأیید ایمیل در این حالت فعال نیست.", "confirmation_disabled");
        if (userManager is null)
            return ProblemResponse("خدمات حساب کاربری در دسترس نیست.", "auth_unavailable", StatusCodes.Status503ServiceUnavailable);

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is not null && !user.EmailConfirmed)
        {
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            await TrySendConfirmationAsync(user, token, HttpContext.RequestAborted);
        }
        return Accepted(new AccountActionResponse("اگر حساب تأییدنشده‌ای با این نشانی وجود داشته باشد، راهنما ارسال می‌شود."));
    }

    [HttpPost("confirmation/complete")]
    [EnableRateLimiting("auth-account")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> CompleteConfirmation(ConfirmationRequest request)
    {
        if (!configuration.Accounts.RequireConfirmedEmail)
            return ProblemResponse("تأیید ایمیل در این حالت فعال نیست.", "confirmation_disabled", StatusCodes.Status403Forbidden);
        if (userManager is null)
            return ProblemResponse("خدمات حساب کاربری در دسترس نیست.", "auth_unavailable", StatusCodes.Status503ServiceUnavailable);
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || user.EmailConfirmed)
            return ProblemResponse("پیوند تأیید معتبر نیست یا منقضی شده است.", "invalid_confirmation", StatusCodes.Status400BadRequest);
        var result = await userManager.ConfirmEmailAsync(user, request.Token);
        return result.Succeeded
            ? NoContent()
            : ProblemResponse("پیوند تأیید معتبر نیست یا منقضی شده است.", "invalid_confirmation", StatusCodes.Status400BadRequest);
    }

    [HttpPost("password/forgot")]
    [EnableRateLimiting("auth-account")]
    [ProducesResponseType<AccountActionResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<ActionResult<AccountActionResponse>> ForgotPassword(EmailRequest request)
    {
        if (!configuration.Accounts.RecoveryEnabled)
            return CapabilityDisabled("بازیابی گذرواژه در این حالت فعال نیست.", "recovery_disabled");
        if (userManager is null)
            return ProblemResponse("خدمات حساب کاربری در دسترس نیست.", "auth_unavailable", StatusCodes.Status503ServiceUnavailable);

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is not null)
        {
            var token = await userManager.GeneratePasswordResetTokenAsync(user);
            var link = BuildAccountLink("reset-password", user.Email!, token);
            await TrySendAsync(user.Email!, "بازیابی گذرواژهٔ دک‌رسا", $"برای انتخاب گذرواژهٔ تازه، این پیوند را در یک ساعت آینده باز کنید:\n{link}", HttpContext.RequestAborted);
        }
        return Accepted(new AccountActionResponse("اگر حسابی با این نشانی وجود داشته باشد، راهنمای بازیابی ارسال می‌شود."));
    }

    [HttpPost("password/reset")]
    [EnableRateLimiting("auth-account")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<DocresaProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request)
    {
        if (!configuration.Accounts.RecoveryEnabled)
            return ProblemResponse("بازیابی گذرواژه در این حالت فعال نیست.", "recovery_disabled", StatusCodes.Status403Forbidden);
        if (userManager is null)
            return ProblemResponse("خدمات حساب کاربری در دسترس نیست.", "auth_unavailable", StatusCodes.Status503ServiceUnavailable);
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
            return ProblemResponse("پیوند بازیابی معتبر نیست یا منقضی شده است.", "invalid_reset", StatusCodes.Status400BadRequest);
        var result = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
            return ProblemResponse("پیوند بازیابی معتبر نیست یا منقضی شده است.", "invalid_reset", StatusCodes.Status400BadRequest);
        await userManager.UpdateSecurityStampAsync(user);
        return NoContent();
    }

    private Task TrySendConfirmationAsync(AppUser user, string token, CancellationToken cancellationToken)
    {
        var link = BuildAccountLink("confirm-email", user.Email!, token);
        return TrySendAsync(user.Email!, "تأیید نشانی ایمیل دک‌رسا", $"برای تأیید نشانی ایمیل خود، این پیوند را باز کنید:\n{link}", cancellationToken);
    }

    private async Task TrySendAsync(string address, string subject, string body, CancellationToken cancellationToken)
    {
        try
        {
            await emailSender.SendAsync(address, subject, body, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Account email delivery failed for the configured sender; request response remains generic.");
        }
    }

    private string BuildAccountLink(string path, string email, string token) =>
        $"{configuration.Site.PublicOrigin.TrimEnd('/')}/{path}?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";

    private ObjectResult CapabilityDisabled(string title, string code) =>
        ProblemResponse(title, code, StatusCodes.Status403Forbidden);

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
public sealed record LoginRequest(
    [param: Required, EmailAddress, MaxLength(320)] string Email,
    [param: Required, StringLength(128, MinimumLength = 12)] string Password,
    string? ReturnTo);
public sealed record LoginResponse(string ReturnTo);
public sealed record RegisterRequest(
    [param: Required, EmailAddress, MaxLength(320)] string Email,
    [param: Required, StringLength(128, MinimumLength = 12)] string Password,
    [param: MaxLength(100)] string? DisplayName,
    string? ReturnTo);
public sealed record RegisterResponse(string Message, string ReturnTo, bool ConfirmationRequired);
public sealed record EmailRequest([param: Required, EmailAddress, MaxLength(320)] string Email);
public sealed record ConfirmationRequest(
    [param: Required, EmailAddress, MaxLength(320)] string Email,
    [param: Required, MaxLength(4096)] string Token);
public sealed record ResetPasswordRequest(
    [param: Required, EmailAddress, MaxLength(320)] string Email,
    [param: Required, MaxLength(4096)] string Token,
    [param: Required, StringLength(128, MinimumLength = 12)] string NewPassword);
public sealed record AccountActionResponse(string Message);
