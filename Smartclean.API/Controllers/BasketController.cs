using AutoMapper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smartclean.API.Helper;
using Smartclean.Application.Interfaces;
using Smartclean.Contracts.DTO;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Entities.Product;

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

        /// <summary>Get the current customer's basket</summary>
        /// <remarks>
        /// **English**: Loads the signed-in customer's basket. Product information and prices are refreshed from the catalog, deleted products are omitted, and a missing basket is returned as an empty basket.
        ///
        /// **Deutsch**: Lädt den Warenkorb des angemeldeten Kunden. Produktinformationen und Preise werden aus dem Katalog aktualisiert, gelöschte Produkte werden ausgelassen und ein fehlender Warenkorb wird als leerer Warenkorb zurückgegeben.
        /// </remarks>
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

            if (basket is null)
            {
                return Ok(new CustomerBasket(userId));
            }

            var validItems = (basket.Items ?? new List<BasketItem>())
                .Where(item =>
                    item is not null &&
                    item.Id > 0 &&
                    item.Quantity >= 1 &&
                    item.Quantity <= 100)
                .GroupBy(item => item.Id)
                .Select(group => group.First())
                .Take(50)
                .ToList();

            var productIds = validItems
                .Select(item => item.Id)
                .ToArray();

            var products = await _work.ProductRepository
                .GetBasketProductsAsync(productIds);

            var productsById = products
                .ToDictionary(p => p.Id);

            var refreshedItems = new List<BasketItem>();

            foreach (var item in validItems)
            {
                if (productsById.TryGetValue(item.Id, out var product))
                {
                    refreshedItems.Add(
                        CreateBasketItem(product, item.Quantity));
                }
            }

            return Ok(new CustomerBasket(userId)
            {
                Items = refreshedItems
            });
        }

        /// <summary>Replace the current customer's basket</summary>
        /// <remarks>
        /// **English**: Saves the complete desired list of product IDs and quantities, replacing the previous basket. Product prices and details are obtained from the catalog; do not send a separate basket ID. Send an empty list to save an empty basket.
        ///
        /// **Deutsch**: Speichert die vollständige gewünschte Liste aus Produkt-IDs und Mengen und ersetzt den bisherigen Warenkorb. Preise und Produktdetails stammen aus dem Katalog; keine separate Warenkorb-ID senden. Eine leere Liste speichert einen leeren Warenkorb.
        /// </remarks>
        [HttpPost("update-basket")]
        public async Task<IActionResult> Update(UpdateBasketDTO dto)
        {
            var userId = CurrentUserId;

            if (string.IsNullOrWhiteSpace(userId))
            {
                return Unauthorized();
            }

            if (dto.Items is null ||
                dto.Items.Count > 50 ||
                dto.Items.Any(item =>
                    item is null ||
                    item.Id < 1 ||
                    item.Quantity < 1 ||
                    item.Quantity > 100))
            {
                return BadRequest(new ResponseAPI(
                    400, "Invalid basket items"));
            }

            var productIds = dto.Items
                .Select(item => item.Id)
                .ToArray();

            if (productIds.Distinct().Count() != productIds.Length)
            {
                return BadRequest(new ResponseAPI(
                    400, "Duplicate products are not allowed"));
            }

            var products = await _work.ProductRepository
                .GetBasketProductsAsync(productIds);

            if (products.Count != productIds.Length)
            {
                return BadRequest(new ResponseAPI(
                    400, "One or more products do not exist"));
            }

            var productsById = products.ToDictionary(p => p.Id);

            var basketItems = new List<BasketItem>();

            foreach (var item in dto.Items)
            {
                var product = productsById[item.Id];

                basketItems.Add(
                    CreateBasketItem(product, item.Quantity));
            }

            var basket = await _work.CustomerBasket
                .UpdateBasketAsync(userId, basketItems);

            if (basket is null)
            {
                return StatusCode(503, new ResponseAPI(
                    503, "Basket could not be saved"));
            }

            return Ok(basket);
        }

        /// <summary>Delete the entire basket</summary>
        /// <remarks>
        /// **English**: Removes the signed-in customer's entire stored basket, not just one product despite the route name. To remove an individual product, send the remaining items using update-basket.
        ///
        /// **Deutsch**: Entfernt den gesamten gespeicherten Warenkorb des angemeldeten Kunden, trotz des Routennamens nicht nur ein Produkt. Zum Entfernen eines einzelnen Produkts die verbleibenden Positionen über update-basket senden.
        /// </remarks>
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

        private static BasketItem CreateBasketItem(Product product, int quantity)
        {
            return new BasketItem
            {
                Id = product.Id,
                Name = product.Name,
                Price = product.NewPrice,
                Quantity = quantity,
                Category = product.Category?.Name ?? string.Empty,
                Image = product.Photos
                    .OrderBy(p => p.Id)
                    .FirstOrDefault()?.ImageName ?? string.Empty
            };
        }
    }
}