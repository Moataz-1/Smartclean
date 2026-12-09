using Smartclean.core.Entities.Product;
using Smartclean.core.Interfaces;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories
{
    public class CategoryRepositry : GenricRepositry<Category>, ICategoryRepositry
    {
        public CategoryRepositry(AppDbContext context) : base(context)
        {
        }
    }
}
