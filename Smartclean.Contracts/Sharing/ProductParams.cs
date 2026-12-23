using Smartclean.Contracts.Validation;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.Sharing
{
    public class ProductParams : IValidatableObject
    {
        private const int MaxPageSize = 10;
        private const int MaxPageNumber = 10000;

        private int _pageSize = 3;
        private int _pageNumber = 1;

        [RegularExpression(
            "^(Name|PriceAce|PriceAsc|PriceDes|PriceDesc)$")]
        public string? Sort { get; set; }

        [Range(1, int.MaxValue)]
        public int? CategoryId { get; set; }

        [StringLength(100)]
        [TextInput]
        public string? Search { get; set; }

        public int pageSize
        {
            get => _pageSize;
            set => _pageSize = Math.Clamp(
                value, 1, MaxPageSize);
        }

        public int PageNumber
        {
            get => _pageNumber;
            set => _pageNumber = Math.Clamp(
                value, 1, MaxPageNumber);
        }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (!string.IsNullOrWhiteSpace(Search) &&
                Search.Split(
                    (char[]?)null,
                    StringSplitOptions.RemoveEmptyEntries).Length > 10)
            {
                yield return new ValidationResult(
                    "Search cannot contain more than 10 words.",
                    new[] { nameof(Search) });
            }
        }
    }
}