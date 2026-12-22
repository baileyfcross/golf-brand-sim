namespace GolfBrandSim.Core.Design;

/// <summary>A 2D point in millimetres.</summary>
public readonly record struct Pt(double X, double Y);

/// <summary>A point mass in head coordinates (mm, grams). X = heel(-) to toe(+), Y = face(0) to back(+), Z = up.</summary>
public readonly record struct MassPoint(double X, double Y, double Z, double Grams);

/// <summary>Spline and polygon helpers for the profile editor.</summary>
public static class Curves
{
    /// <summary>Samples a closed Catmull-Rom spline through the control points.</summary>
    public static List<Pt> SampleClosed(IReadOnlyList<Pt> control, int perSegment = 12)
    {
        var result = new List<Pt>(control.Count * perSegment);
        var n = control.Count;
        if (n < 3)
            return control.ToList();

        for (var i = 0; i < n; i++)
        {
            var p0 = control[(i - 1 + n) % n];
            var p1 = control[i];
            var p2 = control[(i + 1) % n];
            var p3 = control[(i + 2) % n];
            for (var s = 0; s < perSegment; s++)
                result.Add(CatmullRom(p0, p1, p2, p3, s / (double)perSegment));
        }

        return result;
    }

    /// <summary>Value of an open profile defined at evenly spaced stations, at u in [0, 1].</summary>
    public static double SampleProfile(IReadOnlyList<double> stations, double u)
    {
        var n = stations.Count;
        if (n == 0) return 0;
        if (n == 1) return stations[0];

        var t = Math.Clamp(u, 0, 1) * (n - 1);
        var i = Math.Min((int)Math.Floor(t), n - 2);
        var f = t - i;
        var p0 = stations[Math.Max(0, i - 1)];
        var p1 = stations[i];
        var p2 = stations[i + 1];
        var p3 = stations[Math.Min(n - 1, i + 2)];
        var value = CatmullRom1D(p0, p1, p2, p3, f);

        // Keep the spline from overshooting between two stations.
        var lo = Math.Min(p1, p2);
        var hi = Math.Max(p1, p2);
        return Math.Clamp(value, lo - (hi - lo) * 0.25, hi + (hi - lo) * 0.25);
    }

    private static Pt CatmullRom(Pt p0, Pt p1, Pt p2, Pt p3, double t) =>
        new(CatmullRom1D(p0.X, p1.X, p2.X, p3.X, t), CatmullRom1D(p0.Y, p1.Y, p2.Y, p3.Y, t));

    private static double CatmullRom1D(double p0, double p1, double p2, double p3, double t)
    {
        var t2 = t * t;
        var t3 = t2 * t;
        return 0.5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3);
    }

    /// <summary>The leftmost and rightmost X where the horizontal line at <paramref name="y"/> crosses the polygon.</summary>
    public static (double Min, double Max)? SpanAt(IReadOnlyList<Pt> polygon, double y)
    {
        double min = double.MaxValue, max = double.MinValue;
        var n = polygon.Count;
        for (var i = 0; i < n; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % n];
            if ((a.Y <= y && b.Y > y) || (b.Y <= y && a.Y > y))
            {
                var x = a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X);
                min = Math.Min(min, x);
                max = Math.Max(max, x);
            }
        }

        return min <= max ? (min, max) : null;
    }

    public static bool Contains(IReadOnlyList<Pt> polygon, Pt p)
    {
        var inside = false;
        var n = polygon.Count;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            var a = polygon[i];
            var b = polygon[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }

        return inside;
    }

    public static double DistanceToEdge(IReadOnlyList<Pt> polygon, Pt p)
    {
        var best = double.MaxValue;
        var n = polygon.Count;
        for (var i = 0; i < n; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % n];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var lengthSq = dx * dx + dy * dy;
            var t = lengthSq > 0 ? Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lengthSq, 0, 1) : 0;
            var cx = a.X + t * dx - p.X;
            var cy = a.Y + t * dy - p.Y;
            best = Math.Min(best, Math.Sqrt(cx * cx + cy * cy));
        }

        return best;
    }

    public static double Area(IReadOnlyList<Pt> polygon)
    {
        double sum = 0;
        var n = polygon.Count;
        for (var i = 0; i < n; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % n];
            sum += a.X * b.Y - b.X * a.Y;
        }

        return Math.Abs(sum) / 2;
    }

    public static (double MinX, double MinY, double MaxX, double MaxY) Bounds(IReadOnlyList<Pt> polygon) =>
        (polygon.Min(p => p.X), polygon.Min(p => p.Y), polygon.Max(p => p.X), polygon.Max(p => p.Y));

    /// <summary>Point on a superellipse of semi-axes a, b and exponent n at parameter angle t.</summary>
    public static (double X, double Z) SuperEllipse(double a, double b, double n, double t)
    {
        var c = Math.Cos(t);
        var s = Math.Sin(t);
        return (a * Math.Sign(c) * Math.Pow(Math.Abs(c), 2 / n), b * Math.Sign(s) * Math.Pow(Math.Abs(s), 2 / n));
    }

    /// <summary>Area of a superellipse |x/a|^n + |z/b|^n = 1.</summary>
    public static double SuperEllipseArea(double a, double b, double n) =>
        4 * a * b * Math.Pow(Gamma(1 + 1 / n), 2) / Gamma(1 + 2 / n);

    /// <summary>Lanczos approximation of the gamma function (enough precision for areas).</summary>
    public static double Gamma(double x)
    {
        double[] g =
        [
            676.5203681218851, -1259.1392167224028, 771.32342877765313, -176.61502916214059,
            12.507343278686905, -0.13857109526572012, 9.9843695780195716e-6, 1.5056327351493116e-7
        ];
        if (x < 0.5)
            return Math.PI / (Math.Sin(Math.PI * x) * Gamma(1 - x));

        x -= 1;
        var a = 0.99999999999980993;
        var t = x + 7.5;
        for (var i = 0; i < g.Length; i++)
            a += g[i] / (x + i + 1);
        return Math.Sqrt(2 * Math.PI) * Math.Pow(t, x + 0.5) * Math.Exp(-t) * a;
    }
}

/// <summary>Mass, centre of gravity and moments of inertia of a head.</summary>
public sealed record MassProperties(double MassG, double CgX, double CgY, double CgZ, double IzzGcm2, double IxxGcm2)
{
    /// <summary>Sums point masses. Izz is about the vertical axis (heel-toe twist); Ixx about the heel-toe axis (up-down).</summary>
    public static MassProperties From(IReadOnlyCollection<MassPoint> points)
    {
        var mass = points.Sum(p => p.Grams);
        if (mass <= 0)
            return new MassProperties(0, 0, 0, 0, 0, 0);

        var cx = points.Sum(p => p.X * p.Grams) / mass;
        var cy = points.Sum(p => p.Y * p.Grams) / mass;
        var cz = points.Sum(p => p.Z * p.Grams) / mass;
        double izz = 0, ixx = 0;
        foreach (var p in points)
        {
            var dx = p.X - cx;
            var dy = p.Y - cy;
            var dz = p.Z - cz;
            izz += p.Grams * (dx * dx + dy * dy);
            ixx += p.Grams * (dy * dy + dz * dz);
        }

        // g*mm^2 -> g*cm^2
        return new MassProperties(mass, cx, cy, cz, izz / 100, ixx / 100);
    }
}
