using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.IntegrationTests.Fixtures;

namespace Smartclean.IntegrationTests.CleanCheck;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class CleaningLocationIntegrationTests
    : PostgreSqlIntegrationTestBase
{
    private readonly List<int> _companyIds = [];

    public CleaningLocationIntegrationTests(
        PostgreSqlDatabaseFixture database)
        : base(database)
    {
    }

    [Fact]
    public async Task Location_CannotBeReadThroughAnotherCompany()
    {
        using var scope = CreateScope();

        var companies = scope.ServiceProvider
            .GetRequiredService<ICompanyRepository>();

        var locations = scope.ServiceProvider
            .GetRequiredService<ICleaningLocationRepository>();

        try
        {
            var companyA = await CreateCompanyAsync(companies);
            var companyB = await CreateCompanyAsync(companies);

            var locationId = await CreateLocationAsync(
                locations, companyA);

            var location = await locations.GetByIdAsync(companyA, locationId, TestContext.Current.CancellationToken);

            Assert.NotNull(location);
            Assert.Equal(companyA, location.CompanyId);

            var wrongCompany = await locations.GetByIdAsync(companyB, locationId, TestContext.Current.CancellationToken);

            Assert.Null(wrongCompany);
        }
        finally
        {
            await CleanupAsync();
        }
    }

    [Fact]
    public async Task LocationAccess_InactiveAndDuplicate_AreRejected()
    {
        var customer = await CreateUserAsync(
            role: AppRoles.Customer);

        using var scope = CreateScope();

        var companies = scope.ServiceProvider
            .GetRequiredService<ICompanyRepository>();

        var locations = scope.ServiceProvider
            .GetRequiredService<ICleaningLocationRepository>();

        try
        {
            var companyId = await CreateCompanyAsync(companies);

            var locationId = await CreateLocationAsync(
                locations, companyId);

            var membershipId = await LinkCustomerAsync(
                companies, companyId, customer.Id);

            Assert.Equal(
                CleaningLocationWriteResult.Success,
                await locations.SetStatusAsync(companyId, locationId, false, TestContext.Current.CancellationToken));

            Assert.Equal(
                LocationAccessGrantResult.LocationInactive,
                await locations.GrantAccessAsync(companyId, locationId, membershipId, TestContext.Current.CancellationToken));

            Assert.Equal(
                CleaningLocationWriteResult.Success,
                await locations.SetStatusAsync(companyId, locationId, true, TestContext.Current.CancellationToken));

            Assert.Equal(
                CompanyWriteResult.Success,
                await companies.SetStatusAsync(companyId, false, TestContext.Current.CancellationToken));

            Assert.Equal(
                LocationAccessGrantResult.CompanyInactive,
                await locations.GrantAccessAsync(companyId, locationId, membershipId, TestContext.Current.CancellationToken));

            Assert.Equal(
                CompanyWriteResult.Success,
                await companies.SetStatusAsync(companyId, true, TestContext.Current.CancellationToken));

            Assert.Equal(
                LocationAccessGrantResult.Granted,
                await locations.GrantAccessAsync(companyId, locationId, membershipId, TestContext.Current.CancellationToken));

            Assert.Equal(
                LocationAccessGrantResult.AlreadyGranted,
                await locations.GrantAccessAsync(companyId, locationId, membershipId, TestContext.Current.CancellationToken));

            await using var context = Database.CreateDbContext();

            Assert.Equal(
                1,
                await context.Set<CustomerLocationAccess>()
                    .CountAsync(x =>
                        x.LocationId == locationId &&
                        x.CompanyCustomerId == membershipId, cancellationToken: TestContext.Current.CancellationToken));
        }
        finally
        {
            await CleanupAsync();
        }
    }

    [Fact]
    public async Task UnlinkCustomer_DeletesOnlyOwnCompanyAccess()
    {
        var customer = await CreateUserAsync(
            role: AppRoles.Customer);

        using var scope = CreateScope();

        var companies = scope.ServiceProvider
            .GetRequiredService<ICompanyRepository>();

        var locations = scope.ServiceProvider
            .GetRequiredService<ICleaningLocationRepository>();

        try
        {
            var companyA = await CreateCompanyAsync(companies);
            var companyB = await CreateCompanyAsync(companies);

            var locationA = await CreateLocationAsync(
                locations, companyA);

            var locationB = await CreateLocationAsync(
                locations, companyB);

            var membershipA = await LinkCustomerAsync(
                companies, companyA, customer.Id);

            var membershipB = await LinkCustomerAsync(
                companies, companyB, customer.Id);

            Assert.Equal(
                LocationAccessGrantResult.CompanyCustomerNotFound,
                await locations.GrantAccessAsync(companyA, locationA, membershipB, TestContext.Current.CancellationToken));

            Assert.Equal(
                LocationAccessGrantResult.Granted,
                await locations.GrantAccessAsync(companyA, locationA, membershipA, TestContext.Current.CancellationToken));

            Assert.Equal(
                LocationAccessGrantResult.Granted,
                await locations.GrantAccessAsync(companyB, locationB, membershipB, TestContext.Current.CancellationToken));

            Assert.Equal(
                CompanyCustomerUnlinkResult.Removed,
                await companies.UnlinkCustomerAsync(companyA, customer.Id, TestContext.Current.CancellationToken));

            await using var context = Database.CreateDbContext();

            Assert.False(
                await context.Set<CustomerLocationAccess>()
                    .AnyAsync(x =>
                        x.CompanyId == companyA &&
                        x.CompanyCustomerId == membershipA, cancellationToken: TestContext.Current.CancellationToken));

            Assert.True(
                await context.Set<CustomerLocationAccess>()
                    .AnyAsync(x =>
                        x.CompanyId == companyB &&
                        x.LocationId == locationB &&
                        x.CompanyCustomerId == membershipB, cancellationToken: TestContext.Current.CancellationToken));

            Assert.True(
                await context.Users.AnyAsync(x => x.Id == customer.Id, cancellationToken: TestContext.Current.CancellationToken));

            Assert.True(
                await context.Set<CompanyCustomer>()
                    .AnyAsync(x =>
                        x.Id == membershipB &&
                        x.CompanyId == companyB, cancellationToken: TestContext.Current.CancellationToken));
        }
        finally
        {
            await CleanupAsync();
        }
    }

    private async Task<int> CreateCompanyAsync(
        ICompanyRepository repository)
    {
        var companyId = await repository.CreateAsync(
            new Company
            {
                Name = $"CC03-Test-{Guid.NewGuid():N}",
                Street = "Teststraße",
                HouseNumber = "10",
                ZipCode = "38518",
                City = "Gifhorn",
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });

        _companyIds.Add(companyId);

        return companyId;
    }

    private static async Task<int> CreateLocationAsync(
        ICleaningLocationRepository repository,
        int companyId)
    {
        var result = await repository.CreateAsync(
            new CleaningLocation
            {
                CompanyId = companyId,
                Name = $"Location-{Guid.NewGuid():N}",
                Street = "Teststraße",
                HouseNumber = "20",
                ZipCode = "38518",
                City = "Gifhorn",
                AreaInSquareMeters = 150.50m,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });

        Assert.Equal(
            CleaningLocationWriteResult.Success,
            result.Status);

        return result.LocationId
            ?? throw new InvalidOperationException(
                "Location ID is missing.");
    }

    private static async Task<int> LinkCustomerAsync(
        ICompanyRepository repository,
        int companyId,
        string customerUserId)
    {
        Assert.Equal(
            CompanyCustomerLinkResult.Linked,
            await repository.LinkCustomerAsync(
                companyId, customerUserId));

        var customers = await repository.GetCustomersAsync(
            companyId, new CompanyCustomerParams());

        Assert.NotNull(customers);

        var membership = Assert.Single(customers.Items);

        Assert.Equal(customerUserId, membership.CustomerUserId);

        return membership.Id;
    }

    private async Task CleanupAsync()
    {
        await using var context = Database.CreateDbContext();

        await context.Set<CustomerLocationAccess>()
            .Where(x => _companyIds.Contains(x.CompanyId))
            .ExecuteDeleteAsync();

        await context.Set<CleaningLocation>()
            .Where(x => _companyIds.Contains(x.CompanyId))
            .ExecuteDeleteAsync();

        await context.Set<CompanyCustomer>()
            .Where(x => _companyIds.Contains(x.CompanyId))
            .ExecuteDeleteAsync();

        await context.Set<Company>()
            .Where(x => _companyIds.Contains(x.Id))
            .ExecuteDeleteAsync();
    }
}