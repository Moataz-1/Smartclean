using Smartclean.Domain.Entities.Product;
using Smartclean.Application.Interfaces;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories
{
    public class CategoryRepository : GenericRepository<Category>, ICategoryRepository
    {
        public CategoryRepository(AppDbContext context) : base(context)
        {
        }
    }
}

