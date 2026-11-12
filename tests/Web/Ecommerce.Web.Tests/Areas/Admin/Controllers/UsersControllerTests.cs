using Ecommerce.Web.Areas.Admin.Controllers;
using Ecommerce.Web.Clients;
using Ecommerce.Web.Tests.Fakes;
using Ecommerce.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Mvc;

namespace Ecommerce.Web.Tests.Areas.Admin.Controllers;

public class UsersControllerTests
{
    private static UsersController CreateController(FakeIdentityApiClient identityClient, Guid currentUserId)
    {
        var httpContext = ControllerTestHelper.CreateHttpContext();
        ControllerTestHelper.SetAuthenticatedUser(httpContext, currentUserId, "token-abc", "Administrator");
        var controller = new UsersController(identityClient)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
        };
        ControllerTestHelper.AttachTempData(controller);
        return controller;
    }

    [Fact]
    public async Task Promote_Success_SetsSuccessMessageAndRedirectsToIndex()
    {
        var identityClient = new FakeIdentityApiClient();
        var controller = CreateController(identityClient, Guid.NewGuid());
        var targetUserId = Guid.NewGuid();

        var result = await controller.Promote(targetUserId, CancellationToken.None);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(targetUserId, identityClient.LastPromotedUserId);
        Assert.Equal("Utilisateur promu administrateur.", controller.TempData["Success"]);
    }

    [Fact]
    public async Task Demote_WhenApiRejectsSelfDemotion_ShowsServerErrorInsteadOfCrashing()
    {
        var identityClient = new FakeIdentityApiClient
        {
            DemoteException = new IdentityApiException("Vous ne pouvez pas retirer vos propres droits administrateur."),
        };
        var currentUserId = Guid.NewGuid();
        var controller = CreateController(identityClient, currentUserId);

        var result = await controller.Demote(currentUserId, CancellationToken.None);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(
            "Vous ne pouvez pas retirer vos propres droits administrateur.",
            controller.TempData["Error"]);
    }
}
