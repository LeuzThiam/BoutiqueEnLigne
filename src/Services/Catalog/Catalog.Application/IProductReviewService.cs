namespace Catalog.Application;

public interface IProductReviewService
{
    // Retourne null si le produit n'existe pas (404) - une DomainException (second avis du même
    // client, note hors 1-5, ...) est laissée remonter, traduite en Problem Details par le
    // gestionnaire global (Issue #68).
    Task<ProductReviewDto?> SubmitReviewAsync(
        Guid productId,
        Guid customerId,
        string customerEmail,
        int rating,
        string comment,
        string reviewerName,
        CancellationToken cancellationToken);
}
