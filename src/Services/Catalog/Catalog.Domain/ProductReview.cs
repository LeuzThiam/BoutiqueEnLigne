using Catalog.Domain.Common;

namespace Catalog.Domain;

// Avis client sur un produit - alimenté par l'import dummyjson.com (avis fictifs, CustomerId
// null) ou par un vrai client authentifié via Product.AddReview (Issue #68). Même pattern que
// ProductVariant : entité enfant avec Id généré par le Domain, jamais par la DB.
public sealed class ProductReview
{
    public Guid Id { get; }
    // null pour un avis importé (dummyjson.com) - jamais null pour un avis d'un vrai client,
    // sert à n'autoriser qu'un seul avis par client et par produit (voir Product.AddReview).
    public Guid? CustomerId { get; }
    public int Rating { get; private set; }
    public string Comment { get; private set; }
    public string ReviewerName { get; private set; }
    public string ReviewerEmail { get; private set; }
    public DateTime ReviewedAtUtc { get; private set; }

    private ProductReview(Guid id, Guid? customerId, int rating, string comment, string reviewerName, string reviewerEmail, DateTime reviewedAtUtc)
    {
        Id = id;
        CustomerId = customerId;
        Rating = rating;
        Comment = comment;
        ReviewerName = reviewerName;
        ReviewerEmail = reviewerEmail;
        ReviewedAtUtc = reviewedAtUtc;
    }

    internal static ProductReview Create(int rating, string comment, string reviewerName, string reviewerEmail, DateTime reviewedAtUtc, Guid? customerId = null)
    {
        if (rating < 1 || rating > 5)
        {
            throw new DomainException("La note doit être comprise entre 1 et 5.");
        }

        if (string.IsNullOrWhiteSpace(comment))
        {
            throw new DomainException("Le commentaire est requis.");
        }

        if (string.IsNullOrWhiteSpace(reviewerName))
        {
            throw new DomainException("Le nom de l'auteur est requis.");
        }

        return new ProductReview(Guid.NewGuid(), customerId, rating, comment.Trim(), reviewerName.Trim(), reviewerEmail.Trim(), reviewedAtUtc);
    }
}
