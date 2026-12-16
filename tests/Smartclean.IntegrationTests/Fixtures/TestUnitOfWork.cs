using Smartclean.Application.Interfaces;

namespace Smartclean.IntegrationTests.Fixtures;

public sealed class TestUnitOfWork : IUnitOfWork
{
    public IAuth Auth { get; }
    public IUserManagementRepository UserManagement { get; }

    public TestUnitOfWork(
        IAuth? auth = null,
        IUserManagementRepository? userManagement = null)
    {
        Auth = auth ?? throw new ArgumentNullException(nameof(auth));
        UserManagement = userManagement
            ?? throw new ArgumentNullException(nameof(userManagement));
    }

    public ICategoryRepository CategoryRepository =>
        throw new NotSupportedException();

    public IPhotoRepository PhotoRepository =>
        throw new NotSupportedException();

    public IProductRepository ProductRepository =>
        throw new NotSupportedException();

    public ICustomerBasketRepository CustomerBasket =>
        throw new NotSupportedException();
}
