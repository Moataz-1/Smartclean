namespace Smartclean.Domain.Entities
{
    public class BasketItem
    {
        public int Id { get; set; }
        public required string Name { get; set; }
        public required string Image { get; set; }
        public decimal Price { get; set; }
        public int Quantity { get; set; }
        public required string Category { get; set; }
    }
}
