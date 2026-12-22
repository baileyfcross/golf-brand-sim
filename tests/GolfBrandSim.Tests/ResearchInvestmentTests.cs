using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Tests;

public sealed class ResearchInvestmentTests
{
    private static Brand CreateBrand(decimal cash) => new(
        Guid.NewGuid(),
        "TEST",
        ProductCategory.Equipment,
        cash,
        [BrandProduct.CreateStarterLine("TEST", ProductCategory.Equipment)],
        Enum.GetValues<ProductCategory>().Select(c => new ResearchState(c, 30, c == ProductCategory.Equipment)),
        []);

    [Fact]
    public void Invest_InAlreadyUnlockedTrack_ChargesNothing()
    {
        var brand = CreateBrand(100_000m);

        var result = brand.InvestInResearch(ProductCategory.Equipment, 25_000m);

        Assert.Equal(ResearchInvestmentResult.AlreadyUnlocked, result);
        Assert.Equal(100_000m, brand.CashBalance);
    }

    [Fact]
    public void Invest_PartialProgress_ReturnsInvestedAndCharges()
    {
        var brand = CreateBrand(100_000m);

        var result = brand.InvestInResearch(ProductCategory.Apparel, 5_000m);

        Assert.Equal(ResearchInvestmentResult.Invested, result);
        Assert.Equal(95_000m, brand.CashBalance);
        Assert.Equal(1, brand.GetResearch(ProductCategory.Apparel).ProgressPoints);
    }

    [Fact]
    public void Invest_ReachingThreshold_ReturnsUnlocked()
    {
        var brand = CreateBrand(200_000m);

        Assert.Equal(ResearchInvestmentResult.Invested, brand.InvestInResearch(ProductCategory.Apparel, 25_000m));  // 5 pts
        Assert.Equal(ResearchInvestmentResult.Invested, brand.InvestInResearch(ProductCategory.Apparel, 100_000m)); // 25 pts (20 more)
        Assert.Equal(ResearchInvestmentResult.Unlocked, brand.InvestInResearch(ProductCategory.Apparel, 25_000m));  // 30 pts

        Assert.True(brand.GetResearch(ProductCategory.Apparel).IsUnlocked);
        Assert.True(brand.HasProductInCategory(ProductCategory.Apparel));
        Assert.Equal(ResearchInvestmentResult.AlreadyUnlocked, brand.InvestInResearch(ProductCategory.Apparel, 5_000m));
        Assert.Equal(50_000m, brand.CashBalance);
    }

    [Fact]
    public void Invest_WithoutEnoughCash_ReturnsInsufficientCashAndChargesNothing()
    {
        var brand = CreateBrand(4_000m);

        Assert.Equal(ResearchInvestmentResult.InsufficientCash, brand.InvestInResearch(ProductCategory.Apparel, 5_000m));
        Assert.Equal(4_000m, brand.CashBalance);
    }
}
