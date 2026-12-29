using Smartclean.Contracts.Validation;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO.CleanCheck
{
    public sealed class CleaningLocationWriteDTO
        : IValidatableObject
    {
        [Required]
        [StringLength(200)]
        [TextInput]
        public required string Name { get; set; }

        [Required]
        [StringLength(200)]
        [TextInput]
        public required string Street { get; set; }

        [Required]
        [StringLength(20)]
        [TextInput]
        public required string HouseNumber { get; set; }

        [Required]
        [StringLength(10)]
        [TextInput]
        public required string ZipCode { get; set; }

        [Required]
        [StringLength(100)]
        [TextInput]
        public required string City { get; set; }

        public decimal? AreaInSquareMeters { get; set; }

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            if (AreaInSquareMeters is decimal area &&
                (area < 0.01m ||
                 area > 99999999.99m ||
                 decimal.Round(area, 2) != area))
            {
                yield return new ValidationResult(
                    "Fläche muss positiv sein, im gültigen Bereich liegen und höchstens zwei Dezimalstellen haben.",
                    new[] { nameof(AreaInSquareMeters) });
            }
        }
    }

    public sealed record CleaningLocationDTO(
        int Id,
        int CompanyId,
        string Name,
        string Street,
        string HouseNumber,
        string ZipCode,
        string City,
        decimal? AreaInSquareMeters,
        bool IsActive,
        DateTime CreatedAtUtc
    );

    public sealed record CleaningLocationListItemDTO(
        int Id,
        int CompanyId,
        string Name,
        string City,
        decimal? AreaInSquareMeters,
        bool IsActive,
        int CustomerCount
    );

    public sealed class SetLocationStatusDTO
    {
        [Required]
        public bool? IsActive { get; set; }
    }
}