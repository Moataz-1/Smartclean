using Smartclean.core.Entities.Product;
using Smartclean.core.Interfaces;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories
{
    public class CategoryRepository : GenricRepositry<Category>, ICategoryRepository
    {
        public CategoryRepository(AppDbContext context) : base(context)
        {
        }
    }
}
