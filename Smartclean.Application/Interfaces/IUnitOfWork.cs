namespace Smartclean.Application.Interfaces
{
    public interface IUnitOfWork
    {
        public ICategoryRepository CategoryRepository { get; }

        public IPhotoRepository PhotoRepository { get; }

        public IProductRepository ProductRepository { get; }

        public ICustomerBasketRepository CustomerBasket { get; }

        public IAuth Auth { get; }

        public IUserManagementRepository UserManagement { get; }
    }
}
