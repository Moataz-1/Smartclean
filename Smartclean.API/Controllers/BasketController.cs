using AutoMapper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Application.Interfaces;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;

namespace Smartclean.API.Controllers
{
    [Authorize(
        AuthenticationSchemes =
            JwtBearerDefaults.AuthenticationScheme,
        Roles = AppRoles.Customer)]
    public class BasketController : BaseController
    {
        public BasketController(
            IUnitOfWork work,
            IMapper mapper)
            : base(work, mapper)
        {
        }

        [HttpGet("get-basket-item")]
        public async Task<IActionResult> Get()
        {
            var userId = CurrentUserId;

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Unauthorized();
            }

            var basket = await _work.CustomerBasket
                .GetBasketAsync(userId);

            return Ok(
                basket ?? new CustomerBasket(userId));
        }

        [HttpPost("update-basket")]
        public async Task<IActionResult> Update(
            UpdateBasketDTO dto)
        {
            var userId = CurrentUserId;

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Unauthorized();
            }

            var basket = await _work.CustomerBasket
                .UpdateBasketAsync(userId, dto.Items);

            if (basket is null)
            {
                return StatusCode(
                    503,
                    new ResponseAPI(
                        503,
                        "Basket could not be saved"));
            }

            return Ok(basket);
        }

        [HttpDelete("delete-basket-item")]
        public async Task<IActionResult> Delete()
        {
            var userId = CurrentUserId;

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Unauthorized();
            }

            var result = await _work.CustomerBasket
                .DeleteBasketAsync(userId);

            return result
                ? Ok(new ResponseAPI(
                    200,
                    "Basket deleted"))
                : NotFound(new ResponseAPI(
                    404,
                    "Basket not found"));
        }
    }
}