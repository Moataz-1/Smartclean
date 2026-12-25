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

        /// <summary>List product categories</summary>
        /// <remarks>
        /// **English**: Returns all product categories. Use to populate category lists, filters and product category selection.
        ///
        /// **Deutsch**: Liefert alle Produktkategorien. Für Kategorienlisten, Filter und die Kategorieauswahl eines Produkts verwenden.
        /// </remarks>
        [HttpGet("get-all")]
        public async Task<IActionResult> GetAll()
        {
            var categories = await _work.CategoryRepository
                .GetAllAsync();

            return Ok(categories);
        }

        /// <summary>Get a product category</summary>
        /// <remarks>
        /// **English**: Returns one product category by its numeric ID. Use to display its details or load the current data before editing.
        ///
        /// **Deutsch**: Liefert eine einzelne Produktkategorie anhand ihrer numerischen ID. Zum Anzeigen der Details oder Laden der aktuellen Daten vor der Bearbeitung verwenden.
        /// </remarks>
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

        /// <summary>Create a product category</summary>
        /// <remarks>
        /// **English**: Creates a new category and returns a creation response with a Location header. Create the category before assigning products to it.
        ///
        /// **Deutsch**: Erstellt eine neue Kategorie und gibt eine Erstellungsantwort mit Location-Header zurück. Die Kategorie erstellen, bevor ihr Produkte zugewiesen werden.
        /// </remarks>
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

        /// <summary>Update a product category</summary>
        /// <remarks>
        /// **English**: Updates an existing category using the ID and updated data provided in the request body. Use when saving changes to a category.
        ///
        /// **Deutsch**: Aktualisiert eine vorhandene Kategorie anhand der ID und der geänderten Daten im Anfragekörper. Beim Speichern von Kategorieänderungen verwenden.
        /// </remarks>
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

        /// <summary>Delete a product category</summary>
        /// <remarks>
        /// **English**: Deletes the category identified by id. A category that still contains products cannot be deleted; reassign or remove those products first.
        ///
        /// **Deutsch**: Löscht die Kategorie mit der angegebenen id. Eine Kategorie, die noch Produkte enthält, kann nicht gelöscht werden; die Produkte zuerst einer anderen Kategorie zuordnen oder entfernen.
        /// </remarks>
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