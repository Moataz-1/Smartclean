using AutoMapper;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Entities.Product;

namespace Smartclean.API.Mapping
{
    public class CategoryMapping : Profile
    {
        public CategoryMapping()
        {
            CreateMap<CategoryDTO, Category>().ReverseMap();
            CreateMap<UpdateCategoryDTO, Category>().ReverseMap();
        }
    }
}

