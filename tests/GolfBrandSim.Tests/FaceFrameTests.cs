using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Enums;
using Xunit;

namespace GolfBrandSim.Tests;

public sealed class FaceFrameTests
{
    private static HeadModel Build(HeadDesign head, EquipmentType type = EquipmentType.Driver) => HeadBuilder.Build(type, head);

    [Fact]
    public void UnmarkedHead_KeepsTheFrontEdgeAsTheFace()
    {
        var head = ReferenceDesigns.Driver();
        var frame = FaceFrame.For(head);
        var minY = Curves.SampleClosed(head.Outline, 10).Min(p => p.Y);

        Assert.False(frame.Designated);
        Assert.Equal(new Pt(12, 40 - minY), frame.ToModel(new Pt(12, 40)));
    }

    [Fact]
    public void MarkingTheFrontPoints_GivesAFaceAsWideAsTheMarks()
    {
        var head = ReferenceDesigns.Driver();
        head.FaceStart = 1; // (-34, 1)
        head.FaceEnd = 3;   // (34, 1)

        var model = Build(head);

        Assert.True(model.Frame!.Designated);
        Assert.Equal(68, model.Frame.FaceWidth, 1);
        Assert.Equal(68 * 0.92, model.FaceWidthMm, 1);
        Assert.Empty(model.Problems);
    }

    [Fact]
    public void MarkingTheToeSide_TurnsTheHeadToFaceThatWay()
    {
        var head = ReferenceDesigns.Driver();
        var front = Build(head);
        head.FaceStart = 4; // (56, 10)
        head.FaceEnd = 6;   // (45, 84)

        var turned = Build(head);

        // What was heel-to-toe is now face-to-back, and the face spans the marked side.
        Assert.InRange(turned.DepthMm, front.WidthMm - 8, front.WidthMm + 8);
        var chord = Math.Sqrt(Math.Pow(56 - 45, 2) + Math.Pow(10 - 84, 2));
        Assert.Equal(chord, turned.Frame!.FaceWidth, 1);
    }

    [Fact]
    public void TheOrderTheEndsAreClicked_DoesNotMatter()
    {
        var a = ReferenceDesigns.Driver();
        a.FaceStart = 4;
        a.FaceEnd = 6;
        var b = ReferenceDesigns.Driver();
        b.FaceStart = 6;
        b.FaceEnd = 4;

        Assert.Equal(Build(a).Mass.IzzGcm2, Build(b).Mass.IzzGcm2, 3);
        Assert.Equal(Build(a).CgDepthMm, Build(b).CgDepthMm, 3);
    }

    [Fact]
    public void ToDesign_UndoesToModel()
    {
        var head = ReferenceDesigns.Driver();
        head.FaceStart = 4;
        head.FaceEnd = 6;
        var frame = FaceFrame.For(head);

        var p = new Pt(17.5, 63.25);
        var back = frame.ToDesign(frame.ToModel(p));

        Assert.Equal(p.X, back.X, 6);
        Assert.Equal(p.Y, back.Y, 6);
    }

    [Fact]
    public void TheMeshShowsTheFaceOnlyBetweenTheMarks()
    {
        var head = ReferenceDesigns.Driver();
        head.FaceStart = 1;
        head.FaceEnd = 3;

        var model = Build(head);
        var face = model.Mesh.Triangles.Where(t => t.Part == MeshPart.Face).ToList();

        Assert.NotEmpty(face);
        // Shell quads are coloured whole (a clean edge), so a triangle of an edge quad can reach a little past a mark,
        // but never further than one strip of the mesh, and nearly all of the face lies between the marks.
        // Plain numbers only: V3's generated ToString recurses, so never let xUnit print a triangle.
        var frame = model.Frame!;
        var centres = face.Select(t => (t.A.X + t.B.X + t.C.X) / 3).ToList();
        var far = centres.Where(x => x < frame.FaceMinX - 5 || x > frame.FaceMaxX + 5).Select(x => x.ToString("0.0")).ToList();
        var inside = centres.Count(x => x >= frame.FaceMinX && x <= frame.FaceMaxX);
        Assert.True(far.Count == 0, $"face {frame.FaceMinX:0.0}..{frame.FaceMaxX:0.0}, triangles at {string.Join(", ", far.Take(8))}");
        Assert.True(inside >= centres.Count * 0.9, $"{inside} of {centres.Count} face triangles between the marks");
    }

    [Fact]
    public void AFaceSetBackBehindTheRestOfTheHead_IsFlagged()
    {
        var head = ReferenceDesigns.Driver();
        head.Outline = [new(-50, 0), new(-30, 0), new(-18, 14), new(18, 14), new(30, 0), new(50, 0), new(50, 100), new(-50, 100)];
        head.FaceStart = 2;
        head.FaceEnd = 3;

        Assert.Contains("PART OF THE HEAD STICKS OUT IN FRONT OF THE FACE", Build(head).Problems);
    }

    [Fact]
    public void WeightsSitInTheSoleNotBelowIt()
    {
        var head = ReferenceDesigns.Driver(); // one 20 g weight near the back
        var model = Build(head);

        var weight = model.Mesh.Triangles.Where(t => t.Part == MeshPart.Weight).ToList();
        var bottom = weight.Min(t => Math.Min(t.A.Z, Math.Min(t.B.Z, t.C.Z)));
        var y = weight.Average(t => t.A.Y);
        var sole = Curves.SampleProfile(head.Lower, y / model.DepthMm);

        Assert.True(bottom >= sole, $"weight bottom {bottom:0.0} is below the sole {sole:0.0}");
    }

    [Fact]
    public void PutterFace_CanBeMarkedToo()
    {
        var design = ReferenceDesigns.For(EquipmentType.Putter, "P", 1);
        var head = design.Head!;
        var count = head.Outline.Count;
        head.FaceStart = 0;
        head.FaceEnd = count / 2;

        var model = Build(head, EquipmentType.Putter);

        Assert.True(model.Frame!.Designated);
        Assert.True(model.FaceWidthMm > 0);
    }

    [Fact]
    public void EvenSpacingWithAnchors_LeavesTheFaceEndsExactlyInPlace()
    {
        var outline = ReferenceDesigns.Driver().Outline;
        outline[2] = new Pt(-30, 1.2); // bunched

        var spaced = ShapeTools.EvenSpacing(outline, [1, 3]);

        Assert.Equal(outline[1], spaced[1]);
        Assert.Equal(outline[3], spaced[3]);
        Assert.Equal(outline.Count, spaced.Count);
        Assert.NotEqual(outline[2], spaced[2]);
    }

    [Fact]
    public void RemovePoint_NeverRemovesAFaceEnd()
    {
        var outline = ReferenceDesigns.Driver().Outline;
        int[] keep = [0, 1, 2, 3, 4, 5, 6, 7];

        var result = ShapeTools.RemovePoint(outline, keep, out var removed);

        Assert.True(removed is 8 or 9);
        Assert.Equal(outline.Count - 1, result.Count);
    }
}
