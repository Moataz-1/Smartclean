using Smartclean.Domain.Entities;

namespace Smartclean.Application.Interfaces
{
    public interface ICustomerBasketRepository
    {
        Task<CustomerBasket?> GetBasketAsync(
            string userId);

        Task<CustomerBasket?> UpdateBasketAsync(
            string userId,
            List<BasketItem> items);

        Task<bool> DeleteBasketAsync(
            string userId);
    }
}