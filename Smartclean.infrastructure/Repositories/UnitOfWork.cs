using Smartclean.Application.Interfaces;

namespace Smartclean.infrastructure.Repositories
{
    public class UnitOfWork : IUnitOfWork
    {
        public ICategoryRepository CategoryRepository { get; }
        public IPhotoRepository PhotoRepository { get; }
        public IProductRepository ProductRepository { get; }
        public ICustomerBasketRepository CustomerBasket { get; }
        public IAuth Auth { get; }
        public IUserManagementRepository UserManagement { get; }

        public UnitOfWork(
            ICategoryRepository categoryRepository,
            IPhotoRepository photoRepository,
            IProductRepository productRepository,
            ICustomerBasketRepository customerBasket,
            IAuth auth,
            IUserManagementRepository userManagement)
        {
            CategoryRepository = categoryRepository;
            PhotoRepository = photoRepository;
            ProductRepository = productRepository;
            CustomerBasket = customerBasket;
            Auth = auth;
            UserManagement = userManagement;
        }
    }
}

