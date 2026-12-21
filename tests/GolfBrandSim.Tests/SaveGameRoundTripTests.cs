using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

public sealed class SaveGameRoundTripTests : IDisposable
{
    private readonly string _savePath = Path.Combine(Path.GetTempPath(), $"golfbrandsim-test-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_savePath))
            File.Delete(_savePath);
    }

    private static GameSession CreatePlayedSession()
    {
        var session = InitialGameStateFactory.Create("ROUND TRIP", ProductCategory.Equipment, 4242);
        var state = session.State;
        var brand = state.PlayerBrand;

        // Sign a free agent and leave some offers in the log.
        var golfer = state.Golfers
            .Where(g => state.CompetitorBrands.All(c => !c.IsSponsoring(g.Id)))
            .OrderByDescending(g => g.Overall)
            .First();
        var market = GolferMarketValueService.Calculate(golfer, state.SeasonStandings);
        var offer = new ContractOffer(Guid.NewGuid(), golfer.Id, market.MinSigningBonus,
            market.MinWeeklyRetainer, market.MaxWinningsShare, 20, state.CurrentWeekNumber);
        offer.Accept();
        brand.SignGolferFromOffer(offer, state.CurrentWeekNumber);
        state.RecentOffers.Add(offer);
        var rejected = new ContractOffer(Guid.NewGuid(), golfer.Id, 1m, 1m, 0.5m, 10, state.CurrentWeekNumber);
        rejected.Reject();
        state.RecentOffers.Add(rejected);

        brand.LaunchProduct("TEST PREMIUM", ProductCategory.Equipment, ProductQualityTier.Premium);
        brand.InvestInResearch(ProductCategory.Apparel, 25_000m);

        for (var i = 0; i < 5; i++)
            session.AdvanceWeek();

        return session;
    }

    [Fact]
    public void SaveThenLoad_RestoresFullState()
    {
        var original = CreatePlayedSession();
        var store = new SaveGameStore(_savePath);

        store.Save(original);
        Assert.True(store.TryLoad(out var loaded));

        var a = original.State;
        var b = loaded.State;

        // Week progress
        Assert.Equal(a.CurrentWeekNumber, b.CurrentWeekNumber);
        Assert.Equal(6, b.CurrentWeekNumber);
        Assert.NotNull(b.LastWeekResult);
        Assert.NotNull(b.LastWeekResult!.TournamentResult);
        Assert.Equal(a.LastWeekResult!.WeekNumber, b.LastWeekResult.WeekNumber);
        Assert.All(b.CompletedWeeks, w => Assert.NotNull(w.TournamentResult));

        // Cash
        Assert.Equal(a.PlayerBrand.CashBalance, b.PlayerBrand.CashBalance);

        // Contracts
        Assert.Equal(
            a.PlayerBrand.Contracts.Select(c => (c.GolferId, c.ContractName, c.WinningsShareRate, c.AnnualRetainer, c.StartWeek, c.EndWeek)),
            b.PlayerBrand.Contracts.Select(c => (c.GolferId, c.ContractName, c.WinningsShareRate, c.AnnualRetainer, c.StartWeek, c.EndWeek)));
        Assert.NotEmpty(b.PlayerBrand.Contracts);

        // Products
        Assert.Equal(
            a.PlayerBrand.Products.Select(p => (p.Name, p.Category, p.WeeklyRevenueBase, p.MarginRate, p.IsActive, p.QualityTier)),
            b.PlayerBrand.Products.Select(p => (p.Name, p.Category, p.WeeklyRevenueBase, p.MarginRate, p.IsActive, p.QualityTier)));

        // Research
        Assert.Equal(
            a.PlayerBrand.ResearchTracks.Select(r => (r.Category, r.ProgressPoints, r.UnlockThreshold, r.IsUnlocked)),
            b.PlayerBrand.ResearchTracks.Select(r => (r.Category, r.ProgressPoints, r.UnlockThreshold, r.IsUnlocked)));
        Assert.Equal(5, b.PlayerBrand.GetResearch(ProductCategory.Apparel).ProgressPoints);

        // Standings
        Assert.Equal(a.SeasonStandings.Stats.Count, b.SeasonStandings.Stats.Count);
        foreach (var (id, s) in a.SeasonStandings.Stats)
        {
            var t = b.SeasonStandings.Stats[id];
            Assert.Equal(
                (s.Points, s.Wins, s.Top10s, s.Earnings, s.EventsPlayed, s.CutsMade, s.MajorWins, s.BestFinish, s.LastFinish),
                (t.Points, t.Wins, t.Top10s, t.Earnings, t.EventsPlayed, t.CutsMade, t.MajorWins, t.BestFinish, t.LastFinish));
        }

        // Competitor rosters
        Assert.Equal(
            a.CompetitorBrands.Select(c => (c.Id, c.Name, string.Join(",", c.SponsoredGolferIds.OrderBy(g => g)))),
            b.CompetitorBrands.Select(c => (c.Id, c.Name, string.Join(",", c.SponsoredGolferIds.OrderBy(g => g)))));

        // Offers
        Assert.Equal(
            a.RecentOffers.Select(o => (o.Id, o.GolferId, o.SigningBonus, o.WeeklyRetainer, o.WinningsShareRate, o.DurationWeeks, o.CreatedWeek, o.Status)),
            b.RecentOffers.Select(o => (o.Id, o.GolferId, o.SigningBonus, o.WeeklyRetainer, o.WinningsShareRate, o.DurationWeeks, o.CreatedWeek, o.Status)));
    }

    [Fact]
    public void LoadedSession_CanKeepPlaying()
    {
        var store = new SaveGameStore(_savePath);
        store.Save(CreatePlayedSession());
        Assert.True(store.TryLoad(out var loaded));

        var result = loaded.AdvanceWeek();

        Assert.Equal(6, result.WeekNumber);
        Assert.Equal(7, loaded.State.CurrentWeekNumber);
        Assert.All(loaded.State.CompletedWeeks, w => Assert.NotNull(w.TournamentResult));
    }
}
