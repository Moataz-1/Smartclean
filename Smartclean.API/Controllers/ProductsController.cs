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

        /// <summary>Produkte auflisten</summary>
        /// <remarks>
        /// **Deutsch**: Liefert einen paginierten Produktkatalog entsprechend den angegebenen Filtern, Such- und Sortieroptionen. Für Produktlisten und das Durchsuchen des Katalogs verwenden.
        /// </remarks>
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

        /// <summary>Produkt abrufen</summary>
        /// <remarks>
        /// **Deutsch**: Liefert die Details des Produkts mit der angegebenen id, einschließlich Kategorie und Bildern. Für die Produktdetail- oder Bearbeitungsseite verwenden.
        /// </remarks>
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

        /// <summary>Produkt erstellen</summary>
        /// <remarks>
        /// **Deutsch**: Erstellt ein Produkt in einer vorhandenen Kategorie. Produktdaten und optionale Bilder als multipart/form-data senden; der Location-Header verweist auf die erstellte Ressource.
        /// </remarks>
        [Authorize(Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
        [HttpPost("add-product")]
        [RequestSizeLimit(ImageUploadLimits.MaxRequestBytes)]
        public async Task<IActionResult> Add(
            [FromForm] AddProductDTO productDTO)
        {
            if (!await _imageManagementService
                .ValidateImagesAsync(productDTO.Photo))
            {
                return BadRequest(new ResponseAPI(
                    400, "Invalid images or upload limits exceeded"));
            }

            var productId = await _work.ProductRepository
                .AddAsync(productDTO);

            if (productId is null)
            {
                return BadRequest(new ResponseAPI(
                    400, "Invalid product data or category"));
            }

            return CreatedAtAction(
                nameof(GetById),
                new { id = productId.Value },
                new ResponseAPI(201, "Product created successfully"));
        }

        /// <summary>Produkt bearbeiten</summary>
        /// <remarks>
        /// **Deutsch**: Aktualisiert das Produkt anhand der ID im multipart/form-data-Anfragekörper. Werden keine neuen Bilder hochgeladen, bleiben die vorhandenen Bilder erhalten; hochgeladene Bilder ersetzen den bisherigen Bildbestand.
        /// </remarks>
        [Authorize(Roles = AppRoles.SuperAdmin + "," + AppRoles.Admin)]
        [HttpPut("update-product")]
        [RequestSizeLimit(ImageUploadLimits.MaxRequestBytes)]
        public async Task<IActionResult> Update(
        [FromForm] UpdateProductDTO updateProductDTO)
        {
            if (!await _imageManagementService
                .ValidateImagesAsync(updateProductDTO.Photo))
            {
                return BadRequest(new ResponseAPI(
                    400, "Invalid images or upload limits exceeded"));
            }

            var result = await _work.ProductRepository
                .UpdateAsync(updateProductDTO);

            return result switch
            {
                ProductUpdateResult.Updated =>
                    Ok(new ResponseAPI(200, "Product updated successfully")),

                ProductUpdateResult.NotFound =>
                    NotFound(new ResponseAPI(404, "Product not found")),

                ProductUpdateResult.InvalidInput =>
                    BadRequest(new ResponseAPI(400, "Invalid product data or category")),

                _ => StatusCode(500, new ResponseAPI(500))
            };
        }

        /// <summary>Produkt löschen</summary>
        /// <remarks>
        /// **Deutsch**: Löscht das Produkt mit der angegebenen id und seine Bilddatensätze. Nicht mehr verwendete Bilddateien werden separat bereinigt; das Produkt erscheint anschließend weder im Katalog noch in aktualisierten Warenkörben.
        /// </remarks>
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

