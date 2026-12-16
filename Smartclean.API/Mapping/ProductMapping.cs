using AutoMapper;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Entities.Product;

namespace Smartclean.API.Mapping
{
    public class ProductMapping : Profile
    {
        public ProductMapping()
        {
            CreateMap<Product, ProductDTO>()
                .ForMember(
                    destination => destination.CategoryName,
                    options => options.MapFrom(source => GetCategoryName(source)))
                .ReverseMap();
            CreateMap<Photo, PhotoDTO>().ReverseMap();
            CreateMap<AddProductDTO, Product>()
                .ForMember(m => m.Photos, op => op.Ignore())
                .ReverseMap();

            CreateMap<UpdateProductDTO, Product>()
                .ForMember(m => m.Photos, op => op.Ignore())
                .ReverseMap();
        }

        private static string GetCategoryName(Product product) =>
            product.Category?.Name ?? throw new InvalidOperationException(
                "A product category must be loaded before mapping a product response.");
    }
}

