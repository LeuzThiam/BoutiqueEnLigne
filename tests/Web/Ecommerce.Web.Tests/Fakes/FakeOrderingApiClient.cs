using Ecommerce.Web.Clients;
using Ecommerce.Web.Models;

namespace Ecommerce.Web.Tests.Fakes;

public sealed class FakeOrderingApiClient : IOrderingApiClient
{
    public Dictionary<Guid, CartDto> CartsByCustomer { get; } = [];
    public List<(Guid CustomerId, Guid ProductId, int Quantity)> AddItemCalls { get; } = [];
    public OrderDto? CheckoutResult { get; set; }
    public PaymentIntentDto PaymentIntentResult { get; set; } = new("secret_test");
    public List<OrderDto> OrderHistory { get; } = [];
    public bool RefundCalled { get; private set; }

    public Task<CartDto> GetCartAsync(Guid customerId, CancellationToken cancellationToken)
    {
        if (!CartsByCustomer.TryGetValue(customerId, out var cart))
        {
            cart = new CartDto(Guid.NewGuid(), customerId, [], 0m);
        }

        return Task.FromResult(cart);
    }

    public Task<CartDto?> AddItemAsync(Guid customerId, Guid productId, int quantity, CancellationToken cancellationToken)
    {
        AddItemCalls.Add((customerId, productId, quantity));
        return Task.FromResult<CartDto?>(null);
    }

    public Task<CartDto?> UpdateItemQuantityAsync(Guid customerId, Guid productId, int quantity, CancellationToken cancellationToken)
        => Task.FromResult<CartDto?>(null);

    public Task<CartDto?> RemoveItemAsync(Guid customerId, Guid productId, CancellationToken cancellationToken)
        => Task.FromResult<CartDto?>(null);

    public Task<OrderDto?> CheckoutAsync(Guid customerId, CancellationToken cancellationToken)
        => Task.FromResult(CheckoutResult);

    public Task<PaymentIntentDto> CreatePaymentIntentAsync(Guid orderId, Guid customerId, CancellationToken cancellationToken)
        => Task.FromResult(PaymentIntentResult);

    public Task<IReadOnlyList<OrderDto>> GetOrderHistoryAsync(string accessToken, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<OrderDto>>(OrderHistory);

    public Task<OrderDto?> GetOrderAsync(string accessToken, Guid orderId, CancellationToken cancellationToken)
        => Task.FromResult(OrderHistory.FirstOrDefault(o => o.Id == orderId));

    public Task<InvoiceDownload> GetInvoiceAsync(string accessToken, Guid orderId, CancellationToken cancellationToken)
        => Task.FromResult(new InvoiceDownload(null, "Not implemented in fake."));

    public Task<IReadOnlyList<OrderDto>> GetAllOrdersAdminAsync(string accessToken, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<OrderDto>>(OrderHistory);

    public Task<OrderDto?> GetOrderAdminAsync(string accessToken, Guid orderId, CancellationToken cancellationToken)
        => Task.FromResult(OrderHistory.FirstOrDefault(o => o.Id == orderId));

    public Task RefundOrderAsync(string accessToken, Guid orderId, CancellationToken cancellationToken)
    {
        RefundCalled = true;
        return Task.CompletedTask;
    }
}
