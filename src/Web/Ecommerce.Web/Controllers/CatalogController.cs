using System.Security.Claims;
using Ecommerce.Web.Clients;
using Ecommerce.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.Web.Controllers;

public sealed class CatalogController(ICatalogApiClient catalogApiClient) : Controller
{
    public async Task<IActionResult> Index(string? query, Guid? categoryId, int page, CancellationToken cancellationToken)
    {
        var products = await catalogApiClient.SearchProductsAsync(query, categoryId, page <= 0 ? 1 : page, cancellationToken);
        ViewBag.Categories = await catalogApiClient.GetCategoriesAsync(cancellationToken);
        ViewBag.Query = query;
        ViewBag.CategoryId = categoryId;

        return View(products);
    }

    public async Task<IActionResult> Categories(CancellationToken cancellationToken)
    {
        var categories = await catalogApiClient.GetCategoriesAsync(cancellationToken);
        return View(categories);
    }

    [HttpGet("Catalog/Product/{slug}")]
    public async Task<IActionResult> Product(string slug, CancellationToken cancellationToken)
    {
        var product = await catalogApiClient.GetProductBySlugAsync(slug, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        return View(product);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitReview(Guid productId, string slug, int rating, string comment, string reviewerName, CancellationToken cancellationToken)
    {
        try
        {
            await catalogApiClient.SubmitReviewAsync(GetAccessToken(), productId, rating, comment, reviewerName, cancellationToken);
            TempData["Success"] = "Merci pour votre avis !";
        }
        catch (CatalogApiException ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Product), new { slug });
    }

    private string GetAccessToken() => User.FindFirstValue(WebClaimTypes.AccessToken)!;
}
