using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Enums;
using Xunit;

namespace GolfBrandSim.Tests;

public sealed class WeightAndShapeTests
{
    private static HeadDesign DriverWith(params WeightPort[] weights)
    {
        var head = ReferenceDesigns.Driver();
        head.Weights = weights.ToList();
        return head;
    }

    private static HeadModel Build(HeadDesign head) => HeadBuilder.Build(EquipmentType.Driver, head);

    private static IReadOnlyList<Pt> Outline(HeadDesign head) => Curves.SampleClosed(head.Outline, WeightPlacement.OutlineSamples);

    [Fact]
    public void Arrange_PullsAWeightDraggedOutsideBackInsideTheHead()
    {
        var head = DriverWith(new WeightPort(0, 130, 20, Materials.Steel174.Id));

        WeightPlacement.Arrange(head);

        var w = head.Weights[0];
        var p = new Pt(w.X, w.Y);
        Assert.True(Curves.Contains(Outline(head), p));
        Assert.True(Curves.DistanceToEdge(Outline(head), p) >= WeightPlacement.MarginMm(w) - 0.2);
    }

    [Fact]
    public void Arrange_FollowsTheOutlineWhenTheHeadIsReshaped()
    {
        var head = DriverWith(new WeightPort(0, 95, 10, Materials.Steel174.Id));

        // Pull the back of the head in by 30 mm: the weight that was near the back must come with it.
        head.Outline = head.Outline.Select(p => p.Y > 60 ? p with { Y = p.Y - 30 } : p).ToList();
        WeightPlacement.Arrange(head);

        Assert.True(Curves.Contains(Outline(head), new Pt(head.Weights[0].X, head.Weights[0].Y)));
    }

    [Fact]
    public void Arrange_SpreadsWeightsPlacedOnTheSameSpot()
    {
        var head = DriverWith(
            new WeightPort(0, 60, 10, Materials.Steel174.Id),
            new WeightPort(0, 60, 10, Materials.Steel174.Id),
            new WeightPort(0, 60, 10, Materials.Steel174.Id));

        WeightPlacement.Arrange(head);

        Assert.False(WeightPlacement.Overlapping(head));
        Assert.All(head.Weights, w => Assert.True(Curves.Contains(Outline(head), new Pt(w.X, w.Y))));
    }

    [Fact]
    public void AWeightOutsideTheHeadGivesNoMoreMoiThanOneOnTheEdge()
    {
        // Older saves could hold a weight outside the shell. Its mass is counted where it can really sit.
        var outside = Build(DriverWith(new WeightPort(0, 160, 30, Materials.Tungsten.Id)));
        var placed = DriverWith(new WeightPort(0, 160, 30, Materials.Tungsten.Id));
        WeightPlacement.Arrange(placed);
        var inside = Build(placed);

        // Same within rounding (the editor stores positions to 0.1 mm).
        Assert.InRange(outside.Mass.IzzGcm2 / inside.Mass.IzzGcm2, 0.995, 1.005);
        Assert.True(outside.Mass.CgY < 105, "CG cannot be behind the back of the head");
    }

    [Fact]
    public void MovingAWeightBack_MovesTheCgBackAndRaisesMoi()
    {
        var forward = Build(DriverWith(new WeightPort(0, 25, 20, Materials.Steel174.Id)));
        var back = Build(DriverWith(new WeightPort(0, 85, 20, Materials.Steel174.Id)));

        Assert.True(back.CgDepthMm > forward.CgDepthMm + 3);
        Assert.True(back.Mass.IzzGcm2 > forward.Mass.IzzGcm2);
    }

    [Fact]
    public void MovingAWeightToTheToe_MovesTheCgTowardsTheToe()
    {
        var heel = Build(DriverWith(new WeightPort(-35, 50, 20, Materials.Steel174.Id)));
        var toe = Build(DriverWith(new WeightPort(35, 50, 20, Materials.Steel174.Id)));

        Assert.True(toe.Mass.CgX > heel.Mass.CgX + 3);
    }

    [Fact]
    public void HeavierAndExtraWeights_AddExactlyTheirMass()
    {
        var one = Build(DriverWith(new WeightPort(0, 80, 10, Materials.Steel174.Id)));
        var heavier = Build(DriverWith(new WeightPort(0, 80, 25, Materials.Steel174.Id)));
        var two = Build(DriverWith(new WeightPort(0, 80, 10, Materials.Steel174.Id), new WeightPort(30, 60, 10, Materials.Steel174.Id)));

        Assert.Equal(15, heavier.Mass.MassG - one.Mass.MassG, 3);
        Assert.Equal(12, two.Mass.MassG - one.Mass.MassG, 3); // 10 g plus a 2 g welded port
    }

    [Fact]
    public void HeavyWeights_SlowTheClubAndTheSameDesignAlwaysTestsTheSame()
    {
        var light = ReferenceDesigns.For(EquipmentType.Driver, "LIGHT", 1);
        light.Head!.Weights = [new WeightPort(0, 80, 5, Materials.Steel174.Id)];
        var heavy = light.Copy("HEAVY", 1);
        heavy.Head!.Weights = [new WeightPort(-30, 70, 40, Materials.Tungsten.Id), new WeightPort(30, 70, 40, Materials.Tungsten.Id)];

        var lightReport = DesignEvaluator.Evaluate(light);
        var heavyReport = DesignEvaluator.Evaluate(heavy);

        Assert.Contains(heavyReport.Warnings, w => w.Contains("HEAVY"));
        // "CLUB / BALL SPEED": the club speed is the first number.
        static double ClubSpeed(DesignReport r) => double.Parse(r.Tour[0].Value.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(ClubSpeed(heavyReport) < ClubSpeed(lightReport), $"{heavyReport.Tour[0].Value} vs {lightReport.Tour[0].Value}");
        Assert.Equal(lightReport.Values["TourTotal"], DesignEvaluator.Evaluate(light).Values["TourTotal"]);
    }

    [Fact]
    public void Smooth_RoundsOffASharpCornerWithoutShrinkingTheHead()
    {
        var head = ReferenceDesigns.Driver();
        head.Outline[6] = new Pt(70, 110); // drag one point far out: a sharp spike
        var before = head.Outline;

        var after = ShapeTools.Smooth(before);

        Assert.True(ShapeTools.Sharpness(after) < ShapeTools.Sharpness(before));
        var areaBefore = Curves.Area(Curves.SampleClosed(before, 10));
        var areaAfter = Curves.Area(Curves.SampleClosed(after, 10));
        Assert.InRange(areaAfter / areaBefore, 0.93, 1.03);
    }

    [Fact]
    public void EvenSpacing_KeepsThePointCountAndEqualisesGaps()
    {
        var head = ReferenceDesigns.Driver();
        head.Outline[2] = new Pt(-30, 1.2); // bunch two points together
        var spaced = ShapeTools.EvenSpacing(head.Outline);

        Assert.Equal(head.Outline.Count, spaced.Count);
        double Spread(IReadOnlyList<Pt> pts)
        {
            var gaps = pts.Select((p, i) => Math.Sqrt(Math.Pow(pts[(i + 1) % pts.Count].X - p.X, 2) + Math.Pow(pts[(i + 1) % pts.Count].Y - p.Y, 2))).ToList();
            return gaps.Max() / gaps.Min();
        }

        Assert.True(Spread(spaced) < Spread(head.Outline));
        Assert.True(Spread(spaced) < 1.6);
    }

    [Fact]
    public void AddAndRemovePoint_ChangeTheCountWithinLimits()
    {
        var outline = ReferenceDesigns.Driver().Outline;

        Assert.Equal(outline.Count + 1, ShapeTools.AddPoint(outline).Count);
        Assert.Equal(outline.Count - 1, ShapeTools.RemovePoint(outline).Count);

        var minimal = outline.Take(ShapeTools.MinPoints).ToList();
        Assert.Equal(ShapeTools.MinPoints, ShapeTools.RemovePoint(minimal).Count);
    }

    [Fact]
    public void CopyFrom_RestoresAnEarlierSnapshot()
    {
        var head = ReferenceDesigns.Driver();
        var snapshot = head.Clone();

        head.Outline = ShapeTools.Smooth(head.Outline);
        head.Weights.Add(new WeightPort(20, 40, 12, Materials.Tungsten.Id));
        head.CopyFrom(snapshot);

        Assert.Equal(snapshot.Outline, head.Outline);
        Assert.Equal(snapshot.Weights, head.Weights);
    }
}
