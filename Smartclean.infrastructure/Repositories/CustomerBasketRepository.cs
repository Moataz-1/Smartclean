using Smartclean.Application.Interfaces;
using Smartclean.Domain.Entities;
using StackExchange.Redis;
using System.Text.Json;

namespace Smartclean.infrastructure.Repositories
{
    public class CustomerBasketRepository
        : ICustomerBasketRepository
    {
        private readonly IDatabase _database;

        private static readonly TimeSpan BasketExpiration =
            TimeSpan.FromDays(30);

        public CustomerBasketRepository(
            IConnectionMultiplexer redis)
        {
            _database = redis.GetDatabase();
        }

        private static string GetBasketKey(string userId)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(userId);

            return $"smartclean:basket:{userId}";
        }

        public async Task<CustomerBasket?> GetBasketAsync(
            string userId)
        {
            var key = GetBasketKey(userId);

            var result = await _database.StringGetAsync(key);

            if (result.IsNullOrEmpty)
            {
                return null;
            }

            return JsonSerializer
                .Deserialize<CustomerBasket>(
                    result.ToString());
        }

        public async Task<CustomerBasket?> UpdateBasketAsync(
            string userId,
            List<BasketItem> items)
        {
            var key = GetBasketKey(userId);

            var basket = new CustomerBasket(userId)
            {
                Items = items
            };

            var result = await _database.StringSetAsync(
                key,
                JsonSerializer.Serialize(basket),
                BasketExpiration);

            return result ? basket : null;
        }

        public async Task<bool> DeleteBasketAsync(
            string userId)
        {
            var key = GetBasketKey(userId);

            return await _database.KeyDeleteAsync(key);
        }
    }
}