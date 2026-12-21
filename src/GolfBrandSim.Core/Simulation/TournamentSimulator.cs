using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;

namespace GolfBrandSim.Core.Simulation;

public sealed class TournamentSimulator : ITournamentSimulator
{
    private readonly Random _random;

    private static readonly decimal[] PayoutPercentages =
    [
        0.18m,
        0.108m,
        0.068m,
        0.048m,
        0.04m,
        0.036m,
        0.0335m,
        0.031m,
        0.029m,
        0.027m,
        0.025m,
        0.023m
    ];

    public TournamentSimulator(int seed)
    {
        _random = new Random(seed);
    }

    public TournamentResult Simulate(Tournament tournament, IReadOnlyList<Golfer> golfers, IReadOnlyDictionary<Guid, SkillDelta>? gear = null)
    {
        SkillDelta Gear(Golfer golfer) => gear is not null && gear.TryGetValue(golfer.Id, out var delta) ? delta : SkillDelta.Zero;

        var field = golfers
            .OrderByDescending(golfer => golfer.Overall + golfer.Consistency * 0.15 + NextDouble(0, 5))
            .Take(Math.Min(tournament.FieldSize, golfers.Count))
            .ToList();

        var roundsByGolfer = new Dictionary<Guid, List<int>>(field.Count);
        foreach (var golfer in field)
        {
            roundsByGolfer[golfer.Id] =
            [
                SimulateRound(golfer, tournament, Gear(golfer)),
                SimulateRound(golfer, tournament, Gear(golfer))
            ];
        }

        var cutIndex = Math.Min(Math.Max(8, Math.Min(65, field.Count)) - 1, field.Count - 1);
        var cutOrdered = field
            .Select(golfer => new { Golfer = golfer, Total = roundsByGolfer[golfer.Id].Sum() })
            .OrderBy(entry => entry.Total)
            .ThenByDescending(entry => entry.Golfer.Overall)
            .ToList();

        var cutScore = cutOrdered[cutIndex].Total;
        var golfersMakingCut = cutOrdered
            .Where(entry => entry.Total <= cutScore)
            .Select(entry => entry.Golfer)
            .ToHashSet();

        foreach (var golfer in field.Where(golfer => golfersMakingCut.Contains(golfer)))
        {
            roundsByGolfer[golfer.Id].Add(SimulateRound(golfer, tournament, Gear(golfer)));
            roundsByGolfer[golfer.Id].Add(SimulateRound(golfer, tournament, Gear(golfer)));
        }

        // Golfers who made the cut (4 rounds) always finish ahead of those who missed it (2 rounds).
        var orderedStandings = field
            .Select(golfer => BuildStanding(golfer, roundsByGolfer[golfer.Id], golfersMakingCut.Contains(golfer)))
            .OrderByDescending(standing => standing.MadeCut)
            .ThenBy(standing => standing.TotalScore)
            .ThenByDescending(standing => standing.Golfer.Overall)
            .ToList();

        var standings = AssignPlacesAndPayouts(orderedStandings, tournament.Purse);
        return new TournamentResult(tournament, standings, cutScore);
    }

    private TournamentStanding BuildStanding(Golfer golfer, List<int> roundScores, bool madeCut)
    {
        return new TournamentStanding(golfer, 0, roundScores.ToArray(), madeCut, 0m);
    }

    /// <summary>
    /// Assigns places (tied golfers share the same place) and prize money. Tied golfers split the
    /// combined payouts of the places they occupy evenly, so ties never pay out more than the purse.
    /// Expects <paramref name="rawStandings"/> ordered made-cut first, then by total score.
    /// </summary>
    public static IReadOnlyList<TournamentStanding> AssignPlacesAndPayouts(IReadOnlyList<TournamentStanding> rawStandings, decimal purse)
    {
        var standings = new List<TournamentStanding>(rawStandings.Count);
        var paidSpots = rawStandings.Count(s => s.MadeCut);
        var payoutTable = BuildPayoutPercentages(paidSpots);

        var groupStart = 0;
        while (groupStart < rawStandings.Count)
        {
            var first = rawStandings[groupStart];
            var groupEnd = groupStart + 1;
            while (groupEnd < rawStandings.Count &&
                   rawStandings[groupEnd].MadeCut == first.MadeCut &&
                   rawStandings[groupEnd].TotalScore == first.TotalScore)
            {
                groupEnd++;
            }

            var place = groupStart + 1;
            var tiedCount = groupEnd - groupStart;

            var payout = 0m;
            if (first.MadeCut)
            {
                var combinedShare = 0m;
                for (var p = place; p < place + tiedCount && p <= payoutTable.Count; p++)
                    combinedShare += payoutTable[p - 1];

                // Truncate to the cent so rounding can never push the total over the purse.
                payout = decimal.Round(purse * combinedShare / tiedCount, 2, MidpointRounding.ToZero);
            }

            for (var i = groupStart; i < groupEnd; i++)
            {
                var raw = rawStandings[i];
                standings.Add(new TournamentStanding(raw.Golfer, place, raw.RoundScores, raw.MadeCut, payout));
            }

            groupStart = groupEnd;
        }

        return standings;
    }

    private static IReadOnlyList<decimal> BuildPayoutPercentages(int paidSpots)
    {
        if (paidSpots <= 0)
            return [];

        var values = new List<decimal>(paidSpots);
        for (var place = 1; place <= paidSpots; place++)
        {
            if (place <= PayoutPercentages.Length)
            {
                values.Add(PayoutPercentages[place - 1]);
                continue;
            }

            var tail = PayoutPercentages[^1] * (decimal)Math.Pow(0.92, place - PayoutPercentages.Length);
            values.Add(Math.Max(0.0002m, tail));
        }

        // Normalize to a realistic purse distribution pool.
        const decimal payoutPool = 0.80m;
        var total = values.Sum();
        if (total <= 0m)
            return values;

        return values.Select(v => v * payoutPool / total).ToArray();
    }

    private int SimulateRound(Golfer golfer, Tournament tournament, SkillDelta gear)
    {
        var profile = tournament.CourseProfile;

        var totalDemand = profile.DistanceDemand + profile.AccuracyDemand +
                          profile.ApproachDemand + profile.ShortGameDemand + profile.PuttingDemand;

        var weightedSkill = totalDemand > 0
            ? ((golfer.DrivingDistance + gear.DrivingDistance) * profile.DistanceDemand +
               (golfer.DrivingAccuracy + gear.DrivingAccuracy) * profile.AccuracyDemand +
               (golfer.Approach + gear.Approach) * profile.ApproachDemand +
               (golfer.ShortGame + gear.ShortGame) * profile.ShortGameDemand +
               (golfer.Putting + gear.Putting) * profile.PuttingDemand) / (double)totalDemand
            : golfer.Overall;

        var difficultyMod = profile.Difficulty * 0.15;
        var baseline = 76.2 - weightedSkill * 0.095 + difficultyMod;

        var volatilityMod = profile.Volatility * 0.07;
        var variance = 1.4 + (100 - golfer.Consistency) * 0.02 + volatilityMod;

        // Majors: low mentality golfers struggle under pressure
        if (tournament.IsMajor)
        {
            var mentalityPenalty = Math.Max(0, 85 - golfer.Mentality) * 0.010;
            baseline += mentalityPenalty;
        }

        var score = baseline + NextGaussian() * variance;
        return (int)Math.Clamp(Math.Round(score), 63, 82);
    }

    private double NextDouble(double min, double max)
    {
        return min + _random.NextDouble() * (max - min);
    }

    private double NextGaussian()
    {
        var u1 = 1.0 - _random.NextDouble();
        var u2 = 1.0 - _random.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
