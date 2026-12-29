using Smartclean.Contracts.DTO.CleanCheck;
using Smartclean.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.UnitTests;

public sealed class ContractFinancialDtoTests
{
    [Theory]
    [InlineData(50000, 30000, 20000, 4000)]
    [InlineData(10000, 11000, -1000, 0)]
    [InlineData(10000, 10000, 0, 0)]
    [InlineData(10003, 10000, 3, 0)]
    public void SiteMaximumBonus_IsTwentyPercentOfPositiveProfitBeforeTaxesAndBonus(
        int revenue, int costs, int profit, int bonus)
    {
        var dto = new ContractLocationMonthDTO(1, 1, 1, 1, 1, "Fixture",
            revenue / 100m, costs / 100m, 0m, 0m, 0m, 0m);
        Assert.Equal(profit / 100m, dto.ProfitBeforeBonusAndTaxes);
        Assert.Equal(bonus / 100m, dto.MaximumBonus);
    }

    [Fact]
    public void ContractSummary_KeepsSiteCapsIndependentOfAggregatedProfit()
    {
        var dto = new ContractMonthDTO(1, 1, new DateOnly(2027, 1, 1),
            ContractMonthStatus.Open, null, null, 2, 1600m, 1000m, 2, 200m);
        Assert.Equal(600m, dto.ProfitBeforeBonusAndTaxes);
        Assert.Equal(200m, dto.MaximumBonus);
        Assert.Equal(0, dto.MissingLocationCount);
    }

    [Fact]
    public void FinancialSnapshot_SumsAllCostCategories()
    {
        var dto = new ContractLocationMonthDTO(1, 1, 1, 1, 1, "Fixture",
            500m, 200m, 40m, 30m, 20m, 10m);
        Assert.Equal(300m, dto.TotalCosts);
        Assert.Equal(200m, dto.ProfitBeforeBonusAndTaxes);
    }

    [Fact]
    public void FinanceInputs_RejectMissingNegativeAndSubCentAmounts()
    {
        var dto = new ContractLocationMonthWriteDTO
        {
            RevenueNet = 500m, EmployeeCosts = 200m,
            EmployerCosts = 40m, MaterialCosts = 20m,
            TransportCosts = 10m, OtherAllocatedCosts = 0m
        };
        bool Valid(object value) => Validator.TryValidateObject(
            value, new ValidationContext(value), new List<ValidationResult>(), true);
        Assert.True(Valid(dto));
        dto.EmployeeCosts = -1m;
        Assert.False(Valid(dto));
        dto.EmployeeCosts = 1.001m;
        Assert.False(Valid(dto));
        dto.EmployeeCosts = null;
        Assert.False(Valid(dto));
        Assert.False(Valid(new ContractMonthCreateDTO { Month = new DateOnly(2027, 1, 2) }));
        Assert.True(Valid(new ContractMonthCreateDTO { Month = new DateOnly(2027, 1, 1) }));
    }
}
