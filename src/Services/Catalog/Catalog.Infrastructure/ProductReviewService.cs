using Catalog.Application;
using Catalog.Infrastructure.Persistence;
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
        await dbContext.SaveChangesAsync(cancellationToken);

        return new ProductReviewDto(review.Id, review.Rating, review.Comment, review.ReviewerName, review.ReviewerEmail, review.ReviewedAtUtc);
    }
}
