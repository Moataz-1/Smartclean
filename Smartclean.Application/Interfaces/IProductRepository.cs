using Smartclean.Contracts.DTO;
using Smartclean.Contracts.Sharing;
using Smartclean.Domain.Entities.Product;

namespace Smartclean.Application.Interfaces
{
    public enum ProductUpdateResult
    {
        Updated,
        NotFound,
        InvalidInput
    }

    public interface IProductRepository : IGenericRepository<Product>
    {
        Task<IEnumerable<ProductDTO>> GetAllAsync(ProductParams productParams);
        Task<int> CountAsync(ProductParams productParams);
        Task<int?> AddAsync(AddProductDTO productDTO);
        Task<ProductUpdateResult> UpdateAsync(UpdateProductDTO updateProductDTO);
        Task DeleteAsync(Product product);
        Task<IReadOnlyList<Product>> GetBasketProductsAsync(IReadOnlyCollection<int> productIds);
    }
}

