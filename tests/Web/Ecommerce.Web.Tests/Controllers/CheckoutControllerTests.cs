using Ecommerce.Web.Controllers;
using Ecommerce.Web.Tests.Fakes;
using Ecommerce.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace Ecommerce.Web.Tests.Controllers;

public class CheckoutControllerTests
{
    private static CheckoutController CreateController(FakeOrderingApiClient orderingClient, IConfiguration configuration)
    {
        var controller = new CheckoutController(orderingClient, configuration)
        {
            ControllerContext = new ControllerContext { HttpContext = ControllerTestHelper.CreateHttpContext() },
        };
        ControllerTestHelper.AttachTempData(controller);
        return controller;
    }

    private static IConfiguration ConfigurationWithPublishableKey(string? value)
    {
        var data = value is null
            ? new Dictionary<string, string?>()
            : new Dictionary<string, string?> { ["Stripe:PublishableKey"] = value };
        return new ConfigurationBuilder().AddInMemoryCollection(data).Build();
    }

    [Fact]
    public async Task Payment_WithoutPublishableKey_ShowsConfigurationErrorInsteadOfCallingOrderingApi()
    {
        var orderingClient = new FakeOrderingApiClient();
        var controller = CreateController(orderingClient, ConfigurationWithPublishableKey(null));
        var orderId = Guid.NewGuid();

        var result = await controller.Payment(orderId, CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        Assert.NotNull(view.ViewData["ConfigurationError"]);
    }

    [Fact]
    public async Task Payment_WithPublishableKey_RequestsPaymentIntentAndPassesSecretToView()
    {
        var orderingClient = new FakeOrderingApiClient { PaymentIntentResult = new("pi_test_secret") };
        var controller = CreateController(orderingClient, ConfigurationWithPublishableKey("pk_test_123"));
        var orderId = Guid.NewGuid();

        var result = await controller.Payment(orderId, CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.ViewData["ConfigurationError"]);
        Assert.Equal("pi_test_secret", view.ViewData["ClientSecret"]);
        Assert.Equal("pk_test_123", view.ViewData["PublishableKey"]);
    }

    [Fact]
    public async Task Create_WhenCheckoutFails_RedirectsBackToCartInsteadOfPayment()
    {
        var orderingClient = new FakeOrderingApiClient { CheckoutResult = null };
        var controller = CreateController(orderingClient, ConfigurationWithPublishableKey("pk_test_123"));

        var result = await controller.Create(CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("Cart", redirect.ControllerName);
    }
}
