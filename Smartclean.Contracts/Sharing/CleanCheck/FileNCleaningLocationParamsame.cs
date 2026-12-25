using Smartclean.Contracts.Validation;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.Sharing.CleanCheck
{
    public sealed class CleaningLocationParams
    {
        [Range(1, 10000)]
        public int PageNumber { get; set; } = 1;

        [Range(1, 50)]
        public int PageSize { get; set; } = 20;

        [StringLength(100)]
        [TextInput]
        public string? Search { get; set; }

        public bool? IsActive { get; set; }
    }
}