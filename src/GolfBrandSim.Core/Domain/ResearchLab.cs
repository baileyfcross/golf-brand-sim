using GolfBrandSim.Core.Design;

namespace GolfBrandSim.Core.Domain;

/// <summary>A research project in progress.</summary>
public sealed record ResearchProject(string TechId, int WeeksLeft);

public enum TechStatus
{
    Done,
    Active,
    Available,
    Locked
}

/// <summary>The brand's equipment lab: finished research and projects under way (see <see cref="TechTree"/>).</summary>
public sealed class ResearchLab
{
    public HashSet<string> Completed { get; } = [];

    public List<ResearchProject> Active { get; } = [];

    /// <summary>How many projects can run at once.</summary>
    public int Slots => Completed.Contains(TechTree.SecondLab) ? 2 : 1;

    public bool Has(string techId) => Completed.Contains(techId);

    public TechStatus Status(string techId)
    {
        if (Completed.Contains(techId)) return TechStatus.Done;
        if (Active.Any(p => p.TechId == techId)) return TechStatus.Active;
        var node = TechTree.Get(techId);
        return node.Requires.All(Completed.Contains) ? TechStatus.Available : TechStatus.Locked;
    }

    /// <summary>Why a project can't start, or null if it can.</summary>
    public string? WhyNot(string techId, decimal cash)
    {
        var node = TechTree.Get(techId);
        return Status(techId) switch
        {
            TechStatus.Done => "ALREADY RESEARCHED",
            TechStatus.Active => "ALREADY IN PROGRESS",
            TechStatus.Locked => $"NEEDS {string.Join(" + ", node.Requires.Select(r => TechTree.Get(r).Name))}",
            _ when Active.Count >= Slots => "THE LAB IS BUSY",
            _ when cash < node.Cost => "NOT ENOUGH CASH",
            _ => null
        };
    }

    internal void Start(string techId)
    {
        var node = TechTree.Get(techId);
        if (node.Weeks <= 0)
            Completed.Add(techId);
        else
            Active.Add(new ResearchProject(techId, node.Weeks));
    }

    /// <summary>Runs a week of research. Returns the projects that finished.</summary>
    public IReadOnlyList<TechNode> AdvanceWeek()
    {
        var finished = new List<TechNode>();
        for (var i = Active.Count - 1; i >= 0; i--)
        {
            var project = Active[i] with { WeeksLeft = Active[i].WeeksLeft - 1 };
            if (project.WeeksLeft > 0)
            {
                Active[i] = project;
                continue;
            }

            Active.RemoveAt(i);
            Completed.Add(project.TechId);
            finished.Add(TechTree.Get(project.TechId));
        }

        return finished;
    }
}
