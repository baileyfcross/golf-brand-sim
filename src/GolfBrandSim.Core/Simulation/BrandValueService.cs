using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Finance;

namespace GolfBrandSim.Core.Simulation;

/// <summary>One line of the brand-value race.</summary>
public sealed record BrandValueEntry(string Name, decimal Value, decimal Cash, decimal Exposure, int Golfers, bool IsPlayer);

/// <summary>
/// The season goal: finish week 36 with the highest brand value. Brand value = cash + products on the
/// market + exposure (fame earned by sponsored golfers' results). Rivals run a simple economy on the same
/// rules so the race is fair: sales and prize shares in, golfer retainers out.
/// </summary>
public static class BrandValueService
{
    // ---- Exposure: what a finish is worth to the sponsoring brand, before popularity and majors ----
    public const decimal WinExposure = 40_000m;
    public const decimal TopFiveExposure = 15_000m;
    public const decimal TopTenExposure = 7_000m;
    public const decimal MadeCutExposure = 1_500m;
    public const decimal MajorMultiplier = 1.5m;

    // ---- Player running costs ----
    public const decimal HeadOfficeCost = 10_000m;

    /// <summary>Weekly marketing to keep a product on shelves; bigger lines cost more to push.</summary>
    public static decimal MarketingCost(ProductQualityTier tier) => tier switch
    {
        ProductQualityTier.Budget => 2_000m,
        ProductQualityTier.Premium => 9_000m,
        _ => 5_000m
    };

    // ---- Rival economy ----
    public const decimal RivalStartingCash = 650_000m;
    public const decimal RivalProductAssets = 180_000m;
    public const decimal RivalBaseWeeklySales = 24_000m;
    public const decimal RivalSalesPerAggression = 5_000m;
    /// <summary>Rivals keep this much cash in reserve and stop signing golfers below it.</summary>
    public const decimal RivalSigningReserve = 250_000m;

    /// <summary>Exposure a brand earns from one golfer's finish.</summary>
    public static decimal ExposureFor(TournamentStanding standing, Tournament tournament)
    {
        decimal baseValue = standing.Place switch
        {
            1 => WinExposure,
            <= 5 => TopFiveExposure,
            <= 10 => TopTenExposure,
            _ => standing.MadeCut ? MadeCutExposure : 0m
        };

        if (baseValue == 0m)
            return 0m;

        // Popular golfers bring more eyes to the logo; 70 popularity is the baseline.
        var popularity = Math.Clamp(standing.Golfer.Popularity, 30, 100) / 70m;
        var major = tournament.IsMajor ? MajorMultiplier : 1m;
        return decimal.Round(baseValue * popularity * major, 0);
    }

    public static decimal ProductAssets(Brand brand) =>
        brand.Products.Where(p => p.IsActive).Sum(p => p.Equipment?.ToolingCost ?? BrandProduct.GetLaunchCost(p.QualityTier));

    public static decimal PlayerValue(GameState state) =>
        state.PlayerBrand.CashBalance + ProductAssets(state.PlayerBrand) + state.PlayerBrand.Exposure;

    public static decimal RivalValue(CompetitorBrand rival) =>
        rival.Cash + RivalProductAssets + rival.Exposure;

    /// <summary>All brands, best first.</summary>
    public static IReadOnlyList<BrandValueEntry> Rankings(GameState state)
    {
        var week = state.CurrentWeekNumber;
        var player = state.PlayerBrand;
        var entries = new List<BrandValueEntry>
        {
            new(player.Name, PlayerValue(state), player.CashBalance, player.Exposure,
                player.Contracts.Count(c => c.IsActiveForWeek(week)), true)
        };
        entries.AddRange(state.CompetitorBrands.Select(r =>
            new BrandValueEntry(r.Name, RivalValue(r), r.Cash, r.Exposure, r.SponsoredGolferIds.Count, false)));

        return entries.OrderByDescending(e => e.Value).ToList();
    }

    /// <summary>The player's place in the race, 1 = leading.</summary>
    public static int PlayerRank(GameState state) =>
        Rankings(state).ToList().FindIndex(e => e.IsPlayer) + 1;

    /// <summary>
    /// Adds this week's exposure for every brand and runs the rivals' weekly economy.
    /// Player cash is handled by the ledger (see <see cref="AddPlayerOverhead"/>).
    /// </summary>
    public static void ApplyWeek(GameState state, TournamentResult result, int weekNumber)
    {
        var standings = result.Standings.GroupBy(s => s.Golfer.Id).ToDictionary(g => g.Key, g => g.First());

        foreach (var contract in state.PlayerBrand.Contracts.Where(c => c.IsActiveForWeek(weekNumber)))
        {
            if (standings.TryGetValue(contract.GolferId, out var standing))
                state.PlayerBrand.AddExposure(ExposureFor(standing, result.Tournament));
        }

        var golfers = state.Golfers.ToDictionary(g => g.Id);
        foreach (var rival in state.CompetitorBrands)
        {
            rival.Cash += RivalBaseWeeklySales + RivalSalesPerAggression * rival.AggressionLevel;

            foreach (var golferId in rival.SponsoredGolferIds)
            {
                if (!golfers.TryGetValue(golferId, out var golfer))
                    continue;

                var market = GolferMarketValueService.Calculate(golfer, state.SeasonStandings);
                rival.Cash -= market.MinWeeklyRetainer;

                if (standings.TryGetValue(golferId, out var standing))
                {
                    rival.Cash += decimal.Round(standing.PrizeMoney * market.MaxWinningsShare, 0);
                    rival.Exposure += ExposureFor(standing, result.Tournament);
                }
            }
        }
    }

    /// <summary>The player's weekly running costs: head office plus marketing for each product on sale.</summary>
    public static decimal AddPlayerOverhead(Brand brand, int weekNumber, ICollection<FinanceEntry> financeEntries)
    {
        var active = brand.Products.Where(p => p.IsActive).ToList();
        var marketing = active.Sum(p => MarketingCost(p.QualityTier));
        financeEntries.Add(new FinanceEntry(weekNumber, FinanceEntryType.Overhead, "HEAD OFFICE", -HeadOfficeCost));
        if (active.Count > 0)
            financeEntries.Add(new FinanceEntry(weekNumber, FinanceEntryType.Overhead,
                $"MARKETING FOR {active.Count} PRODUCT{(active.Count == 1 ? "" : "S")}", -marketing));

        return HeadOfficeCost + marketing;
    }
}
