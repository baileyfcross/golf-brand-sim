using System.Text.Json.Nodes;
using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

public sealed class MultiSeasonTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"golfbrandsim-seasons-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static GameSession NewSession(int seed = 2026) =>
        InitialGameStateFactory.Create("SEASONS", ProductCategory.Equipment, seed);

    private static void PlaySeason(GameSession session)
    {
        while (session.CanAdvanceWeek)
            session.AdvanceWeek();
    }

    private static Golfer FreeAgent(GameSession session, Func<Golfer, bool>? where = null) =>
        session.State.Golfers
            .Where(g => session.State.CompetitorBrands.All(b => !b.IsSponsoring(g.Id)))
            .Where(g => session.State.PlayerBrand.Contracts.All(c => c.GolferId != g.Id))
            .First(where ?? (_ => true));

    private static SponsorshipContract Sign(GameSession session, Golfer golfer, int weeks)
    {
        var week = session.State.CurrentWeekNumber;
        Assert.True(session.State.PlayerBrand.SignGolferFromOffer(
            new ContractOffer(Guid.NewGuid(), golfer.Id, 0m, 1_000m, 0.05m, weeks, week), week));
        return session.State.PlayerBrand.Contracts.Last();
    }

    private static Golfer Player(int age, int skill, int potential = 0) =>
        new(Guid.NewGuid(), "TEST PLAYER", "USA", age, skill, skill, skill, skill, skill, skill, skill, 50, 50, potential);

    [Fact]
    public void NextSeason_KeepsTheBrand_AndMovesRunningDealsBack()
    {
        var session = NewSession();
        var state = session.State;
        var young = FreeAgent(session, g => g.Age < 27 && g.Overall > 66);
        var other = FreeAgent(session, g => g.Id != young.Id);
        Sign(session, young, 108);
        Sign(session, other, 20);
        PlaySeason(session);
        // Rivals may have bid for them during the season; put the long deal back so the test only covers the rollover.
        state.PlayerBrand.Contracts.Clear();
        state.PlayerBrand.Contracts.Add(new SponsorshipContract(young.Id, "LONG", 0.05m, 52_000m, 1, 108));
        state.PlayerBrand.Contracts.Add(new SponsorshipContract(other.Id, "SHORT", 0.05m, 52_000m, 1, 20));
        foreach (var rival in state.CompetitorBrands)
            rival.ReleaseGolfer(young.Id);
        var cash = state.PlayerBrand.CashBalance;
        var products = state.PlayerBrand.Products.ToList();

        var news = session.StartNextSeason();

        Assert.Equal(2027, state.SeasonSchedule.Year);
        Assert.Equal(1, state.CurrentWeekNumber);
        Assert.Equal(37, state.TotalWeek);
        Assert.False(state.IsSeasonComplete);
        Assert.Empty(state.SeasonStandings.Stats);
        Assert.Equal(cash, state.PlayerBrand.CashBalance);
        Assert.Equal(products, state.PlayerBrand.Products);
        Assert.Equal(cash, Assert.Single(state.FinanceLedger.Entries).Amount);
        Assert.Equal(2026, Assert.Single(state.History).Year);
        Assert.Contains(news.YourGolfers, g => g.After.Id == young.Id);

        var deal = Assert.Single(state.PlayerBrand.Contracts);
        Assert.Equal((young.Id, -35, 72), (deal.GolferId, deal.StartWeek, deal.EndWeek));
        Assert.True(deal.IsActiveForWeek(1));
    }

    [Fact]
    public void TheGame_KeepsGoing_WithAFullFieldOfDifferentNames()
    {
        var session = NewSession(7);
        var state = session.State;
        var field = state.Golfers.Count;
        state.PlayerBrand.ApplyCashChange(20_000_000m); // An idle brand would go bankrupt long before this test ends.
        for (var season = 0; season < 12; season++)
        {
            PlaySeason(session);
            session.StartNextSeason();
            Assert.Equal(field, state.Golfers.Count);
            Assert.Equal(field, state.Golfers.Select(g => g.FullName).Distinct().Count());
            Assert.All(state.Golfers, g => Assert.InRange(g.Overall, 40, 97));
            var ids = state.Golfers.Select(g => g.Id).ToHashSet();
            Assert.All(state.CompetitorBrands, b => Assert.All(b.SponsoredGolferIds, id => Assert.Contains(id, ids)));
        }

        Assert.Equal(12, state.History.Count);
        Assert.Contains(state.Golfers, g => g.Age <= 23);
        Assert.NotNull(session.AdvanceWeek());
    }

    [Fact]
    public void NextSeason_CannotStartEarly() =>
        Assert.Throws<InvalidOperationException>(() => NewSession().StartNextSeason());

    [Fact]
    public void ARetiredGolfer_LeavesNothingBehind()
    {
        var session = NewSession();
        var state = session.State;
        var golfer = FreeAgent(session);
        PlaySeason(session);
        state.PlayerBrand.Contracts.Add(new SponsorshipContract(golfer.Id, "LONG", 0.05m, 52_000m, 30, 100));
        state.CompetitorBrands[0].SignGolfer(golfer.Id, 90);
        state.NegotiationLockouts[golfer.Id] = 50;
        state.RivalBids.Clear();
        state.RivalBids.Add(new RivalBid(golfer.Id, state.CompetitorBrands[1].Id, 1.2m, 37));
        var record = SeasonRollover.Summarize(state);
        var rest = state.Golfers.Where(g => g.Id != golfer.Id).ToList();

        state.StartNextSeason(record, new SeasonGenerator().Generate(2027, rest.Count), rest, new HashSet<Guid> { golfer.Id });

        Assert.DoesNotContain(state.PlayerBrand.Contracts, c => c.GolferId == golfer.Id);
        Assert.DoesNotContain(state.CompetitorBrands, b => b.IsSponsoring(golfer.Id));
        Assert.Empty(state.RivalBids);
        Assert.False(state.NegotiationLockouts.ContainsKey(golfer.Id));
    }

    [Fact]
    public void YoungGolfersGrowTowardTheirPotential_AndOldOnesFade()
    {
        var random = new Random(5);
        double After(Golfer start, int seasons) => Enumerable.Range(0, 200).Average(_ =>
        {
            var g = start;
            for (var i = 0; i < seasons; i++)
                g = GolferDevelopment.NextSeason(g, null, random);
            return g.Overall;
        });

        Assert.InRange(After(Player(21, 65, 85), 7), 78, 86);
        Assert.InRange(After(Player(21, 65, 65), 7), 63, 67);
        Assert.InRange(After(Player(30, 80, 80), 3), 78, 82);
        Assert.True(After(Player(37, 80, 80), 5) < 76);
    }

    [Fact]
    public void Retirement_ComesWithAge()
    {
        var random = new Random(5);
        int Retired(int age) => Enumerable.Range(0, 1000).Count(_ => GolferDevelopment.Retires(Player(age, 80), random));

        Assert.Equal(0, Retired(30));
        Assert.InRange(Retired(40), 80, 260);
        Assert.Equal(1000, Retired(52));
    }

    [Fact]
    public void MostOfTheTourIsSigned_AndRivalsRespectTheirRosterSize()
    {
        var session = NewSession(3);
        var state = session.State;
        Assert.Equal(12, state.CompetitorBrands.Count);
        var releasedAndLater = false;
        var signedBefore = state.CompetitorBrands.SelectMany(b => b.SponsoredGolferIds).ToHashSet();
        while (session.CanAdvanceWeek)
        {
            session.AdvanceWeek();
            var signed = state.CompetitorBrands.SelectMany(b => b.SponsoredGolferIds).ToList();
            Assert.Equal(signed.Count, signed.Distinct().Count());
            releasedAndLater |= signedBefore.Any(id => !signed.Contains(id));
            Assert.All(state.CompetitorBrands, b => Assert.True(b.SponsoredGolferIds.Count <= RivalBrands.RosterSize(b)));
        }

        Assert.True(releasedAndLater, "deals end, so golfers come back to the market");
        var free = state.Golfers.Count - state.CompetitorBrands.Sum(b => b.SponsoredGolferIds.Count);
        Assert.InRange(free, 25, 50);
    }

    [Fact]
    public void AFullRivalThatPoachesAGolfer_LetsItsWeakestGo()
    {
        var session = NewSession();
        var state = session.State;
        var rival = state.CompetitorBrands[0];
        foreach (var g in state.Golfers.Where(g => state.CompetitorBrands.All(b => !b.IsSponsoring(g.Id))).ToList())
        {
            if (rival.SponsoredGolferIds.Count < RivalBrands.RosterSize(rival))
                rival.SignGolfer(g.Id, 30);
        }

        var poached = FreeAgent(session);
        CompetitorSponsorshipService.SignPoached(state, rival, poached.Id);

        Assert.True(rival.IsSponsoring(poached.Id));
        Assert.Equal(RivalBrands.RosterSize(rival), rival.SponsoredGolferIds.Count);
    }

    [Fact]
    public void ProductStandards_RiseThroughSeasonOne_ThenLevelOff()
    {
        Assert.Equal(50 - 35 * DesignRatings.SalesCreepPerWeek, DesignRatings.SalesScoreAt(50, 36), 6);
        Assert.True(DesignRatings.SalesScoreAt(80, 72) < DesignRatings.SalesScoreAt(80, 36));
        Assert.True(DesignRatings.SalesScoreAt(80, 36 * 40) > 55);
    }

    [Fact]
    public void ALongDeal_CostsMoreWithAGolferWhoWantsAShortOne()
    {
        var session = NewSession();
        var golfer = session.State.Golfers.First(g => NegotiationProfile.For(g).PreferredDurationWeeks <= 14);
        var talks = new ContractNegotiationService(new Random(1)).Start(golfer, session.State.SeasonStandings, 1);
        ContractOffer Offer(int weeks) => new(Guid.NewGuid(), golfer.Id, talks.Market.MinSigningBonus,
            talks.Market.MinWeeklyRetainer, talks.Market.MaxWinningsShare, weeks, 1);

        Assert.True(talks.Satisfaction(Offer(108)) < talks.Satisfaction(Offer(36)));
        Assert.Contains(session.State.Golfers, g => NegotiationProfile.For(g).PreferredDurationWeeks == 108);
    }

    [Theory]
    [InlineData(7, "WK 07")]
    [InlineData(36, "WK 36")]
    [InlineData(37, "WK 01 NEXT SEASON")]
    [InlineData(108, "WK 36 IN 2 SEASONS")]
    [InlineData(0, "LAST SEASON")]
    [InlineData(-40, "2 SEASONS AGO")]
    public void WeekLabels_NameTheSeason(int week, string expected) =>
        Assert.Equal(expected, Formatters.WeekLabel(week));

    [Fact]
    public void ASecondSeasonSave_RoundTrips()
    {
        var session = NewSession();
        PlaySeason(session);
        session.StartNextSeason();
        session.AdvanceWeek();
        session.State.PlayerBrand.AddResults(2, 1, 3);
        var store = new SaveSlots(_directory).Store(1);

        store.Save(session);
        var a = session.State;
        var b = store.Load().Session!.State;

        Assert.Equal(a.History, b.History);
        Assert.Equal(a.TotalWeek, b.TotalWeek);
        Assert.Equal(a.SeasonSchedule.Year, b.SeasonSchedule.Year);
        Assert.Equal(a.Golfers.Select(g => (g.Id, g.Age, g.Potential)), b.Golfers.Select(g => (g.Id, g.Age, g.Potential)));
        Assert.Equal((a.PlayerBrand.SeasonWins, a.PlayerBrand.SeasonMajors, a.PlayerBrand.SeasonTopTens),
            (b.PlayerBrand.SeasonWins, b.PlayerBrand.SeasonMajors, b.PlayerBrand.SeasonTopTens));
        foreach (var (before, after) in a.CompetitorBrands.Zip(b.CompetitorBrands))
            Assert.Equal(before.Deals.OrderBy(d => d.Key), after.Deals.OrderBy(d => d.Key));
    }

    [Fact]
    public void AFinishedSeasonSavedBeforeVersion9_CanCarryOn()
    {
        var session = NewSession();
        PlaySeason(session);
        var store = new SaveSlots(_directory).Store(1);
        store.Save(session);

        // Take out everything version 9 added, and all but the four original rivals.
        var path = Path.Combine(_directory, "save-slot-1.json");
        var json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        json["Version"] = 8;
        json.Remove("History");
        foreach (var golfer in json["Golfers"]!.AsArray())
            golfer!.AsObject().Remove("Potential");
        var rivals = json["CompetitorBrands"]!.AsArray();
        while (rivals.Count > 4)
            rivals.RemoveAt(rivals.Count - 1);
        foreach (var rival in rivals)
            rival!.AsObject().Remove("DealEnds");
        File.WriteAllText(path, json.ToJsonString());

        var loaded = store.Load().Session!;
        var again = store.Load().Session!;

        Assert.Equal(12, loaded.State.CompetitorBrands.Count);
        Assert.Equal(loaded.State.Golfers.Select(g => g.Potential), again.State.Golfers.Select(g => g.Potential));
        loaded.StartNextSeason();
        PlaySeason(loaded);
        Assert.All(loaded.State.CompetitorBrands, b => Assert.All(b.Deals.Values, end => Assert.NotNull(end)));
        var signed = loaded.State.CompetitorBrands.Sum(b => b.SponsoredGolferIds.Count);
        Assert.InRange(signed, 65, 90);
    }
}
