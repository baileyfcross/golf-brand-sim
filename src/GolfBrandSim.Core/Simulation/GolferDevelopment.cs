using GolfBrandSim.Core.Domain;

namespace GolfBrandSim.Core.Simulation;

/// <summary>
/// How golfers change between seasons: young ones grow toward a hidden potential, they hold their level around 30,
/// then decline and retire. Nothing here is ever shown to the player; they see only age and current skills.
/// </summary>
public static class GolferDevelopment
{
    public const int DeclineAge = 35;
    private const int MinRetirementAge = 38;
    private const int CertainRetirementAge = 52;
    private const int MaxSkill = 97;
    private const int MinSkill = 40;

    /// <summary>Below this rating a golfer of 28 or older may lose their place on tour at any age.</summary>
    private const int TourLevel = 64;

    /// <summary>
    /// The best overall rating a golfer could reach. Most have a little room to grow and a few have a lot; the older they
    /// are now, the less is left.
    /// </summary>
    public static int RollPotential(int age, int overall, Random random)
    {
        var youth = Math.Clamp((31 - age) / 10.0, 0, 1);
        // Exponential: many small gains, a few big ones.
        var room = -Math.Log(1 - random.NextDouble()) * 8.5 * youth;
        return Math.Clamp(overall + (int)Math.Round(room), overall, Math.Max(overall, 95));
    }

    /// <summary>The golfer a year older, with skills and fame changed by age and last season's results.</summary>
    public static Golfer NextSeason(Golfer golfer, GolferSeasonStats? lastSeason, Random random)
    {
        var age = golfer.Age + 1;
        var change = OverallChange(age, golfer.Overall, golfer.Potential, random);

        int Skill(int value, double extra = 0) =>
            Math.Clamp((int)Math.Round(value + change + extra + (random.NextDouble() - 0.5) * 2), MinSkill, MaxSkill);

        // Distance goes first with age; the head for the game keeps improving into the late thirties.
        var distanceLoss = age >= DeclineAge ? -0.6 : 0;
        var experience = age < DeclineAge ? 0.4 : 0.8;

        var aged = new Golfer(golfer.Id, golfer.FullName, golfer.CountryCode, age,
            Skill(golfer.DrivingDistance, distanceLoss),
            Skill(golfer.DrivingAccuracy),
            Skill(golfer.Approach),
            Skill(golfer.ShortGame),
            Skill(golfer.Putting),
            Skill(golfer.Mentality, experience),
            Skill(golfer.Consistency, experience),
            golfer.Popularity,
            golfer.Marketability,
            golfer.Potential);

        var glory = lastSeason is null ? 0 : lastSeason.Wins * 2 + lastSeason.MajorWins * 3;
        return aged.WithFame(Fame(golfer.Popularity, aged.Overall, glory), Fame(golfer.Marketability, aged.Overall, glory));
    }

    /// <summary>Whether a golfer (at their new age) leaves the tour before the season starts.</summary>
    public static bool Retires(Golfer golfer, Random random)
    {
        if (golfer.Age >= CertainRetirementAge)
            return true;

        var chance = golfer.Age >= MinRetirementAge ? 0.04 + (golfer.Age - MinRetirementAge) * 0.06 : 0;
        if (golfer.Age >= 28 && golfer.Overall < TourLevel)
            chance += 0.18;
        return random.NextDouble() < chance;
    }

    private static double OverallChange(int age, int overall, int potential, Random random)
    {
        var room = Math.Max(0, potential - overall);
        double Between(double low, double high) => low + random.NextDouble() * (high - low);

        return age switch
        {
            <= 24 => room * Between(0.15, 0.50),
            <= 28 => room * Between(0.10, 0.40),
            <= 31 => room * Between(0.0, 0.25) + Between(-0.6, 0.6),
            < DeclineAge => Between(-1.0, 0.8),
            <= 38 => Between(-1.8, 0.2),
            <= 42 => Between(-2.8, -0.5),
            _ => Between(-4.0, -1.5)
        };
    }

    /// <summary>Fame drifts toward what the golfer's level deserves; winning lifts it above that.</summary>
    private static int Fame(int current, int overall, int glory)
    {
        var deserved = Math.Clamp(30 + (overall - 60) * 2.0, 25, 90);
        return Math.Clamp((int)Math.Round(current + (deserved - current) * 0.25 + Math.Min(15, glory)), 20, 99);
    }
}
