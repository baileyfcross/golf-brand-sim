namespace GolfBrandSim.Core.Design;

/// <summary>
/// Keeps weight ports where they can physically go: inside the head's outline, clear of its wall, and not on top of
/// each other. Positions are in the editor's coordinates (the same ones <see cref="WeightPort"/> stores).
/// </summary>
public static class WeightPlacement
{
    /// <summary>Wall material between a port and the outside of the head.</summary>
    public const double WallMm = 1.5;

    /// <summary>How finely the outline is sampled when checking ports (matches the editor's drawing).</summary>
    public const int OutlineSamples = 10;

    /// <summary>Edge length of the weight as modelled (a cube of its own volume, plus a little for the port).</summary>
    public static double SizeMm(WeightPort weight)
    {
        var material = Materials.Find(weight.MaterialId) ?? Materials.Steel174;
        return Math.Max(4, Math.Cbrt(weight.Grams / material.Density * 1000) * 1.1);
    }

    /// <summary>How far the weight's centre must stay from the outline.</summary>
    public static double MarginMm(WeightPort weight) => SizeMm(weight) / 2 + WallMm;

    /// <summary>The closest spot to <paramref name="p"/> where something needing <paramref name="margin"/> fits inside the polygon.</summary>
    public static Pt KeepInside(IReadOnlyList<Pt> polygon, Pt p, double margin)
    {
        if (polygon.Count < 3 || Fits(polygon, p, margin))
            return p;

        // Walk in from the nearest point of the outline towards the middle of the head until the weight fits.
        var centre = Centroid(polygon);
        var edge = NearestOnEdge(polygon, p);
        const int steps = 200;
        for (var i = 1; i <= steps; i++)
        {
            var t = i / (double)steps;
            var candidate = new Pt(edge.X + (centre.X - edge.X) * t, edge.Y + (centre.Y - edge.Y) * t);
            if (Fits(polygon, candidate, margin))
                return candidate;
        }

        return centre;
    }

    /// <summary>
    /// Moves every weight inside the outline and pushes overlapping weights apart. Called after any edit, so a
    /// weight can never end up outside the head, whether it was dragged there or the outline moved under it.
    /// </summary>
    public static void Arrange(HeadDesign head)
    {
        if (head.Weights.Count == 0 || head.Outline.Count < 3)
            return;

        var polygon = Curves.SampleClosed(head.Outline, OutlineSamples);
        var points = head.Weights.Select(w => new Pt(w.X, w.Y)).ToArray();
        var margins = head.Weights.Select(MarginMm).ToArray();
        var radii = head.Weights.Select(w => SizeMm(w) / 2).ToArray();

        for (var pass = 0; pass < 12; pass++)
        {
            for (var i = 0; i < points.Length; i++)
                points[i] = KeepInside(polygon, points[i], margins[i]);

            var moved = false;
            for (var i = 0; i < points.Length; i++)
            for (var j = i + 1; j < points.Length; j++)
            {
                var dx = points[j].X - points[i].X;
                var dy = points[j].Y - points[i].Y;
                var distance = Math.Sqrt(dx * dx + dy * dy);
                var overlap = radii[i] + radii[j] + 0.5 - distance;
                if (overlap <= 0.01) continue;

                // Two ports on the same spot: split them heel and toe.
                if (distance < 1e-6) (dx, dy, distance) = (1, 0, 1);
                var push = overlap / 2 / distance;
                points[i] = new Pt(points[i].X - dx * push, points[i].Y - dy * push);
                points[j] = new Pt(points[j].X + dx * push, points[j].Y + dy * push);
                moved = true;
            }

            if (!moved) break;
        }

        // Inside the head wins over spacing if the head is too crowded to fit them all apart.
        for (var i = 0; i < points.Length; i++)
        {
            var p = KeepInside(polygon, points[i], margins[i]);
            head.Weights[i] = head.Weights[i] with { X = Math.Round(p.X, 1), Y = Math.Round(p.Y, 1) };
        }
    }

    /// <summary>True when some weights still overlap (there wasn't room to space them out).</summary>
    public static bool Overlapping(HeadDesign head)
    {
        var w = head.Weights;
        for (var i = 0; i < w.Count; i++)
        for (var j = i + 1; j < w.Count; j++)
        {
            var distance = Math.Sqrt(Math.Pow(w[i].X - w[j].X, 2) + Math.Pow(w[i].Y - w[j].Y, 2));
            if (distance < (SizeMm(w[i]) + SizeMm(w[j])) / 2 - 1)
                return true;
        }

        return false;
    }

    private static bool Fits(IReadOnlyList<Pt> polygon, Pt p, double margin) =>
        Curves.Contains(polygon, p) && Curves.DistanceToEdge(polygon, p) >= margin - 0.05;

    private static Pt NearestOnEdge(IReadOnlyList<Pt> polygon, Pt p)
    {
        var best = polygon[0];
        var bestDistance = double.MaxValue;
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var lengthSq = dx * dx + dy * dy;
            var t = lengthSq > 0 ? Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lengthSq, 0, 1) : 0;
            var q = new Pt(a.X + t * dx, a.Y + t * dy);
            var distance = Math.Pow(q.X - p.X, 2) + Math.Pow(q.Y - p.Y, 2);
            if (distance < bestDistance)
                (best, bestDistance) = (q, distance);
        }

        return best;
    }

    /// <summary>The polygon's centre of area.</summary>
    public static Pt Centroid(IReadOnlyList<Pt> polygon)
    {
        double area = 0, cx = 0, cy = 0;
        for (var i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            var cross = a.X * b.Y - b.X * a.Y;
            area += cross;
            cx += (a.X + b.X) * cross;
            cy += (a.Y + b.Y) * cross;
        }

        if (Math.Abs(area) < 1e-9)
            return new Pt(polygon.Average(p => p.X), polygon.Average(p => p.Y));

        return new Pt(cx / (3 * area), cy / (3 * area));
    }
}

/// <summary>Tools for tidying a hand-drawn outline or profile so it reads as a smooth, made object.</summary>
public static class ShapeTools
{
    public const int MinPoints = 5;
    public const int MaxPoints = 24;

    /// <summary>
    /// Rounds off sharp corners without shrinking the shape (Taubin smoothing: a pull towards the neighbours,
    /// then a slightly larger push back out).
    /// </summary>
    public static List<Pt> Smooth(IReadOnlyList<Pt> points)
    {
        var n = points.Count;
        if (n < 3)
            return points.ToList();

        var result = points.ToList();
        foreach (var factor in new[] { 0.5, -0.53, 0.5, -0.53 })
        {
            var current = result.ToArray();
            for (var i = 0; i < n; i++)
            {
                var prev = current[(i - 1 + n) % n];
                var next = current[(i + 1) % n];
                var p = current[i];
                result[i] = new Pt(
                    Math.Round(p.X + factor * ((prev.X + next.X) / 2 - p.X), 1),
                    Math.Round(p.Y + factor * ((prev.Y + next.Y) / 2 - p.Y), 1));
            }
        }

        return result;
    }

    /// <summary>The same smoothing for an open profile (crown, sole, thickness). Its two ends stay put.</summary>
    public static List<double> SmoothProfile(IReadOnlyList<double> stations)
    {
        var n = stations.Count;
        var result = stations.ToList();
        if (n < 3)
            return result;

        foreach (var factor in new[] { 0.5, -0.53 })
        {
            var current = result.ToArray();
            for (var i = 1; i < n - 1; i++)
                result[i] = Math.Round(current[i] + factor * ((current[i - 1] + current[i + 1]) / 2 - current[i]), 1);
        }

        return result;
    }

    /// <summary>Re-spaces the points evenly along the curve, which removes kinks from points bunched together.</summary>
    public static List<Pt> EvenSpacing(IReadOnlyList<Pt> control) => Resample(control, control.Count);

    /// <summary>
    /// Re-spaces the points evenly along the curve while the <paramref name="anchors"/> (e.g. the face's ends) stay
    /// exactly where they are: the points between each pair of anchors are spread out along that stretch.
    /// </summary>
    public static List<Pt> EvenSpacing(IReadOnlyList<Pt> control, IEnumerable<int> anchors)
    {
        var n = control.Count;
        var fixedPoints = anchors.Where(i => i >= 0 && i < n).Distinct().Order().ToList();
        if (n < 3 || fixedPoints.Count == 0)
            return EvenSpacing(control);

        const int perSegment = 24;
        var curve = Curves.SampleClosed(control, perSegment);
        var result = control.ToList();
        for (var k = 0; k < fixedPoints.Count; k++)
        {
            var from = fixedPoints[k];
            var to = fixedPoints[(k + 1) % fixedPoints.Count];
            var gap = (to - from + n) % n;
            if (gap == 0) gap = n; // one anchor: the stretch is the whole way round
            if (gap < 2) continue;

            // Sample the stretch, then place the in-between points at equal distances along it.
            var samples = new List<Pt>();
            for (var s = 0; s <= gap * perSegment; s++)
                samples.Add(curve[(from * perSegment + s) % curve.Count]);
            var lengths = new double[samples.Count];
            for (var s = 1; s < samples.Count; s++)
                lengths[s] = lengths[s - 1] + Distance(samples[s - 1], samples[s]);

            for (var m = 1; m < gap; m++)
            {
                var target = lengths[^1] * m / gap;
                var s = Array.FindIndex(lengths, l => l >= target);
                var a = samples[Math.Max(0, s - 1)];
                var b = samples[s];
                var span = lengths[s] - lengths[Math.Max(0, s - 1)];
                var t = span > 0 ? (target - lengths[Math.Max(0, s - 1)]) / span : 0;
                result[(from + m) % n] = new Pt(Math.Round(a.X + (b.X - a.X) * t, 1), Math.Round(a.Y + (b.Y - a.Y) * t, 1));
            }
        }

        return result;
    }

    /// <summary>Adds a point in the middle of the longest gap, on the curve, so the shape doesn't change.</summary>
    public static List<Pt> AddPoint(IReadOnlyList<Pt> control) => AddPoint(control, out _);

    /// <summary>As <see cref="AddPoint(IReadOnlyList{Pt})"/>; <paramref name="insertedAt"/> is the new point's index (-1 if none).</summary>
    public static List<Pt> AddPoint(IReadOnlyList<Pt> control, out int insertedAt)
    {
        insertedAt = -1;
        var n = control.Count;
        if (n < 3 || n >= MaxPoints)
            return control.ToList();

        const int perSegment = 12;
        var curve = Curves.SampleClosed(control, perSegment);
        var longest = 0;
        var longestLength = -1.0;
        for (var i = 0; i < n; i++)
        {
            var length = 0.0;
            for (var s = 0; s < perSegment; s++)
            {
                var a = curve[i * perSegment + s];
                var b = curve[(i * perSegment + s + 1) % curve.Count];
                length += Distance(a, b);
            }

            if (length > longestLength)
                (longest, longestLength) = (i, length);
        }

        var middle = curve[longest * perSegment + perSegment / 2];
        var result = control.ToList();
        insertedAt = longest + 1;
        result.Insert(insertedAt, new Pt(Math.Round(middle.X, 1), Math.Round(middle.Y, 1)));
        return result;
    }

    /// <summary>Removes the point that matters least to the shape (the one closest to the line between its neighbours).</summary>
    public static List<Pt> RemovePoint(IReadOnlyList<Pt> control) => RemovePoint(control, [], out _);

    /// <summary>
    /// As <see cref="RemovePoint(IReadOnlyList{Pt})"/>, never removing a point in <paramref name="keep"/> (the face's ends).
    /// <paramref name="removedAt"/> is the index that went (-1 if none).
    /// </summary>
    public static List<Pt> RemovePoint(IReadOnlyList<Pt> control, IReadOnlyCollection<int> keep, out int removedAt)
    {
        removedAt = -1;
        var n = control.Count;
        if (n <= MinPoints)
            return control.ToList();

        var leastIndex = -1;
        var least = double.MaxValue;
        for (var i = 0; i < n; i++)
        {
            if (keep.Contains(i)) continue;
            var prev = control[(i - 1 + n) % n];
            var next = control[(i + 1) % n];
            var deviation = Curves.DistanceToEdge([prev, next], control[i]);
            if (deviation < least)
                (leastIndex, least) = (i, deviation);
        }

        var result = control.ToList();
        if (leastIndex < 0)
            return result;

        removedAt = leastIndex;
        result.RemoveAt(leastIndex);
        return result;
    }

    /// <summary>The sharpest bend along the drawn curve, in degrees between neighbouring samples. Lower is smoother.</summary>
    public static double Sharpness(IReadOnlyList<Pt> control)
    {
        var curve = Curves.SampleClosed(control, 10);
        var n = curve.Count;
        var worst = 0.0;
        for (var i = 0; i < n; i++)
        {
            var a = curve[(i - 1 + n) % n];
            var b = curve[i];
            var c = curve[(i + 1) % n];
            var h1 = Math.Atan2(b.Y - a.Y, b.X - a.X);
            var h2 = Math.Atan2(c.Y - b.Y, c.X - b.X);
            var turn = Math.Abs(Math.IEEERemainder(h2 - h1, 2 * Math.PI)) * 180 / Math.PI;
            worst = Math.Max(worst, turn);
        }

        return worst;
    }

    /// <summary><paramref name="count"/> points at equal distances along the drawn curve, starting from the first point.</summary>
    private static List<Pt> Resample(IReadOnlyList<Pt> control, int count)
    {
        if (control.Count < 3)
            return control.ToList();

        var curve = Curves.SampleClosed(control, 24);
        var cumulative = new double[curve.Count + 1];
        for (var i = 0; i < curve.Count; i++)
            cumulative[i + 1] = cumulative[i] + Distance(curve[i], curve[(i + 1) % curve.Count]);

        var total = cumulative[^1];
        var result = new List<Pt>(count);
        var segment = 0;
        for (var k = 0; k < count; k++)
        {
            var target = total * k / count;
            while (segment < curve.Count - 1 && cumulative[segment + 1] < target)
                segment++;

            var a = curve[segment];
            var b = curve[(segment + 1) % curve.Count];
            var span = cumulative[segment + 1] - cumulative[segment];
            var t = span > 0 ? (target - cumulative[segment]) / span : 0;
            result.Add(new Pt(Math.Round(a.X + (b.X - a.X) * t, 1), Math.Round(a.Y + (b.Y - a.Y) * t, 1)));
        }

        return result;
    }

    private static double Distance(Pt a, Pt b) => Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
}
