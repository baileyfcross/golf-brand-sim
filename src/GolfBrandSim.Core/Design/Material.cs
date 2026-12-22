using GolfBrandSim.Core.Enums;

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
/// Putter inserts use resilience as the face's COR. Feel (0..1) is how soft and quiet a strike feels; process is the
/// extra manufacturing cost per part (forging, laying up carbon, casting urethane). OnlyFor limits a material to the
/// products it makes sense in (no copper drivers).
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
    double Compression = 0,
    double Feel = 0.6,
    decimal Process = 0,
    EquipmentType[]? OnlyFor = null)
{
    public bool CanBeUsedAs(MaterialRole role) => Roles.Contains(role);

    public bool CanBeUsedIn(EquipmentType type) => OnlyFor is null || OnlyFor.Contains(type);
}

/// <summary>Every material in the game. Some need research before they can be used.</summary>
public static class Materials
{
    public const string None = "NONE";

    public static readonly Material Steel174 = new("STEEL_174", "17-4 STAINLESS", 7.80, 197, 1000, 12m,
        [MaterialRole.Body, MaterialRole.Face, MaterialRole.Weight, MaterialRole.Crown], WallMm: 0.75);

    public static readonly Material CarbonSteel = new("CARBON_1025", "1025 FORGED CARBON STEEL", 7.87, 200, 420, 9m,
        [MaterialRole.Body, MaterialRole.Face], WallMm: 0.9, Feel: 1.0, Process: 4m);

    public static readonly Material Titanium64 = new("TI_64", "TI-6AL-4V TITANIUM", 4.43, 114, 880, 90m,
        [MaterialRole.Body, MaterialRole.Face, MaterialRole.Crown], WallMm: 0.70);

    public static readonly Material Aluminium = new("AL_7075", "7075 ALUMINIUM", 2.81, 72, 500, 22m,
        [MaterialRole.Body, MaterialRole.Crown], RequiredTech: "ALUMINIUM", WallMm: 1.0);

    public static readonly Material BetaTitanium = new("BETA_TI", "BETA TITANIUM", 4.62, 103, 1150, 160m,
        [MaterialRole.Face], RequiredTech: "BETA_TI");

    public static readonly Material Maraging = new("MARAGING", "C300 MARAGING STEEL", 8.00, 190, 1930, 60m,
        [MaterialRole.Face], RequiredTech: "MARAGING");

    public static readonly Material CarbonComposite = new("CARBON_COMP", "CARBON COMPOSITE", 1.55, 70, 600, 220m,
        [MaterialRole.Crown, MaterialRole.Body], RequiredTech: "CARBON_CROWN", WallMm: 0.75, Process: 12m);

    public static readonly Material Tungsten = new("TUNGSTEN", "TUNGSTEN ALLOY", 17.5, 340, 900, 150m,
        [MaterialRole.Weight], RequiredTech: "TUNGSTEN");

    public static readonly Material PolymerInsert = new("POLYMER", "TPU POLYMER INSERT", 1.20, 0.05, 40, 30m,
        [MaterialRole.Insert], Resilience: 0.70, Feel: 1.0);

    public static readonly Material AluminiumInsert = new("AL_INSERT", "MILLED ALUMINIUM INSERT", 2.81, 72, 500, 40m,
        [MaterialRole.Insert], RequiredTech: "ALUMINIUM", Resilience: 0.78, Feel: 0.75);

    // ---- Researched alloys and composites. Properties are published typical values, rounded. ----

    // Alpha-beta titanium with a very fine grain (Ti-4.5Al-3V-2Mo-2Fe). It forms superplastically, so faces and
    // walls can be made thinner than Ti-6Al-4V at similar strength.
    public static readonly Material Sp700 = new("SP700", "SP700 TITANIUM", 4.54, 110, 1000, 130m,
        [MaterialRole.Face, MaterialRole.Body, MaterialRole.Crown], RequiredTech: "SP700", WallMm: 0.62,
        OnlyFor: [EquipmentType.Driver, EquipmentType.Irons]);

    // Ti-8Al-1Mo-1V: lighter and stiffer than 6-4, used for thin-walled driver bodies.
    public static readonly Material Ti811 = new("TI_811", "TI-8-1-1 TITANIUM", 4.37, 120, 930, 100m,
        [MaterialRole.Body, MaterialRole.Crown], RequiredTech: "TI_811", WallMm: 0.66, OnlyFor: [EquipmentType.Driver]);

    // AZ91 magnesium: very light and cheap, but weak, so walls must be thick.
    public static readonly Material Magnesium = new("MG_AZ91", "AZ91 MAGNESIUM", 1.81, 45, 160, 30m,
        [MaterialRole.Body, MaterialRole.Crown], RequiredTech: "MAGNESIUM", WallMm: 1.5, OnlyFor: [EquipmentType.Driver]);

    // Chopped-fibre carbon pressed in a mould: lighter than woven layups and can form curved soles as well as crowns.
    public static readonly Material ForgedCarbon = new("FORGED_CARBON", "FORGED CARBON", 1.45, 55, 400, 260m,
        [MaterialRole.Crown, MaterialRole.Body], RequiredTech: "FORGED_CARBON", WallMm: 0.65, Process: 14m,
        OnlyFor: [EquipmentType.Driver]);

    // 4120 chromium-molybdenum steel: forgeable like carbon steel but much stronger, so faces can be thinner.
    public static readonly Material Chromoly = new("CHROMOLY", "4120 CHROMOLY STEEL", 7.85, 205, 750, 14m,
        [MaterialRole.Body, MaterialRole.Face], RequiredTech: "CHROMOLY", WallMm: 0.85, Feel: 0.9, Process: 4m,
        OnlyFor: [EquipmentType.Irons, EquipmentType.Wedges, EquipmentType.Putter]);

    // Low-carbon steel with a trace of boron: the soft forged feel of 1025 with about 30% more strength.
    public static readonly Material BoronSteel = new("BORON_STEEL", "BORON-INFUSED STEEL", 7.85, 205, 550, 18m,
        [MaterialRole.Body, MaterialRole.Face], RequiredTech: "BORON_STEEL", WallMm: 0.88, Feel: 1.0, Process: 5m,
        OnlyFor: [EquipmentType.Irons, EquipmentType.Wedges]);

    // 8620 cast steel: the cheap, soft-feeling workhorse of cast wedges and irons. No research needed.
    public static readonly Material CastSteel8620 = new("CAST_8620", "8620 CAST STEEL", 7.85, 205, 385, 7m,
        [MaterialRole.Body, MaterialRole.Face], WallMm: 0.9, Feel: 0.8,
        OnlyFor: [EquipmentType.Irons, EquipmentType.Wedges, EquipmentType.Putter]);

    // Beryllium copper: dense, strong and warm-feeling; for heavy putter heads and face inserts.
    public static readonly Material BerylliumCopper = new("BECU", "BERYLLIUM COPPER", 8.25, 128, 1000, 70m,
        [MaterialRole.Body, MaterialRole.Insert], RequiredTech: "BECU", Resilience: 0.76, Feel: 0.85,
        OnlyFor: [EquipmentType.Putter]);

    // Brass: a cheap, moderately dense weight. No research needed.
    public static readonly Material Brass = new("BRASS", "BRASS WEIGHT", 8.50, 100, 300, 8m, [MaterialRole.Weight]);

    // ---- Ball: compression in PGA points, resilience = coefficient of restitution of the layer at driver speed ----
    public static readonly Material SoftCore = new("PBD_SOFT", "SOFT POLYBUTADIENE CORE", 1.13, 0.03, 0, 6m,
        [MaterialRole.Core], Resilience: 0.775, Compression: 65);

    public static readonly Material MediumCore = new("PBD_MED", "MID POLYBUTADIENE CORE", 1.15, 0.05, 0, 6m,
        [MaterialRole.Core], Resilience: 0.790, Compression: 85);

    public static readonly Material FirmCore = new("PBD_FIRM", "FIRM POLYBUTADIENE CORE", 1.18, 0.08, 0, 6m,
        [MaterialRole.Core], Resilience: 0.800, Compression: 100);

    public static readonly Material HighEnergyCore = new("HEC", "HIGH-ENERGY CORE", 1.16, 0.06, 0, 14m,
        [MaterialRole.Core], RequiredTech: "HIGH_ENERGY_CORE", Resilience: 0.807, Compression: 90);

    // Highly neutralised polymer core: the fastest, but firm.
    public static readonly Material HnpCore = new("HNP_CORE", "HNP CORE", 0.98, 0.09, 0, 22m,
        [MaterialRole.Core], RequiredTech: "HNP_CORE", Resilience: 0.815, Compression: 96);

    // Polybutadiene with graphene: stiffer outer core with a soft centre. Nearly as fast as a high-energy core but much softer.
    public static readonly Material GrapheneCore = new("GRAPHENE_CORE", "GRAPHENE-INFUSED CORE", 1.15, 0.05, 0, 20m,
        [MaterialRole.Core], RequiredTech: "GRAPHENE_CORE", Resilience: 0.805, Compression: 76);

    public static readonly Material HnpMantle = new("HNP", "HNP IONOMER MANTLE", 0.96, 0.30, 0, 18m,
        [MaterialRole.Mantle], RequiredTech: "MULTI_LAYER", Resilience: 0.82, Hardness: 62);

    public static readonly Material IonomerCover = new("SURLYN", "IONOMER COVER", 0.95, 0.40, 0, 10m,
        [MaterialRole.Cover], Resilience: 0.80, Hardness: 65);

    public static readonly Material UrethaneCover = new("URETHANE", "CAST URETHANE COVER", 1.10, 0.05, 0, 40m,
        [MaterialRole.Cover], RequiredTech: "URETHANE", Resilience: 0.74, Hardness: 50, Process: 4m);

    // Thermoplastic urethane: injection moulded, so cheaper than cast urethane; between it and ionomer.
    public static readonly Material TpuCover = new("TPU_COVER", "THERMOPLASTIC URETHANE COVER", 1.12, 0.05, 0, 22m,
        [MaterialRole.Cover], RequiredTech: "TPU_COVER", Resilience: 0.77, Hardness: 56, Process: 2m);

    // A soft ionomer blend: distance-ball durability with less click.
    public static readonly Material SoftIonomerCover = new("SOFT_IONOMER", "SOFT IONOMER COVER", 0.95, 0.30, 0, 12m,
        [MaterialRole.Cover], RequiredTech: "SOFT_IONOMER", Resilience: 0.79, Hardness: 59);

    public static IReadOnlyList<Material> All { get; } =
    [
        Steel174, CarbonSteel, CastSteel8620, Titanium64, Aluminium, BetaTitanium, Maraging, Sp700, Ti811, Magnesium,
        CarbonComposite, ForgedCarbon, Chromoly, BoronSteel, BerylliumCopper, Tungsten, Brass,
        PolymerInsert, AluminiumInsert, SoftCore, MediumCore, FirmCore, HighEnergyCore, HnpCore, GrapheneCore, HnpMantle,
        IonomerCover, SoftIonomerCover, TpuCover, UrethaneCover
    ];

    private static readonly Dictionary<string, Material> ById = All.ToDictionary(m => m.Id);

    public static Material Get(string id) =>
        ById.TryGetValue(id, out var material) ? material : throw new ArgumentException($"Unknown material {id}", nameof(id));

    public static Material? Find(string? id) =>
        id is not null && ById.TryGetValue(id, out var material) ? material : null;

    /// <summary>Materials usable in this role, with or without the research they need.</summary>
    public static IReadOnlyList<Material> ForRole(MaterialRole role) => All.Where(m => m.CanBeUsedAs(role)).ToList();

    /// <summary>Materials usable in this role on this kind of product.</summary>
    public static IReadOnlyList<Material> ForRole(MaterialRole role, EquipmentType type) =>
        All.Where(m => m.CanBeUsedAs(role) && m.CanBeUsedIn(type)).ToList();
}
