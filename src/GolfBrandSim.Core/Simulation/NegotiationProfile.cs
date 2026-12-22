using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Simulation;

/// <summary>
/// A golfer's hidden negotiating style. Derived only from the golfer's own data, so it is the
/// same after a save/load and does not need to be stored.
/// </summary>
public sealed record NegotiationProfile(
    NegotiationPersonality Personality,
    double RetainerWeight,
    double BonusWeight,
    double ShareWeight,
    double DurationWeight,
    int PreferredDurationWeeks,
    int StartingPatience,
    double OpeningDemand,
    double FloorDemand,
    int LineVariant)
{
    public double WeightOf(NegotiationTerm term) => term switch
    {
        NegotiationTerm.WeeklyRetainer => RetainerWeight,
        NegotiationTerm.SigningBonus => BonusWeight,
        NegotiationTerm.WinningsShare => ShareWeight,
        _ => DurationWeight
    };

    /// <summary>The term this golfer cares about most.</summary>
    public NegotiationTerm TopPriority =>
        Enum.GetValues<NegotiationTerm>().OrderByDescending(WeightOf).First();

    public static NegotiationProfile For(Golfer golfer)
    {
        var key = golfer.FullName.ToUpperInvariant();

        // Mostly random per golfer, nudged by attributes so there is some logic to discover:
        // veterans want security, strong minds back themselves, popular players want a payday.
        var affinity = new Dictionary<NegotiationPersonality, int>
        {
            [NegotiationPersonality.Balanced] = Roll(key, 1, 100) - 15,
            [NegotiationPersonality.Security] = Roll(key, 2, 100) + (golfer.Age - 30) * 3,
            [NegotiationPersonality.CashNow] = Roll(key, 3, 100) + (golfer.Popularity - 60),
            [NegotiationPersonality.Competitor] = Roll(key, 4, 100) + (golfer.Mentality - 75) * 2
        };
        var personality = affinity.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).First().Key;

        var patienceJitter = Roll(key, 5, 21) - 10;       // -10..+10
        var opening = 1.10 + Roll(key, 6, 8) / 100.0;      // 1.10..1.17
        var floor = 0.92 + Roll(key, 7, 5) / 100.0;        // 0.92..0.96
        var variant = Roll(key, 8, 2);

        // Players who want security want years, the more so when young. Others mostly want to stay flexible.
        int[] securityLengths = golfer.Age < 30 ? [36, 72, 108] : [30, 36, 72];
        var securityWeeks = securityLengths[Roll(key, 9, 3)];
        var balancedWeeks = Roll(key, 9, 3) == 0 ? 36 : 22;

        return personality switch
        {
            NegotiationPersonality.Security =>
                new(personality, 0.45, 0.10, 0.15, 0.30, securityWeeks, 110 + patienceJitter, opening, floor, variant),
            NegotiationPersonality.CashNow =>
                new(personality, 0.20, 0.50, 0.20, 0.10, 14, 90 + patienceJitter, opening, floor, variant),
            NegotiationPersonality.Competitor =>
                new(personality, 0.25, 0.15, 0.45, 0.15, 12, 75 + patienceJitter, opening, floor, variant),
            _ =>
                new(personality, 0.50, 0.25, 0.15, 0.10, balancedWeeks, 100 + patienceJitter, opening, floor, variant)
        };
    }

    /// <summary>Deterministic 0..range-1 value from a string (string.GetHashCode is randomized per process).</summary>
    private static int Roll(string key, int salt, int range)
    {
        unchecked
        {
            var hash = 2166136261u ^ (uint)salt * 16777619u;
            foreach (var c in key)
            {
                hash ^= c;
                hash *= 16777619u;
            }

            hash ^= hash >> 15;
            hash *= 2246822519u;
            hash ^= hash >> 13;
            return (int)(hash % (uint)range);
        }
    }
}
