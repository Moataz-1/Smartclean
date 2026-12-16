using System.Diagnostics.CodeAnalysis;

namespace Smartclean.Domain.Entities
{
    public class CustomerBasket
    {
        public CustomerBasket()
        {
        }

        [SetsRequiredMembers]
        public CustomerBasket(string id)
        {
            Id = id;
        }

        public required string Id { get; set; }
        public List<BasketItem> Items { get; set; } = new List<BasketItem>();
    }
}

