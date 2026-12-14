
using Smartclean.Contracts.Sharing;

namespace Smartclean.UnitTests;

public class ProductParamsTests
{
    [Fact]
    public void PageSize_DefaultsToThree()
    {
        var parameters = new ProductParams();

        Assert.Equal(3, parameters.pageSize);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(3, 3)]
    [InlineData(10, 10)]
    [InlineData(20, 10)]
    [InlineData(int.MaxValue, 10)]
    public void PageSize_IsLimited(int input, int expected)
    {
        var parameters = new ProductParams
        {
            pageSize = input
        };

        Assert.Equal(expected, parameters.pageSize);
    }

    [Fact]
    public void PageNumber_DefaultsToOne()
    {
        var parameters = new ProductParams();

        Assert.Equal(1, parameters.PageNumber);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(5, 5)]
    [InlineData(int.MaxValue, 10000)]
    public void PageNumber_IsLimited(int input, int expected)
    {
        var parameters = new ProductParams
        {
            PageNumber = input
        };

        Assert.Equal(expected, parameters.PageNumber);
    }
}
