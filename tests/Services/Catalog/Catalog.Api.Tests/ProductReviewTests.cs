using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Catalog.Application;

namespace Catalog.Api.Tests;

public class ProductReviewTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _adminClient = CreateAuthenticatedClient(factory, Guid.NewGuid(), "admin@example.com", "Administrator");

    private static HttpClient CreateAuthenticatedClient(CustomWebApplicationFactory factory, Guid customerId, string email, params string[] roles)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.GenerateTokenForCustomer(customerId, email, roles));
        return client;
    }

    [Fact]
    public async Task SubmitReview_AuthenticatedCustomer_AppearsOnProductDetail()
    {
        var (productId, slug) = await CreateProductAsync();
        var customerId = Guid.NewGuid();
        var customerClient = CreateAuthenticatedClient(factory, customerId, "client@example.com");

        var response = await customerClient.PostAsJsonAsync($"/api/catalog/products/{productId}/reviews",
            new { rating = 4, comment = "Très bon produit", reviewerName = "Alex" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var detailResponse = await _adminClient.GetAsync($"/api/catalog/products/{slug}");
        var detail = await detailResponse.Content.ReadFromJsonAsync<ProductResponse>();

        var review = Assert.Single(detail!.Reviews!);
        Assert.Equal(4, review.Rating);
        Assert.Equal("Très bon produit", review.Comment);
        Assert.Equal("Alex", review.ReviewerName);
        Assert.Equal("client@example.com", review.ReviewerEmail);
    }

    [Fact]
    public async Task SubmitReview_SameCustomerTwiceOnSameProduct_SecondIsRejected()
    {
        var (productId, _) = await CreateProductAsync();
        var customerId = Guid.NewGuid();
        var customerClient = CreateAuthenticatedClient(factory, customerId, "repeat@example.com");

        var first = await customerClient.PostAsJsonAsync($"/api/catalog/products/{productId}/reviews",
            new { rating = 5, comment = "Premier avis", reviewerName = "Sam" });
        var second = await customerClient.PostAsJsonAsync($"/api/catalog/products/{productId}/reviews",
            new { rating = 2, comment = "Deuxième avis", reviewerName = "Sam" });

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Fact]
    public async Task SubmitReview_Unauthenticated_ReturnsUnauthorized()
    {
        var (productId, _) = await CreateProductAsync();
        using var anonymousClient = factory.CreateClient();

        var response = await anonymousClient.PostAsJsonAsync($"/api/catalog/products/{productId}/reviews",
            new { rating = 3, comment = "Avis", reviewerName = "Anonyme" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ReimportingProduct_PreservesCustomerSubmittedReview()
    {
        var productName = $"Produit-Reimport-{Guid.NewGuid()}";
        factory.ImportSource.SetProducts(new ExternalProductDto(productName, 15m, 4, "Categorie-Reimport",
            Reviews: [new ExternalReviewDto(5, "Avis dummy initial", "Dummy", "dummy@example.com", DateTime.UtcNow)]));
        await _adminClient.PostAsync("/api/catalog/admin/products/import-dummy", null);

        var listResponse = await _adminClient.GetAsync($"/api/catalog/admin/products?sort=name&page=1&pageSize=100&query={Uri.EscapeDataString(productName)}");
        var page = await listResponse.Content.ReadFromJsonAsync<PagedResponse>();
        var product = page!.Items.Single(p => p.Name == productName);

        var customerClient = CreateAuthenticatedClient(factory, Guid.NewGuid(), "customer@example.com");
        await customerClient.PostAsJsonAsync($"/api/catalog/products/{product.Id}/reviews",
            new { rating = 5, comment = "Avis client réel", reviewerName = "Vrai Client" });

        // Ré-import avec un avis dummy différent - ne doit remplacer que les avis importés.
        factory.ImportSource.SetProducts(new ExternalProductDto(productName, 15m, 4, "Categorie-Reimport",
            Reviews: [new ExternalReviewDto(3, "Avis dummy mis à jour", "Dummy2", "dummy2@example.com", DateTime.UtcNow)]));
        await _adminClient.PostAsync("/api/catalog/admin/products/import-dummy", null);

        var detailResponse = await _adminClient.GetAsync($"/api/catalog/products/{product.Slug}");
        var detail = await detailResponse.Content.ReadFromJsonAsync<ProductResponse>();

        Assert.Contains(detail!.Reviews!, r => r.ReviewerName == "Vrai Client");
        Assert.Contains(detail.Reviews!, r => r.ReviewerName == "Dummy2");
        Assert.DoesNotContain(detail.Reviews!, r => r.ReviewerName == "Dummy");
    }

    [Fact]
    public async Task SubmitReview_UnknownProduct_ReturnsNotFound()
    {
        var customerClient = CreateAuthenticatedClient(factory, Guid.NewGuid(), "client2@example.com");

        var response = await customerClient.PostAsJsonAsync($"/api/catalog/products/{Guid.NewGuid()}/reviews",
            new { rating = 3, comment = "Avis", reviewerName = "Quelqu'un" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<(Guid Id, string Slug)> CreateProductAsync()
    {
        var categoryResponse = await _adminClient.PostAsJsonAsync("/api/catalog/categories", new { name = $"Categorie-{Guid.NewGuid()}" });
        var category = await categoryResponse.Content.ReadFromJsonAsync<CategoryResponse>();

        var productResponse = await _adminClient.PostAsJsonAsync("/api/catalog/products", new
        {
            name = $"Produit-{Guid.NewGuid()}",
            price = 10m,
            stock = 5,
            categoryId = category!.Id
        });

        var product = await productResponse.Content.ReadFromJsonAsync<ProductResponse>();
        return (product!.Id, product.Slug);
    }

    private sealed record CategoryResponse(Guid Id, string Name);
    private sealed record ProductReviewResponse(Guid Id, int Rating, string Comment, string ReviewerName, string ReviewerEmail, DateTime ReviewedAtUtc);
    private sealed record ProductResponse(Guid Id, string Name, string Slug, decimal Price, int Stock, Guid CategoryId, bool IsActive, List<ProductReviewResponse>? Reviews);
    private sealed record PagedResponse(List<ProductResponse> Items);
}
