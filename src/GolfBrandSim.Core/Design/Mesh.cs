namespace GolfBrandSim.Core.Design;

public readonly record struct V3(double X, double Y, double Z)
{
    public static V3 operator -(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static V3 operator +(V3 a, V3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static V3 operator *(V3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static V3 Cross(V3 a, V3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
    public V3 Normalized => Length > 1e-9 ? this * (1 / Length) : this;

    /// <summary>
    /// Written by hand: the generated one prints every property, and <see cref="Normalized"/> is itself a V3, so
    /// printing never ended (a stack overflow that took down whatever printed it, e.g. a failing test).
    /// </summary>
    public override string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({X:0.###}, {Y:0.###}, {Z:0.###})");
}

/// <summary>Which part of the product a triangle belongs to (the preview colours parts differently).</summary>
public enum MeshPart
{
    Body,
    Crown,
    Face,
    Weight,
    Insert,
    Cavity,
    Core,
    Mantle,
    Cover
}

public readonly record struct MeshTriangle(V3 A, V3 B, V3 C, MeshPart Part);

/// <summary>Triangle soup for the 3D preview, in head coordinates (mm).</summary>
public sealed class Mesh
{
    public List<MeshTriangle> Triangles { get; } = [];

    public void Add(V3 a, V3 b, V3 c, MeshPart part) => Triangles.Add(new MeshTriangle(a, b, c, part));

    public void Quad(V3 a, V3 b, V3 c, V3 d, MeshPart part)
    {
        Add(a, b, c, part);
        Add(a, c, d, part);
    }

    /// <summary>Fan-triangulates a ring around its centroid (fine for the near-convex outlines heads use).</summary>
    public void Fan(IReadOnlyList<V3> ring, MeshPart part, bool flip = false) => Fan(ring, (_, _, _) => part, flip);

    /// <summary>As <see cref="Fan(IReadOnlyList{V3}, MeshPart, bool)"/>, choosing each triangle's part from its corners.</summary>
    public void Fan(IReadOnlyList<V3> ring, Func<V3, V3, V3, MeshPart> partOf, bool flip = false)
    {
        if (ring.Count < 3) return;
        var centre = new V3(ring.Average(p => p.X), ring.Average(p => p.Y), ring.Average(p => p.Z));
        for (var i = 0; i < ring.Count; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % ring.Count];
            var part = partOf(centre, a, b);
            if (flip) Add(centre, b, a, part);
            else Add(centre, a, b, part);
        }
    }

    public void Box(V3 centre, double size, MeshPart part)
    {
        var h = size / 2;
        V3 P(double x, double y, double z) => new(centre.X + x * h, centre.Y + y * h, centre.Z + z * h);
        Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), part);
        Quad(P(-1, -1, 1), P(-1, 1, 1), P(1, 1, 1), P(1, -1, 1), part);
        Quad(P(-1, -1, -1), P(-1, -1, 1), P(1, -1, 1), P(1, -1, -1), part);
        Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), part);
        Quad(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1), part);
        Quad(P(1, -1, -1), P(1, -1, 1), P(1, 1, 1), P(1, 1, -1), part);
    }

    public void Sphere(V3 centre, double radius, MeshPart part, int rings = 14, int segments = 24)
    {
        V3 P(int r, int s)
        {
            var phi = Math.PI * r / rings;
            var theta = 2 * Math.PI * s / segments;
            return new V3(centre.X + radius * Math.Sin(phi) * Math.Cos(theta),
                centre.Y + radius * Math.Sin(phi) * Math.Sin(theta),
                centre.Z + radius * Math.Cos(phi));
        }

        for (var r = 0; r < rings; r++)
        for (var s = 0; s < segments; s++)
            Quad(P(r, s), P(r + 1, s), P(r + 1, s + 1), P(r, s + 1), part);
    }
}
