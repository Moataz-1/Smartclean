using Smartclean.Domain.Entities;
using Smartclean.infrastructure.Repositories;
using Smartclean.IntegrationTests.Fixtures;

namespace Smartclean.IntegrationTests.Redis;

[Collection(RealRedisIntegrationCollection.Name)]
public sealed class RealRedisBasketReliabilityTests(RealRedisFixture redis)
{
    private static List<BasketItem> Items(int quantity) => [
        new() { Id = 123, Quantity = quantity, Name = "Synthetic product", Price = 4.25m, Category = "Test", Image = "test.jpg" }
    ];

    [Fact]
    public async Task BasketPersistsWithThirtyDayTtlAndRefreshesOnUpdate()
    {
        var user = redis.NewKey("basket-ttl");
        var key = "smartclean:basket:" + user;
        var repository = new CustomerBasketRepository(redis.Connection);
        var db = redis.Connection.GetDatabase();
        try
        {
            Assert.NotNull(await repository.UpdateBasketAsync(user, Items(1)));
            var firstTtl = await db.KeyTimeToLiveAsync(key);
            Assert.NotNull(firstTtl);
            Assert.InRange(firstTtl.GetValueOrDefault(), TimeSpan.FromDays(29.9), TimeSpan.FromDays(30));
            // Simulate an existing older expiry without waiting days.
            Assert.True(await db.KeyExpireAsync(key, TimeSpan.FromMinutes(1)));
            Assert.NotNull(await repository.UpdateBasketAsync(user, Items(4)));
            var refreshed = await db.KeyTimeToLiveAsync(key);
            Assert.NotNull(refreshed);
            Assert.InRange(refreshed.GetValueOrDefault(), TimeSpan.FromDays(29.9), TimeSpan.FromDays(30));
            Assert.Equal(4, Assert.Single((await repository.GetBasketAsync(user))!.Items).Quantity);
        }
        finally { await repository.DeleteBasketAsync(user); }
    }

    [Fact]
    public async Task SeparateRepositoryInstancesShareOnlyTheSameCustomersBasket()
    {
        var a = redis.NewKey("basket-a");
        var b = redis.NewKey("basket-b");
        var first = new CustomerBasketRepository(redis.Connection);
        var second = new CustomerBasketRepository(redis.Connection);
        try
        {
            await first.UpdateBasketAsync(a, Items(2));
            await second.UpdateBasketAsync(b, Items(7));
            Assert.Equal(2, Assert.Single((await second.GetBasketAsync(a))!.Items).Quantity);
            Assert.Equal(7, Assert.Single((await first.GetBasketAsync(b))!.Items).Quantity);
            Assert.True(await first.DeleteBasketAsync(a));
            Assert.Null(await second.GetBasketAsync(a));
            Assert.False(await second.DeleteBasketAsync(a));
            Assert.Equal(7, Assert.Single((await first.GetBasketAsync(b))!.Items).Quantity);
        }
        finally
        {
            await first.DeleteBasketAsync(a);
            await second.DeleteBasketAsync(b);
        }
    }

    [Fact]
    public async Task ExpiredBasketDoesNotReturnStaleData()
    {
        var user = redis.NewKey("basket-expiry");
        var repository = new CustomerBasketRepository(redis.Connection);
        try
        {
            await repository.UpdateBasketAsync(user, Items(1));
            Assert.True(await redis.Connection.GetDatabase().KeyExpireAsync(
                "smartclean:basket:" + user, TimeSpan.FromMilliseconds(100)));
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline && await repository.GetBasketAsync(user) is not null)
                await Task.Delay(50, TestContext.Current.CancellationToken);
            Assert.Null(await repository.GetBasketAsync(user));
        }
        finally { await repository.DeleteBasketAsync(user); }
    }
}
