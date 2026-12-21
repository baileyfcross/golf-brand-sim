using System.Text.Json;
using GolfBrandSim.Core.Design;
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

        // A golfer who walked away from talks.
        var sulking = state.Golfers.First(g => g.Id != golfer.Id && state.CompetitorBrands.All(c => !c.IsSponsoring(g.Id)));
        state.NegotiationLockouts[sulking.Id] = 7;

        // A driver designed in the lab and put on sale, and a research project that finishes during the weeks.
        var design = ReferenceDesigns.For(EquipmentType.Driver, "TEST DRIVER", 1);
        design.Head!.FaceThicknessMm = 2.8;
        design.Head.Weights.Add(new WeightPort(20, 60, 6, Materials.Steel174.Id));
        brand.Designs.Add(design);
        var report = DesignEvaluator.Evaluate(design);
        Assert.Null(brand.LaunchEquipment(design, report, DesignRatings.Rate(report), 599m, 1));
        Assert.Null(brand.StartResearch(TechTree.PutterDesign));
        var skin = SkinCatalog.ForType(EquipmentType.Driver).First(s => s.Rarity == SkinRarity.Rare);
        brand.AddSkin(skin.Id);
        Assert.True(brand.ApplySkin(design, skin));
        brand.AddPacks(2);
        brand.AddFanPoints(57);
        brand.InvestInResearch(ProductCategory.Apparel, 25_000m);

        for (var i = 0; i < 5; i++)
            session.AdvanceWeek();

        // One project still under way when the game is saved.
        Assert.Null(brand.StartResearch(TechTree.Tungsten));

        // Added after the weeks are played, or the unanswered bid would already have cost us the golfer.
        state.RivalBids.Clear();
        state.RivalBids.Add(new RivalBid(golfer.Id, state.CompetitorBrands[0].Id, 1.3m, state.CurrentWeekNumber));
        state.Notices.Add("TEST NOTICE");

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
        Assert.Equal(
            a.PlayerBrand.Products.Select(p => p.Equipment).OfType<EquipmentLine>().Select(e =>
                (e.DesignId, e.Type, e.Price, e.UnitCost, e.SalesScore, e.Skills, e.Conforming, e.Durability, e.LaunchWeek, e.ToolingCost, e.UnitsLastWeek)),
            b.PlayerBrand.Products.Select(p => p.Equipment).OfType<EquipmentLine>().Select(e =>
                (e.DesignId, e.Type, e.Price, e.UnitCost, e.SalesScore, e.Skills, e.Conforming, e.Durability, e.LaunchWeek, e.ToolingCost, e.UnitsLastWeek)));
        Assert.Equal(2, b.PlayerBrand.Products.Count(p => p.Equipment is not null));

        // Lab: designs, finished research and the project under way
        Assert.Equal(
            a.PlayerBrand.Designs.Select(d => (d.Id, d.Name, d.Type, d.CreatedWeek, JsonSerializer.Serialize(d.Head), JsonSerializer.Serialize(d.Ball))),
            b.PlayerBrand.Designs.Select(d => (d.Id, d.Name, d.Type, d.CreatedWeek, JsonSerializer.Serialize(d.Head), JsonSerializer.Serialize(d.Ball))));
        Assert.Equal(a.PlayerBrand.Lab.Completed.OrderBy(t => t), b.PlayerBrand.Lab.Completed.OrderBy(t => t));
        Assert.Contains(TechTree.PutterDesign, b.PlayerBrand.Lab.Completed);
        Assert.Equal(a.PlayerBrand.Lab.Active, b.PlayerBrand.Lab.Active);
        Assert.NotEmpty(b.PlayerBrand.Lab.Active);
        Assert.Equal(a.PlayerBrand.Buzz, b.PlayerBrand.Buzz);

        // Skins
        Assert.Equal(a.PlayerBrand.Packs, b.PlayerBrand.Packs);
        Assert.Equal(a.PlayerBrand.FanPoints, b.PlayerBrand.FanPoints);
        Assert.True(b.PlayerBrand.FanPoints >= 57);
        Assert.True(b.PlayerBrand.Packs >= 2);
        Assert.Equal(a.PlayerBrand.OwnedSkins.OrderBy(x => x), b.PlayerBrand.OwnedSkins.OrderBy(x => x));
        Assert.Equal(a.PlayerBrand.Designs.Select(d => d.SkinId), b.PlayerBrand.Designs.Select(d => d.SkinId));
        Assert.Contains(b.PlayerBrand.Products, p => p.Equipment?.SkinId is not null);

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
            a.CompetitorBrands.Select(c => (c.Id, c.Name, string.Join(",", c.SponsoredGolferIds.OrderBy(g => g)), c.Cash, c.Exposure)),
            b.CompetitorBrands.Select(c => (c.Id, c.Name, string.Join(",", c.SponsoredGolferIds.OrderBy(g => g)), c.Cash, c.Exposure)));
        Assert.Equal(a.PlayerBrand.Exposure, b.PlayerBrand.Exposure);
        Assert.Equal(BrandValueService.BrandStandings(a), BrandValueService.BrandStandings(b));
        Assert.Equal(BrandValueService.PlayerValue(a), BrandValueService.PlayerValue(b));

        // Negotiation lockouts
        Assert.Equal(a.NegotiationLockouts.OrderBy(p => p.Key), b.NegotiationLockouts.OrderBy(p => p.Key));
        Assert.NotEmpty(b.NegotiationLockouts);
        Assert.Equal(a.RivalBids, b.RivalBids);
        Assert.NotEmpty(b.RivalBids);
        Assert.Equal(a.Notices, b.Notices);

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
