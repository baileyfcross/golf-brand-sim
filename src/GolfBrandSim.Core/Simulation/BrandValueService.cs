using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Finance;

namespace GolfBrandSim.Core.Simulation;

/// <summary>A brand's golfers and their results this season.</summary>
public sealed record BrandStanding(string Name, int Golfers, int Wins, int Points, bool IsPlayer);

/// <summary>
/// What brands are worth and what running one costs. Brand value = cash + products on the market + exposure (fame
/// earned by sponsored golfers' results) - loans; it measures the player's own growth, not a race. Rivals run a simple economy
/// that decides which golfers they can afford: sales and prize shares in, golfer retainers out.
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
        state.PlayerBrand.CashBalance + ProductAssets(state.PlayerBrand) + state.PlayerBrand.Exposure - BankService.Owed(state.PlayerBrand);

    /// <summary>
    /// How each brand's current golfers are doing this season, best first. For information: the game has no winner.
    /// </summary>
    public static IReadOnlyList<BrandStanding> BrandStandings(GameState state)
    {
        var week = state.CurrentWeekNumber;
        BrandStanding For(string name, IEnumerable<Guid> golferIds, bool isPlayer)
        {
            var stats = golferIds.Distinct().ToList();
            var season = stats.Select(id => state.SeasonStandings.Stats.GetValueOrDefault(id)).Where(s => s is not null).ToList();
            return new BrandStanding(name, stats.Count, season.Sum(s => s!.Wins), season.Sum(s => s!.Points), isPlayer);
        }

        return state.CompetitorBrands
            .Select(r => For(r.Name, r.SponsoredGolferIds, false))
            .Prepend(For(state.PlayerBrand.Name,
                state.PlayerBrand.Contracts.Where(c => c.IsActiveForWeek(week)).Select(c => c.GolferId), true))
            .OrderByDescending(b => b.Points)
            .ThenByDescending(b => b.Golfers)
            .ToList();
    }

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
