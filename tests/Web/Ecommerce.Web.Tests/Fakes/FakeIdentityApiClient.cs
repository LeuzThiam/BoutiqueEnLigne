using Ecommerce.Web.Clients;
using Ecommerce.Web.Models;

namespace Ecommerce.Web.Tests.Fakes;

public sealed class FakeIdentityApiClient : IIdentityApiClient
{
    public LoginResult? LoginResult { get; set; }
    public IdentityApiException? LoginException { get; set; }
    public RegisterResult RegisterResult { get; set; } = new(true);
    public List<UserAdminDto> Users { get; } = [];
    public IdentityApiException? PromoteException { get; set; }
    public IdentityApiException? DemoteException { get; set; }
    public Guid? LastPromotedUserId { get; private set; }
    public Guid? LastDemotedUserId { get; private set; }

    public Task<LoginResult?> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        if (LoginException is not null)
        {
            throw LoginException;
        }

        return Task.FromResult(LoginResult);
    }

    public Task<RegisterResult> RegisterAsync(string email, string password, string displayName, CancellationToken cancellationToken)
        => Task.FromResult(RegisterResult);

    public Task<UserDto?> GetProfileAsync(string accessToken, CancellationToken cancellationToken)
        => Task.FromResult<UserDto?>(null);

    public Task<UserDto?> UpdateProfileAsync(string accessToken, string displayName, CancellationToken cancellationToken)
        => Task.FromResult<UserDto?>(null);

    public Task<IReadOnlyList<AddressDto>> GetAddressesAsync(string accessToken, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<AddressDto>>([]);

    public Task AddAddressAsync(string accessToken, string line1, string? line2, string city, string postalCode, string country, CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task<IReadOnlyList<UserAdminDto>> GetAllUsersAdminAsync(string accessToken, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<UserAdminDto>>(Users);

    public Task PromoteUserAsync(string accessToken, Guid userId, CancellationToken cancellationToken)
    {
        LastPromotedUserId = userId;
        if (PromoteException is not null)
        {
            throw PromoteException;
        }

        return Task.CompletedTask;
    }

    public Task DemoteUserAsync(string accessToken, Guid userId, CancellationToken cancellationToken)
    {
        LastDemotedUserId = userId;
        if (DemoteException is not null)
        {
            throw DemoteException;
        }

        return Task.CompletedTask;
    }
}
