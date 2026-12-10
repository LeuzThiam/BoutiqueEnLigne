using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Ordering.Application;

namespace Ordering.Api.Tests;

// Issue #62 : un client authentifié ne doit jamais pouvoir agir pour un autre customerId que le
// sien, même s'il le connaît - alors qu'un visiteur anonyme (sans compte) doit continuer à
// pouvoir utiliser son panier via le GUID de route (voir le commentaire au-dessus des routes de
// panier/checkout dans Program.cs).
public class CrossCustomerAuthorizationTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task GetCart_AsAnotherAuthenticatedCustomer_ReturnsNotFound()
    {
        var ownerId = Guid.NewGuid();
        var attackerId = Guid.NewGuid();
        using var attackerClient = factory.CreateClient();
        attackerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.GenerateToken(attackerId));

        var response = await attackerClient.GetAsync($"/api/ordering/cart/{ownerId}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AddCartItem_AsAnotherAuthenticatedCustomer_ReturnsNotFound()
    {
        var ownerId = Guid.NewGuid();
        var attackerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        factory.CatalogClient.AddProduct(new ProductSnapshot(productId, "Produit", 10m, 5));
        using var attackerClient = factory.CreateClient();
        attackerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.GenerateToken(attackerId));

        var response = await attackerClient.PostAsJsonAsync($"/api/ordering/cart/{ownerId}/items", new { productId, quantity = 1 });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Checkout_AsAnotherAuthenticatedCustomer_ReturnsNotFound()
    {
        var ownerId = Guid.NewGuid();
        var attackerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        factory.CatalogClient.AddProduct(new ProductSnapshot(productId, "Produit", 10m, 5));
        factory.StockClient.SetStock(productId, 5);
        using var ownerClient = factory.CreateClient();
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.GenerateToken(ownerId));
        await ownerClient.PostAsJsonAsync($"/api/ordering/cart/{ownerId}/items", new { productId, quantity = 1 });

        using var attackerClient = factory.CreateClient();
        attackerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.GenerateToken(attackerId));
        var response = await attackerClient.PostAsync($"/api/ordering/checkout/{ownerId}", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task CreatePaymentIntent_ForAnotherCustomersOrder_ReturnsNotFound()
    {
        var ownerId = Guid.NewGuid();
        var attackerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        factory.CatalogClient.AddProduct(new ProductSnapshot(productId, "Produit", 10m, 5));
        factory.StockClient.SetStock(productId, 5);
        using var ownerClient = factory.CreateClient();
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.GenerateToken(ownerId));
        await ownerClient.PostAsJsonAsync($"/api/ordering/cart/{ownerId}/items", new { productId, quantity = 1 });
        var checkoutResponse = await ownerClient.PostAsync($"/api/ordering/checkout/{ownerId}", null);
        var order = await checkoutResponse.Content.ReadFromJsonAsync<OrderDto>();

        using var attackerClient = factory.CreateClient();
        attackerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.GenerateToken(attackerId));
        var response = await attackerClient.PostAsync($"/api/ordering/orders/{order!.Id}/payment-intent?customerId={ownerId}", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Checkout_AnonymousVisitor_StillWorks()
    {
        // Non-régression : le panier/checkout anonyme (Issue #6) ne doit pas être cassé par le
        // durcissement de l'Issue #62.
        var customerId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        factory.CatalogClient.AddProduct(new ProductSnapshot(productId, "Produit", 10m, 5));
        factory.StockClient.SetStock(productId, 5);
        using var anonymousClient = factory.CreateClient();

        await anonymousClient.PostAsJsonAsync($"/api/ordering/cart/{customerId}/items", new { productId, quantity = 1 });
        var response = await anonymousClient.PostAsync($"/api/ordering/checkout/{customerId}", null);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }
}
