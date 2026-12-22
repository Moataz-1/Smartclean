using Smartclean.Contracts.DTO;
using Smartclean.Domain.Entities.Product;

namespace Smartclean.Application.Interfaces
{
    public enum CategoryDeletionResult
    {
        Deleted,
        NotFound,
        HasProducts
    }

    public interface ICategoryRepository
        : IGenericRepository<Category>
    {
        Task<CategoryDeletionResult> DeleteCategoryAsync(int id);
        Task<bool> UpdateCategoryAsync(UpdateCategoryDTO categoryDTO);
    }
}