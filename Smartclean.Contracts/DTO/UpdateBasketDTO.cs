using Smartclean.Domain.Entities;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.DTO
{
    public class UpdateBasketDTO
    {
        [Required]
        public required List<BasketItem> Items { get; set; }
    }
}