using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Domain;

/// <summary>
/// The lab results a designed product was launched with. The design can change later; the product on the shelves
/// keeps the numbers it was tested with.
/// </summary>
public sealed class EquipmentLine
{
    public EquipmentLine(Guid designId, EquipmentType type, decimal price, decimal unitCost, double salesScore,
        SkillDelta skills, bool conforming, double durability, int launchWeek, decimal toolingCost)
    {
        DesignId = designId;
        Type = type;
        Price = price;
        UnitCost = unitCost;
        SalesScore = salesScore;
        Skills = skills;
        Conforming = conforming;
        Durability = durability;
        LaunchWeek = launchWeek;
        ToolingCost = toolingCost;
    }

    public Guid DesignId { get; }
    public EquipmentType Type { get; }

    /// <summary>Retail price; the brand gets the wholesale share of it.</summary>
    public decimal Price { get; set; }

    public decimal UnitCost { get; }

    /// <summary>Sales score at launch (50 = as good as tour-standard gear in week 1).</summary>
    public double SalesScore { get; }

    /// <summary>Skill points for tour golfers who play it, at launch.</summary>
    public SkillDelta Skills { get; }

    public bool Conforming { get; }

    /// <summary>Face strength margin (below 1.4 some faces crack and come back).</summary>
    public double Durability { get; }

    public int LaunchWeek { get; }
    public decimal ToolingCost { get; }

    /// <summary>The skin it's sold in (null = stock). Rarer skins sell a little better.</summary>
    public string? SkinId { get; set; }

    /// <summary>Units sold in the most recent week (for the products screen).</summary>
    public int UnitsLastWeek { get; set; }
}
