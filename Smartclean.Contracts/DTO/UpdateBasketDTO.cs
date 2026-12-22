using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public class UpdateBasketDTO
    {
        [Required]
        public required List<BasketUpdateItemDTO> Items { get; set; }
    }

    public class BasketUpdateItemDTO
    {
        [Range(1, int.MaxValue)]
        public int Id { get; set; }

        [Range(1, 100)]
        public int Quantity { get; set; }
    }
}