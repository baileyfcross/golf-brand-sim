using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

public sealed class ContractNegotiationTests
{
    private static readonly GolferMarketValue Market = new(5_000m, 20_000m, 0.15m);

    private static ContractOffer Offer(decimal share, decimal retainer = 5_000m, decimal bonus = 20_000m) =>
        new(Guid.NewGuid(), Guid.NewGuid(), bonus, retainer, share, 26, 1);

    [Fact]
    public void WeightedScore_HigherBrandShare_NeverRaisesScore()
    {
        double? previous = null;
        for (var share = 0m; share <= 0.50m; share += 0.01m)
        {
            var score = ContractNegotiationService.CalculateWeightedScore(Offer(share), Market);
            if (previous is not null)
                Assert.True(score <= previous.Value, $"share {share:P0} scored {score} > {previous}");
            previous = score;
        }
    }

    [Fact]
    public void WeightedScore_AskingForLessThanMax_BeatsAskingForMore()
    {
        var atMax = ContractNegotiationService.CalculateWeightedScore(Offer(0.15m), Market);
        var below = ContractNegotiationService.CalculateWeightedScore(Offer(0.10m), Market);
        var above = ContractNegotiationService.CalculateWeightedScore(Offer(0.20m), Market);

        Assert.Equal(1.0, atMax, 6);
        Assert.True(below > atMax);
        Assert.True(above < atMax);
    }

    [Fact]
    public void Evaluate_GreedyShare_IsAcceptedLessOftenThanFairShare()
    {
        var session = InitialGameStateFactory.Create("TEST BRAND", ProductCategory.Equipment, 99);
        var state = session.State;
        var golfer = state.Golfers.OrderByDescending(g => g.Overall).First();
        var market = GolferMarketValueService.Calculate(golfer, state.SeasonStandings);

        int CountAccepted(decimal share)
        {
            var service = new ContractNegotiationService(new Random(7));
            var accepted = 0;
            for (var i = 0; i < 400; i++)
            {
                var offer = new ContractOffer(Guid.NewGuid(), golfer.Id, market.MinSigningBonus,
                    market.MinWeeklyRetainer, share, 26, state.CurrentWeekNumber);
                if (service.Evaluate(offer, golfer, state.SeasonStandings, state.PlayerBrand, state.CurrentWeekNumber).IsAccepted)
                    accepted++;
            }
            return accepted;
        }

        Assert.True(CountAccepted(market.MaxWinningsShare * 2m) < CountAccepted(market.MaxWinningsShare));
    }
}
