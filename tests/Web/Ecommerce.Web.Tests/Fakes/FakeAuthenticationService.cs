using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

namespace Ecommerce.Web.Tests.Fakes;

// Évite d'avoir à monter un vrai pipeline d'authentification cookie pour tester
// AccountController.Login - on capture juste le principal avec lequel SignInAsync a été appelé.
public sealed class FakeAuthenticationService : IAuthenticationService
{
    public ClaimsPrincipal? SignedInPrincipal { get; private set; }
    public string? SignedInScheme { get; private set; }

    public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
        => throw new NotSupportedException("Not needed by the tests using this fake.");

    public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        => throw new NotSupportedException("Not needed by the tests using this fake.");

    public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        => throw new NotSupportedException("Not needed by the tests using this fake.");

    public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
    {
        SignedInPrincipal = principal;
        SignedInScheme = scheme;
        return Task.CompletedTask;
    }

    public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        => throw new NotSupportedException("Not needed by the tests using this fake.");
}
