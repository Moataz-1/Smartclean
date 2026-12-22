using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Application.Interfaces;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.Product;

namespace Smartclean.API.Controllers
{
    [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class CategorysController : BaseController
    {
        public CategorysController(IUnitOfWork work, IMapper mapper) : base(work, mapper)
        {
        }

        [HttpGet("get-all")]
        public async Task<IActionResult> GetAll()
        {
            var categories = await _work.CategoryRepository
                .GetAllAsync();

            return Ok(categories);
        }

        [HttpGet("get-by-id/{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var category = await _work.CategoryRepository
                .GetByIdAsync(id);

            if (category is null)
            {
                return NotFound(new ResponseAPI(
                    404,
                    "Category not found"));
            }

            return Ok(category);
        }

        [Authorize(Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
        [HttpPost("add-category")]
        public async Task<IActionResult> Add(CategoryDTO categoryDTO)
        {
            var category = _mapper.Map<Category>(categoryDTO);

            await _work.CategoryRepository.AddAsync(category);

            return CreatedAtAction(
                nameof(GetById),
                new { id = category.Id },
                new ResponseAPI(201, "Category created successfully"));
        }

        [Authorize(Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
        [HttpPut("update-category")]
        public async Task<IActionResult> Update(UpdateCategoryDTO categoryDTO)
        {
            var result = await _work.CategoryRepository
                .UpdateCategoryAsync(categoryDTO);

            if (!result)
            {
                return NotFound(new ResponseAPI(404, "Category not found"));
            }

            return Ok(new ResponseAPI(200, "Category updated successfully"));
        }

        [Authorize(Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
        [HttpDelete("delete-category/{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var result = await _work.CategoryRepository
                .DeleteCategoryAsync(id);

            return result switch
            {
                CategoryDeletionResult.Deleted =>
                    Ok(new ResponseAPI(200, "Category deleted successfully")),

                CategoryDeletionResult.NotFound =>
                    NotFound(new ResponseAPI(404, "Category not found")),

                CategoryDeletionResult.HasProducts =>
                    Conflict(new ResponseAPI(409, "Category contains products")),

                _ => StatusCode(500, new ResponseAPI(500))
            };
        }
    }
}