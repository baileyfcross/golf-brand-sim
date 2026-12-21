using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Finance;
using GolfBrandSim.Core.Simulation;

namespace GolfBrandSim.Infrastructure.Seed;

public static class InitialGameStateFactory
{
    public static GameSession Create(string brandName, ProductCategory specialization, int seed)
    {
        return Create(brandName, specialization, GameDifficulty.Normal, seed);
    }

    public static GameSession Create(string brandName, ProductCategory specialization, GameDifficulty difficulty, int seed)
    {
        // How far each golfer can develop is rolled fresh for every game.
        var potentialRandom = new Random(seed + 59);
        var golfers = FictionalGolferSeedData.CreateGolfers()
            .Select(g => g.WithPotential(GolferDevelopment.RollPotential(g.Age, g.Overall, potentialRandom)))
            .ToList();
        var brand = CreateBrand(brandName, specialization, difficulty);
        var financeLedger = new FinanceLedger();
        financeLedger.Add(new FinanceEntry(0, FinanceEntryType.Capital, "FOUNDER CAPITAL", brand.CashBalance));

        ISeasonGenerator seasonGenerator = new SeasonGenerator();
        ITournamentSimulator tournamentSimulator = new TournamentSimulator(seed);

        var state = new GameState(brand, golfers, seasonGenerator.Generate(2026, golfers.Count), financeLedger);
        RivalBrands.AddMissing(state);

        var competitorService = new CompetitorSponsorshipService(new Random(seed + 17));
        competitorService.SeedInitialRosters(state);

        var negotiationService = new ContractNegotiationService(new Random(seed + 31));
        return new GameSession(
            state,
            new WeeklyGameLoop(tournamentSimulator, competitorService),
            negotiationService,
            new Random(seed + 47));
    }

    private static Brand CreateBrand(string brandName, ProductCategory specialization, GameDifficulty difficulty)
    {
        var startingCash = specialization switch
        {
            ProductCategory.Apparel => 550_000m,
            ProductCategory.Accessories => 600_000m,
            _ => 650_000m
        };

        startingCash = difficulty switch
        {
            GameDifficulty.Easy => startingCash + 150_000m,
            GameDifficulty.Hard => startingCash - 150_000m,
            _ => startingCash
        };

        // Equipment brands start with a designed driver (see Brand.AddEquipmentStarter).
        var products = specialization == ProductCategory.Equipment
            ? Array.Empty<BrandProduct>()
            : [BrandProduct.CreateStarterLine(brandName, specialization)];

        var researchTracks = Enum.GetValues<ProductCategory>()
            .Select(category => new ResearchState(category, 30, category == specialization))
            .ToArray();

        var brand = new Brand(
            Guid.NewGuid(),
            brandName,
            specialization,
            startingCash,
            products,
            researchTracks,
            []);

        if (specialization == ProductCategory.Equipment)
            brand.AddEquipmentStarter(1);

        // A free skin pack to start the collection.
        brand.AddPacks(1);

        return brand;
    }
}
