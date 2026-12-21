using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

public sealed class TournamentPayoutTests
{
    private static readonly IReadOnlyList<Golfer> Golfers = FictionalGolferSeedData.CreateGolfers();

    private static TournamentStanding Raw(int index, int total, bool madeCut)
    {
        // Spread the total over 4 rounds (made cut) or 2 rounds (missed cut).
        var rounds = madeCut
            ? new[] { total - 210, 70, 70, 70 }
            : new[] { total - 70, 70 };
        return new TournamentStanding(Golfers[index], 0, rounds, madeCut, 0m);
    }

    [Fact]
    public void TiedGolfers_ShareSamePlace_AndSplitCombinedPayouts()
    {
        const decimal purse = 10_000_000m;
        var raw = new List<TournamentStanding>
        {
            Raw(0, 270, true), Raw(1, 270, true),                      // T1
            Raw(2, 272, true),                                         // 3
            Raw(3, 273, true), Raw(4, 273, true), Raw(5, 273, true),   // T4
            Raw(6, 280, true),                                         // 7
            Raw(7, 140, false), Raw(8, 141, false)                     // missed cut
        };
        var untied = new List<TournamentStanding>
        {
            Raw(0, 270, true), Raw(1, 271, true), Raw(2, 272, true), Raw(3, 273, true),
            Raw(4, 274, true), Raw(5, 275, true), Raw(6, 280, true),
            Raw(7, 140, false), Raw(8, 141, false)
        };

        var tied = TournamentSimulator.AssignPlacesAndPayouts(raw, purse);
        var solo = TournamentSimulator.AssignPlacesAndPayouts(untied, purse);

        Assert.Equal(new[] { 1, 1, 3, 4, 4, 4, 7, 8, 9 }, tied.Select(s => s.Place));

        // T1 splits 1st + 2nd; T4 splits 4th + 5th + 6th.
        var expectedT1 = (solo[0].PrizeMoney + solo[1].PrizeMoney) / 2m;
        var expectedT4 = (solo[3].PrizeMoney + solo[4].PrizeMoney + solo[5].PrizeMoney) / 3m;
        Assert.InRange(tied[0].PrizeMoney, expectedT1 - 0.02m, expectedT1 + 0.02m);
        Assert.Equal(tied[0].PrizeMoney, tied[1].PrizeMoney);
        Assert.Equal(solo[2].PrizeMoney, tied[2].PrizeMoney);
        Assert.InRange(tied[3].PrizeMoney, expectedT4 - 0.02m, expectedT4 + 0.02m);
        Assert.Equal(solo[6].PrizeMoney, tied[6].PrizeMoney);
        Assert.All(tied.Where(s => !s.MadeCut), s => Assert.Equal(0m, s.PrizeMoney));

        Assert.True(tied.Sum(s => s.PrizeMoney) <= solo.Sum(s => s.PrizeMoney));
        Assert.True(tied.Sum(s => s.PrizeMoney) <= purse);
    }

    [Fact]
    public void SimulatedTournaments_NeverPayMoreThanPurse_AndWinnerMadeCut()
    {
        var schedule = new SeasonGenerator().Generate(2026, Golfers.Count);

        for (var seed = 1; seed <= 40; seed++)
        {
            var simulator = new TournamentSimulator(seed);
            foreach (var tournament in schedule.Tournaments.Take(6))
            {
                var result = simulator.Simulate(tournament, Golfers);

                Assert.True(result.Standings.Sum(s => s.PrizeMoney) <= tournament.Purse,
                    $"seed {seed}, week {tournament.WeekNumber} paid {result.Standings.Sum(s => s.PrizeMoney)} of {tournament.Purse}");
                Assert.True(result.Winner.MadeCut);
                Assert.Equal(1, result.Winner.Place);
                Assert.All(result.Standings.Where(s => !s.MadeCut), s => Assert.Equal(0m, s.PrizeMoney));
                Assert.All(result.Standings.Where(s => s.MadeCut),
                    s => Assert.True(s.Place <= result.Standings.Count(x => x.MadeCut)));
            }
        }
    }
}
