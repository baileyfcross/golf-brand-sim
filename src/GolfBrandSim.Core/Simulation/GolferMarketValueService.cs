using GolfBrandSim.Core.Domain;

namespace GolfBrandSim.Core.Simulation;

/// <summary>
/// Calculates the contract terms a golfer expects: minimum retainer and signing bonus, and the
/// maximum cut of their winnings they are willing to give the brand.
/// </summary>
public sealed record GolferMarketValue(
    decimal MinWeeklyRetainer,
    decimal MinSigningBonus,
    decimal MaxWinningsShare);

public static class GolferMarketValueService
{
    /// <summary>Golfers you can sponsor before new deals cost more.</summary>
    public const int FreeRosterSpots = 3;

    /// <summary>Extra retainer asked for each golfer you already sponsor beyond <see cref="FreeRosterSpots"/>.</summary>
    public const decimal RosterPremiumPerGolfer = 0.25m;

    /// <summary>
    /// Retainer multiplier for a brand that already sponsors <paramref name="otherGolfers"/> golfers:
    /// a crowded stable means less attention for each player, so they ask for more. 1.0 = no premium.
    /// </summary>
    public static decimal RosterPremium(int otherGolfers) =>
        1m + RosterPremiumPerGolfer * Math.Max(0, otherGolfers - FreeRosterSpots);

    /// <summary>The ask with the roster premium applied to the weekly retainer.</summary>
    public static GolferMarketValue ForRoster(GolferMarketValue market, int otherGolfers)
    {
        var premium = RosterPremium(otherGolfers);
        if (premium == 1m)
            return market;

        return market with { MinWeeklyRetainer = Math.Ceiling(market.MinWeeklyRetainer * premium / 100m) * 100m };
    }

    public static GolferMarketValue Calculate(Golfer golfer, SeasonStandings standings)
    {
        // Base weekly retainer scales with overall rating
        var baseWeekly = 500m + (decimal)Math.Pow(Math.Max(0.0, golfer.Overall - 60), 1.5) * 42m;

        // Popularity premium
        baseWeekly += golfer.Popularity * 12m;

        // In-season performance bonus
        if (standings.Stats.TryGetValue(golfer.Id, out var stats))
        {
            baseWeekly += stats.Wins * 250m;
            baseWeekly += stats.Top10s * 35m;
        }

        var weeklyMin = RoundToNearest(baseWeekly, 100m); // round to $100s
        var signingMin = RoundToNearest(weeklyMin * 4m, 1000m); // round to $1000s
        // The brand's cut of prize money. Kept small: at 13% for a top player the cut alone paid for
        // any contract several times over, so signing everyone was always right.
        var shareMin = Math.Round(Math.Clamp(0.02m + (golfer.Overall - 60) * 0.0015m, 0.02m, 0.12m), 2);

        return new GolferMarketValue(weeklyMin, signingMin, shareMin);
    }

    private static decimal RoundToNearest(decimal value, decimal increment)
    {
        if (increment <= 0m)
            return value;

        return Math.Round(value / increment, 0, MidpointRounding.AwayFromZero) * increment;
    }
}
