using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Finance;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.UI;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

public sealed class BrandValueTests
{
    private static GameSession NewSession(int seed = 2026) =>
        InitialGameStateFactory.Create("RACE", ProductCategory.Equipment, seed);

    private static TournamentStanding Finish(Golfer golfer, int place, bool madeCut = true) =>
        new(golfer, place, [70, 70, 70, 70], madeCut, 0m);

    [Fact]
    public void Exposure_RewardsBetterFinishes_PopularGolfers_AndMajors()
    {
        var session = NewSession();
        var golfers = session.State.Golfers.OrderByDescending(g => g.Popularity).ToList();
        var star = golfers.First();
        var unknown = golfers.Last();
        var tournaments = session.State.SeasonSchedule.Tournaments;
        var regular = tournaments.First(t => !t.IsMajor);
        var major = tournaments.First(t => t.IsMajor);

        var win = BrandValueService.ExposureFor(Finish(star, 1), regular);
        var top5 = BrandValueService.ExposureFor(Finish(star, 4), regular);
        var top10 = BrandValueService.ExposureFor(Finish(star, 9), regular);
        var cut = BrandValueService.ExposureFor(Finish(star, 40), regular);
        var missed = BrandValueService.ExposureFor(Finish(star, 90, madeCut: false), regular);

        Assert.True(win > top5 && top5 > top10 && top10 > cut && cut > 0m);
        Assert.Equal(0m, missed);
        Assert.True(BrandValueService.ExposureFor(Finish(unknown, 1), regular) < win);
        Assert.Equal(win * BrandValueService.MajorMultiplier, BrandValueService.ExposureFor(Finish(star, 1), major), 0);
    }

    [Fact]
    public void AdvanceWeek_ChargesHeadOfficeAndMarketingByTier()
    {
        var session = InitialGameStateFactory.Create("RACE", ProductCategory.Apparel, 2026);
        var brand = session.State.PlayerBrand;
        Assert.True(brand.LaunchProduct("PREMIUM LINE", ProductCategory.Apparel, ProductQualityTier.Premium));

        var result = session.AdvanceWeek();

        var overhead = result.FinanceEntries.Where(e => e.Type == FinanceEntryType.Overhead).Sum(e => e.Amount);
        var expected = BrandValueService.HeadOfficeCost
                       + brand.Products.Where(p => p.IsActive).Sum(p => BrandValueService.MarketingCost(p.QualityTier));
        Assert.Equal(-expected, overhead);
    }

    [Fact]
    public void Rivals_StopSigningBelowTheirCashReserve()
    {
        var session = NewSession();
        var state = session.State;
        foreach (var rival in state.CompetitorBrands)
            rival.Cash = BrandValueService.RivalSigningReserve; // any bonus would take them below the reserve
        var rosters = state.CompetitorBrands.Sum(r => r.SponsoredGolferIds.Count);

        var service = new CompetitorSponsorshipService(new Random(1));
        for (var i = 0; i < 20; i++)
            service.ProcessWeek(state);

        Assert.Equal(rosters, state.CompetitorBrands.Sum(r => r.SponsoredGolferIds.Count));
    }

    [Fact]
    public void BrandStandings_ListEveryBrand_ByItsGolfersPoints()
    {
        var session = NewSession();
        for (var i = 0; i < 3; i++)
            session.AdvanceWeek();

        var brands = BrandValueService.BrandStandings(session.State);

        Assert.Equal(session.State.CompetitorBrands.Count + 1, brands.Count);
        Assert.Single(brands, b => b.IsPlayer);
        Assert.Equal(brands.OrderByDescending(b => b.Points).Select(b => b.Points), brands.Select(b => b.Points));
        Assert.True(brands.Sum(b => b.Wins) <= 3);
        Assert.True(brands[0].Points > 0);
    }

    [Theory]
    [InlineData(1, "1ST")]
    [InlineData(2, "2ND")]
    [InlineData(3, "3RD")]
    [InlineData(4, "4TH")]
    [InlineData(11, "11TH")]
    [InlineData(12, "12TH")]
    [InlineData(22, "22ND")]
    public void Ordinal_FormatsPlaces(int number, string expected) =>
        Assert.Equal(expected, Formatters.Ordinal(number));
}
