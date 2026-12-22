using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

/// <summary>Skins: the catalogue, ripping packs, putting skins on products, and earning packs.</summary>
public sealed class SkinTests
{
    private static GameSession NewSession(int seed = 2026) =>
        InitialGameStateFactory.Create("SKINS", ProductCategory.Equipment, seed);

    /// <summary>Lets one golfer win every event.</summary>
    private sealed class FixedWinner(Guid winnerId) : ITournamentSimulator
    {
        public TournamentResult Simulate(Tournament tournament, IReadOnlyList<Golfer> golfers, IReadOnlyDictionary<Guid, SkillDelta>? gear = null)
        {
            var ordered = golfers.OrderBy(g => g.Id == winnerId ? 0 : 1).ToList();
            var standings = ordered.Select((g, i) => new TournamentStanding(g, i + 1, [68 + i, 68 + i, 68 + i, 68 + i], true, 0m)).ToList();
            return new TournamentResult(tournament, standings, 300);
        }
    }

    [Fact]
    public void Catalog_HasAtLeastTenSkinsPerEquipment_WithOneStockAndEveryRarity()
    {
        Assert.Equal(SkinCatalog.All.Count, SkinCatalog.All.Select(s => s.Id).Distinct().Count());
        foreach (var type in Enum.GetValues<EquipmentType>())
        {
            var skins = SkinCatalog.ForType(type);
            Assert.True(skins.Count(s => !s.IsStock) >= 10);
            Assert.Single(skins, s => s.IsStock);
            Assert.Equal(Enum.GetValues<SkinRarity>().Length, skins.Select(s => s.Rarity).Distinct().Count());
        }

        Assert.True(SkinCatalog.All.Max(s => SkinCatalog.SalesBonus(s)) > SkinCatalog.All.Where(s => !s.IsStock).Min(s => SkinCatalog.SalesBonus(s)));
    }

    [Fact]
    public void OpeningAPack_UsesIt_GivesThreeCards_AndTheLastIsAtLeastUncommon()
    {
        var session = NewSession();
        var brand = session.State.PlayerBrand;
        Assert.Equal(1, brand.Packs);

        var cards = session.OpenPack(new Random(3));

        Assert.Equal(0, brand.Packs);
        Assert.Equal(SkinCatalog.CardsPerPack, cards.Count);
        Assert.NotEqual(SkinRarity.Common, cards[^1].Skin.Rarity);
        Assert.All(cards, c => Assert.False(c.Skin.IsStock));
        Assert.All(cards.Where(c => c.IsNew), c => Assert.Contains(c.Skin.Id, brand.OwnedSkins));
        Assert.Empty(session.OpenPack(new Random(3)));
    }

    [Fact]
    public void Duplicates_TurnIntoFanPoints_NotCash()
    {
        var session = NewSession();
        var brand = session.State.PlayerBrand;
        foreach (var skin in SkinCatalog.All.Where(s => !s.IsStock))
            brand.AddSkin(skin.Id);
        var cash = brand.CashBalance;

        var cards = session.OpenPack(new Random(9));

        Assert.All(cards, c => Assert.False(c.IsNew));
        var points = cards.Sum(c => c.DuplicatePoints);
        Assert.Equal(cards.Sum(c => SkinCatalog.DuplicatePoints(c.Skin.Rarity)), points);
        Assert.Equal(points, brand.FanPoints);
        Assert.Equal(cash, brand.CashBalance);
    }

    [Fact]
    public void BuyingAPack_CostsFanPoints_NeverCash()
    {
        var session = NewSession();
        var brand = session.State.PlayerBrand;
        var cash = brand.CashBalance;

        Assert.False(session.TryBuyPack());
        Assert.Equal(1, brand.Packs);

        brand.AddFanPoints(SkinCatalog.PackPointCost + 30);
        Assert.True(session.TryBuyPack());

        Assert.Equal(2, brand.Packs);
        Assert.Equal(30, brand.FanPoints);
        Assert.Equal(cash, brand.CashBalance);
    }

    [Fact]
    public void FanPoints_RewardBetterFinishes_AndDoubleInMajors()
    {
        var golfer = FictionalGolferSeedData.CreateGolfers()[0];
        TournamentStanding At(int place, bool cut = true) => new(golfer, place, [70, 70], cut, 0m);

        Assert.Equal(100, SkinCatalog.FanPointsFor(At(1), major: false));
        Assert.Equal(200, SkinCatalog.FanPointsFor(At(1), major: true));
        Assert.True(SkinCatalog.FanPointsFor(At(4), false) > SkinCatalog.FanPointsFor(At(9), false));
        Assert.True(SkinCatalog.FanPointsFor(At(9), false) > SkinCatalog.FanPointsFor(At(20), false));
        Assert.True(SkinCatalog.FanPointsFor(At(40), false) > 0);
        Assert.Equal(0, SkinCatalog.FanPointsFor(At(90, cut: false), false));
    }

    [Fact]
    public void Skins_MustBeOwned_ReachTheProductOnSale_AndLiftSales()
    {
        var session = NewSession();
        var brand = session.State.PlayerBrand;
        var design = brand.Designs.Single();
        var line = brand.Products.Single().Equipment!;
        var legendary = SkinCatalog.ForType(EquipmentType.Driver).Single(s => s.Rarity == SkinRarity.Legendary);
        var stockUnits = ProductDemandService.Units(line, 5, 1.0);

        Assert.False(brand.ApplySkin(design, legendary));
        Assert.False(brand.ApplySkin(design, SkinCatalog.ForType(EquipmentType.Ball)[1]));

        brand.AddSkin(legendary.Id);
        Assert.True(brand.ApplySkin(design, legendary));

        Assert.Equal(legendary.Id, design.SkinId);
        Assert.Equal(legendary.Id, line.SkinId);
        Assert.True(ProductDemandService.Units(line, 5, 1.0) > stockUnits);
    }

    [Fact]
    public void YourGolfersResults_EarnFanPoints_AndPaidLaunchesEarnAPack()
    {
        var setup = NewSession();
        var state = setup.State;
        var brand = state.PlayerBrand;
        var golfer = state.Golfers.First(g => state.CompetitorBrands.All(c => !c.IsSponsoring(g.Id)));
        var market = GolferMarketValueService.Calculate(golfer, state.SeasonStandings);
        var offer = new ContractOffer(Guid.NewGuid(), golfer.Id, market.MinSigningBonus, market.MinWeeklyRetainer, market.MaxWinningsShare, 36, 1);
        offer.Accept();
        Assert.True(brand.SignGolferFromOffer(offer, 1));

        var session = new GameSession(state, new WeeklyGameLoop(new FixedWinner(golfer.Id)));
        var before = brand.Packs;
        var tournament = state.SeasonSchedule.GetTournamentForWeek(state.CurrentWeekNumber);
        session.AdvanceWeek();
        Assert.Equal(tournament.IsMajor ? 200 : 100, brand.FanPoints);
        Assert.Equal(before, brand.Packs);
        Assert.Contains(state.Notices, n => n.Contains("FAN POINTS"));

        var design = ReferenceDesigns.For(EquipmentType.Driver, "MK2", 2);
        brand.Designs.Add(design);
        var report = DesignEvaluator.Evaluate(design);
        Assert.Null(brand.LaunchEquipment(design, report, DesignRatings.Rate(report), 549m, 2));
        Assert.Equal(before + 1, brand.Packs);
    }
}
