namespace Smartclean.core.Interfaces
{
    public interface IUnitOfWork
    {
        public ICategoryRepository CategoryRepository { get; }

        public IPhotoRepositry PhotoRepositry { get; }

        public IProductRepositry ProductRepositry { get; }

        public ICustomerBasketRepository CustomerBasket { get; }

        public IAuth Auth { get; }

        public IUserManagementRepository UserManagement { get; }
    }
}