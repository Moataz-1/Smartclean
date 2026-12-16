using System.ComponentModel.DataAnnotations.Schema;

namespace Smartclean.Domain.Entities.Product
{
    public class Product : BaseEntity
    {
        public required string Name { get; set; }
        public required string Description { get; set; }
        public decimal NewPrice { get; set; }
        public decimal OldPrice { get; set; }

        public List<Photo> Photos { get; set; } = new();
        public int CategoryId { get; set; }
        [ForeignKey(nameof(CategoryId))]
        public virtual Category? Category { get; set; }
    }
}

