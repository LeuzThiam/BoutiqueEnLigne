using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Ecommerce.Web.Tests.Fakes;

// RedirectToAction/LocalRedirect passent par ControllerBase.Url, résolu via IUrlHelperFactory -
// sans ça, tout appel à ces méthodes jette dans un contrôleur testé hors pipeline ASP.NET Core.
public sealed class StubUrlHelper(ActionContext actionContext) : IUrlHelper
{
    public ActionContext ActionContext { get; } = actionContext;
    public string? Action(UrlActionContext actionContext) => null;
    public string? Content(string? contentPath) => contentPath;
    public bool IsLocalUrl(string? url) => url is not null && url.StartsWith('/');
    public string? Link(string? routeName, object? values) => null;
    public string? RouteUrl(UrlRouteContext routeContext) => null;
}

public sealed class StubUrlHelperFactory : IUrlHelperFactory
{
    public IUrlHelper GetUrlHelper(ActionContext context) => new StubUrlHelper(context);
}
