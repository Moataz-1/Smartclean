using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Contracts.DTO;
using Smartclean.Application.Interfaces;
using Smartclean.Contracts.Sharing;

namespace Smartclean.API.Controllers
{
    public class ProductsController : BaseController
    {
        public ProductsController(
            IUnitOfWork work,
            IMapper mapper)
            : base(work, mapper)
        {
        }

        [HttpGet("get-all")]
        public async Task<IActionResult> GetAll([FromQuery] ProductParams productParams)
        {
            try
            {

                var Product = await _work.ProductRepository
                    .GetAllAsync(productParams);

                var totalCount = await _work.ProductRepository.CountAsync(productParams);
                return Ok(new Pagination<ProductDTO>(productParams.PageNumber, productParams.pageSize, totalCount, Product));
            }
            catch (Exception ex)
            {

                return BadRequest(ex.Message);
            }
        }

        [HttpGet("get-by-id/{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            try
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
            catch (Exception ex)
            {

                return BadRequest(ex.Message);
            }
        }

        [HttpPost("add-product")]
        public async Task<IActionResult> Add([FromForm] AddProductDTO productDTO)
        {
            try
            {
                await _work.ProductRepository.AddAsync(productDTO);
                return Ok(new ResponseAPI(200));
            }
            catch (Exception ex)
            {

                return BadRequest(new ResponseAPI(400, ex.Message));
            }
        }

        [HttpPut("update-product")]
        public async Task<IActionResult> Update([FromForm] UpdateProductDTO updateProductDTO)
        {
            try
            {
                await _work.ProductRepository.UpdateAsync(updateProductDTO);
                return Ok(new ResponseAPI(200));
            }
            catch (Exception ex)
            {

                return BadRequest(new ResponseAPI(400, ex.Message));
            }
        }

        [HttpDelete("delete-product/{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            try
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
            catch (Exception ex)
            {

                return BadRequest(new ResponseAPI(400, ex.Message));
            }
        }
    }
}

