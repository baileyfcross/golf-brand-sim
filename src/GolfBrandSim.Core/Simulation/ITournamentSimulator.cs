using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;

namespace GolfBrandSim.Core.Simulation;

public interface ITournamentSimulator
{
    /// <summary>Plays a tournament. <paramref name="gear"/> adds skill points for golfers playing a brand's equipment.</summary>
    TournamentResult Simulate(Tournament tournament, IReadOnlyList<Golfer> golfers, IReadOnlyDictionary<Guid, SkillDelta>? gear = null);
}