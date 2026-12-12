using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Ordering.Application;
using Ordering.Domain;
using Ordering.Domain.Common;
using Ordering.Infrastructure;
using Ordering.Infrastructure.Emailing;
using Ordering.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("La chaîne de connexion DefaultConnection est requise.");

builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddHealthChecks().AddDbContextCheck<ApplicationDbContext>();

var catalogApiBaseUrl = builder.Configuration["Services:CatalogApi"]
    ?? throw new InvalidOperationException("La configuration Services:CatalogApi est requise.");

builder.Services.AddHttpClient<IProductCatalogClient, HttpProductCatalogClient>(client =>
{
    client.BaseAddress = new Uri(catalogApiBaseUrl);
});

// Catalog.Api protège ses endpoints internes de stock par une clé partagée plutôt qu'un rôle,
// puisque cet appel est fait de service à service et ne porte pas de JWT utilisateur (Issue #62).
var internalApiKey = builder.Configuration["Internal:ApiKey"]
    ?? throw new InvalidOperationException("Internal:ApiKey est requis — doit être identique sur Catalog.Api et Ordering.Api.");

builder.Services.AddHttpClient<IStockReservationClient, HttpStockReservationClient>(client =>
{
    client.BaseAddress = new Uri(catalogApiBaseUrl);
    client.DefaultRequestHeaders.Add("X-Internal-Api-Key", internalApiKey);
});

builder.Services.AddScoped<ICartRepository, CartRepository>();
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<IOrderService, CheckoutService>();

builder.Services.AddOptions<StripeOptions>().Bind(builder.Configuration.GetSection(StripeOptions.SectionName));
builder.Services.AddScoped<IPaymentGateway, StripePaymentGateway>();
builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();
builder.Services.AddScoped<IPaymentService, PaymentService>();

// En Production, l'email de confirmation de commande part réellement par SMTP (même pattern
// qu'Identity.Api). Partout ailleurs (Development, Testing), on se contente de le logguer.
if (builder.Environment.IsProduction())
{
    builder.Services.AddOptions<SmtpOptions>().Bind(builder.Configuration.GetSection(SmtpOptions.SectionName));
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
}
else
{
    builder.Services.AddSingleton<IEmailSender, DevelopmentEmailSender>();
}

// Licence Community QuestPDF — gratuite, requise par la bibliothèque dès le premier appel de
// génération, peu importe l'environnement.
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
builder.Services.AddScoped<IInvoicePdfGenerator, QuestPdfInvoiceGenerator>();
builder.Services.AddScoped<IInvoiceService, InvoiceService>();

// Même clé de signature que Identity.Api — c'est ce qui permet à ce service de valider
// l'identité d'un appelant sans dépendre directement d'Identity.Api à l'exécution.
var jwtSecretKey = builder.Configuration["Jwt:SecretKey"]
    ?? throw new InvalidOperationException("Jwt:SecretKey est requis — doit être identique sur Identity.Api, Catalog.Api et Ordering.Api.");
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "Ecommerce";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "Ecommerce";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecretKey)),
            ValidateLifetime = true,
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("AdminOnly", policy => policy.RequireRole("Administrator"));

var app = builder.Build();

// Gestionnaire global : traduit toute DomainException (violation d'une règle métier) en Problem
// Details 400 avec le message du domaine, au lieu de laisser chaque endpoint répéter son propre
// try/catch. Toute autre exception est logguée (jamais avalée silencieusement) puis renvoyée
// comme Problem Details 500 générique, sans fuite de détails internes au client.
app.UseExceptionHandler(exceptionApp => exceptionApp.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;

    if (exception is DomainException domainException)
    {
        await Results.Problem(title: "Règle métier violée", detail: domainException.Message, statusCode: StatusCodes.Status400BadRequest)
            .ExecuteAsync(context);
        return;
    }

    context.RequestServices.GetRequiredService<ILogger<Program>>()
        .LogError(exception, "Erreur non gérée lors du traitement de {Method} {Path}", context.Request.Method, context.Request.Path);

    await Results.Problem(title: "Une erreur inattendue est survenue.", statusCode: StatusCodes.Status500InternalServerError)
        .ExecuteAsync(context);
}));

if (!app.Environment.IsEnvironment("Testing"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseAuthorization();

// Le panier et le checkout restent accessibles par customerId de route (panier anonyme, cookie
// côté Web - voir Issue #6) : un visiteur non connecté doit pouvoir acheter. Seule la consultation
// de l'historique (ci-dessous) exige une identité authentifiée, puisqu'un client sans compte n'a
// justement rien à "retrouver" d'une visite à l'autre.
//
// Un visiteur anonyme prouve son droit sur ce customerId par la simple connaissance du GUID
// (stocké uniquement dans son cookie, cf. CustomerCookie côté Web) - on ne peut pas vérifier son
// identité autrement puisqu'il n'a pas de compte. Un visiteur authentifié, en revanche, ne doit
// JAMAIS pouvoir agir pour un autre customerId que le sien, même s'il le connaît (ex. visible
// côté vue admin) - sinon il peut lire/modifier le panier ou déclencher le checkout de n'importe
// quel autre compte (Issue #62).
app.MapGet("/api/ordering/cart/{customerId}", async (
    Guid customerId,
    ClaimsPrincipal principal,
    ICartService cartService,
    CancellationToken cancellationToken) =>
{
    if (!CanActAsCustomer(customerId, principal))
    {
        return Results.NotFound();
    }

    return Results.Ok(await cartService.GetAsync(customerId, cancellationToken));
});

app.MapPost("/api/ordering/cart/{customerId}/items", async (
    Guid customerId,
    AddCartItemRequest request,
    ClaimsPrincipal principal,
    ICartService cartService,
    CancellationToken cancellationToken) =>
{
    if (!CanActAsCustomer(customerId, principal))
    {
        return Results.NotFound();
    }

    return Results.Ok(await cartService.AddItemAsync(customerId, request.ProductId, request.Quantity, cancellationToken));
});

app.MapPut("/api/ordering/cart/{customerId}/items/{productId}", async (
    Guid customerId,
    Guid productId,
    UpdateCartItemQuantityRequest request,
    ClaimsPrincipal principal,
    ICartService cartService,
    CancellationToken cancellationToken) =>
{
    if (!CanActAsCustomer(customerId, principal))
    {
        return Results.NotFound();
    }

    return Results.Ok(await cartService.UpdateQuantityAsync(customerId, productId, request.Quantity, cancellationToken));
});

app.MapDelete("/api/ordering/cart/{customerId}/items/{productId}", async (
    Guid customerId,
    Guid productId,
    ClaimsPrincipal principal,
    ICartService cartService,
    CancellationToken cancellationToken) =>
{
    if (!CanActAsCustomer(customerId, principal))
    {
        return Results.NotFound();
    }

    return Results.Ok(await cartService.RemoveItemAsync(customerId, productId, cancellationToken));
});

app.MapPost("/api/ordering/checkout/{customerId}", async (
    Guid customerId,
    ClaimsPrincipal principal,
    IOrderService orderService,
    CancellationToken cancellationToken) =>
{
    if (!CanActAsCustomer(customerId, principal))
    {
        return Results.NotFound();
    }

    // null pour un checkout anonyme (Issue #6) - l'email ne sert qu'à la confirmation de
    // commande (Issue #64), jamais à l'autorisation.
    var customerEmail = principal.Identity?.IsAuthenticated == true
        ? principal.FindFirstValue(ClaimTypes.Email)
        : null;

    var order = await orderService.CheckoutAsync(customerId, customerEmail, cancellationToken);
    return Results.Created($"/api/ordering/orders/{order.Id}", order);
});

app.MapGet("/api/ordering/orders", async (
    ClaimsPrincipal principal,
    IOrderRepository orderRepository,
    CancellationToken cancellationToken) =>
{
    var orders = await orderRepository.GetByCustomerIdAsync(GetCustomerId(principal), cancellationToken);
    return Results.Ok(orders.Select(o => ToOrderDto(o)));
})
.RequireAuthorization()
.WithName("GetOrderHistory");

app.MapGet("/api/ordering/orders/{orderId:guid}", async (
    Guid orderId,
    ClaimsPrincipal principal,
    IOrderRepository orderRepository,
    IPaymentRepository paymentRepository,
    CancellationToken cancellationToken) =>
{
    var order = await orderRepository.GetByIdAsync(orderId, cancellationToken);

    // Toujours répondre 404 (jamais 403) quand la commande appartient à quelqu'un d'autre : on ne
    // révèle même pas qu'un identifiant deviné correspond à une commande qui existe.
    if (order is null || order.CustomerId != GetCustomerId(principal))
    {
        return Results.NotFound();
    }

    var payments = await paymentRepository.GetByOrderIdAsync(orderId, cancellationToken);
    return Results.Ok(ToOrderDto(order, payments));
})
.RequireAuthorization()
.WithName("GetOrder");

app.MapGet("/api/ordering/orders/{orderId:guid}/invoice", async (
    Guid orderId,
    ClaimsPrincipal principal,
    IOrderRepository orderRepository,
    IInvoiceService invoiceService,
    CancellationToken cancellationToken) =>
{
    var order = await orderRepository.GetByIdAsync(orderId, cancellationToken);

    // Même règle de confidentialité que GetOrder : 404, jamais 403, sur une commande qui n'est
    // pas la sienne.
    if (order is null || order.CustomerId != GetCustomerId(principal))
    {
        return Results.NotFound();
    }

    var pdfBytes = invoiceService.GenerateInvoice(order);
    return Results.File(pdfBytes, "application/pdf", $"facture-{order.Id}.pdf");
})
.RequireAuthorization()
.WithName("DownloadInvoice");

app.MapPost("/api/ordering/orders/{orderId:guid}/refund", async (
    Guid orderId,
    IPaymentService paymentService,
    CancellationToken cancellationToken) =>
{
    await paymentService.RefundAsync(orderId, cancellationToken);
    return Results.NoContent();
})
.RequireAuthorization("AdminOnly")
.WithName("RefundOrder");

// Vue administrateur : toutes les commandes de tous les clients, sans filtrage par CustomerId -
// contrairement à GetOrderHistory qui ne montre jamais que les commandes de l'appelant.
app.MapGet("/api/ordering/admin/orders", async (
    IOrderRepository orderRepository,
    CancellationToken cancellationToken) =>
{
    var orders = await orderRepository.GetAllAsync(cancellationToken);
    return Results.Ok(orders.Select(o => ToOrderDto(o)));
})
.RequireAuthorization("AdminOnly")
.WithName("GetAllOrdersAdmin");

app.MapGet("/api/ordering/admin/orders/{orderId:guid}", async (
    Guid orderId,
    IOrderRepository orderRepository,
    IPaymentRepository paymentRepository,
    CancellationToken cancellationToken) =>
{
    var order = await orderRepository.GetByIdAsync(orderId, cancellationToken);
    if (order is null)
    {
        return Results.NotFound();
    }

    var payments = await paymentRepository.GetByOrderIdAsync(orderId, cancellationToken);
    return Results.Ok(ToOrderDto(order, payments));
})
.RequireAuthorization("AdminOnly")
.WithName("GetOrderAdmin");

// customerId est transmis en query string (pas d'en-tête d'auth obligatoire : un checkout
// anonyme doit pouvoir être payé) et revérifié ici contre le vrai propriétaire de la commande -
// même logique de confiance que le panier ci-dessus (Issue #62).
app.MapPost("/api/ordering/orders/{orderId}/payment-intent", async (
    Guid orderId,
    Guid customerId,
    ClaimsPrincipal principal,
    IOrderRepository orderRepository,
    IPaymentService paymentService,
    CancellationToken cancellationToken) =>
{
    var order = await orderRepository.GetByIdAsync(orderId, cancellationToken);
    if (order is null || order.CustomerId != customerId || !CanActAsCustomer(customerId, principal))
    {
        return Results.NotFound();
    }

    return Results.Ok(await paymentService.CreatePaymentIntentAsync(orderId, cancellationToken));
});

// Stripe envoie ce webhook pour confirmer (ou refuser) un paiement. On lit le corps brut de la
// requête (pas de liaison JSON automatique) car la vérification de signature a besoin du texte
// exact, octet pour octet, tel qu'envoyé par Stripe.
app.MapPost("/api/ordering/payments/webhook", async (
    HttpRequest request,
    IPaymentService paymentService,
    CancellationToken cancellationToken) =>
{
    using var reader = new StreamReader(request.Body);
    var payload = await reader.ReadToEndAsync(cancellationToken);
    var signature = request.Headers["Stripe-Signature"].ToString();

    await paymentService.HandleWebhookAsync(payload, signature, cancellationToken);
    return Results.Ok();
});

app.MapHealthChecks("/health/live");

app.Run();

static Guid GetCustomerId(ClaimsPrincipal principal) =>
    Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);

static bool CanActAsCustomer(Guid customerId, ClaimsPrincipal principal) =>
    principal.Identity?.IsAuthenticated != true || GetCustomerId(principal) == customerId;

static OrderDto ToOrderDto(Order order, IReadOnlyList<Payment>? payments = null)
{
    var items = order.Items
        .Select(i => new OrderItemDto(i.ProductId, i.ProductName, i.UnitPrice, i.Quantity, i.Subtotal))
        .ToList();

    var paymentAttempts = payments?
        .Select(p => new PaymentAttemptDto(p.Id, p.Status.ToString(), p.CreatedAtUtc))
        .ToList();

    return new OrderDto(order.Id, order.CustomerId, order.Status.ToString(), items, order.Total, order.CreatedAtUtc, paymentAttempts);
}

record AddCartItemRequest(Guid ProductId, int Quantity);
record UpdateCartItemQuantityRequest(int Quantity);

public partial class Program;
