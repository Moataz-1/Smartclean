using Microsoft.EntityFrameworkCore;
using Npgsql;
using Smartclean.Application.Interfaces;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Entities.Product;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories
{
    public class CategoryRepository
        : GenericRepository<Category>, ICategoryRepository
    {
        private readonly AppDbContext _context;

        public CategoryRepository(AppDbContext context)
            : base(context)
        {
            _context = context;
        }

        public async Task<CategoryDeletionResult> DeleteCategoryAsync(int id)
        {
            var category = await _context.Categories.FindAsync(id);

            if (category is null)
                return CategoryDeletionResult.NotFound;

            var hasProducts = await _context.Products
                .AnyAsync(p => p.CategoryId == id);

            if (hasProducts)
                return CategoryDeletionResult.HasProducts;

            _context.Categories.Remove(category);

            try
            {
                await _context.SaveChangesAsync();

                return CategoryDeletionResult.Deleted;
            }
            catch (DbUpdateException ex) when
                (ex.InnerException is PostgresException pg
                && pg.SqlState == PostgresErrorCodes.ForeignKeyViolation
                && pg.ConstraintName == "FK_Products_Categories_CategoryId")
            {
                _context.Entry(category).State = EntityState.Unchanged;

                return CategoryDeletionResult.HasProducts;
            }
        }
        public async Task<bool> UpdateCategoryAsync(
            UpdateCategoryDTO categoryDTO)
        {
            var category = await _context.Categories
                .FindAsync(categoryDTO.id);

            if (category is null)
            {
                return false;
            }

            category.Name = categoryDTO.Name;
            category.Description = categoryDTO.Description;

            try
            {
                await _context.SaveChangesAsync();

                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                return false;
            }
        }
    }
}