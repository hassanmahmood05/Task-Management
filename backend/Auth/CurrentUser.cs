using System.Security.Claims;

namespace TaskManagerBackend.Auth;

/// <summary>The user making the current request, as established by authentication.</summary>
public interface ICurrentUser
{
    string Id { get; }
}

/// <summary>
/// Reads the user from the authenticated principal, never from the raw request.
/// Only valid on endpoints that require authorization.
/// </summary>
public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string Id =>
        accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("No authenticated user on this request.");
}
