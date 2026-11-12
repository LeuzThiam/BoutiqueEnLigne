using System.Security.Claims;
using Ecommerce.Web.Controllers;
using Ecommerce.Web.Tests.Fakes;
using Ecommerce.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.Web.Tests.Controllers;

public class CartControllerTests
{
    private static CartController CreateController(FakeOrderingApiClient orderingClient, out DefaultHttpContext httpContext)
    {
        httpContext = ControllerTestHelper.CreateHttpContext();
        var controller = new CartController(orderingClient)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
        };
        return controller;
    }

    [Fact]
    public async Task Add_AsAuthenticatedUser_UsesRealUserIdNotAnonymousCookie()
    {
        var orderingClient = new FakeOrderingApiClient();
        var controller = CreateController(orderingClient, out var httpContext);
        var userId = Guid.NewGuid();
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "TestAuth"));
        httpContext.Request.Headers.Cookie = $"ecommerce_customer_id={Guid.NewGuid()}";
        var productId = Guid.NewGuid();

        await controller.Add(productId, 3, CancellationToken.None);

        var call = Assert.Single(orderingClient.AddItemCalls);
        Assert.Equal(userId, call.CustomerId);
        Assert.Equal(3, call.Quantity);
    }

    [Fact]
    public async Task Add_AsAnonymousVisitor_UsesCookieIdAndSetsCookieOnFirstVisit()
    {
        var orderingClient = new FakeOrderingApiClient();
        var controller = CreateController(orderingClient, out var httpContext);
        var productId = Guid.NewGuid();

        await controller.Add(productId, 1, CancellationToken.None);

        var call = Assert.Single(orderingClient.AddItemCalls);
        Assert.NotEqual(Guid.Empty, call.CustomerId);
        Assert.True(httpContext.Response.Headers.ContainsKey("Set-Cookie"));
    }

    [Fact]
    public async Task Add_WithZeroOrNegativeQuantity_DefaultsToOne()
    {
        var orderingClient = new FakeOrderingApiClient();
        var controller = CreateController(orderingClient, out _);
        var productId = Guid.NewGuid();

        await controller.Add(productId, 0, CancellationToken.None);

        Assert.Equal(1, orderingClient.AddItemCalls.Single().Quantity);
    }
}
