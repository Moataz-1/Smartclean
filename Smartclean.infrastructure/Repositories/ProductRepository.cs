using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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

            if (!string.IsNullOrEmpty(productParams.Sort))
            {
                query = productParams.Sort switch
                {
                    "PriceAce" => query.OrderBy(m => m.NewPrice),
                    "PriceDes" => query.OrderByDescending(m => m.NewPrice),
                    _ => query.OrderBy(m => m.Name),
                };
            }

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
                var searchWords = productParams.Search
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries);

                query = query.Where(m => searchWords.All(word =>
                    EF.Functions.ILike(m.Name, $"%{word}%") ||
                    EF.Functions.ILike(m.Description, $"%{word}%")));
            }

            if (productParams.CategoryId.HasValue)
            {
                query = query.Where(m => m.CategoryId == productParams.CategoryId.Value);
            }

            return query;
        }

        public async Task<bool> AddAsync(AddProductDTO productDTO)
        {
            if (productDTO is null)
            {
                return false;
            }

            if (!await imageManagementService
                .ValidateImagesAsync(productDTO.Photo))
            {
                return false;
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

            await context.SaveChangesAsync();

            return true;
        }

        public async Task<bool> UpdateAsync(UpdateProductDTO updateProductDTO)
        {
            if (updateProductDTO is null)
            {
                return false;
            }

            if (!await imageManagementService
                .ValidateImagesAsync(updateProductDTO.Photo))
            {
                return false;
            }

            var product = await context.Products
                .Include(p => p.Photos)
                .FirstOrDefaultAsync(p => p.Id == updateProductDTO.id);

            if (product is null)
            {
                return false;
            }

            mapper.Map(updateProductDTO, product);

            // Keep existing images when no new images are uploaded
            if (updateProductDTO.Photo is null ||
                updateProductDTO.Photo.Count == 0)
            {
                await context.SaveChangesAsync();
                return true;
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

            await context.SaveChangesAsync();

            await CleanupImageFilesAsync(oldPhotos, product.Id);

            return true;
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
    }
}

