using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Design;

/// <summary>The solid built from a <see cref="HeadDesign"/>: dimensions, mass properties and a preview mesh.</summary>
public sealed class HeadModel
{
    public required EquipmentType Type { get; init; }
    public required MassProperties Mass { get; init; }
    public required double VolumeCc { get; init; }

    /// <summary>Heel-to-toe length, face-to-back depth and overall height (mm).</summary>
    public required double WidthMm { get; init; }
    public required double DepthMm { get; init; }
    public required double HeightMm { get; init; }

    public required double FaceWidthMm { get; init; }
    public required double FaceHeightMm { get; init; }

    /// <summary>Face area that is free to flex (mm2): the whole face of a hollow driver, the cavity of an iron.</summary>
    public required double FlexAreaMm2 { get; init; }

    /// <summary>The centre of the hitting area in head coordinates (X and height).</summary>
    public required double FaceCenterX { get; init; }
    public required double FaceCenterZ { get; init; }

    /// <summary>Silhouette seen from the heel (what the air hits for most of the downswing) and from the front (mm2).</summary>
    public required double SideAreaMm2 { get; init; }
    public required double FrontAreaMm2 { get; init; }

    /// <summary>How bluntly the back of the head ends: tail height over peak height (0 = knife edge, 1 = box).</summary>
    public required double TailRatio { get; init; }

    /// <summary>Wedges: how far the leading edge sits off the ground at address (mm).</summary>
    public double LeadingEdgeHeightMm { get; init; }

    /// <summary>Sole width at the leading area (irons and wedges), mm.</summary>
    public double SoleWidthMm { get; init; }

    public required Mesh Mesh { get; init; }

    /// <summary>Grams of each material in the head (for unit cost).</summary>
    public required IReadOnlyDictionary<string, double> MaterialGrams { get; init; }

    public IReadOnlyList<string> Problems { get; init; } = [];

    /// <summary>Woods and putters: how the editor's top view maps onto the head (null for irons and wedges).</summary>
    public FaceFrame? Frame { get; init; }

    /// <summary>CG distance behind the face (mm).</summary>
    public double CgDepthMm => Mass.CgY;

    /// <summary>CG height above the ground (mm).</summary>
    public double CgHeightMm => Mass.CgZ;
}

/// <summary>Builds the solid for each kind of head.</summary>
public static class HeadBuilder
{
    private const double SoleWallFactor = 1.7;

    public static HeadModel Build(EquipmentType type, HeadDesign design) => type switch
    {
        EquipmentType.Driver => BuildHollowWood(design),
        EquipmentType.Putter => BuildPutter(design),
        EquipmentType.Irons or EquipmentType.Wedges => BuildIron(type, design),
        _ => throw new ArgumentException("Balls are not heads", nameof(type))
    };

    // ------------------------------------------------------------------ driver

    private static HeadModel BuildHollowWood(HeadDesign d)
    {
        var problems = new List<string>();
        var body = Materials.Get(d.BodyMaterial);
        var crownMat = Materials.Get(d.CrownMaterial);
        var faceMat = Materials.Get(d.FaceMaterial);

        // The outline turned so the face (marked by the designer, or the front edge) looks down -Y from Y = 0.
        var frame = FaceFrame.For(d);
        var poly = frame.Outline.ToList();
        var depth = poly.Max(p => p.Y);
        var (minX, _, maxX, _) = Curves.Bounds(poly);
        if (frame.SticksOutInFront)
            problems.Add("PART OF THE HEAD STICKS OUT IN FRONT OF THE FACE");

        const int sliceCount = 40;
        const int ringPoints = 32;
        var dy = depth / sliceCount;
        var masses = new List<MassPoint>();
        var mesh = new Mesh();
        double volume = 0, sideArea = 0, frontArea = 0, peakHeight = 0, maxCrown = 0, minSole = double.MaxValue;
        List<V3>? previousRing = null;
        List<V3>? firstRing = null;
        double shellMass = 0;
        var used = new Dictionary<string, double>();

        for (var i = 0; i <= sliceCount; i++)
        {
            // Rings at the slice boundaries for the mesh; mass and volume at the slice centres.
            var y = Math.Clamp(i * dy, 0.3, depth - 0.3);
            var span = Curves.SpanAt(poly, y);
            if (span is null) continue;
            var (xl, xr) = span.Value;
            var u = y / depth;
            var crown = Curves.SampleProfile(d.Upper, u);
            var sole = Curves.SampleProfile(d.Lower, u);
            if (crown - sole < 3) crown = sole + 3;

            var a = (xr - xl) / 2;
            var b = (crown - sole) / 2;
            var xc = (xl + xr) / 2;
            var zc = (crown + sole) / 2;
            maxCrown = Math.Max(maxCrown, crown);
            minSole = Math.Min(minSole, sole);
            peakHeight = Math.Max(peakHeight, crown - sole);

            var ring = new List<V3>(ringPoints);
            for (var k = 0; k < ringPoints; k++)
            {
                var (px, pz) = Curves.SuperEllipse(a, b, d.Squareness, 2 * Math.PI * k / ringPoints);
                ring.Add(new V3(xc + px, y, zc + pz));
            }

            if (previousRing is not null)
            {
                for (var k = 0; k < ringPoints; k++)
                {
                    var p0 = previousRing[k];
                    var p1 = previousRing[(k + 1) % ringPoints];
                    var q0 = ring[k];
                    var q1 = ring[(k + 1) % ringPoints];
                    var top = (p0.Z + p1.Z) / 2 > zc;
                    var shell = top ? MeshPart.Crown : MeshPart.Body;
                    FaceQuad(mesh, frame, p0, q0, q1, p1, MeshPart.Face, shell);
                }
            }

            firstRing ??= ring;
            previousRing = ring;

            if (i == sliceCount) break;

            // Slice centre: shell mass around the perimeter, and solid volume.
            var yc = (i + 0.5) * dy;
            var spanC = Curves.SpanAt(poly, yc);
            if (spanC is null) continue;
            var uc = yc / depth;
            var crownC = Curves.SampleProfile(d.Upper, uc);
            var soleC = Curves.SampleProfile(d.Lower, uc);
            if (crownC - soleC < 3) crownC = soleC + 3;
            var ac = (spanC.Value.Max - spanC.Value.Min) / 2;
            var bc = (crownC - soleC) / 2;
            var xcc = (spanC.Value.Max + spanC.Value.Min) / 2;
            var zcc = (crownC + soleC) / 2;

            volume += Curves.SuperEllipseArea(ac, bc, d.Squareness) * dy;
            sideArea += (crownC - soleC) * dy;
            frontArea = Math.Max(frontArea, Curves.SuperEllipseArea(ac, bc, d.Squareness));

            var prev = Curves.SuperEllipse(ac, bc, d.Squareness, 0);
            for (var k = 1; k <= ringPoints; k++)
            {
                var next = Curves.SuperEllipse(ac, bc, d.Squareness, 2 * Math.PI * k / ringPoints);
                var length = Math.Sqrt(Math.Pow(next.X - prev.X, 2) + Math.Pow(next.Z - prev.Z, 2));
                var mz = (next.Z + prev.Z) / 2;
                // The sole and skirt run thicker than the crown: they take ground strikes and carry the ports.
                var mat = mz > 0 ? crownMat : body;
                var wall = mz > 0 ? mat.WallMm : mat.WallMm * SoleWallFactor;
                var grams = length * dy * wall * mat.Density / 1000 * 1.06;
                shellMass += grams;
                Track(used, mat.Id, grams);
                masses.Add(new MassPoint(xcc + (next.X + prev.X) / 2, yc, zcc + mz, grams));
                prev = next;
            }
        }


        // Face plate, from the shape of the front of the head (measured a little behind the curved leading edge).
        var faceSpan = (Min: frame.FaceMinX, Max: frame.FaceMaxX);
        var crown0 = Curves.SampleProfile(d.Upper, 0);
        var sole0 = Curves.SampleProfile(d.Lower, 0);
        var faceA = (faceSpan.Max - faceSpan.Min) / 2 * 0.92;
        var faceB = (crown0 - sole0) / 2 * 0.88;
        var faceCx = (faceSpan.Max + faceSpan.Min) / 2;
        var faceCz = (crown0 + sole0) / 2;
        var faceArea = Curves.SuperEllipseArea(faceA, faceB, d.Squareness);
        var faceGrams = faceArea * d.FaceThicknessMm * faceMat.Density / 1000;
        Track(used, faceMat.Id, faceGrams);
        AddPlate(masses, faceCx, faceCz, faceA, faceB, faceGrams, d.FaceThicknessMm / 2);

        // Hosel (steel ferrule and shaft adapter) at the heel.
        masses.Add(new MassPoint(faceSpan.Min + 6, 10, sole0 + (crown0 - sole0) * 0.75, 9));
        Track(used, Materials.Steel174.Id, 9);

        if (firstRing is not null) mesh.Fan(firstRing, (a, b, c) => InFace(frame, a, b, c) ? MeshPart.Face : MeshPart.Body, flip: true);
        if (previousRing is not null) mesh.Fan(previousRing, MeshPart.Body);

        // Weights sit in ports in the sole: their bottom is a wall's thickness above the sole, never through it.
        AddWeights(d, masses, mesh, poly, problems, used, (x, y, size) =>
        {
            var u = Math.Clamp(y / depth, 0, 1);
            var sole = Curves.SampleProfile(d.Lower, u);
            var crown = Curves.SampleProfile(d.Upper, u);
            return Math.Min(sole + size / 2 + WeightPlacement.WallMm, (sole + crown) / 2);
        }, frame.ToModel, inPlane: true);

        var tailU = 0.85;
        var tailHeight = Curves.SampleProfile(d.Upper, tailU) - Curves.SampleProfile(d.Lower, tailU);

        return new HeadModel
        {
            Type = EquipmentType.Driver,
            Frame = frame,
            Mass = MassProperties.From(masses),
            VolumeCc = volume / 1000,
            WidthMm = maxX - minX,
            DepthMm = depth,
            HeightMm = maxCrown - Math.Min(0, minSole),
            FaceWidthMm = faceA * 2,
            FaceHeightMm = faceB * 2,
            FlexAreaMm2 = faceArea,
            FaceCenterX = faceCx,
            FaceCenterZ = faceCz,
            SideAreaMm2 = sideArea,
            FrontAreaMm2 = frontArea,
            TailRatio = peakHeight > 0 ? Math.Clamp(tailHeight / peakHeight, 0, 1) : 1,
            Mesh = mesh,
            MaterialGrams = used,
            Problems = problems
        };
    }

    private static void Track(Dictionary<string, double> used, string materialId, double grams) =>
        used[materialId] = used.GetValueOrDefault(materialId) + grams;

    private static void AddPlate(List<MassPoint> masses, double cx, double cz, double a, double b, double grams, double y)
    {
        const int n = 5;
        var points = new List<(double X, double Z)>();
        for (var i = 0; i < n; i++)
        for (var j = 0; j < n; j++)
        {
            var px = -1 + 2 * (i + 0.5) / n;
            var pz = -1 + 2 * (j + 0.5) / n;
            if (px * px + pz * pz <= 1) points.Add((cx + px * a, cz + pz * b));
        }

        foreach (var (x, z) in points)
            masses.Add(new MassPoint(x, y, z, grams / points.Count));
    }

    /// <summary>
    /// A quad of the shell, coloured as face when its centre is on the face. Whole quads (not single triangles) keep the
    /// edge of the face a clean line instead of a sawtooth.
    /// </summary>
    private static void FaceQuad(Mesh mesh, FaceFrame frame, V3 a, V3 b, V3 c, V3 d, MeshPart face, MeshPart shell) =>
        mesh.Quad(a, b, c, d, InFace(frame, a, b, c, d) ? face : shell);

    /// <summary>A quad is part of the face when it lies across the face's width, in front of where the face ends.</summary>
    private static bool InFace(FaceFrame frame, params V3[] corners)
    {
        var x = corners.Average(c => c.X);
        var y = corners.Average(c => c.Y);
        return x >= frame.FaceMinX && x <= frame.FaceMaxX && y <= frame.FaceBackY;
    }

    /// <summary>
    /// Adds weight ports. <paramref name="toModel"/> takes the editor position into head coordinates;
    /// <paramref name="third"/> gives the remaining coordinate from the position and the weight's size.
    /// inPlane = the editor view is the top view (X, Y); otherwise the face view (X, Z).
    /// </summary>
    private static void AddWeights(HeadDesign d, List<MassPoint> masses, Mesh mesh, IReadOnlyList<Pt> poly,
        List<string> problems, Dictionary<string, double> used, Func<double, double, double, double> third, Func<Pt, Pt> toModel, bool inPlane)
    {
        // Screw-in ports (researched) use a lighter housing than a welded-in pocket.
        var housing = d.Techs.Contains(TechTree.AdjustableWeights) ? 1.0 : 2.0;
        foreach (var w in d.Weights)
        {
            var mat = Materials.Find(w.MaterialId) ?? Materials.Steel174;

            // A weight's mass always sits inside the head, even if a design (or an old save) put it outside:
            // mass hung outside the shell would give impossible MOI.
            var p = WeightPlacement.KeepInside(poly, toModel(new Pt(w.X, w.Y)), WeightPlacement.MarginMm(w));

            var t = third(p.X, p.Y, WeightPlacement.SizeMm(w));
            var position = inPlane ? new V3(p.X, p.Y, t) : new V3(p.X, t, p.Y);
            masses.Add(new MassPoint(position.X, position.Y, position.Z, w.Grams + housing));
            Track(used, mat.Id, w.Grams);
            Track(used, Materials.Steel174.Id, housing);
            mesh.Box(position, WeightPlacement.SizeMm(w), MeshPart.Weight);
        }
    }

    // ------------------------------------------------------------------ irons and wedges

    private static HeadModel BuildIron(EquipmentType type, HeadDesign d)
    {
        var problems = new List<string>();
        var body = Materials.Get(d.BodyMaterial);
        var faceMat = Materials.Get(d.FaceMaterial);
        var hollow = d.Techs.Contains(TechTree.HollowBody);

        var poly = Curves.SampleClosed(d.Outline, 8);
        var minZ = poly.Min(p => p.Y);
        poly = poly.Select(p => new Pt(p.X, p.Y - minZ)).ToList();
        var (minX, _, maxX, height) = Curves.Bounds(poly);

        const double cell = 1.5;
        var masses = new List<MassPoint>();
        var used = new Dictionary<string, double>();
        double volume = 0, flexArea = 0;
        var t = d.FaceThicknessMm;

        for (var x = minX + cell / 2; x < maxX; x += cell)
        for (var z = cell / 2; z < height; z += cell)
        {
            var p = new Pt(x, z);
            if (!Curves.Contains(poly, p)) continue;
            var u = z / height;
            var thick = Math.Max(t, Curves.SampleProfile(d.Upper, u));
            var area = cell * cell;
            var inCavity = d.CavityBandMm > 0 && u > 0.2 && Curves.DistanceToEdge(poly, p) > d.CavityBandMm;

            // Face layer (may be a different material), then whatever is behind it.
            masses.Add(new MassPoint(x, t / 2, z, area * t * faceMat.Density / 1000));
            Track(used, faceMat.Id, area * t * faceMat.Density / 1000);
            if (inCavity)
            {
                flexArea += area;
                if (hollow)
                {
                    const double backPlate = 1.4;
                    masses.Add(new MassPoint(x, thick - backPlate / 2, z, area * backPlate * body.Density / 1000));
                    Track(used, body.Id, area * backPlate * body.Density / 1000);
                    volume += area * thick;
                }
                else
                {
                    volume += area * t;
                }
            }
            else
            {
                var rest = thick - t;
                masses.Add(new MassPoint(x, t + rest / 2, z, area * rest * body.Density / 1000));
                Track(used, body.Id, area * rest * body.Density / 1000);
                volume += area * thick;
            }
        }

        // Hosel at the heel, top.
        masses.Add(new MassPoint(minX + 5, 9, height * 0.8, type == EquipmentType.Wedges ? 16 : 14));
        Track(used, body.Id, type == EquipmentType.Wedges ? 16 : 14);

        var mesh = BuildIronMesh(d, poly, height, hollow);
        AddWeights(d, masses, mesh, poly, problems, used, (x, z, _) =>
            Math.Max(t, Curves.SampleProfile(d.Upper, z / height)) * 0.6, p => new Pt(p.X, p.Y - minZ), inPlane: false);

        var faceCz = height * 0.40;
        var span = Curves.SpanAt(poly, faceCz) ?? (minX, maxX);
        var soleWidth = Curves.SampleProfile(d.Upper, 0);
        var flexSupport = hollow ? 1.25 : 1.0;

        return new HeadModel
        {
            Type = type,
            Mass = MassProperties.From(masses),
            VolumeCc = volume / 1000,
            WidthMm = maxX - minX,
            DepthMm = d.Upper.Max(),
            HeightMm = height,
            FaceWidthMm = span.Max - span.Min,
            FaceHeightMm = height,
            FlexAreaMm2 = flexArea * flexSupport,
            FaceCenterX = (span.Min + span.Max) / 2,
            FaceCenterZ = faceCz,
            SideAreaMm2 = height * d.Upper.Average(),
            FrontAreaMm2 = Curves.Area(poly),
            TailRatio = 1,
            SoleWidthMm = soleWidth,
            LeadingEdgeHeightMm = soleWidth * Math.Sin(d.BounceDeg * Math.PI / 180),
            Mesh = mesh,
            MaterialGrams = used,
            Problems = problems
        };
    }

    private static Mesh BuildIronMesh(HeadDesign d, IReadOnlyList<Pt> poly, double height, bool hollow)
    {
        var mesh = new Mesh();
        var t = d.FaceThicknessMm;
        // Thin the outline for the mesh so the preview stays light.
        var ring = poly.Where((_, i) => i % 2 == 0).ToList();
        var cx = ring.Average(p => p.X);
        var cz = ring.Average(p => p.Y);

        var front = ring.Select(p => new V3(p.X, 0, p.Y)).ToList();
        var back = ring.Select(p => new V3(p.X, Math.Max(t, Curves.SampleProfile(d.Upper, p.Y / height)), p.Y)).ToList();
        mesh.Fan(front, MeshPart.Face, flip: true);
        for (var i = 0; i < ring.Count; i++)
        {
            var j = (i + 1) % ring.Count;
            mesh.Quad(front[i], back[i], back[j], front[j], MeshPart.Body);
        }

        if (d.CavityBandMm <= 0 || hollow)
        {
            mesh.Fan(back, hollow ? MeshPart.Body : MeshPart.Body);
            return mesh;
        }

        // Cavity: the outline pulled in by the perimeter band, sunk to the face thickness.
        var inner = ring.Select(p =>
        {
            var dx = cx - p.X;
            var dz = cz - p.Y;
            var len = Math.Sqrt(dx * dx + dz * dz);
            var pull = Math.Min(d.CavityBandMm, len * 0.8);
            var x = p.X + dx / len * pull;
            var z = Math.Max(height * 0.2, p.Y + dz / len * pull);
            return (x, z);
        }).ToList();
        var innerTop = inner.Select(p => new V3(p.x, Math.Max(t, Curves.SampleProfile(d.Upper, p.z / height)), p.z)).ToList();
        var innerFloor = inner.Select(p => new V3(p.x, t, p.z)).ToList();
        for (var i = 0; i < ring.Count; i++)
        {
            var j = (i + 1) % ring.Count;
            mesh.Quad(back[i], innerTop[i], innerTop[j], back[j], MeshPart.Body);
            mesh.Quad(innerTop[i], innerFloor[i], innerFloor[j], innerTop[j], MeshPart.Cavity);
        }

        mesh.Fan(innerFloor, MeshPart.Cavity);
        return mesh;
    }

    // ------------------------------------------------------------------ putter

    private static HeadModel BuildPutter(HeadDesign d)
    {
        var problems = new List<string>();
        var body = Materials.Get(d.BodyMaterial);
        var insert = Materials.Find(d.InsertMaterial);

        var frame = FaceFrame.For(d);
        var poly = frame.Outline.ToList();
        var depth = poly.Max(p => p.Y);
        var (minX, _, maxX, _) = Curves.Bounds(poly);
        if (frame.SticksOutInFront)
            problems.Add("PART OF THE HEAD STICKS OUT IN FRONT OF THE FACE");

        // An unmarked putter's face is the full width at the front; a marked one runs between the marks.
        var faceSpan = frame.Designated ? (Min: frame.FaceMinX, Max: frame.FaceMaxX) : Curves.SpanAt(poly, 0.5) ?? (minX, maxX);

        const double cell = 2;
        const double insertDepth = 3;
        const double pocketFloor = 4;
        var masses = new List<MassPoint>();
        var used = new Dictionary<string, double>();
        double volume = 0;

        for (var x = minX + cell / 2; x < maxX; x += cell)
        for (var y = cell / 2; y < depth; y += cell)
        {
            var p = new Pt(x, y);
            if (!Curves.Contains(poly, p)) continue;
            var u = y / depth;
            var top = Math.Max(5, Curves.SampleProfile(d.Upper, u));
            var milled = d.CavityBandMm > 0 && u > 0.12 && Curves.DistanceToEdge(poly, p) > d.CavityBandMm;
            var h = milled ? pocketFloor : top;
            var area = cell * cell;
            var mat = insert is not null && y < insertDepth && x >= faceSpan.Min && x <= faceSpan.Max ? insert : body;
            masses.Add(new MassPoint(x, y, h / 2, area * h * mat.Density / 1000));
            Track(used, mat.Id, area * h * mat.Density / 1000);
            volume += area * h;
        }

        var faceHeight = Math.Max(5, Curves.SampleProfile(d.Upper, 0));
        masses.Add(new MassPoint(faceSpan.Min + 8, 6, faceHeight, 10)); // neck / shaft bore
        Track(used, Materials.Steel174.Id, 10);

        var mesh = new Mesh();
        var facePart = insert is not null ? MeshPart.Insert : MeshPart.Face;
        const int slices = 24;
        List<V3>? previous = null;
        List<V3>? first = null;
        for (var i = 0; i <= slices; i++)
        {
            var y = Math.Clamp(i * depth / slices, 0.3, depth - 0.3);
            var span = Curves.SpanAt(poly, y);
            if (span is null) continue;
            var top = Math.Max(5, Curves.SampleProfile(d.Upper, y / depth));
            var a = (span.Value.Max - span.Value.Min) / 2;
            var xc = (span.Value.Max + span.Value.Min) / 2;
            var ring = new List<V3>();
            for (var k = 0; k < 24; k++)
            {
                var (px, pz) = Curves.SuperEllipse(a, top / 2, Math.Max(4, d.Squareness), 2 * Math.PI * k / 24);
                ring.Add(new V3(xc + px, y, top / 2 + pz));
            }

            if (previous is not null)
                for (var k = 0; k < 24; k++)
                    FaceQuad(mesh, frame, previous[k], ring[k], ring[(k + 1) % 24], previous[(k + 1) % 24], facePart, MeshPart.Body);
            first ??= ring;
            previous = ring;
        }

        if (first is not null) mesh.Fan(first, (a, b, c) => InFace(frame, a, b, c) ? facePart : MeshPart.Body, flip: true);
        if (previous is not null) mesh.Fan(previous, MeshPart.Body);

        AddWeights(d, masses, mesh, poly, problems, used, (_, _, size) => Math.Max(3, size / 2 + 1), frame.ToModel, inPlane: true);

        return new HeadModel
        {
            Type = EquipmentType.Putter,
            Frame = frame,
            Mass = MassProperties.From(masses),
            VolumeCc = volume / 1000,
            WidthMm = maxX - minX,
            DepthMm = depth,
            HeightMm = d.Upper.Max(),
            FaceWidthMm = faceSpan.Max - faceSpan.Min,
            FaceHeightMm = faceHeight,
            FlexAreaMm2 = 0,
            FaceCenterX = (faceSpan.Min + faceSpan.Max) / 2,
            FaceCenterZ = faceHeight / 2,
            SideAreaMm2 = 0,
            FrontAreaMm2 = 0,
            TailRatio = 1,
            Mesh = mesh,
            MaterialGrams = used,
            Problems = problems
        };
    }
}
