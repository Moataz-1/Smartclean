using Smartclean.Contracts.Validation;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public record CategoryDTO(
        [Required, StringLength(30), TextInput]
        string Name,

        [Required, StringLength(2000)]
        [TextInput(AllowMultiline = true)]
        string Description
    );

    public record UpdateCategoryDTO(
        [Required, StringLength(30), TextInput]
        string Name,

        [Required, StringLength(2000)]
        [TextInput(AllowMultiline = true)]
        string Description,

        [Range(1, int.MaxValue)]
        int id
    );
}