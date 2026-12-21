namespace GolfBrandSim.Core.Design;

/// <summary>
/// Where the face of a wood or putter is, and how the top-view outline (as drawn in the editor) turns into head
/// coordinates: face at Y = 0 looking down -Y, heel at -X, toe at +X.
/// <para>
/// When the designer has marked the face (<see cref="HeadDesign.FaceStart"/> and <see cref="HeadDesign.FaceEnd"/>),
/// the head is turned so the stretch of outline between those two points faces the target, and the face is as wide as
/// the gap between them. Unmarked designs keep the original rule: the edge lowest in the view is the face.
/// </para>
/// </summary>
public sealed class FaceFrame
{
    private readonly double _cos;
    private readonly double _sin;
    private readonly Pt _pivot;
    private readonly double _shift;

    private FaceFrame(double angle, Pt pivot, double shift)
    {
        _cos = Math.Cos(angle);
        _sin = Math.Sin(angle);
        _pivot = pivot;
        _shift = shift;
    }

    /// <summary>True when the designer marked the face; false for the automatic front edge.</summary>
    public bool Designated { get; private init; }

    /// <summary>The outline in head coordinates (front of the head at Y = 0).</summary>
    public IReadOnlyList<Pt> Outline { get; private init; } = [];

    /// <summary>The face's heel and toe ends across the head (head X).</summary>
    public double FaceMinX { get; private init; }
    public double FaceMaxX { get; private init; }

    /// <summary>How far back from the front the face surface reaches (head Y); everything in front of this, between the ends, is face.</summary>
    public double FaceBackY { get; private init; }

    /// <summary>The face's stretch of the outline, in editor coordinates (for drawing it).</summary>
    public IReadOnlyList<Pt> FaceArc { get; private init; } = [];

    /// <summary>Part of the head reaches further forward than the face (it would hit the ball first).</summary>
    public bool SticksOutInFront { get; private init; }

    public double Depth => Outline.Count == 0 ? 0 : Outline.Max(p => p.Y);

    public double FaceWidth => FaceMaxX - FaceMinX;

    /// <summary>Editor coordinates to head coordinates.</summary>
    public Pt ToModel(Pt p)
    {
        var dx = p.X - _pivot.X;
        var dy = p.Y - _pivot.Y;
        return new Pt(_pivot.X + dx * _cos - dy * _sin, _pivot.Y + dx * _sin + dy * _cos - _shift);
    }

    /// <summary>Head coordinates back to editor coordinates (to draw the CG in the view).</summary>
    public Pt ToDesign(Pt p)
    {
        var dx = p.X - _pivot.X;
        var dy = p.Y + _shift - _pivot.Y;
        return new Pt(_pivot.X + dx * _cos + dy * _sin, _pivot.Y - dx * _sin + dy * _cos);
    }

    /// <summary>True when both face marks point at real, different outline points.</summary>
    public static bool HasMarkedFace(HeadDesign head) =>
        head.FaceStart >= 0 && head.FaceEnd >= 0 && head.FaceStart != head.FaceEnd &&
        head.FaceStart < head.Outline.Count && head.FaceEnd < head.Outline.Count;

    public static FaceFrame For(HeadDesign head, int samples = 10)
    {
        var drawn = Curves.SampleClosed(head.Outline, samples);
        if (drawn.Count < 3)
            return new FaceFrame(0, new Pt(0, 0), 0) { Outline = drawn };

        return HasMarkedFace(head) ? Marked(head, drawn, samples) : Automatic(drawn);
    }

    /// <summary>The original rule: the lowest edge in the view is the face, measured a little behind the front.</summary>
    private static FaceFrame Automatic(List<Pt> drawn)
    {
        var minY = drawn.Min(p => p.Y);
        var frame = new FaceFrame(0, new Pt(0, 0), minY);
        var outline = drawn.Select(frame.ToModel).ToList();
        var depth = outline.Max(p => p.Y);
        var band = Math.Min(8, depth / 4);
        var (minX, _, maxX, _) = Curves.Bounds(outline);
        var span = Curves.SpanAt(outline, band) ?? (minX, maxX);
        var arc = drawn.Where(p => p.Y - minY <= band && p.X >= span.Min - 1 && p.X <= span.Max + 1).ToList();

        return new FaceFrame(0, new Pt(0, 0), minY)
        {
            Designated = false,
            Outline = outline,
            FaceMinX = span.Min,
            FaceMaxX = span.Max,
            FaceBackY = band,
            FaceArc = arc
        };
    }

    private static FaceFrame Marked(HeadDesign head, List<Pt> drawn, int samples)
    {
        var a = head.Outline[head.FaceStart];
        var b = head.Outline[head.FaceEnd];
        var pivot = new Pt((a.X + b.X) / 2, (a.Y + b.Y) / 2);

        // Turn the head so the line between the marks runs heel to toe, with the rest of the head behind it.
        var angle = -Math.Atan2(b.Y - a.Y, b.X - a.X);
        var trial = new FaceFrame(angle, pivot, 0);
        var centre = trial.ToModel(WeightPlacement.Centroid(drawn));
        if (centre.Y < pivot.Y)
            angle += Math.PI;

        var turned = new FaceFrame(angle, pivot, 0);
        var rotated = drawn.Select(turned.ToModel).ToList();

        // Of the two stretches of outline between the marks, the face is the one at the front.
        var n = drawn.Count;
        var arcOne = Stretch(head.FaceStart * samples, head.FaceEnd * samples, n);
        var arcTwo = Stretch(head.FaceEnd * samples, head.FaceStart * samples, n);
        var faceIndices = arcOne.Average(i => rotated[i].Y) <= arcTwo.Average(i => rotated[i].Y) ? arcOne : arcTwo;
        var faceSet = faceIndices.ToHashSet();

        var front = rotated.Min(p => p.Y);
        var frame = new FaceFrame(angle, pivot, front);
        var outline = rotated.Select(p => new Pt(p.X, p.Y - front)).ToList();
        var ends = new[] { frame.ToModel(a), frame.ToModel(b) };
        var faceFront = faceIndices.Min(i => outline[i].Y);
        var restFront = Enumerable.Range(0, n).Where(i => !faceSet.Contains(i)).Select(i => outline[i].Y).DefaultIfEmpty(double.MaxValue).Min();

        return new FaceFrame(angle, pivot, front)
        {
            Designated = true,
            Outline = outline,
            FaceMinX = ends.Min(p => p.X),
            FaceMaxX = ends.Max(p => p.X),
            // The face reaches back to its ends (a curved face bulges forward of them), plus a little for the edge radius,
            // and at least as deep as an unmarked face so a flat face still shows as a clean band in the preview.
            FaceBackY = Math.Max(faceIndices.Max(i => outline[i].Y) + 1.5, Math.Min(8, outline.Max(p => p.Y) / 4)),
            FaceArc = faceIndices.Select(i => drawn[i]).ToList(),
            SticksOutInFront = restFront < faceFront - 2
        };
    }

    /// <summary>Sample indices from one point to another going forwards round the closed outline, both ends included.</summary>
    private static List<int> Stretch(int from, int to, int count)
    {
        var result = new List<int>();
        for (var i = from; ; i = (i + 1) % count)
        {
            result.Add(i);
            if (i == to) break;
        }

        return result;
    }
}
