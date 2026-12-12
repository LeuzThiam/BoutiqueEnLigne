namespace Ordering.Application;

public interface IOrderService
{
    Task<OrderDto> CheckoutAsync(Guid customerId, string? customerEmail, CancellationToken cancellationToken);
}
