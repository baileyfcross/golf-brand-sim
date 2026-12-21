using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

public sealed class RosterPremiumTests
{
    [Theory]
    [InlineData(0, 1.00)]
    [InlineData(3, 1.00)]
    [InlineData(4, 1.25)]
    [InlineData(6, 1.75)]
    public void RosterPremium_IsFreeUpToThreeGolfers_ThenRisesPerGolfer(int otherGolfers, double expected) =>
        Assert.Equal((decimal)expected, GolferMarketValueService.RosterPremium(otherGolfers));

    [Fact]
    public void ForRoster_RaisesOnlyTheRetainer_RoundedUpToHundreds()
    {
        var market = new GolferMarketValue(6_100m, 24_000m, 0.08m);

        var raised = GolferMarketValueService.ForRoster(market, 4);

        Assert.Equal(7_700m, raised.MinWeeklyRetainer); // 6,100 x 1.25 = 7,625 -> 7,700
        Assert.Equal(market.MinSigningBonus, raised.MinSigningBonus);
        Assert.Equal(market.MaxWinningsShare, raised.MaxWinningsShare);
        Assert.Same(market, GolferMarketValueService.ForRoster(market, 3));
    }

    [Fact]
    public void Talks_AskForMore_OnceTheRosterIsBig()
    {
        var session = InitialGameStateFactory.Create("ROSTER", ProductCategory.Equipment, 404);
        var state = session.State;
        var week = state.CurrentWeekNumber;
        var free = state.Golfers
            .Where(g => state.CompetitorBrands.All(r => !r.IsSponsoring(g.Id)))
            .OrderBy(g => g.Overall)
            .ToList();
        var target = free.Last();
        var baseAsk = GolferMarketValueService.Calculate(target, state.SeasonStandings);

        Assert.Equal(baseAsk.MinWeeklyRetainer, session.GetAsk(target).MinWeeklyRetainer);

        // Sign four cheap golfers: the fifth deal carries one step of premium.
        foreach (var golfer in free.Take(4))
        {
            var m = GolferMarketValueService.Calculate(golfer, state.SeasonStandings);
            Assert.True(state.PlayerBrand.SignGolferFromOffer(
                new ContractOffer(Guid.NewGuid(), golfer.Id, m.MinSigningBonus, m.MinWeeklyRetainer, m.MaxWinningsShare, 24, week), week));
        }

        var expected = GolferMarketValueService.ForRoster(baseAsk, 4).MinWeeklyRetainer;
        Assert.True(expected > baseAsk.MinWeeklyRetainer);
        Assert.Equal(expected, session.GetAsk(target).MinWeeklyRetainer);

        Assert.True(session.TryStartNegotiation(target, out var negotiation, out _));
        Assert.Equal(expected, negotiation!.Market.MinWeeklyRetainer);
    }

    [Fact]
    public void OwnGolfer_DoesNotCountTowardsTheirOwnPremium()
    {
        var session = InitialGameStateFactory.Create("ROSTER", ProductCategory.Equipment, 404);
        var state = session.State;
        var week = state.CurrentWeekNumber;
        var golfer = state.Golfers.First(g => state.CompetitorBrands.All(r => !r.IsSponsoring(g.Id)));
        var m = GolferMarketValueService.Calculate(golfer, state.SeasonStandings);
        Assert.True(state.PlayerBrand.SignGolferFromOffer(
            new ContractOffer(Guid.NewGuid(), golfer.Id, m.MinSigningBonus, m.MinWeeklyRetainer, m.MaxWinningsShare, 24, week), week));

        Assert.Equal(0, session.OtherSponsoredGolfers(golfer.Id));
        Assert.Equal(1, session.OtherSponsoredGolfers(Guid.Empty));
    }
}
