using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Design;

/// <summary>What a research project unlocks.</summary>
public enum TechKind
{
    ProductLine,
    Material,
    Technique,
    Facility
}

/// <summary>
/// A research project: costs cash, takes weeks, and unlocks a product type, a material, a technique or a facility.
/// Items lists the products it helps; empty means it helps the whole lab.
/// </summary>
public sealed record TechNode(
    string Id,
    string Name,
    string Description,
    decimal Cost,
    int Weeks,
    string[] Requires,
    EquipmentType? ProductType = null,
    TechKind Kind = TechKind.Technique,
    EquipmentType[]? Items = null)
{
    /// <summary>The products this project is for. A product-line project is for its own product.</summary>
    public IReadOnlyList<EquipmentType> ForItems =>
        ProductType is { } type ? [type] : Items ?? [];

    public bool IsGeneral => ForItems.Count == 0;

    public bool AppliesTo(EquipmentType type) => ForItems.Contains(type);
}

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
    public const string Sp700 = "SP700";
    public const string Ti811 = "TI_811";
    public const string Magnesium = "MAGNESIUM";
    public const string ForgedCarbon = "FORGED_CARBON";
    public const string Chromoly = "CHROMOLY";
    public const string BoronSteel = "BORON_STEEL";
    public const string BerylliumCopper = "BECU";
    public const string HnpCore = "HNP_CORE";
    public const string GrapheneCore = "GRAPHENE_CORE";
    public const string TpuCover = "TPU_COVER";
    public const string SoftIonomer = "SOFT_IONOMER";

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
        // Product lines
        new(DriverDesign, "DRIVER DESIGN", "DESIGN HOLLOW DRIVER HEADS.", 0m, 0, [], EquipmentType.Driver, TechKind.ProductLine),
        new(IronDesign, "IRON DESIGN", "DESIGN IRON SETS: FACE SHAPE, CAVITY AND SOLE.", 60_000m, 4, [], EquipmentType.Irons, TechKind.ProductLine),
        new(WedgeDesign, "WEDGE DESIGN", "DESIGN WEDGES: BOUNCE, SOLE WIDTH AND SPIN.", 40_000m, 3, [IronDesign], EquipmentType.Wedges, TechKind.ProductLine),
        new(PutterDesign, "PUTTER DESIGN", "DESIGN BLADES AND MALLETS.", 40_000m, 3, [], EquipmentType.Putter, TechKind.ProductLine),
        new(BallDesign, "BALL DESIGN", "DESIGN BALLS: CORE, COVER AND DIMPLES.", 120_000m, 6, [], EquipmentType.Ball, TechKind.ProductLine),

        // Club materials
        new(Tungsten, "TUNGSTEN WEIGHTS", "17.5 G/CC WEIGHTS: MOVE THE CG WITH LESS MASS.", 50_000m, 3, [],
            Kind: TechKind.Material, Items: [EquipmentType.Driver, EquipmentType.Irons, EquipmentType.Wedges, EquipmentType.Putter]),
        new(BetaTitanium, "BETA TITANIUM FACE", "LOWER STIFFNESS, HIGHER STRENGTH: THINNER, HOTTER FACES.", 80_000m, 4, [],
            Kind: TechKind.Material, Items: [EquipmentType.Driver, EquipmentType.Irons]),
        new(Maraging, "MARAGING STEEL FACE", "VERY HIGH STRENGTH FACE PLATES FOR IRONS AND WOODS.", 70_000m, 4, [IronDesign],
            Kind: TechKind.Material, Items: [EquipmentType.Driver, EquipmentType.Irons, EquipmentType.Wedges]),
        new(Sp700, "SP700 TITANIUM", "FINE-GRAIN TITANIUM: FORMS THIN, STRONG FACES AND WALLS.", 110_000m, 5, [BetaTitanium],
            Kind: TechKind.Material, Items: [EquipmentType.Driver, EquipmentType.Irons]),
        new(Ti811, "TI-8-1-1 BODY", "LIGHTER, STIFFER TITANIUM: SAVES MASS TO PUT LOW AND BACK.", 70_000m, 4, [],
            Kind: TechKind.Material, Items: [EquipmentType.Driver]),
        new(Magnesium, "MAGNESIUM BODY", "1.8 G/CC AND CHEAP, BUT WEAK: NEEDS THICK WALLS.", 60_000m, 3, [],
            Kind: TechKind.Material, Items: [EquipmentType.Driver]),
        new(CarbonCrown, "CARBON CROWN", "1.55 G/CC CROWN: FREES MASS TO PUT LOW AND BACK.", 90_000m, 5, [],
            Kind: TechKind.Material, Items: [EquipmentType.Driver]),
        new(ForgedCarbon, "FORGED CARBON", "PRESSED CHOPPED-FIBRE CARBON: LIGHTER THAN WOVEN, FOR CROWN AND SOLE.", 140_000m, 6, [CarbonCrown],
            Kind: TechKind.Material, Items: [EquipmentType.Driver]),
        new(Chromoly, "CHROMOLY FORGING", "4120 CR-MO STEEL: FORGED FEEL, FAR STRONGER, THINNER FACES.", 60_000m, 3, [IronDesign],
            Kind: TechKind.Material, Items: [EquipmentType.Irons, EquipmentType.Wedges, EquipmentType.Putter]),
        new(BoronSteel, "BORON-INFUSED STEEL", "SOFT FORGED FEEL WITH ABOUT 30% MORE STRENGTH THAN 1025.", 90_000m, 4, [Chromoly],
            Kind: TechKind.Material, Items: [EquipmentType.Irons, EquipmentType.Wedges]),
        new(Aluminium, "ALUMINIUM BODIES", "LIGHT BODIES AND MILLED INSERTS FOR PUTTERS.", 30_000m, 2, [PutterDesign],
            Kind: TechKind.Material, Items: [EquipmentType.Putter]),
        new(BerylliumCopper, "BERYLLIUM COPPER", "DENSE, WARM-FEELING COPPER ALLOY: HEAVY HEADS AND FACE INSERTS.", 50_000m, 3, [PutterDesign],
            Kind: TechKind.Material, Items: [EquipmentType.Putter]),

        // Ball materials
        new(Urethane, "URETHANE COVER", "SOFT COVER: TOUR WEDGE SPIN.", 90_000m, 5, [BallDesign],
            Kind: TechKind.Material, Items: [EquipmentType.Ball]),
        new(TpuCover, "TPU COVER", "INJECTION-MOULDED URETHANE: MOST OF THE SPIN FOR LESS COST.", 50_000m, 3, [BallDesign],
            Kind: TechKind.Material, Items: [EquipmentType.Ball]),
        new(SoftIonomer, "SOFT IONOMER COVER", "DURABLE DISTANCE COVER WITH A SOFTER FEEL.", 40_000m, 2, [BallDesign],
            Kind: TechKind.Material, Items: [EquipmentType.Ball]),
        new(MultiLayer, "MULTI-LAYER BALL", "FIRM MANTLE: LESS DRIVER SPIN.", 70_000m, 4, [BallDesign],
            Kind: TechKind.Material, Items: [EquipmentType.Ball]),
        new(HighEnergyCore, "HIGH-ENERGY CORE", "MORE RESILIENT CORE: FASTER BALL.", 80_000m, 4, [BallDesign],
            Kind: TechKind.Material, Items: [EquipmentType.Ball]),
        new(HnpCore, "HNP CORE", "HIGHLY NEUTRALISED POLYMER: THE FASTEST CORE, BUT FIRM.", 110_000m, 5, [HighEnergyCore],
            Kind: TechKind.Material, Items: [EquipmentType.Ball]),
        new(GrapheneCore, "GRAPHENE CORE", "GRAPHENE-STIFFENED OUTER CORE: FAST AND SOFT.", 130_000m, 6, [HighEnergyCore],
            Kind: TechKind.Material, Items: [EquipmentType.Ball]),

        // Techniques
        new(AdjustableWeights, "WEIGHT PORTS", "SCREW-IN PORTS: LIGHTER (1 G) AND CHEAPER TO FIT THAN WELDED WEIGHTS.", 60_000m, 3, [Tungsten],
            Items: [EquipmentType.Driver, EquipmentType.Irons, EquipmentType.Wedges, EquipmentType.Putter]),
        new(VariableFace, "VARIABLE FACE THICKNESS", "FACE STAYS HOT ON MISHITS AND STRONGER AT THE CENTRE.", 100_000m, 5, [BetaTitanium],
            Items: [EquipmentType.Driver, EquipmentType.Irons]),
        new(AeroTrip, "AERO TRIP STEP", "CROWN STEP THAT CUTS SIDE DRAG BY 20%.", 70_000m, 4, [], Items: [EquipmentType.Driver]),
        new(HollowBody, "HOLLOW-BODY IRONS", "FREE-FLEXING FACE AND LOW CG IN A BLADE SHAPE.", 90_000m, 5, [IronDesign], Items: [EquipmentType.Irons]),
        new(MilledGrooves, "MILLED GROOVES", "SHARPER GROOVES: +6% WEDGE SPIN.", 50_000m, 3, [WedgeDesign], Items: [EquipmentType.Wedges]),
        new(DimpleOptimization, "DIMPLE OPTIMISATION", "WIND-TUNNEL DIMPLES: 4% LESS DRAG.", 60_000m, 3, [BallDesign], Items: [EquipmentType.Ball]),

        // Facilities
        new(SecondLab, "SECOND LAB", "RUN TWO RESEARCH PROJECTS AT ONCE.", 100_000m, 4, [], Kind: TechKind.Facility)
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
        EquipmentType.Driver => [VariableFace, AeroTrip, AdjustableWeights],
        EquipmentType.Irons => [HollowBody, VariableFace, AdjustableWeights],
        EquipmentType.Wedges => [MilledGrooves, AdjustableWeights],
        EquipmentType.Putter => [AdjustableWeights],
        EquipmentType.Ball => [DimpleOptimization],
        _ => []
    };

    /// <summary>Balls have no weights; heads take as many as fit (head mass, cost and the MOI rule are the limits).</summary>
    public static bool TakesWeights(EquipmentType type) => type != EquipmentType.Ball;
}
