using System.Security.Claims;
using Ecommerce.Web.Clients;
using Ecommerce.Web.Controllers;
using Ecommerce.Web.Models;
using Ecommerce.Web.Tests.Fakes;
using Ecommerce.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.Web.Tests.Controllers;

public class AccountControllerLoginTests
{
    private static AccountController CreateController(
        FakeIdentityApiClient identityClient,
        FakeOrderingApiClient orderingClient,
        FakeAuthenticationService authService,
        out Microsoft.AspNetCore.Http.DefaultHttpContext httpContext)
    {
        httpContext = ControllerTestHelper.CreateHttpContext(authService);
        var controller = new AccountController(identityClient, orderingClient)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
        };
        ControllerTestHelper.AttachTempData(controller);
        return controller;
    }

    [Fact]
    public async Task Login_WithWrongCredentials_ShowsGenericErrorAndDoesNotSignIn()
    {
        var identityClient = new FakeIdentityApiClient { LoginResult = null };
        var orderingClient = new FakeOrderingApiClient();
        var authService = new FakeAuthenticationService();
        var controller = CreateController(identityClient, orderingClient, authService, out _);

        var result = await controller.Login("user@test.local", "wrong-password", returnUrl: null, CancellationToken.None);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.Null(authService.SignedInPrincipal);
    }

    [Fact]
    public async Task Login_WithUnconfirmedEmail_ShowsServerMessageInsteadOfGenericOne()
    {
        var identityClient = new FakeIdentityApiClient
        {
            LoginException = new IdentityApiException("Votre email n'est pas encore confirmé."),
        };
        var orderingClient = new FakeOrderingApiClient();
        var controller = CreateController(identityClient, orderingClient, new FakeAuthenticationService(), out _);

        var result = await controller.Login("user@test.local", "whatever", returnUrl: null, CancellationToken.None);

        Assert.IsType<ViewResult>(result);
        var error = Assert.Single(controller.ModelState[string.Empty]!.Errors);
        Assert.Equal("Votre email n'est pas encore confirmé.", error.ErrorMessage);
    }

    [Fact]
    public async Task Login_WithValidCredentials_SignsInWithRealUserIdAndRoleClaims()
    {
        var userId = Guid.NewGuid();
        var accessToken = ControllerTestHelper.CreateAccessToken(userId, "Administrator");
        var identityClient = new FakeIdentityApiClient { LoginResult = new LoginResult(accessToken) };
        var orderingClient = new FakeOrderingApiClient();
        var authService = new FakeAuthenticationService();
        var controller = CreateController(identityClient, orderingClient, authService, out _);

        var result = await controller.Login("admin@test.local", "correct-password", returnUrl: null, CancellationToken.None);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(authService.SignedInPrincipal);
        Assert.Equal(userId.ToString(), authService.SignedInPrincipal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.True(authService.SignedInPrincipal.IsInRole("Administrator"));
    }

    [Fact]
    public async Task Login_MergesAnonymousCartIntoAccountCart()
    {
        var userId = Guid.NewGuid();
        var accessToken = ControllerTestHelper.CreateAccessToken(userId);
        var identityClient = new FakeIdentityApiClient { LoginResult = new LoginResult(accessToken) };
        var orderingClient = new FakeOrderingApiClient();
        var controller = CreateController(identityClient, orderingClient, new FakeAuthenticationService(), out var httpContext);

        // Simule un visiteur anonyme qui avait déjà un panier (cookie posé avant la connexion).
        var anonymousCustomerId = Guid.NewGuid();
        httpContext.Request.Headers.Cookie = $"ecommerce_customer_id={anonymousCustomerId}";
        var productId = Guid.NewGuid();
        orderingClient.CartsByCustomer[anonymousCustomerId] =
            new CartDto(Guid.NewGuid(), anonymousCustomerId, [new CartItemDto(productId, "Produit test", 9.99m, 2, 19.98m)], 19.98m);

        await controller.Login("user@test.local", "correct-password", returnUrl: null, CancellationToken.None);

        var mergeCall = Assert.Single(orderingClient.AddItemCalls);
        Assert.Equal(userId, mergeCall.CustomerId);
        Assert.Equal(productId, mergeCall.ProductId);
        Assert.Equal(2, mergeCall.Quantity);
    }

    [Fact]
    public async Task Login_WithLocalReturnUrl_RedirectsThere()
    {
        var userId = Guid.NewGuid();
        var accessToken = ControllerTestHelper.CreateAccessToken(userId);
        var identityClient = new FakeIdentityApiClient { LoginResult = new LoginResult(accessToken) };
        var controller = CreateController(identityClient, new FakeOrderingApiClient(), new FakeAuthenticationService(), out _);

        // Url.IsLocalUrl résout via le StubUrlHelperFactory déjà enregistré par
        // ControllerTestHelper.CreateHttpContext (considère tout chemin commençant par "/" comme local).
        var result = await controller.Login("user@test.local", "correct-password", "/Cart", CancellationToken.None);

        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal("/Cart", redirect.Url);
    }
}
