using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public record CategoryDTO(
        [Required, StringLength(30)]
        string Name,

        [Required, StringLength(2000)]
        string Description
    );

    public record UpdateCategoryDTO(
        [Required, StringLength(30)]
        string Name,

        [Required, StringLength(2000)]
        string Description,

        [Range(1, int.MaxValue)]
        int id
    );
}