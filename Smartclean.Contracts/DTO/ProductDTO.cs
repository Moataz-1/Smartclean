using Microsoft.AspNetCore.Http;
using Smartclean.Contracts.Validation;
using System.ComponentModel.DataAnnotations;


namespace Smartclean.Contracts.DTO
{
    public record ProductDTO
    {
        public int Id { get; set; }
        [Required]
        [StringLength(100)]
        public required string Name { get; set; }

        [Required]
        [StringLength(2000)]
        public required string Description { get; set; }
        [Range(0, double.MaxValue)]
        public decimal NewPrice { get; set; }
        public List<PhotoDTO> Photos { get; set; } = new();
        public required string CategoryName { get; set; }
    }
    public record PhotoDTO
    {
        public required string ImageName { get; set; }
        public int ProductId { get; set; }
    }
    public record AddProductDTO : IValidatableObject
    {
        private const decimal MaxPrice = 9999999999999999.99m;

        [Required]
        [StringLength(100)]
        [TextInput]
        public required string Name { get; set; }

        [Required]
        [StringLength(2000)]
        [TextInput(AllowMultiline = true)]
        public required string Description { get; set; }

        public decimal NewPrice { get; set; }

        [Range(1, int.MaxValue)]
        public int CategoryId { get; set; }

        public IFormFileCollection? Photo { get; set; }

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            if (NewPrice < 0 || NewPrice > MaxPrice)
            {
                yield return new ValidationResult(
                    "Price is outside the allowed range.",
                    new[] { nameof(NewPrice) });
            }

            if (decimal.Round(NewPrice, 2) != NewPrice)
            {
                yield return new ValidationResult(
                    "Price must have at most two decimal places.",
                    new[] { nameof(NewPrice) });
            }
        }
    }

    public record UpdateProductDTO : AddProductDTO
    {
        [Range(1, int.MaxValue)]
        public int id { get; set; }
    }
}

