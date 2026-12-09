using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace TaskManagerBackend.Auth;

/// <summary>
/// Trust boundary: turns the X-User-Id request header into the authenticated user.
/// Endpoints never read the header themselves; they use <see cref="ICurrentUser"/>.
/// This stands in for a real identity provider: switching to JWT means replacing only this handler.
/// </summary>
public sealed partial class UserHeaderAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "UserHeader";
    public const string HeaderName = "X-User-Id";

    [GeneratedRegex("^[A-Za-z0-9_.@-]{1,64}$")]
    private static partial Regex ValidUserId();

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderName, out var values))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var userId = values.Count == 1 ? values[0]?.Trim() : null;
        if (userId is null || !ValidUserId().IsMatch(userId))
        {
            return Task.FromResult(AuthenticateResult.Fail($"Invalid {HeaderName} header."));
        }

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], SchemeName);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    // Same { code, detail } shape as the API's other errors.
    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        await Response.WriteAsJsonAsync(new
        {
            code = "UNAUTHENTICATED",
            detail = $"Send a valid {HeaderName} header (1-64 letters, digits, '_', '.', '@' or '-')."
        });
    }
}
