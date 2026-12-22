using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Simulation;

/// <summary>
/// What sells products: the golfers wearing and playing them (presence and buzz from their results), and for
/// designed equipment, how it performs, its price and how new it is. Also works out the skill boost each sponsored
/// golfer gets from playing the brand's equipment.
/// </summary>
public static class ProductDemandService
{
    /// <summary>Demand with no sponsored golfers at all.</summary>
    public const double BaseDemand = 0.7;

    /// <summary>Most that sponsored golfers' popularity can add just by being seen with the brand.</summary>
    public const double MaxPresence = 0.45;

    /// <summary>Buzz fades by this share each week.</summary>
    public const double BuzzDecay = 0.25;

    /// <summary>Exposure (see <see cref="BrandValueService.ExposureFor"/>) needed for one full unit of buzz.</summary>
    public const double ExposurePerBuzz = 60_000;

    public const double MaxBuzz = 1.0;

    /// <summary>The brand's share of the retail price.</summary>
    public const decimal WholesaleShare = 0.6m;

    /// <summary>Price elasticity of demand for equipment.</summary>
    public const double PriceElasticity = 1.3;

    public static decimal ReferencePrice(EquipmentType type) => type switch
    {
        EquipmentType.Driver => 549m,
        EquipmentType.Irons => 1_099m,
        EquipmentType.Wedges => 179m,
        EquipmentType.Putter => 349m,
        _ => 49m
    };

    /// <summary>Tooling, testing and launch marketing for a new product.</summary>
    public static decimal ToolingCost(EquipmentType type) => type switch
    {
        EquipmentType.Driver => 90_000m,
        EquipmentType.Irons => 120_000m,
        EquipmentType.Wedges => 50_000m,
        EquipmentType.Putter => 45_000m,
        _ => 150_000m
    };

    /// <summary>Weekly units sold at the reference price by a tour-standard product with normal golfer demand.</summary>
    public static double BaseUnits(EquipmentType type) => type switch
    {
        EquipmentType.Driver => 70,
        EquipmentType.Irons => 30,
        EquipmentType.Wedges => 90,
        EquipmentType.Putter => 60,
        _ => 900
    };

    public static string UnitName(EquipmentType type) => type switch
    {
        EquipmentType.Irons => "SETS",
        EquipmentType.Ball => "DOZEN",
        _ => "UNITS"
    };

    /// <summary>What a product earned last week (equipment) or earns at today's demand (other lines), before marketing.</summary>
    public static decimal RecentProfit(BrandProduct product, double demand) => product.Equipment is { } line
        ? Profit(line, line.UnitsLastWeek)
        : product.CalculateWeeklyProfit((decimal)demand);

    /// <summary>Golfer-driven demand for every product: base + popularity of the golfers on the books + buzz.</summary>
    public static double GolferDemand(Brand brand, IReadOnlyList<Golfer> golfers, int weekNumber)
    {
        var sponsored = brand.Contracts.Where(c => c.IsActiveForWeek(weekNumber)).Select(c => c.GolferId).ToHashSet();
        var presence = golfers.Where(g => sponsored.Contains(g.Id)).Sum(g => g.Popularity) / 1000.0;
        return BaseDemand + Math.Min(MaxPresence, presence) + brand.Buzz;
    }

    /// <summary>Buzz after this week: last week's fades, and this week's finishes by sponsored golfers add to it.</summary>
    public static double NextBuzz(Brand brand, TournamentResult result, int weekNumber)
    {
        var sponsored = brand.Contracts.Where(c => c.IsActiveForWeek(weekNumber)).Select(c => c.GolferId).ToHashSet();
        var exposure = result.Standings
            .Where(s => sponsored.Contains(s.Golfer.Id))
            .Sum(s => (double)BrandValueService.ExposureFor(s, result.Tournament));
        return Math.Min(MaxBuzz, brand.Buzz * (1 - BuzzDecay) + exposure / ExposurePerBuzz);
    }

    /// <summary>Launch excitement: a new product sells extra for its first few weeks.</summary>
    public static double Novelty(int weeksOnSale) => 1 + 0.6 * Math.Exp(-Math.Max(0, weeksOnSale) / 5.0);

    /// <summary>Units of a designed product sold this week.</summary>
    public static int Units(EquipmentLine line, int weekNumber, double golferDemand)
    {
        var score = DesignRatings.SalesScoreAt(line.SalesScore, weekNumber);
        var price = (double)(line.Price / ReferencePrice(line.Type));
        var units = BaseUnits(line.Type)
                    * Math.Exp(0.035 * (score - 50))
                    * Math.Pow(Math.Max(0.2, price), -PriceElasticity)
                    * golferDemand
                    * Novelty(weekNumber - line.LaunchWeek)
                    * (line.Conforming ? 1 : 0.6)
                    * DurabilityFactor(line.Durability)
                    * (1 + SkinCatalog.SalesBonus(SkinCatalog.For(line.Type, line.SkinId)));
        return (int)Math.Round(units);
    }

    /// <summary>Weak faces crack and come back: refunds eat into sales.</summary>
    public static double DurabilityFactor(double safety) => safety >= 1.4 ? 1 : Math.Clamp(0.6 + (safety - 1) / 0.4 * 0.4, 0.6, 1);

    public static decimal Profit(EquipmentLine line, int units) =>
        decimal.Round(units * (line.Price * WholesaleShare - line.UnitCost), 2);

    /// <summary>
    /// Skill boosts for the brand's sponsored golfers this week: for each kind of equipment, the best product the
    /// brand sells that is legal on tour. Tour-standard gear keeps improving, so boosts fade.
    /// </summary>
    public static IReadOnlyDictionary<Guid, SkillDelta> GearFor(Brand brand, int weekNumber, int? totalWeek = null)
    {
        // Contracts run on season weeks; products age on the total count.
        var bag = BagSkills(brand, totalWeek ?? weekNumber);
        if (bag.Total == 0)
            return new Dictionary<Guid, SkillDelta>();

        return brand.Contracts
            .Where(c => c.IsActiveForWeek(weekNumber))
            .Select(c => c.GolferId)
            .Distinct()
            .ToDictionary(id => id, _ => bag);
    }

    /// <summary>The combined skill boost of the best tour-legal product of each type the brand sells.</summary>
    public static SkillDelta BagSkills(Brand brand, int weekNumber)
    {
        var bag = SkillDelta.Zero;
        foreach (var group in brand.Products
                     .Where(p => p.IsActive && p.Equipment is { Conforming: true })
                     .GroupBy(p => p.Equipment!.Type))
        {
            var best = group
                .Select(p => DesignRatings.SkillsAt(p.Equipment!.Skills, weekNumber))
                .OrderByDescending(s => s.Total)
                .First();
            bag += best;
        }

        return bag.Clamped();
    }
}
