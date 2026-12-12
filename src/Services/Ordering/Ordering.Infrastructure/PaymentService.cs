using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Ordering.Application;
using Ordering.Domain;
using Ordering.Domain.Common;

namespace Ordering.Infrastructure;

public sealed class PaymentService(
    IOrderRepository orderRepository,
    IPaymentRepository paymentRepository,
    IPaymentGateway paymentGateway,
    IStockReservationClient stockClient,
    IEmailSender emailSender,
    ILogger<PaymentService> logger) : IPaymentService
{
    public async Task<PaymentIntentDto> CreatePaymentIntentAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var order = await orderRepository.GetByIdAsync(orderId, cancellationToken)
            ?? throw new DomainException("Cette commande n'existe pas.");

        if (order.Status != OrderStatus.PendingPayment)
        {
            throw new DomainException("Cette commande n'est plus en attente de paiement.");
        }

        var payment = Payment.Create(order.Id, order.Total);
        var intent = await paymentGateway.CreatePaymentIntentAsync(order.Total, "cad", cancellationToken);
        payment.AttachProviderPaymentId(intent.ProviderPaymentId);

        await paymentRepository.AddAsync(payment, cancellationToken);
        await paymentRepository.SaveChangesAsync(cancellationToken);

        return new PaymentIntentDto(intent.ClientSecret);
    }

    public async Task HandleWebhookAsync(string payload, string signatureHeader, CancellationToken cancellationToken)
    {
        // ParseWebhookEvent retourne null si la signature est invalide ou absente — dans ce
        // cas on ne touche à rien du tout. Aucune commande n'est jamais confirmée sans un
        // webhook réellement signé par Stripe.
        var webhookEvent = paymentGateway.ParseWebhookEvent(payload, signatureHeader);
        if (webhookEvent is null)
        {
            logger.LogWarning("Webhook Stripe rejeté : signature invalide ou absente.");
            return;
        }

        logger.LogInformation("Webhook Stripe reçu : {Type} pour {ProviderPaymentId}", webhookEvent.Type, webhookEvent.ProviderPaymentId);

        // Idempotence : si on a déjà traité cet événement (Stripe garantit "au moins une fois",
        // donc des doublons arrivent), on s'arrête ici sans rien refaire.
        if (await paymentRepository.HasProcessedEventAsync(webhookEvent.EventId, cancellationToken))
        {
            logger.LogInformation("Webhook Stripe {EventId} déjà traité, ignoré.", webhookEvent.EventId);
            return;
        }

        var payment = await paymentRepository.GetByProviderPaymentIdAsync(webhookEvent.ProviderPaymentId, cancellationToken);
        if (payment is null)
        {
            logger.LogWarning("Webhook Stripe : aucun paiement trouvé pour {ProviderPaymentId}.", webhookEvent.ProviderPaymentId);
            await paymentRepository.MarkEventAsProcessedAsync(webhookEvent.EventId, cancellationToken);
            await paymentRepository.SaveChangesAsync(cancellationToken);
            return;
        }

        var order = await orderRepository.GetByIdAsync(payment.OrderId, cancellationToken);

        switch (webhookEvent.Type)
        {
            case "payment_intent.succeeded":
                payment.MarkAsSucceeded();
                order?.MarkAsPaid();
                if (order is not null && !string.IsNullOrWhiteSpace(order.CustomerEmail))
                {
                    // Le webhook Stripe est le seul moment où un paiement est authentifié
                    // côté serveur (Issue #64) - jamais envoyé avant, ni depuis la page de
                    // confirmation côté navigateur, qui n'a aucune valeur probante.
                    await emailSender.SendAsync(
                        order.CustomerEmail,
                        $"Confirmation de votre commande #{order.Id:N}",
                        BuildOrderConfirmationBody(order),
                        cancellationToken);
                }
                break;

            case "payment_intent.payment_failed":
                payment.MarkAsFailed();
                if (order is not null)
                {
                    order.Cancel();
                    foreach (var item in order.Items)
                    {
                        await stockClient.ReleaseAsync(item.ProductId, item.Quantity, cancellationToken);
                    }
                }
                break;
        }

        await paymentRepository.MarkEventAsProcessedAsync(webhookEvent.EventId, cancellationToken);
        await paymentRepository.SaveChangesAsync(cancellationToken);
        await orderRepository.SaveChangesAsync(cancellationToken);
    }

    public async Task RefundAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var order = await orderRepository.GetByIdAsync(orderId, cancellationToken)
            ?? throw new DomainException("Cette commande n'existe pas.");

        if (order.Status != OrderStatus.Paid)
        {
            throw new DomainException("Cette commande n'est pas payée, elle ne peut pas être remboursée.");
        }

        var payments = await paymentRepository.GetByOrderIdAsync(orderId, cancellationToken);
        var succeededPayment = payments.FirstOrDefault(p => p.Status == PaymentStatus.Succeeded)
            ?? throw new DomainException("Aucun paiement réussi n'a été trouvé pour cette commande.");

        await paymentGateway.RefundAsync(succeededPayment.ProviderPaymentId!, succeededPayment.Amount, cancellationToken);

        succeededPayment.MarkAsRefunded();
        order.Refund();

        await paymentRepository.SaveChangesAsync(cancellationToken);
        await orderRepository.SaveChangesAsync(cancellationToken);
    }

    private static string BuildOrderConfirmationBody(Order order)
    {
        var body = new StringBuilder();
        body.AppendLine($"Merci pour votre commande #{order.Id:N} !");
        body.AppendLine();
        foreach (var item in order.Items)
        {
            body.AppendLine($"- {item.ProductName} x{item.Quantity} : {item.Subtotal.ToString("C", CultureInfo.GetCultureInfo("fr-CA"))}");
        }
        body.AppendLine();
        body.AppendLine($"Total : {order.Total.ToString("C", CultureInfo.GetCultureInfo("fr-CA"))}");

        return body.ToString();
    }
}
