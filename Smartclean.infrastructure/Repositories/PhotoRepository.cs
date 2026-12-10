using Smartclean.Domain.Entities.Product;
using Smartclean.Application.Interfaces;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories
{
    public class PhotoRepository : GenericRepository<Photo>, IPhotoRepository
    {
        public PhotoRepository(AppDbContext context) : base(context)
        {
        }
    }
}

