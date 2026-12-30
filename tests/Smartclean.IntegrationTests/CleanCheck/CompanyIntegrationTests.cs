using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smartclean.Application.Interfaces.CleanCheck;
using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Contracts.Sharing.CleanCheck;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.IntegrationTests.Fixtures;

namespace Smartclean.IntegrationTests.CleanCheck;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class CompanyIntegrationTests
    : PostgreSqlIntegrationTestBase
{
    public CompanyIntegrationTests(
        PostgreSqlDatabaseFixture database)
        : base(database)
    {
    }

    [Fact]
    public async Task Company_CreateUpdateAndDeactivate_Succeeds()
    {
        using var scope = CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<ICompanyRepository>();

        var companyName = $"Integration-{Guid.NewGuid():N}";

        var companyId = await repository.CreateAsync(new Company
            {
                Name = companyName,
                Street = "Teststraße",
                HouseNumber = "10",
                ZipCode = "38518",
                City = "Gifhorn",
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            }, TestContext.Current.CancellationToken);

        try
        {
            var company = await repository.GetByIdAsync(companyId, TestContext.Current.CancellationToken);

            Assert.NotNull(company);
            Assert.Equal(companyName, company.Name);
            Assert.True(company.IsActive);

            var result = await repository.UpdateAsync(companyId, new CompanyWriteDTO
                {
                    Name = companyName + "-Updated",
                    Street = "Teststraße",
                    HouseNumber = "20",
                    ZipCode = "38518",
                    City = "Gifhorn"
                }, TestContext.Current.CancellationToken);

            Assert.Equal(CompanyWriteResult.Success, result);

            var updated = await repository.GetByIdAsync(companyId, TestContext.Current.CancellationToken);

            Assert.NotNull(updated);
            Assert.Equal("20", updated.HouseNumber);
            Assert.Equal(companyName + "-Updated", updated.Name);

            Assert.Equal(
                CompanyWriteResult.Success,
                await repository.SetStatusAsync(companyId, false, TestContext.Current.CancellationToken));

            var inactive = await repository.GetByIdAsync(companyId, TestContext.Current.CancellationToken);

            Assert.NotNull(inactive);
            Assert.False(inactive.IsActive);

            var activeCompanies = await repository.GetAllAsync(new CompanyParams
                {
                    Search = companyName,
                    IsActive = true,
                    PageNumber = 1,
                    PageSize = 20
                }, TestContext.Current.CancellationToken);

            Assert.Empty(activeCompanies.Items);
            Assert.Equal(0, activeCompanies.TotalCount);
        }
        finally
        {
            await DeleteTestCompanyAsync(companyId);
        }
    }

    [Fact]
    public async Task LinkCustomer_DuplicateAndUnlink_WorkCorrectly()
    {
        var customer = await CreateUserAsync(
            role: AppRoles.Customer);

        using var scope = CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<ICompanyRepository>();

        var companyId = await CreateTestCompanyAsync(repository);

        try
        {
            Assert.Equal(
                CompanyCustomerLinkResult.Linked,
                await repository.LinkCustomerAsync(companyId, customer.Id, TestContext.Current.CancellationToken));

            Assert.Equal(
                CompanyCustomerLinkResult.AlreadyLinked,
                await repository.LinkCustomerAsync(companyId, customer.Id, TestContext.Current.CancellationToken));

            var customers = await repository.GetCustomersAsync(companyId, new CompanyCustomerParams(), TestContext.Current.CancellationToken);

            Assert.NotNull(customers);
            Assert.Equal(1, customers.TotalCount);

            var linkedCustomer = Assert.Single(customers.Items);

            Assert.Equal(customer.Id, linkedCustomer.CustomerUserId);

            Assert.Equal(
                CompanyCustomerUnlinkResult.Removed,
                await repository.UnlinkCustomerAsync(companyId, customer.Id, TestContext.Current.CancellationToken));

            Assert.Equal(
                CompanyCustomerUnlinkResult.NotLinked,
                await repository.UnlinkCustomerAsync(companyId, customer.Id, TestContext.Current.CancellationToken));

            var remainingCustomers =
                await repository.GetCustomersAsync(companyId, new CompanyCustomerParams(), TestContext.Current.CancellationToken);

            Assert.NotNull(remainingCustomers);
            Assert.Equal(0, remainingCustomers.TotalCount);
            Assert.Empty(remainingCustomers.Items);

            await using var context = Database.CreateDbContext();

            Assert.True(await context.Users.AnyAsync(user => user.Id == customer.Id, cancellationToken: TestContext.Current.CancellationToken));
        }
        finally
        {
            await DeleteTestCompanyAsync(companyId);
        }
    }

    [Theory]
    [InlineData(AppRoles.Admin, true, true, true)]
    [InlineData(AppRoles.Employee, true, true, true)]
    [InlineData(AppRoles.Customer, false, true, true)]
    [InlineData(AppRoles.Customer, true, false, true)]
    [InlineData(AppRoles.Customer, true, true, false)]
    public async Task LinkCustomer_IneligibleUser_IsRejected(
        string role,
        bool emailConfirmed,
        bool isApproved,
        bool withPassword)
    {
        var user = await CreateUserAsync(
            role: role,
            emailConfirmed: emailConfirmed,
            isApproved: isApproved,
            withPassword: withPassword);

        using var scope = CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<ICompanyRepository>();

        var companyId = await CreateTestCompanyAsync(repository);

        try
        {
            var result = await repository.LinkCustomerAsync(companyId, user.Id, TestContext.Current.CancellationToken);

            Assert.Equal(
                CompanyCustomerLinkResult.CustomerNotEligible,
                result);

            var customers = await repository.GetCustomersAsync(companyId, new CompanyCustomerParams(), TestContext.Current.CancellationToken);

            Assert.NotNull(customers);
            Assert.Empty(customers.Items);
            Assert.Equal(0, customers.TotalCount);
        }
        finally
        {
            await DeleteTestCompanyAsync(companyId);
        }
    }

    private static Task<int> CreateTestCompanyAsync(
        ICompanyRepository repository)
    {
        return repository.CreateAsync(new Company
        {
            Name = $"Integration-{Guid.NewGuid():N}",
            Street = "Teststraße",
            HouseNumber = "10",
            ZipCode = "38518",
            City = "Gifhorn",
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        });
    }

    private async Task DeleteTestCompanyAsync(int companyId)
    {
        await using var context = Database.CreateDbContext();

        await context.Set<CompanyCustomer>()
            .Where(x => x.CompanyId == companyId)
            .ExecuteDeleteAsync();

        await context.Set<Company>()
            .Where(x => x.Id == companyId)
            .ExecuteDeleteAsync();
    }
}