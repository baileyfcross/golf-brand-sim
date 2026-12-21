using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Design;

/// <summary>
/// Starting designs: what an ordinary tour-standard product looks like. New designs in the lab start from these,
/// and the "tour standard" every other golfer plays is measured from them.
/// </summary>
public static class ReferenceDesigns
{
    public static HeadDesign Driver() => new()
    {
        Outline =
        [
            new(-54, 9), new(-34, 1), new(0, 0), new(34, 1), new(56, 10),
            new(59, 44), new(45, 84), new(13, 105), new(-25, 100), new(-51, 63)
        ],
        Upper = [57, 62, 62, 57, 48, 35, 23],
        Lower = [2, 0, 0, 1, 4, 9, 14],
        Squareness = 2.4,
        BodyMaterial = Materials.Titanium64.Id,
        CrownMaterial = Materials.Titanium64.Id,
        FaceMaterial = Materials.Titanium64.Id,
        FaceThicknessMm = 3.0,
        LoftDeg = 10.5,
        Weights = [new WeightPort(0, 88, 20, Materials.Steel174.Id)]
    };

    public static HeadDesign Irons() => new()
    {
        Outline =
        [
            new(-37, 3), new(-10, 0), new(20, 0), new(36, 4), new(39, 18),
            new(35, 40), new(24, 47), new(-8, 41), new(-34, 33), new(-40, 16)
        ],
        Upper = [27, 22, 17, 12, 9, 8],
        Squareness = 2,
        BodyMaterial = Materials.Steel174.Id,
        FaceMaterial = Materials.Steel174.Id,
        CrownMaterial = Materials.Steel174.Id,
        FaceThicknessMm = 2.8,
        LoftDeg = 33,
        CavityBandMm = 8,
        Weights = []
    };

    public static HeadDesign Wedges() => new()
    {
        Outline =
        [
            new(-35, 3), new(-8, 0), new(22, 0), new(37, 6), new(40, 24),
            new(36, 46), new(24, 55), new(-6, 49), new(-31, 38), new(-38, 17)
        ],
        Upper = [26, 14, 9, 7, 6, 5.5],
        Squareness = 2,
        BodyMaterial = Materials.CarbonSteel.Id,
        FaceMaterial = Materials.CarbonSteel.Id,
        CrownMaterial = Materials.CarbonSteel.Id,
        FaceThicknessMm = 3.2,
        LoftDeg = 56,
        BounceDeg = 10,
        Weights = []
    };

    public static HeadDesign Putter() => new()
    {
        Outline = [new(-50, 0), new(0, 0), new(50, 0), new(52, 9), new(46, 25), new(0, 26), new(-46, 25), new(-52, 9)],
        Upper = [22, 20, 16, 12, 9],
        Squareness = 6,
        BodyMaterial = Materials.Steel174.Id,
        FaceMaterial = Materials.Steel174.Id,
        CrownMaterial = Materials.Steel174.Id,
        InsertMaterial = Materials.None,
        FaceThicknessMm = 0,
        LoftDeg = 3,
        Weights = []
    };

    public static BallDesign Ball() => new()
    {
        CoreMaterial = Materials.MediumCore.Id,
        MantleMaterial = Materials.None,
        CoverMaterial = Materials.IonomerCover.Id,
        CoverThicknessMm = 1.6,
        CoreFillerDensity = 0.02,
        DimpleCount = 332,
        DimpleDepthMm = 0.21
    };

    public static ProductDesign For(EquipmentType type, string name, int week) => type switch
    {
        EquipmentType.Ball => new ProductDesign(Guid.NewGuid(), name, type, null, Ball(), week),
        _ => new ProductDesign(Guid.NewGuid(), name, type, HeadFor(type), null, week)
    };

    public static HeadDesign HeadFor(EquipmentType type) => type switch
    {
        EquipmentType.Driver => Driver(),
        EquipmentType.Irons => Irons(),
        EquipmentType.Wedges => Wedges(),
        EquipmentType.Putter => Putter(),
        _ => throw new ArgumentException("Balls have no head", nameof(type))
    };
}
