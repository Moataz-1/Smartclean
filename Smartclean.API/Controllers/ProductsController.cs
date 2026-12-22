using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Application.Interfaces;
using Smartclean.Application.Services;
using Smartclean.Contracts.DTO;
using Smartclean.Contracts.Sharing;
using Smartclean.Domain.Constants;

namespace Smartclean.API.Controllers
{
    [Authorize]
    public class ProductsController : BaseController
    {
        private readonly IImageManagementService _imageManagementService;

        public ProductsController(
            IUnitOfWork work,
            IMapper mapper,
            IImageManagementService imageManagementService)
            : base(work, mapper)
        {
            _imageManagementService = imageManagementService;
        }

        [HttpGet("get-all")]
        public async Task<IActionResult> GetAll(
    [FromQuery] ProductParams productParams)
        {
            var products = await _work.ProductRepository
                .GetAllAsync(productParams);

            var totalCount = await _work.ProductRepository
                .CountAsync(productParams);

            return Ok(new Pagination<ProductDTO>(
                productParams.PageNumber,
                productParams.pageSize,
                totalCount,
                products));
        }

        [HttpGet("get-by-id/{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            var product = await _work.ProductRepository.GetByIdAsync(id,
                x => x.Category, x => x.Photos);
            if (product is null)
            {
                return NotFound(new ResponseAPI(404, "Product not found"));

            }
            var result = _mapper.Map<ProductDTO>(product);
            return Ok(result);

        }

        [Authorize(Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
        [HttpPost("add-product")]
        [RequestSizeLimit(ImageUploadLimits.MaxRequestBytes)]
        public async Task<IActionResult> Add([FromForm] AddProductDTO productDTO)
        {
            if (!await _imageManagementService.ValidateImagesAsync(productDTO.Photo))
            {
                return BadRequest(new ResponseAPI(
                    400, "Invalid images or upload limits exceeded"));
            }

            var result = await _work.ProductRepository.AddAsync(productDTO);

            if (!result)
            {
                return BadRequest(new ResponseAPI(
                    400, "Product could not be created"));
            }

            return Ok(new ResponseAPI(200));
        }

        [Authorize(Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
        [HttpPut("update-product")]
        [RequestSizeLimit(ImageUploadLimits.MaxRequestBytes)]
        public async Task<IActionResult> Update([FromForm] UpdateProductDTO updateProductDTO)
        {
            if (!await _imageManagementService.ValidateImagesAsync(updateProductDTO.Photo))
            {
                return BadRequest(new ResponseAPI(
                    400, "Invalid images or upload limits exceeded"));
            }

            var result = await _work.ProductRepository.UpdateAsync(updateProductDTO);

            if (!result)
            {
                return BadRequest(new ResponseAPI(
                    400, "Product could not be updated"));
            }

            return Ok(new ResponseAPI(200));
        }

        [Authorize(Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
        [HttpDelete("delete-product/{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var product = await _work.ProductRepository
                .GetByIdAsync(id, x => x.Photos, x => x.Category);
            if (product is null)
            {
                return NotFound(new ResponseAPI(404, "Product not found"));
            }
            await _work.ProductRepository.DeleteAsync(product);
            return Ok(new ResponseAPI(200));
        }
    }
}

