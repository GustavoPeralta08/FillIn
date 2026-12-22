using System.Security.Claims;

namespace FillIn.Shared.Http;

public static class ClaimsPrincipalExtensions
{
    /// <summary>JWT "sub" claim: the FillIn user id. Inbound claim mapping is off, so it keeps its JWT name.</summary>
    public const string UserIdClaim = "sub";

    public static Guid GetUserId(this ClaimsPrincipal principal)
        => Guid.Parse(principal.FindFirstValue(UserIdClaim)
            ?? throw new InvalidOperationException("The authenticated user has no 'sub' claim."));
}
