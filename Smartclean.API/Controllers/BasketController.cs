using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Domain.Entities;
using Smartclean.Application.Interfaces;

namespace Smartclean.API.Controllers
{
    public class BasketController : BaseController
    {
        public BasketController(IUnitOfWork work, IMapper mapper) : base(work, mapper)
        {
        }

        [HttpGet("get-basket-item/{id}")]
        public async Task<IActionResult> Get(string id)
        {
            var result = await _work.CustomerBasket.GetBasketAsync(id);
            if (result is null)
            {
                return Ok(new CustomerBasket());
            }
            return Ok(result);
        }

        [HttpPost("update-basket")]
        public async Task<IActionResult> Update(CustomerBasket basket)
        {
            var updatedBasket = await _work.CustomerBasket
                .UpdateBasketAsync(basket);

            return Ok(updatedBasket);
        }

        [HttpDelete("delete-basket-item/{id}")]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return BadRequest(new ResponseAPI(400, "Basket id is required"));
            }

            var result = await _work.CustomerBasket.DeleteBasketAsync(id);
            return result
                ? Ok(new ResponseAPI(200, "Basket deleted"))
                : NotFound(new ResponseAPI(404, "Basket not found"));
        }
    }
}

