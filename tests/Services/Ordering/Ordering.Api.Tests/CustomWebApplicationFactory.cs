using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Ordering.Application;
using Ordering.Infrastructure.Persistence;

namespace Ordering.Api.Tests;

public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    // Clé de test uniquement — jamais utilisée en dehors de ce projet, aucun lien avec une
    // vraie clé de production. Les mêmes valeurs côté Program.cs (via la variable
    // d'environnement ci-dessous) permettent de générer ici des tokens que l'application
    // testée acceptera comme réellement valides.
    private const string TestJwtSecretKey = "test-secret-key-never-used-outside-of-tests-0123456789";
    private const string TestInternalApiKey = "test-internal-api-key-never-used-outside-of-tests";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    public FakeProductCatalogClient CatalogClient { get; } = new();
    public FakeStockReservationClient StockClient { get; } = new();
    public FakePaymentGateway PaymentGateway { get; } = new();
    public FakeEmailSender EmailSender { get; } = new();

    public string GenerateToken(Guid customerId, params string[] roles)
    {
        var claims = new List<Claim> { new(JwtRegisteredClaimNames.Sub, customerId.ToString()) };
        return BuildToken(claims, roles);
    }

    // Variante portant un claim "email" - nécessaire pour tester l'email de confirmation de
    // commande (Issue #64), capturé au checkout depuis ce claim quand le client est authentifié.
    public string GenerateTokenForEmail(Guid customerId, string email, params string[] roles)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, customerId.ToString()),
            new(JwtRegisteredClaimNames.Email, email),
        };
        return BuildToken(claims, roles);
    }

    private static string BuildToken(List<Claim> claims, string[] roles)
    {
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestJwtSecretKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: "Ecommerce",
            audience: "Ecommerce",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _connection.Open();

        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", "Data Source=:memory:");
        Environment.SetEnvironmentVariable("Services__CatalogApi", "http://localhost");
        Environment.SetEnvironmentVariable("Jwt__SecretKey", TestJwtSecretKey);
        Environment.SetEnvironmentVariable("Internal__ApiKey", TestInternalApiKey);

        builder.UseEnvironment("Testing");

        builder.ConfigureServices(services =>
        {
            var efCoreDescriptors = services
                .Where(d => d.ServiceType.FullName?.Contains("EntityFrameworkCore") == true
                    || d.ServiceType == typeof(ApplicationDbContext))
                .ToList();

            foreach (var descriptor in efCoreDescriptors)
            {
                services.Remove(descriptor);
            }

            services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(_connection));

            // Remplace le vrai client HTTP par notre faux, configurable depuis les tests.
            services.RemoveAll<IProductCatalogClient>();
            services.AddSingleton<IProductCatalogClient>(CatalogClient);

            services.RemoveAll<IStockReservationClient>();
            services.AddSingleton<IStockReservationClient>(StockClient);

            services.RemoveAll<IPaymentGateway>();
            services.AddSingleton<IPaymentGateway>(PaymentGateway);

            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(EmailSender);

            using var scope = services.BuildServiceProvider().CreateScope();
            scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureCreated();
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _connection.Dispose();
    }
}
