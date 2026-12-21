using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Design;

/// <summary>A weight screwed into the head. Position is in the editor view's coordinates (mm).</summary>
public sealed record WeightPort(double X, double Y, double Grams, string MaterialId);

/// <summary>
/// An editable club head. What the profiles mean depends on <see cref="ProductDesign.Type"/>:
/// <list type="bullet">
/// <item>Driver: <see cref="Outline"/> is the top view (X heel-/toe+, Y face-to-back). <see cref="Upper"/> is crown height
/// and <see cref="Lower"/> sole height (mm above the ground) at evenly spaced stations from face to back.</item>
/// <item>Putter: top view outline; <see cref="Upper"/> is body height from face to back.</item>
/// <item>Irons and wedges: <see cref="Outline"/> is the face view (X heel-/toe+, Y = height). <see cref="Upper"/> is the
/// back thickness at stations from sole to top line.</item>
/// </list>
/// </summary>
public sealed class HeadDesign
{
    public List<Pt> Outline { get; set; } = [];
    public List<double> Upper { get; set; } = [];
    public List<double> Lower { get; set; } = [];

    /// <summary>Cross-section shape: 2 = round, higher = squarer (drivers and putters).</summary>
    public double Squareness { get; set; } = 2.4;

    public string BodyMaterial { get; set; } = Materials.Titanium64.Id;
    public string FaceMaterial { get; set; } = Materials.Titanium64.Id;
    public string CrownMaterial { get; set; } = Materials.Titanium64.Id;
    public string InsertMaterial { get; set; } = Materials.None;

    public double FaceThicknessMm { get; set; } = 3.0;
    public double LoftDeg { get; set; } = 10.5;

    /// <summary>Irons: width of the solid perimeter around the cavity (0 = solid muscle back). Putters: milled pocket.</summary>
    public double CavityBandMm { get; set; }

    /// <summary>Wedges: sole bounce angle.</summary>
    public double BounceDeg { get; set; } = 10;

    public List<WeightPort> Weights { get; set; } = [];

    /// <summary>
    /// Woods and putters: the two outline points the face runs between (-1 = not marked, the lowest edge in the
    /// view is the face). See <see cref="FaceFrame"/>.
    /// </summary>
    public int FaceStart { get; set; } = -1;
    public int FaceEnd { get; set; } = -1;

    /// <summary>Researched techniques applied to this head (see <see cref="TechTree"/>).</summary>
    public HashSet<string> Techs { get; set; } = [];

    public HeadDesign Clone() => new()
    {
        Outline = Outline.ToList(),
        Upper = Upper.ToList(),
        Lower = Lower.ToList(),
        Squareness = Squareness,
        BodyMaterial = BodyMaterial,
        FaceMaterial = FaceMaterial,
        CrownMaterial = CrownMaterial,
        InsertMaterial = InsertMaterial,
        FaceThicknessMm = FaceThicknessMm,
        LoftDeg = LoftDeg,
        CavityBandMm = CavityBandMm,
        BounceDeg = BounceDeg,
        Weights = Weights.ToList(),
        FaceStart = FaceStart,
        FaceEnd = FaceEnd,
        Techs = Techs.ToHashSet()
    };

    /// <summary>Makes this head match <paramref name="other"/> (the editor's undo restores a snapshot this way).</summary>
    public void CopyFrom(HeadDesign other)
    {
        var copy = other.Clone();
        Outline = copy.Outline;
        Upper = copy.Upper;
        Lower = copy.Lower;
        Squareness = copy.Squareness;
        BodyMaterial = copy.BodyMaterial;
        FaceMaterial = copy.FaceMaterial;
        CrownMaterial = copy.CrownMaterial;
        InsertMaterial = copy.InsertMaterial;
        FaceThicknessMm = copy.FaceThicknessMm;
        LoftDeg = copy.LoftDeg;
        CavityBandMm = copy.CavityBandMm;
        BounceDeg = copy.BounceDeg;
        Weights = copy.Weights;
        FaceStart = copy.FaceStart;
        FaceEnd = copy.FaceEnd;
        Techs = copy.Techs;
    }
}

/// <summary>An editable golf ball: three layers and a dimple pattern. Diameter is fixed at the 42.67 mm minimum.</summary>
public sealed class BallDesign
{
    public const double RadiusMm = 21.335;

    public string CoreMaterial { get; set; } = Materials.MediumCore.Id;
    public string MantleMaterial { get; set; } = Materials.None;
    public string CoverMaterial { get; set; } = Materials.IonomerCover.Id;

    public double MantleThicknessMm { get; set; }
    public double CoverThicknessMm { get; set; } = 1.6;

    /// <summary>Extra core density from filler (zinc oxide / tungsten powder), g/cm3. Used to trim the ball's weight.</summary>
    public double CoreFillerDensity { get; set; } = 0.02;

    public int DimpleCount { get; set; } = 332;
    public double DimpleDepthMm { get; set; } = 0.21;

    public HashSet<string> Techs { get; set; } = [];

    public double CoreRadiusMm => RadiusMm - CoverThicknessMm - (MantleMaterial == Materials.None ? 0 : MantleThicknessMm);

    public BallDesign Clone() => new()
    {
        CoreMaterial = CoreMaterial,
        MantleMaterial = MantleMaterial,
        CoverMaterial = CoverMaterial,
        MantleThicknessMm = MantleThicknessMm,
        CoverThicknessMm = CoverThicknessMm,
        CoreFillerDensity = CoreFillerDensity,
        DimpleCount = DimpleCount,
        DimpleDepthMm = DimpleDepthMm,
        Techs = Techs.ToHashSet()
    };
}

/// <summary>A design saved in the lab. A product is launched from a design.</summary>
public sealed class ProductDesign
{
    public ProductDesign(Guid id, string name, EquipmentType type, HeadDesign? head, BallDesign? ball, int createdWeek)
    {
        Id = id;
        Name = name;
        Type = type;
        Head = head;
        Ball = ball;
        CreatedWeek = createdWeek;
    }

    public Guid Id { get; }
    public string Name { get; set; }
    public EquipmentType Type { get; }
    public HeadDesign? Head { get; }
    public BallDesign? Ball { get; }
    public int CreatedWeek { get; }

    /// <summary>The skin it wears (null = stock).</summary>
    public string? SkinId { get; set; }

    public ProductDesign Copy(string name, int week) =>
        new(Guid.NewGuid(), name, Type, Head?.Clone(), Ball?.Clone(), week) { SkinId = SkinId };
}
