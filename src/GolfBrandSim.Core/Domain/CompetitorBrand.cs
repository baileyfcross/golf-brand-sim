namespace GolfBrandSim.Core.Domain;

/// <summary>A CPU-controlled competing golf brand that signs golfers from the free agent pool.</summary>
public sealed class CompetitorBrand
{
    private readonly HashSet<Guid> _sponsoredGolferIds = new();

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

    /// <summary>Fame earned this season from sponsored golfers' results, counted in brand value.</summary>
    public decimal Exposure { get; set; }

    public IReadOnlyCollection<Guid> SponsoredGolferIds => _sponsoredGolferIds;

    public bool IsSponsoring(Guid golferId) => _sponsoredGolferIds.Contains(golferId);

    public void SignGolfer(Guid golferId) => _sponsoredGolferIds.Add(golferId);

    public void ReleaseGolfer(Guid golferId) => _sponsoredGolferIds.Remove(golferId);
}
