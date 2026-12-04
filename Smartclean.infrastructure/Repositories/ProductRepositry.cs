using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Smartclean.core.DTO;
using Smartclean.core.Entities.Product;
using Smartclean.core.Interfaces;
using Smartclean.core.Services;
using Smartclean.core.Sharing;
using Smartclean.infrastructure.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Smartclean.infrastructure.Repositories
{
    public class ProductRepositry : GenricRepositry<Product>, IProductRepositry
    {
        private readonly AppDbContext context;
        private readonly IMapper mapper;
        private readonly IImageManagementService imageManagementService;

        public ProductRepositry(AppDbContext context, IMapper mapper, IImageManagementService imageManagementService) : base(context)
        {
            this.context = context;
            this.mapper = mapper;
            this.imageManagementService = imageManagementService;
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
            if (productDTO == null) 
            {
                return false;
            }
            var product = mapper.Map<Product>(productDTO);
            await context.Products.AddAsync(product);
            await context.SaveChangesAsync();
            var ImagePath = await imageManagementService.AddImageAsync(productDTO.Photo, productDTO.Name);

            var Photo = ImagePath.Select(path => new Photo
            {
                ImageName = path,
                ProductId = product.Id,

            }).ToList();
            await context.Photos.AddRangeAsync(Photo);
            await context.SaveChangesAsync();
            return true;
        }

        public async Task<bool> UpdateAsync(UpdateProductDTO updateProductDTO)
        {
            if (updateProductDTO is null)
            {
                return false;
            }
            var FindProduct = await context.Products.Include(m => m.Category)
                .Include(m => m.Photos)
                .FirstOrDefaultAsync(m => m.Id == updateProductDTO.id);
            if (FindProduct is null)
            {
                return false;
            }

            mapper.Map(updateProductDTO, FindProduct);
            var FindPhoto = await context.Photos.Where(m => m.ProductId == updateProductDTO.id)
                .ToListAsync();

            foreach (var item in FindPhoto)
            {
                await imageManagementService.DeleteImageAsync(item.ImageName);
            }
            context.Photos.RemoveRange(FindPhoto);

            var ImagePath = await imageManagementService.AddImageAsync(updateProductDTO.Photo, updateProductDTO.Name);
            var photo = ImagePath.Select(path => new Photo
            {
                ImageName = path,
                ProductId = updateProductDTO.id
            }).ToList();
            await context.Photos.AddRangeAsync(photo);
            await context.SaveChangesAsync();
            return true;
        }

        public async Task DeleteAsync(Product product)
        {
            var photo = await context.Photos.Where(m => m.ProductId == product.Id)
                .ToListAsync();
            foreach (var item in photo)
            {
                await imageManagementService.DeleteImageAsync(item.ImageName);
            }
            context.Products.Remove(product);
            await context.SaveChangesAsync();
        }
    }
}
