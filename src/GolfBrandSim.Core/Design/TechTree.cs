using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Design;

/// <summary>A research project: costs cash, takes weeks, and unlocks a product type, a material or a technique.</summary>
public sealed record TechNode(
    string Id,
    string Name,
    string Description,
    decimal Cost,
    int Weeks,
    string[] Requires,
    EquipmentType? ProductType = null);

/// <summary>The equipment research tree.</summary>
public static class TechTree
{
    // Product types
    public const string DriverDesign = "DRIVER_DESIGN";
    public const string IronDesign = "IRON_DESIGN";
    public const string WedgeDesign = "WEDGE_DESIGN";
    public const string PutterDesign = "PUTTER_DESIGN";
    public const string BallDesign = "BALL_DESIGN";

    // Materials (ids match Material.RequiredTech)
    public const string BetaTitanium = "BETA_TI";
    public const string Maraging = "MARAGING";
    public const string CarbonCrown = "CARBON_CROWN";
    public const string Tungsten = "TUNGSTEN";
    public const string Aluminium = "ALUMINIUM";
    public const string Urethane = "URETHANE";
    public const string MultiLayer = "MULTI_LAYER";
    public const string HighEnergyCore = "HIGH_ENERGY_CORE";

    // Techniques
    public const string VariableFace = "VARIABLE_FACE";
    public const string AeroTrip = "AERO_TRIP";
    public const string AdjustableWeights = "ADJUSTABLE_WEIGHTS";
    public const string HollowBody = "HOLLOW_BODY";
    public const string MilledGrooves = "MILLED_GROOVES";
    public const string DimpleOptimization = "DIMPLE_OPTIMIZATION";
    public const string SecondLab = "SECOND_LAB";

    public static IReadOnlyList<TechNode> All { get; } =
    [
        new(DriverDesign, "DRIVER DESIGN", "DESIGN HOLLOW DRIVER HEADS.", 0m, 0, [], EquipmentType.Driver),
        new(IronDesign, "IRON DESIGN", "DESIGN IRON SETS: FACE SHAPE, CAVITY AND SOLE.", 60_000m, 4, [], EquipmentType.Irons),
        new(WedgeDesign, "WEDGE DESIGN", "DESIGN WEDGES: BOUNCE, SOLE WIDTH AND SPIN.", 40_000m, 3, [IronDesign], EquipmentType.Wedges),
        new(PutterDesign, "PUTTER DESIGN", "DESIGN BLADES AND MALLETS.", 40_000m, 3, [], EquipmentType.Putter),
        new(BallDesign, "BALL DESIGN", "DESIGN BALLS: CORE, COVER AND DIMPLES.", 120_000m, 6, [], EquipmentType.Ball),

        new(Tungsten, "TUNGSTEN WEIGHTS", "17.5 G/CC WEIGHTS: MOVE THE CG WITH LESS MASS.", 50_000m, 3, []),
        new(AdjustableWeights, "WEIGHT PORTS", "UP TO 3 WEIGHTS IN A HEAD.", 60_000m, 3, [Tungsten]),
        new(BetaTitanium, "BETA TITANIUM FACE", "LOWER STIFFNESS, HIGHER STRENGTH: THINNER, HOTTER FACES.", 80_000m, 4, []),
        new(Maraging, "MARAGING STEEL FACE", "VERY HIGH STRENGTH FACE PLATES FOR IRONS AND WOODS.", 70_000m, 4, [IronDesign]),
        new(CarbonCrown, "CARBON CROWN", "1.55 G/CC CROWN: FREES MASS TO PUT LOW AND BACK.", 90_000m, 5, []),
        new(VariableFace, "VARIABLE FACE THICKNESS", "FACE STAYS HOT ON MISHITS AND STRONGER AT THE CENTRE.", 100_000m, 5, [BetaTitanium]),
        new(AeroTrip, "AERO TRIP STEP", "CROWN STEP THAT CUTS SIDE DRAG BY 20%.", 70_000m, 4, []),
        new(HollowBody, "HOLLOW-BODY IRONS", "FREE-FLEXING FACE AND LOW CG IN A BLADE SHAPE.", 90_000m, 5, [IronDesign]),
        new(MilledGrooves, "MILLED GROOVES", "SHARPER GROOVES: +6% WEDGE SPIN.", 50_000m, 3, [WedgeDesign]),
        new(Aluminium, "ALUMINIUM BODIES", "LIGHT BODIES AND MILLED INSERTS FOR PUTTERS.", 30_000m, 2, [PutterDesign]),
        new(Urethane, "URETHANE COVER", "SOFT COVER: TOUR WEDGE SPIN.", 90_000m, 5, [BallDesign]),
        new(MultiLayer, "MULTI-LAYER BALL", "FIRM MANTLE: LESS DRIVER SPIN.", 70_000m, 4, [BallDesign]),
        new(HighEnergyCore, "HIGH-ENERGY CORE", "MORE RESILIENT CORE: FASTER BALL.", 80_000m, 4, [BallDesign]),
        new(DimpleOptimization, "DIMPLE OPTIMISATION", "WIND-TUNNEL DIMPLES: 4% LESS DRAG.", 60_000m, 3, [BallDesign]),
        new(SecondLab, "SECOND LAB", "RUN TWO RESEARCH PROJECTS AT ONCE.", 100_000m, 4, [])
    ];

    private static readonly Dictionary<string, TechNode> ById = All.ToDictionary(n => n.Id);

    public static TechNode Get(string id) => ById[id];

    public static TechNode? Find(string id) => ById.GetValueOrDefault(id);

    public static string ForProductType(EquipmentType type) => type switch
    {
        EquipmentType.Driver => DriverDesign,
        EquipmentType.Irons => IronDesign,
        EquipmentType.Wedges => WedgeDesign,
        EquipmentType.Putter => PutterDesign,
        _ => BallDesign
    };

    /// <summary>Techniques a head of this type can use.</summary>
    public static IReadOnlyList<string> TechniquesFor(EquipmentType type) => type switch
    {
        EquipmentType.Driver => [VariableFace, AeroTrip],
        EquipmentType.Irons => [HollowBody, VariableFace],
        EquipmentType.Wedges => [MilledGrooves],
        EquipmentType.Ball => [DimpleOptimization],
        _ => []
    };

    public static int MaxWeights(EquipmentType type, ISet<string> completed) => type switch
    {
        EquipmentType.Ball => 0,
        _ => completed.Contains(AdjustableWeights) ? 3 : 1
    };
}
