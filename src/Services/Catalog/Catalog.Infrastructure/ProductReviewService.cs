using Catalog.Application;
using Catalog.Domain.Common;
using Catalog.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Infrastructure;

public sealed class ProductReviewService(ApplicationDbContext dbContext) : IProductReviewService
{
    public async Task<ProductReviewDto?> SubmitReviewAsync(
        Guid productId,
        Guid customerId,
        string customerEmail,
        int rating,
        string comment,
        string reviewerName,
        CancellationToken cancellationToken)
    {
        var product = await dbContext.Products
            .Include(p => p.Reviews)
            .FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        if (product is null)
        {
            return null;
        }

        var review = product.AddReview(customerId, rating, comment, reviewerName, customerEmail);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Rattrape la course entre deux requêtes concurrentes du même client qui passeraient
            // toutes les deux la vérification en mémoire de Product.AddReview avant qu'aucune
            // n'ait sauvegardé - l'index unique (ProductId, CustomerId) tranche en base.
            dbContext.Entry(review).State = EntityState.Detached;
            throw new DomainException("Vous avez déjà laissé un avis pour ce produit.");
        }

        return new ProductReviewDto(review.Id, review.Rating, review.Comment, review.ReviewerName, review.ReviewerEmail, review.ReviewedAtUtc);
    }
}
