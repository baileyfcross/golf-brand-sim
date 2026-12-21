namespace GolfBrandSim.Core.Design;

/// <summary>Where a material can go in a design.</summary>
public enum MaterialRole
{
    Body,
    Face,
    Crown,
    Weight,
    Insert,
    Core,
    Mantle,
    Cover
}

/// <summary>
/// An engineering material. Values are real-world figures (rounded): density in g/cm3, Young's modulus in GPa,
/// yield strength in MPa. Ball materials also carry resilience (energy returned, 0..1) and hardness (Shore D).
/// </summary>
public sealed record Material(
    string Id,
    string Name,
    double Density,
    double ModulusGpa,
    double YieldMpa,
    decimal CostPerKg,
    MaterialRole[] Roles,
    string? RequiredTech = null,
    double WallMm = 0.8,
    double Resilience = 0,
    double Hardness = 0,
    double Compression = 0)
{
    public bool CanBeUsedAs(MaterialRole role) => Roles.Contains(role);
}

/// <summary>Every material in the game. Some need research before they can be used.</summary>
public static class Materials
{
    public const string None = "NONE";

    public static readonly Material Steel174 = new("STEEL_174", "17-4 STAINLESS", 7.80, 197, 1000, 12m,
        [MaterialRole.Body, MaterialRole.Face, MaterialRole.Weight, MaterialRole.Crown], WallMm: 0.75);

    public static readonly Material CarbonSteel = new("CARBON_1025", "1025 FORGED CARBON STEEL", 7.87, 200, 420, 9m,
        [MaterialRole.Body, MaterialRole.Face], WallMm: 0.9);

    public static readonly Material Titanium64 = new("TI_64", "TI-6AL-4V TITANIUM", 4.43, 114, 880, 90m,
        [MaterialRole.Body, MaterialRole.Face, MaterialRole.Crown], WallMm: 0.70);

    public static readonly Material Aluminium = new("AL_7075", "7075 ALUMINIUM", 2.81, 72, 500, 22m,
        [MaterialRole.Body, MaterialRole.Crown], RequiredTech: "ALUMINIUM", WallMm: 1.0);

    public static readonly Material BetaTitanium = new("BETA_TI", "BETA TITANIUM", 4.62, 103, 1150, 160m,
        [MaterialRole.Face], RequiredTech: "BETA_TI");

    public static readonly Material Maraging = new("MARAGING", "C300 MARAGING STEEL", 8.00, 190, 1930, 60m,
        [MaterialRole.Face], RequiredTech: "MARAGING");

    public static readonly Material CarbonComposite = new("CARBON_COMP", "CARBON COMPOSITE", 1.55, 70, 600, 220m,
        [MaterialRole.Crown, MaterialRole.Body], RequiredTech: "CARBON_CROWN", WallMm: 0.75);

    public static readonly Material Tungsten = new("TUNGSTEN", "TUNGSTEN ALLOY", 17.5, 340, 900, 150m,
        [MaterialRole.Weight], RequiredTech: "TUNGSTEN");

    public static readonly Material PolymerInsert = new("POLYMER", "TPU POLYMER INSERT", 1.20, 0.05, 40, 30m,
        [MaterialRole.Insert]);

    public static readonly Material AluminiumInsert = new("AL_INSERT", "MILLED ALUMINIUM INSERT", 2.81, 72, 500, 40m,
        [MaterialRole.Insert], RequiredTech: "ALUMINIUM");

    // ---- Ball: compression in PGA points, resilience = coefficient of restitution of the layer at driver speed ----
    public static readonly Material SoftCore = new("PBD_SOFT", "SOFT POLYBUTADIENE CORE", 1.13, 0.03, 0, 6m,
        [MaterialRole.Core], Resilience: 0.775, Compression: 65);

    public static readonly Material MediumCore = new("PBD_MED", "MID POLYBUTADIENE CORE", 1.15, 0.05, 0, 6m,
        [MaterialRole.Core], Resilience: 0.790, Compression: 85);

    public static readonly Material FirmCore = new("PBD_FIRM", "FIRM POLYBUTADIENE CORE", 1.18, 0.08, 0, 6m,
        [MaterialRole.Core], Resilience: 0.800, Compression: 100);

    public static readonly Material HighEnergyCore = new("HEC", "HIGH-ENERGY CORE", 1.16, 0.06, 0, 14m,
        [MaterialRole.Core], RequiredTech: "HIGH_ENERGY_CORE", Resilience: 0.807, Compression: 90);

    public static readonly Material HnpMantle = new("HNP", "HNP IONOMER MANTLE", 0.96, 0.30, 0, 18m,
        [MaterialRole.Mantle], RequiredTech: "MULTI_LAYER", Resilience: 0.82, Hardness: 62);

    public static readonly Material IonomerCover = new("SURLYN", "IONOMER COVER", 0.95, 0.40, 0, 10m,
        [MaterialRole.Cover], Resilience: 0.80, Hardness: 65);

    public static readonly Material UrethaneCover = new("URETHANE", "CAST URETHANE COVER", 1.10, 0.05, 0, 40m,
        [MaterialRole.Cover], RequiredTech: "URETHANE", Resilience: 0.74, Hardness: 50);

    public static IReadOnlyList<Material> All { get; } =
    [
        Steel174, CarbonSteel, Titanium64, Aluminium, BetaTitanium, Maraging, CarbonComposite, Tungsten,
        PolymerInsert, AluminiumInsert, SoftCore, MediumCore, FirmCore, HighEnergyCore, HnpMantle,
        IonomerCover, UrethaneCover
    ];

    private static readonly Dictionary<string, Material> ById = All.ToDictionary(m => m.Id);

    public static Material Get(string id) =>
        ById.TryGetValue(id, out var material) ? material : throw new ArgumentException($"Unknown material {id}", nameof(id));

    public static Material? Find(string? id) =>
        id is not null && ById.TryGetValue(id, out var material) ? material : null;

    /// <summary>Materials usable in this role, with or without the research they need.</summary>
    public static IReadOnlyList<Material> ForRole(MaterialRole role) => All.Where(m => m.CanBeUsedAs(role)).ToList();
}
