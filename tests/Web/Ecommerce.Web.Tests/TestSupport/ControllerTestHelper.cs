using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Ecommerce.Web.Tests.Fakes;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;

namespace Ecommerce.Web.Tests.TestSupport;

public static class ControllerTestHelper
{
    // JWT non signé : suffisant pour JwtSecurityTokenHandler().ReadJwtToken(...), qui lit les
    // claims sans vérifier de signature - exactement ce que fait AccountController côté Web.
    public static string CreateAccessToken(Guid userId, params string[] roles)
    {
        var claims = new List<Claim> { new(JwtRegisteredClaimNames.Sub, userId.ToString()) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        var token = new JwtSecurityToken(issuer: "Ecommerce", audience: "Ecommerce", claims: claims);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public static DefaultHttpContext CreateHttpContext(FakeAuthenticationService? authService = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAuthenticationService>(authService ?? new FakeAuthenticationService());
        services.AddSingleton<IUrlHelperFactory, StubUrlHelperFactory>();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider(),
        };
        return httpContext;
    }

    public static void AttachTempData(Controller controller)
    {
        controller.TempData = new TempDataDictionary(controller.HttpContext, new FakeTempDataProvider());
    }

    public static void SetAuthenticatedUser(DefaultHttpContext httpContext, Guid userId, string accessToken, params string[] roles)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new("access_token", accessToken),
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }
}
