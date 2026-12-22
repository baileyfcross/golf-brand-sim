namespace GolfBrandSim.Core.Design;

/// <summary>A built golf ball: mass, inertia, compression, and what its layers do to speed and spin.</summary>
public sealed class BallModel
{
    public required double MassG { get; init; }
    public required double MomentKgM2 { get; init; }
    public required double Compression { get; init; }

    /// <summary>Ball COR relative to the reference two-piece ball (1.0 = same speed off the face).</summary>
    public required double SpeedFactor { get; init; }

    /// <summary>Spin relative to the reference ball on a driver and on a wedge.</summary>
    public required double DriverSpinFactor { get; init; }
    public required double WedgeSpinFactor { get; init; }

    /// <summary>Aerodynamics from the dimple pattern.</summary>
    public required BallAero Aero { get; init; }

    public required Mesh Mesh { get; init; }

    public IReadOnlyList<string> Problems { get; init; } = [];

    private const double ReferenceResilience = 0.790 * 0.85 + 0.80 * 0.15;

    public static BallModel Build(BallDesign d)
    {
        var problems = new List<string>();
        var core = Materials.Get(d.CoreMaterial);
        var mantle = Materials.Find(d.MantleMaterial);
        var cover = Materials.Get(d.CoverMaterial);
        var r = BallDesign.RadiusMm / 10; // cm
        var rCore = d.CoreRadiusMm / 10;
        var rMantle = rCore + (mantle is null ? 0 : d.MantleThicknessMm / 10);
        if (rCore < 1.2) problems.Add("CORE IS TOO SMALL");

        static double Shell(double ro, double ri) => 4.0 / 3 * Math.PI * (ro * ro * ro - ri * ri * ri);
        static double ShellI(double rho, double ro, double ri) => 8 * Math.PI / 15 * rho * (Math.Pow(ro, 5) - Math.Pow(ri, 5));

        var coreDensity = core.Density + d.CoreFillerDensity;
        var mass = Shell(rCore, 0) * coreDensity
                   + (mantle is null ? 0 : Shell(rMantle, rCore) * mantle.Density)
                   + Shell(r, rMantle) * cover.Density;
        var inertia = ShellI(coreDensity, rCore, 0)
                      + (mantle is null ? 0 : ShellI(mantle.Density, rMantle, rCore))
                      + ShellI(cover.Density, r, rMantle); // g*cm2

        // Energy return: volume-weighted resilience of the layers, the core doing most of the work.
        var vCore = Shell(rCore, 0);
        var vMantle = mantle is null ? 0 : Shell(rMantle, rCore);
        var vCover = Shell(r, rMantle);
        var resilience = (vCore * core.Resilience + vMantle * (mantle?.Resilience ?? 0) + vCover * cover.Resilience)
                         / (vCore + vMantle + vCover);
        // Filler stiffens and deadens the core slightly.
        resilience -= d.CoreFillerDensity * 0.05;

        // Spin separation: a soft cover grips wedge faces; a firm mantle under it keeps driver spin down.
        var coverSoftness = (65 - cover.Hardness) / 15.0; // 0 ionomer .. 1 urethane
        var coverThick = d.CoverThicknessMm;
        var wedgeSpin = 0.80 + 0.20 * coverSoftness + 0.06 * coverSoftness * (1 - Math.Clamp(coverThick / 1.2, 0, 1.5));
        var driverSpin = 1.0 + 0.10 * coverSoftness * Math.Clamp(coverThick / 0.8, 0.5, 2)
                         - (mantle is null ? 0 : 0.10 * Math.Clamp(d.MantleThicknessMm / 1.2, 0, 1.5))
                         + (core.Compression - 85) * 0.002;

        var compression = core.Compression + (mantle is null ? 0 : 4) + (cover.Hardness - 60) * 0.3;

        return new BallModel
        {
            MassG = mass,
            MomentKgM2 = inertia * 1e-7,
            Compression = compression,
            SpeedFactor = 1 + (resilience - ReferenceResilience) * 1.2,
            DriverSpinFactor = driverSpin,
            WedgeSpinFactor = wedgeSpin,
            Aero = BallAero.FromDimples(d.DimpleCount, d.DimpleDepthMm, d.Techs.Contains(TechTree.DimpleOptimization)),
            Mesh = BuildMesh(d, mantle is not null),
            Problems = problems
        };
    }

    private static Mesh BuildMesh(BallDesign d, bool hasMantle)
    {
        var mesh = new Mesh();
        mesh.Sphere(new V3(0, 0, 0), BallDesign.RadiusMm, MeshPart.Cover, 16, 28);
        return mesh;
    }
}
