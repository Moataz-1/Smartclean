using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Smartclean.Application.Interfaces;
using Smartclean.Application.Services;
using Smartclean.Contracts.DTO;
using Smartclean.Contracts.Sharing;
using Smartclean.Domain.Entities.Product;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories
{
    public class ProductRepository : GenericRepository<Product>, IProductRepository
    {
        private readonly AppDbContext context;
        private readonly IMapper mapper;
        private readonly IImageManagementService imageManagementService;
        private readonly ILogger<ProductRepository> logger;

        public ProductRepository(AppDbContext context, IMapper mapper, IImageManagementService imageManagementService,
            ILogger<ProductRepository> logger) : base(context)
        {
            this.context = context;
            this.mapper = mapper;
            this.imageManagementService = imageManagementService;
            this.logger = logger;
        }

        public async Task<IEnumerable<ProductDTO>> GetAllAsync(ProductParams productParams)
        {
            IQueryable<Product> query = GetFilteredQuery(productParams)
                .Include(m => m.Category)
                .Include(m => m.Photos);

            query = productParams.Sort switch
            {
                "PriceAce" or "PriceAsc" =>
                    query.OrderBy(p => p.NewPrice)
                        .ThenBy(p => p.Id),

                "PriceDes" or "PriceDesc" =>
                    query.OrderByDescending(p => p.NewPrice)
                        .ThenBy(p => p.Id),

                _ =>
                    query.OrderBy(p => p.Name)
                        .ThenBy(p => p.Id)
            };

            query = query.Skip(productParams.pageSize * (productParams.PageNumber - 1)).Take(productParams.pageSize);

            var products = await query.ToListAsync();
            return mapper.Map<List<ProductDTO>>(products);
        }

        public async Task<int> CountAsync(ProductParams productParams)
        {
            return await GetFilteredQuery(productParams).CountAsync();
        }

        private IQueryable<Product> GetFilteredQuery(ProductParams productParams)
        {
            var query = context.Products.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(productParams.Search))
            {
                var searchWords = productParams.Search.Split(
                    (char[]?)null,
                    StringSplitOptions.RemoveEmptyEntries);

                foreach (var word in searchWords)
                {
                    var pattern = $"%{EscapeLikePattern(word)}%";

                    query = query.Where(p =>
                        EF.Functions.ILike(p.Name, pattern, "\\") ||
                        EF.Functions.ILike(p.Description, pattern, "\\"));
                }
            }

            if (productParams.CategoryId.HasValue)
            {
                query = query.Where(p =>
                    p.CategoryId == productParams.CategoryId.Value);
            }

            return query;
        }

        public async Task<int?> AddAsync(AddProductDTO productDTO)
        {
            if (productDTO is null)
            {
                return null;
            }

            if (!await imageManagementService
                .ValidateImagesAsync(productDTO.Photo))
            {
                return null;
            }
            var categoryExists = await context.Categories.AnyAsync(c =>
            c.Id == productDTO.CategoryId);

            if (!categoryExists)
            {
                return null;
            }
            var product = mapper.Map<Product>(productDTO);

            var imagePaths = await imageManagementService
                .AddImageAsync(productDTO.Photo, productDTO.Name);

            if (imagePaths.Count != (productDTO.Photo?.Count ?? 0))
            {
                throw new InvalidOperationException(
                    "Not all product images could be saved.");
            }

            product.Photos = imagePaths.Select(path => new Photo
            {
                ImageName = path
            }).ToList();

            await context.Products.AddAsync(product);

            if (!await TrySaveProductChangesAsync(product.Photos, product.Id))
            {
                return null;
            }

            return product.Id;
        }

        public async Task<ProductUpdateResult> UpdateAsync(
                UpdateProductDTO updateProductDTO)
        {
            if (updateProductDTO is null)
            {
                return ProductUpdateResult.InvalidInput;
            }

            if (!await imageManagementService
                .ValidateImagesAsync(updateProductDTO.Photo))
            {
                return ProductUpdateResult.InvalidInput;
            }

            var product = await context.Products
                .Include(p => p.Photos)
                .FirstOrDefaultAsync(p => p.Id == updateProductDTO.id);

            if (product is null)
            {
                return ProductUpdateResult.NotFound;
            }

            var categoryExists = await context.Categories
                .AnyAsync(c => c.Id == updateProductDTO.CategoryId);

            if (!categoryExists)
            {
                return ProductUpdateResult.InvalidInput;
            }

            mapper.Map(updateProductDTO, product);

            // Keep existing images when no new images are uploaded
            if (updateProductDTO.Photo is null ||
                updateProductDTO.Photo.Count == 0)
            {
                if (!await TrySaveProductChangesAsync(
                    Array.Empty<Photo>(), product.Id))
                {
                    return ProductUpdateResult.InvalidInput;
                }

                return ProductUpdateResult.Updated;
            }

            var oldPhotos = product.Photos.ToList();

            // Save new images first
            var newImagePaths = await imageManagementService
                .AddImageAsync(
                    updateProductDTO.Photo,
                    updateProductDTO.Name);

            if (newImagePaths.Count != updateProductDTO.Photo.Count)
            {
                throw new InvalidOperationException(
                    "Not all product images could be saved.");
            }

            var newPhotos = newImagePaths.Select(path => new Photo
            {
                ImageName = path,
                ProductId = product.Id
            }).ToList();

            context.Photos.RemoveRange(oldPhotos);
            context.Photos.AddRange(newPhotos);

            if (!await TrySaveProductChangesAsync(
                newPhotos, product.Id))
            {
                return ProductUpdateResult.InvalidInput;
            }

            await CleanupImageFilesAsync(oldPhotos, product.Id);

            return ProductUpdateResult.Updated;
        }

        public async Task DeleteAsync(Product product)
        {
            var photos = await context.Photos
                .Where(p => p.ProductId == product.Id)
                .ToListAsync();

            context.Photos.RemoveRange(photos);
            context.Products.Remove(product);

            await context.SaveChangesAsync();

            await CleanupImageFilesAsync(photos, product.Id);
        }

        private async Task CleanupImageFilesAsync(IEnumerable<Photo> photos, int productId)
        {
            foreach (var photo in photos)
            {
                try
                {
                    var normalizedPath = photo.ImageName.Replace("\\", "/").ToLowerInvariant();

                    var stillReferenced = await context.Photos
                        .AnyAsync(p => p.ImageName
                            .Replace("\\", "/")
                            .ToLower() == normalizedPath);

                    if (stillReferenced)
                        continue;
                    await imageManagementService
                        .DeleteImageAsync(photo.ImageName);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(
                        "Image cleanup failed. ProductId: {ProductId}, PhotoId: {PhotoId}, ErrorType: {ErrorType}",
                        productId,
                        photo.Id,
                        ex.GetType().Name);
                }
            }
        }

        private async Task<bool> TrySaveProductChangesAsync(
            IEnumerable<Photo> newPhotos, int productId)
        {
            try
            {
                await context.SaveChangesAsync();

                return true;
            }
            catch (DbUpdateException ex) when
                (ex.InnerException is PostgresException pg
                && pg.SqlState == PostgresErrorCodes.ForeignKeyViolation
                && pg.ConstraintName == "FK_Products_Categories_CategoryId")
            {
                await CleanupImageFilesAsync(newPhotos, productId);

                return false;
            }
        }

        public async Task<IReadOnlyList<Product>> GetBasketProductsAsync
            (IReadOnlyCollection<int> productIds)
        {
            if (productIds.Count == 0)
            {
                return Array.Empty<Product>();
            }

            return await context.Products
                .AsNoTracking()
                .Where(p => productIds.Contains(p.Id))
                .Include(p => p.Category)
                .Include(p => p.Photos)
                .ToListAsync();
        }

        private static string EscapeLikePattern(string value)
        {
            return value
                .Replace("\\", "\\\\")
                .Replace("%", "\\%")
                .Replace("_", "\\_");
        }
    }
}

