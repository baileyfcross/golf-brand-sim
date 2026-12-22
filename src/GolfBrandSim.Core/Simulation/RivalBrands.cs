using GolfBrandSim.Core.Domain;

namespace GolfBrandSim.Core.Simulation;

/// <summary>The rival companies. Together they have room for about 85 golfers, so most of the tour is under contract.</summary>
public static class RivalBrands
{
    private static readonly (string Name, string Specialization, int Aggression)[] All =
    [
        ("NORTH RIDGE ATHLETICS", "APPAREL", 3),
        ("FAIRWAY FORGE", "EQUIPMENT", 4),
        ("PIN SEEKER CO.", "ACCESSORIES", 2),
        ("GREENLINE SPORTS", "APPAREL", 5),
        ("IRONCLAD GOLF", "EQUIPMENT", 5),
        ("TRUE ROLL PUTTERS", "EQUIPMENT", 2),
        ("DOGLEG APPAREL", "APPAREL", 3),
        ("BACK NINE SUPPLY", "ACCESSORIES", 3),
        ("SWEET SPOT LABS", "EQUIPMENT", 4),
        ("BUNKER AND CO.", "ACCESSORIES", 1),
        ("LINKSIDE OUTFITTERS", "APPAREL", 2),
        ("APEX TOUR GEAR", "EQUIPMENT", 4)
    ];

    /// <summary>Adds every rival the game doesn't have yet, e.g. to a save from when there were only four.</summary>
    public static void AddMissing(GameState state)
    {
        foreach (var (name, specialization, aggression) in All)
        {
            if (state.CompetitorBrands.All(b => b.Name != name))
                state.CompetitorBrands.Add(new CompetitorBrand(Guid.NewGuid(), name, specialization, aggression, BrandValueService.RivalStartingCash));
        }
    }

    /// <summary>How many golfers a rival wants on its books: 5 to 9.</summary>
    public static int RosterSize(CompetitorBrand brand) => 4 + Math.Clamp(brand.AggressionLevel, 1, 5);
}
