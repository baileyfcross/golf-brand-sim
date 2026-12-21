using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

public sealed class CostCuttingTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"golfbrandsim-costs-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static (GameSession Session, Golfer Golfer) WithDeal(int weeks, decimal retainer = 4_000m)
    {
        var session = InitialGameStateFactory.Create("COSTS", ProductCategory.Equipment, 2026);
        var golfer = session.State.Golfers.First(g => session.State.CompetitorBrands.All(b => !b.IsSponsoring(g.Id)));
        session.State.PlayerBrand.Contracts.Add(new SponsorshipContract(golfer.Id, "TEST", 0.05m, retainer * 52m, 1, weeks));
        return (session, golfer);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(4, 1)]
    [InlineData(20, 5)]
    [InlineData(36, 9)]
    [InlineData(108, 12)]
    public void TheFee_IsAQuarterOfTheRest_UpToTwelveWeeksPay(int weeksLeft, int weeksCharged)
    {
        var (session, _) = WithDeal(weeksLeft);
        Assert.Equal(4_000m * weeksCharged, session.FeeToEndDeal(session.State.PlayerBrand.Contracts[0]));
    }

    [Fact]
    public void EndingADeal_ChargesTheFee_StopsThePay_AndClosesTheDoor()
    {
        var (session, golfer) = WithDeal(36);
        var state = session.State;
        var cash = state.PlayerBrand.CashBalance;

        Assert.True(session.TryEndDeal(golfer.Id, out _));

        Assert.Empty(state.PlayerBrand.Contracts);
        Assert.Equal(cash - 36_000m, state.PlayerBrand.CashBalance);
        Assert.Equal(-36_000m, Assert.Single(state.FinanceLedger.Entries, e => e.Type == FinanceEntryType.DealEnded).Amount);
        Assert.False(session.TryStartNegotiation(golfer, out _, out _));
        Assert.False(session.TryEndDeal(golfer.Id, out _));
        Assert.DoesNotContain(session.AdvanceWeek().FinanceEntries, e => e.Type == FinanceEntryType.OperatingExpense);
    }

    [Fact]
    public void SeasonTotals_MatchTheBooks()
    {
        var (session, golfer) = WithDeal(36);
        var weeks = Enumerable.Range(0, 5).Select(_ => session.AdvanceWeek()).ToList();

        var (share, pay) = session.SeasonTotals(golfer);

        Assert.Equal(weeks.Sum(w => w.SponsorshipIncome), share);
        Assert.Equal(20_000m, pay);
    }

    [Fact]
    public void ADealCanBeEnded_WhenAlreadyBelowZero()
    {
        var (session, golfer) = WithDeal(36);
        session.State.PlayerBrand.ApplyCashChange(-5_000_000m);
        Assert.True(session.TryEndDeal(golfer.Id, out _));
    }

    [Fact]
    public void OpenRenewalTalks_DieWithTheDeal()
    {
        var (session, golfer) = WithDeal(3);
        Assert.True(session.TryStartNegotiation(golfer, out var talks, out _));

        Assert.True(session.TryEndDeal(golfer.Id, out _));

        var offer = new ContractOffer(Guid.NewGuid(), golfer.Id, 0m, 50_000m, 0m, 36, 1);
        Assert.False(session.TrySubmitOffer(talks!, offer, out _));
        Assert.Empty(session.State.PlayerBrand.Contracts);
    }

    [Fact]
    public void AGolferWithARivalBid_IsLetGoInTheMarketInstead()
    {
        var (session, golfer) = WithDeal(36);
        session.State.RivalBids.Add(new RivalBid(golfer.Id, session.State.CompetitorBrands[0].Id, 1.2m, 2));

        Assert.False(session.TryEndDeal(golfer.Id, out var problem));

        Assert.Contains("RIVAL", problem);
        Assert.Single(session.State.PlayerBrand.Contracts);
    }

    [Fact]
    public void OffSale_EarnsAndCostsNothing_AndGolfersStopPlayingIt()
    {
        var (session, _) = WithDeal(36);
        var brand = session.State.PlayerBrand;
        var product = brand.Products.Single();
        session.AdvanceWeek();
        Assert.True(product.Equipment!.UnitsLastWeek > 0);

        product.SetOnSale(false);
        var week = session.AdvanceWeek();

        Assert.DoesNotContain(week.FinanceEntries, e => e.Type == FinanceEntryType.ProductRevenue);
        Assert.Equal(-BrandValueService.HeadOfficeCost, week.FinanceEntries.Where(e => e.Type == FinanceEntryType.Overhead).Sum(e => e.Amount));
        Assert.Equal(0, product.Equipment.UnitsLastWeek);
        Assert.Empty(ProductDemandService.GearFor(brand, session.State.CurrentWeekNumber));
        Assert.Equal(0m, BrandValueService.ProductAssets(brand));

        product.SetOnSale(true);
        Assert.Contains(session.AdvanceWeek().FinanceEntries, e => e.Type == FinanceEntryType.ProductRevenue);
    }

    [Fact]
    public void OffSale_AndTheLockout_AreSaved()
    {
        var (session, golfer) = WithDeal(36);
        session.State.PlayerBrand.Products.Single().SetOnSale(false);
        session.TryEndDeal(golfer.Id, out _);
        var store = new SaveSlots(_directory).Store(1);
        store.Save(session);

        var loaded = store.Load().Session!.State;

        Assert.False(loaded.PlayerBrand.Products.Single().IsActive);
        Assert.Equal(1 + GameSession.DroppedLockoutWeeks, loaded.NegotiationLockouts[golfer.Id]);
        Assert.Contains(loaded.FinanceLedger.Entries, e => e.Type == FinanceEntryType.DealEnded);
    }
}
