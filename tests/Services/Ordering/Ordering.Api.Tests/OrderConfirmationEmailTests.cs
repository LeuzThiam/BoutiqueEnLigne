using System.Net.Http.Headers;
using System.Net.Http.Json;
using Ordering.Application;

namespace Ordering.Api.Tests;

public class OrderConfirmationEmailTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Webhook_PaymentSucceeded_AuthenticatedCustomer_SendsConfirmationEmail()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var productId = Guid.NewGuid();
        factory.CatalogClient.AddProduct(new ProductSnapshot(productId, "Produit", 10m, 5));
        factory.StockClient.SetStock(productId, 5);
        var customerId = Guid.NewGuid();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.GenerateTokenForEmail(customerId, email));
        await _client.PostAsJsonAsync($"/api/ordering/cart/{customerId}/items", new { productId, quantity = 2 });

        var checkoutResponse = await _client.PostAsync($"/api/ordering/checkout/{customerId}", null);
        var order = await checkoutResponse.Content.ReadFromJsonAsync<OrderDto>();

        var intentResponse = await _client.PostAsync($"/api/ordering/orders/{order!.Id}/payment-intent?customerId={customerId}", null);
        var intent = await intentResponse.Content.ReadFromJsonAsync<PaymentIntentDto>();
        var providerPaymentId = intent!.ClientSecret.Replace("_secret", "");

        await SendWebhookAsync($"evt_email_1|payment_intent.succeeded|{providerPaymentId}");

        var sentEmail = factory.EmailSender.SentEmails.Single(e => e.To == email);
        Assert.Contains(order.Id.ToString("N"), sentEmail.Subject);
        Assert.Contains("Produit", sentEmail.Body);
        Assert.Contains("20,00", sentEmail.Body);
    }

    [Fact]
    public async Task Webhook_PaymentSucceeded_AnonymousCheckout_DoesNotSendEmail()
    {
        // Non-régression : le checkout anonyme (Issue #6) n'a pas d'adresse email connue - pas
        // d'email à envoyer, le webhook ne doit pas échouer pour autant (Issue #64).
        var productId = Guid.NewGuid();
        factory.CatalogClient.AddProduct(new ProductSnapshot(productId, "Produit", 10m, 5));
        factory.StockClient.SetStock(productId, 5);
        var customerId = Guid.NewGuid();
        using var anonymousClient = factory.CreateClient();
        await anonymousClient.PostAsJsonAsync($"/api/ordering/cart/{customerId}/items", new { productId, quantity = 1 });

        var checkoutResponse = await anonymousClient.PostAsync($"/api/ordering/checkout/{customerId}", null);
        var order = await checkoutResponse.Content.ReadFromJsonAsync<OrderDto>();

        var intentResponse = await anonymousClient.PostAsync($"/api/ordering/orders/{order!.Id}/payment-intent?customerId={customerId}", null);
        var intent = await intentResponse.Content.ReadFromJsonAsync<PaymentIntentDto>();
        var providerPaymentId = intent!.ClientSecret.Replace("_secret", "");

        await SendWebhookAsync($"evt_email_2|payment_intent.succeeded|{providerPaymentId}");

        Assert.DoesNotContain(factory.EmailSender.SentEmails, e => e.Subject.Contains(order.Id.ToString("N")));
    }

    private async Task<HttpResponseMessage> SendWebhookAsync(string payload)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/ordering/payments/webhook")
        {
            Content = new StringContent(payload)
        };
        request.Headers.Add("Stripe-Signature", FakePaymentGateway.ValidSignature);
        return await _client.SendAsync(request);
    }
}
