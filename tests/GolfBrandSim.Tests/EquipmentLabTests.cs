using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

/// <summary>The equipment lab: research projects, designed products, golfer-driven demand and gear on tour.</summary>
public sealed class EquipmentLabTests
{
    private static GameSession NewSession(int seed = 2026) =>
        InitialGameStateFactory.Create("LAB", ProductCategory.Equipment, seed);

    private static void Sign(GameSession session, Golfer golfer)
    {
        var state = session.State;
        var market = GolferMarketValueService.Calculate(golfer, state.SeasonStandings);
        var offer = new ContractOffer(Guid.NewGuid(), golfer.Id, market.MinSigningBonus, market.MinWeeklyRetainer,
            market.MaxWinningsShare, 36, state.CurrentWeekNumber);
        offer.Accept();
        Assert.True(state.PlayerBrand.SignGolferFromOffer(offer, state.CurrentWeekNumber));
    }

    private static Golfer FreeGolfer(GameState state) =>
        state.Golfers.Where(g => state.CompetitorBrands.All(c => !c.IsSponsoring(g.Id)))
            .OrderByDescending(g => g.Popularity).First();

    [Fact]
    public void EquipmentBrand_StartsWithADesignedDriver_AndCannotLaunchTierEquipment()
    {
        var brand = NewSession().State.PlayerBrand;

        var starter = Assert.Single(brand.Products);
        Assert.NotNull(starter.Equipment);
        Assert.Equal(EquipmentType.Driver, starter.Equipment!.Type);
        Assert.True(starter.Equipment.Conforming);
        Assert.Single(brand.Designs);
        Assert.True(brand.CanDesign(EquipmentType.Driver));
        Assert.False(brand.CanDesign(EquipmentType.Irons));
        Assert.False(brand.LaunchProduct("OLD WAY", ProductCategory.Equipment, ProductQualityTier.Premium));
    }

    [Fact]
    public void ResearchProject_CostsCash_TakesItsWeeks_AndUnlocksTheProductType()
    {
        var session = NewSession();
        var brand = session.State.PlayerBrand;
        var node = TechTree.Get(TechTree.IronDesign);
        var cash = brand.CashBalance;

        Assert.Null(brand.StartResearch(TechTree.IronDesign));
        Assert.Equal(cash - node.Cost, brand.CashBalance);
        Assert.Equal("THE LAB IS BUSY", brand.StartResearch(TechTree.PutterDesign));
        Assert.StartsWith("NEEDS", brand.StartResearch(TechTree.WedgeDesign));

        for (var week = 1; week < node.Weeks; week++)
        {
            session.AdvanceWeek();
            Assert.False(brand.CanDesign(EquipmentType.Irons));
        }

        session.AdvanceWeek();
        Assert.True(brand.CanDesign(EquipmentType.Irons));
        Assert.Contains(session.State.Notices, n => n.Contains(node.Name));
        Assert.Equal(TechStatus.Available, brand.Lab.Status(TechTree.WedgeDesign));
    }

    [Fact]
    public void LaunchEquipment_ChargesTooling_AndRefusesPricesBelowCost()
    {
        var session = NewSession();
        var brand = session.State.PlayerBrand;
        var design = ReferenceDesigns.For(EquipmentType.Driver, "DRIVER MK2", 1);
        brand.Designs.Add(design);
        var report = DesignEvaluator.Evaluate(design);
        var rating = DesignRatings.Rate(report);

        Assert.Equal("PRICE IS BELOW COST", brand.LaunchEquipment(design, report, rating, 10m, 1));

        var cash = brand.CashBalance;
        Assert.Null(brand.LaunchEquipment(design, report, rating, 549m, 1));
        Assert.Equal(cash - ProductDemandService.ToolingCost(EquipmentType.Driver), brand.CashBalance);
        Assert.Equal(2, brand.Products.Count(p => p.Equipment is not null));
    }

    [Fact]
    public void Physics_FlagsRuleBreaks_AndRewardsAThinnerFace()
    {
        var reference = DesignEvaluator.Evaluate(ReferenceDesigns.For(EquipmentType.Driver, "REF", 1));
        Assert.True(reference.Conforming);

        var big = ReferenceDesigns.For(EquipmentType.Driver, "BIG", 1);
        big.Head!.Outline = big.Head.Outline.Select(p => new Pt(p.X * 1.08, p.Y * 1.08)).ToList();
        Assert.Contains(DesignEvaluator.Evaluate(big).RuleBreaks, r => r.Contains("CC"));

        var thin = ReferenceDesigns.For(EquipmentType.Driver, "THIN", 1);
        thin.Head!.FaceThicknessMm = 2.6;
        var thinReport = DesignEvaluator.Evaluate(thin);
        Assert.True(thinReport.Cor > reference.Cor);
        Assert.True(thinReport.DurabilitySafety < reference.DurabilitySafety);

        var heavyBall = ReferenceDesigns.For(EquipmentType.Ball, "HEAVY", 1);
        heavyBall.Ball!.CoreFillerDensity = 0.2;
        Assert.Contains(DesignEvaluator.Evaluate(heavyBall).RuleBreaks, r => r.Contains("WEIGHS"));
    }

    [Fact]
    public void Units_FallWithPrice_RiseWithScore_AndAreCutWhenNonconforming()
    {
        EquipmentLine Line(decimal price, double score, bool conforming) =>
            new(Guid.NewGuid(), EquipmentType.Driver, price, 60m, score, SkillDelta.Zero, conforming, 2, 1, 0m);

        var standard = ProductDemandService.Units(Line(549m, 50, true), 10, 1.0);
        Assert.True(ProductDemandService.Units(Line(699m, 50, true), 10, 1.0) < standard);
        Assert.True(ProductDemandService.Units(Line(549m, 60, true), 10, 1.0) > standard);
        Assert.True(ProductDemandService.Units(Line(549m, 50, false), 10, 1.0) < standard);
        Assert.True(ProductDemandService.Units(Line(549m, 50, true), 10, 1.5) > standard);
    }

    [Fact]
    public void SponsoredGolfers_RaiseDemand_AndTheirFinishesBuildBuzz()
    {
        var session = NewSession();
        var state = session.State;
        var brand = state.PlayerBrand;
        var week = state.CurrentWeekNumber;
        var without = ProductDemandService.GolferDemand(brand, state.Golfers, week);
        Assert.Equal(ProductDemandService.BaseDemand, without, 6);

        var golfer = FreeGolfer(state);
        Sign(session, golfer);
        Assert.True(ProductDemandService.GolferDemand(brand, state.Golfers, week) > without);

        var tournament = state.SeasonSchedule.Tournaments[0];
        var win = new TournamentResult(tournament, [new TournamentStanding(golfer, 1, [66, 66, 66, 66], true, 0m)], 0);
        var buzz = ProductDemandService.NextBuzz(brand, win, week);
        Assert.True(buzz > 0);

        brand.SetBuzz(buzz);
        var quiet = new TournamentResult(tournament, [new TournamentStanding(golfer, 70, [75, 75], false, 0m)], 0);
        Assert.True(ProductDemandService.NextBuzz(brand, quiet, week) < buzz);
    }

    [Fact]
    public void SponsoredGolfers_PlayTheBestLegalGear_AndScoreBetterWithIt()
    {
        var session = NewSession();
        var state = session.State;
        var brand = state.PlayerBrand;
        var golfer = FreeGolfer(state);
        Sign(session, golfer);

        // A product that helps on tour, and an illegal one that would help more but can't be played.
        var legal = new SkillDelta(3, 3, 0, 0, 0);
        var design = ReferenceDesigns.For(EquipmentType.Driver, "LEGAL", 1);
        brand.Products.Add(new BrandProduct("LEGAL", ProductCategory.Equipment, 0m, 0m, true, ProductQualityTier.Standard)
        {
            Equipment = new EquipmentLine(design.Id, EquipmentType.Driver, 549m, 60m, 60, legal, true, 2, 1, 0m)
        });
        brand.Products.Add(new BrandProduct("ILLEGAL", ProductCategory.Equipment, 0m, 0m, true, ProductQualityTier.Standard)
        {
            Equipment = new EquipmentLine(Guid.NewGuid(), EquipmentType.Driver, 549m, 60m, 70, new SkillDelta(9, 9, 0, 0, 0), false, 2, 1, 0m)
        });

        var gear = ProductDemandService.GearFor(brand, 1);
        var bag = Assert.Single(gear).Value;
        Assert.Equal(golfer.Id, gear.Keys.Single());
        Assert.Equal(legal.DrivingDistance, bag.DrivingDistance, 6);

        var tournament = state.SeasonSchedule.Tournaments.First(t => !t.IsMajor);
        var plain = new TournamentSimulator(5).Simulate(tournament, state.Golfers);
        var geared = new TournamentSimulator(5).Simulate(tournament, state.Golfers,
            new Dictionary<Guid, SkillDelta> { [golfer.Id] = new SkillDelta(10, 10, 10, 10, 10) });
        int Score(TournamentResult r) => r.Standings.First(s => s.Golfer.Id == golfer.Id).RoundScores.Take(2).Sum();
        Assert.True(Score(geared) < Score(plain));
    }
}
