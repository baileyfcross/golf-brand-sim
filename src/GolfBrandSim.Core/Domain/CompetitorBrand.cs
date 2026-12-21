namespace GolfBrandSim.Core.Domain;

/// <summary>A CPU-controlled competing golf brand that signs golfers from the free agent pool.</summary>
public sealed class CompetitorBrand
{
    // Each sponsored golfer and the last week of their deal (null in saves from before rival deals ended).
    private readonly Dictionary<Guid, int?> _deals = new();

    public CompetitorBrand(Guid id, string name, string specialization, int aggressionLevel, decimal cash = 0m, decimal exposure = 0m)
    {
        Id = id;
        Name = name;
        Specialization = specialization;
        AggressionLevel = aggressionLevel;
        Cash = cash;
        Exposure = exposure;
    }

    public Guid Id { get; }

    public string Name { get; }

    public string Specialization { get; }

    /// <summary>1–5. Higher means more likely to sign a golfer each week.</summary>
    public int AggressionLevel { get; }

    /// <summary>Simulated cash: weekly sales and prize shares in, golfer retainers out.</summary>
    public decimal Cash { get; set; }

    /// <summary>Fame earned from sponsored golfers' results.</summary>
    public decimal Exposure { get; set; }

    public IReadOnlyCollection<Guid> SponsoredGolferIds => _deals.Keys;

    /// <summary>Sponsored golfers and the last week of each deal; null when the end hasn't been set yet.</summary>
    public IReadOnlyDictionary<Guid, int?> Deals => _deals;

    public bool IsSponsoring(Guid golferId) => _deals.ContainsKey(golferId);

    public void SignGolfer(Guid golferId, int? endWeek = null) => _deals[golferId] = endWeek;

    public void ReleaseGolfer(Guid golferId) => _deals.Remove(golferId);

    /// <summary>Moves deals back by one season and drops golfers who retired.</summary>
    public void StartNextSeason(IReadOnlySet<Guid> retired)
    {
        foreach (var (golferId, endWeek) in _deals.ToList())
        {
            if (retired.Contains(golferId))
                _deals.Remove(golferId);
            else
                _deals[golferId] = endWeek - SeasonCalendar.WeeksPerSeason;
        }
    }
}
