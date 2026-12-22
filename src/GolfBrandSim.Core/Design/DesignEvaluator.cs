using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Design;

/// <summary>A labelled reading for the lab's results panel.</summary>
public sealed record Metric(string Label, string Value);

/// <summary>Skill points a product adds to a tour golfer who plays it (versus tour-standard gear).</summary>
public sealed record SkillDelta(double DrivingDistance, double DrivingAccuracy, double Approach, double ShortGame, double Putting)
{
    public static SkillDelta Zero { get; } = new(0, 0, 0, 0, 0);

    public const double Cap = 10;

    public static SkillDelta operator +(SkillDelta a, SkillDelta b) => new(
        a.DrivingDistance + b.DrivingDistance, a.DrivingAccuracy + b.DrivingAccuracy, a.Approach + b.Approach,
        a.ShortGame + b.ShortGame, a.Putting + b.Putting);

    public SkillDelta Clamped() => new(
        Math.Clamp(DrivingDistance, -Cap, Cap), Math.Clamp(DrivingAccuracy, -Cap, Cap), Math.Clamp(Approach, -Cap, Cap),
        Math.Clamp(ShortGame, -Cap, Cap), Math.Clamp(Putting, -Cap, Cap));

    public double Total => DrivingDistance + DrivingAccuracy + Approach + ShortGame + Putting;
}

/// <summary>Everything the lab knows about a design after testing it.</summary>
public sealed class DesignReport
{
    public required EquipmentType Type { get; init; }
    public HeadModel? Head { get; init; }
    public BallModel? Ball { get; init; }

    public required IReadOnlyList<Metric> Specs { get; init; }
    public required IReadOnlyList<Metric> Tour { get; init; }
    public required IReadOnlyList<Metric> Amateur { get; init; }

    /// <summary>Rules of golf the design breaks. Pros cannot play a non-conforming product.</summary>
    public required IReadOnlyList<string> RuleBreaks { get; init; }

    public required IReadOnlyList<string> Warnings { get; init; }

    /// <summary>Face strength over the stress of a tour-speed strike. Below 1 the face cracks; below 1.4 some do.</summary>
    public required double DurabilitySafety { get; init; }

    public required double Cor { get; init; }
    public required decimal UnitCost { get; init; }

    /// <summary>Raw numbers used to compare designs (keys are per product type).</summary>
    public required IReadOnlyDictionary<string, double> Values { get; init; }

    /// <summary>A centred tour shot and a spray of club-golfer shots, for the flight chart.</summary>
    public FlightResult? TourShot { get; init; }
    public IReadOnlyList<FlightResult> AmateurShots { get; init; } = [];

    public bool Conforming => RuleBreaks.Count == 0;
    public bool FaceCracks => DurabilitySafety < 1.0;
}

/// <summary>
/// Tests designs: builds the solid, then strikes it hundreds of times with a tour swing and a club golfer's swing
/// (with realistic scatter across the face) and flies every shot.
/// </summary>
public static class DesignEvaluator
{
    public const double CorLimit = 0.830;
    public const double VolumeLimitCc = 470;      // 460 cc + tolerance
    public const double MoiLimitGcm2 = 5900;
    public const double MaxHeadWidthMm = 127;     // 5.0 inches heel to toe
    public const double MaxHeadHeightMm = 71;     // 2.8 inches
    public const double BallMassLimitG = 45.93;
    public const double Yards = 1.09361;

    private const int TourSamples = 150;
    private const int AmateurSamples = 250;
    private const double SystemMassKg = 0.45;     // arms + shaft share of the swing's moving mass

    private static readonly Lazy<BallModel> ReferenceBall = new(() => BallModel.Build(ReferenceDesigns.Ball()));
    private static readonly Dictionary<EquipmentType, HeadModel> ReferenceHeads = new();
    private static readonly object Sync = new();

    public static DesignReport Evaluate(ProductDesign design) => design.Type switch
    {
        EquipmentType.Ball => EvaluateBall(design.Ball ?? throw new ArgumentException("No ball spec", nameof(design))),
        EquipmentType.Putter => EvaluatePutter(design.Head!),
        EquipmentType.Driver => EvaluateDriver(design.Head!),
        _ => EvaluateIron(design.Type, design.Head!)
    };

    private static HeadModel ReferenceHead(EquipmentType type)
    {
        lock (Sync)
        {
            if (!ReferenceHeads.TryGetValue(type, out var head))
            {
                head = HeadBuilder.Build(type, ReferenceDesigns.HeadFor(type));
                ReferenceHeads[type] = head;
            }

            return head;
        }
    }

    // ------------------------------------------------------------------ shared physics

    /// <summary>
    /// Face COR from how freely the face can flex: plate bending stiffness D ~ E t^3 against the flexing area.
    /// A rigid face returns about 0.76; a thin, wide, low-modulus face approaches 0.84.
    /// </summary>
    public static double CenterCor(double rigidCor, double flexAreaMm2, Material face, double thicknessMm, bool variableFace)
    {
        if (flexAreaMm2 <= 0) return rigidCor;
        var stiffness = face.ModulusGpa * Math.Pow(thicknessMm, 3);
        var flex = flexAreaMm2 / 3800 * (114 * 27 / stiffness) * (variableFace ? 1.12 : 1);
        return rigidCor + 0.097 * flex / (flex + 0.94);
    }

    private static double CorAt(double rigid, double centre, double toeMm, double highMm, double faceW, double faceH, bool variableFace)
    {
        var k = variableFace ? 1.0 : 1.6;
        var r = Math.Pow(toeMm / (faceW / 2), 2) + Math.Pow(highMm / (faceH / 2), 2);
        return rigid + (centre - rigid) * Math.Max(0, 1 - k * r);
    }

    /// <summary>Face strength over bending stress at a tour-speed strike (thin plate under a central load).</summary>
    private static double FaceSafety(Material face, double thicknessMm, double flexAreaMm2, double ballSpeedMs, bool variableFace)
    {
        var force = Impact.PeakForce(BallFlight.ReferenceBallMassKg, ballSpeedMs);
        var span = Math.Sqrt(Math.Max(flexAreaMm2, 1200) / 3800);
        var stress = 0.32 * span * force / (thicknessMm * thicknessMm) * (variableFace ? 0.85 : 1);
        return face.YieldMpa / stress;
    }

    /// <summary>Head aerodynamics: drag area through the downswing (mostly heel-first, face-first at the end), m2.</summary>
    public static double DragArea(HeadModel head, HeadDesign design)
    {
        var sideCd = (0.30 + 0.45 * head.TailRatio + 0.05 * (design.Squareness - 2)) * (design.Techs.Contains(TechTree.AeroTrip) ? 0.8 : 1);
        const double frontCd = 0.9;
        return (0.65 * sideCd * head.SideAreaMm2 + 0.35 * frontCd * head.FrontAreaMm2) * 1e-6;
    }

    /// <summary>Club speed relative to the reference head: heavier heads swing slower; draggier heads lose speed.</summary>
    private static double SpeedFactor(double massG, double refMassG, double dragArea = 0, double refDragArea = 0)
    {
        const double pathM = 10; // the fast part of the downswing arc
        var loss = BallFlight.AirDensity * dragArea * pathM / 0.65;
        var refLoss = BallFlight.AirDensity * refDragArea * pathM / 0.65;
        return Math.Sqrt((refMassG / 1000 + SystemMassKg) / (massG / 1000 + SystemMassKg)) * Math.Sqrt((1 - loss) / (1 - refLoss));
    }

    /// <summary>Swing-weight penalty: heads far from the weight a club is built around are harder to time.</summary>
    private static double TimingScatter(double massG, double idealG) => 1 + 0.3 * Math.Pow((massG - idealG) / (idealG * 0.125), 2);

    private static double Gaussian(Random random)
    {
        var u1 = 1.0 - random.NextDouble();
        var u2 = 1.0 - random.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    private static double StdDev(IReadOnlyCollection<double> values)
    {
        var mean = values.Average();
        return Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / values.Count);
    }

    private sealed record ShotSet(List<FlightResult> Shots, List<LaunchConditions> Launches);

    private sealed record HitSetup(
        double ClubMph, double LoftAdd, double Attack, double RigidCor, double CentreCor, double IdealMassG,
        double SpeedFactor, double SpinFactor, double Bulge, double Roll, double DynamicLoftExtra, bool KeepPaths);

    /// <summary>Strikes a head many times with a swing and flies every shot. Sample 0 is a perfect centred strike.</summary>
    private static ShotSet Hit(HeadModel head, HeadDesign design, SwingProfile swing, int samples, int seed, HitSetup setup, BallModel ball)
    {
        var random = new Random(seed);
        var shots = new List<FlightResult>(samples);
        var launches = new List<LaunchConditions>(samples);
        var variableFace = design.Techs.Contains(TechTree.VariableFace);
        var scatter = TimingScatter(head.Mass.MassG, setup.IdealMassG);
        var izz = Math.Max(head.Mass.IzzGcm2, 50) * 1e-7;
        var ixx = Math.Max(head.Mass.IxxGcm2, 50) * 1e-7;

        for (var i = 0; i < samples; i++)
        {
            var first = i == 0;
            var toe = first ? 0 : swing.MeanToeMm + Gaussian(random) * swing.SigmaToeMm * scatter;
            var high = first ? swing.MeanHighMm : swing.MeanHighMm + Gaussian(random) * swing.SigmaHighMm * scatter;
            var face = first ? 0 : Gaussian(random) * swing.FaceSigmaDeg * scatter;
            var path = first ? 0 : Gaussian(random) * swing.PathSigmaDeg;
            var speed = setup.ClubMph * setup.SpeedFactor * (first ? 1 : 1 + Gaussian(random) * swing.SpeedSigma) / 2.23694;

            var cor = CorAt(setup.RigidCor, setup.CentreCor, toe, high, head.FaceWidthMm, head.FaceHeightMm, variableFace);
            var input = new StrikeInput(
                ClubSpeedMs: speed,
                HeadMassKg: head.Mass.MassG / 1000,
                IzzKgM2: izz,
                IxxKgM2: ixx,
                CgDepthMm: Math.Max(1, head.CgDepthMm),
                Cor: cor,
                DynamicLoftDeg: design.LoftDeg + setup.LoftAdd + setup.DynamicLoftExtra,
                AttackDeg: setup.Attack,
                FaceDeg: face,
                PathDeg: path,
                ToeFromCgMm: toe + head.FaceCenterX - head.Mass.CgX,
                AboveCgMm: high + head.FaceCenterZ - head.CgHeightMm,
                ToeFromCentreMm: toe,
                AboveCentreMm: high,
                BulgeRadiusMm: setup.Bulge,
                RollRadiusMm: setup.Roll,
                SpinFactor: setup.SpinFactor,
                BallMassKg: ball.MassG / 1000,
                BallSpeedFactor: ball.SpeedFactor);
            var launch = Impact.Strike(input);
            launches.Add(launch);
            shots.Add(BallFlight.Fly(launch.BallSpeedMs, launch.LaunchDeg, launch.DirectionDeg, launch.BackspinRpm,
                launch.TiltDeg, ball.Aero, ball.MassG / 1000, setup.KeepPaths && i < 30));
        }

        return new ShotSet(shots, launches);
    }

    private static decimal MaterialCost(HeadModel head) =>
        head.MaterialGrams.Sum(kv => (decimal)(kv.Value / 1000) * Materials.Get(kv.Key).CostPerKg);

    private static string Yd(double metres) => $"{metres * Yards:0.0} YD";

    /// <summary>Fitting cost per weight: screw-in ports (researched) are cheaper than welding a pocket.</summary>
    private static decimal PortCost(HeadDesign d) => d.Weights.Count * (d.Techs.Contains(TechTree.AdjustableWeights) ? 1m : 3m);

    private static void CheckWeights(HeadDesign d, List<string> warnings)
    {
        if (WeightPlacement.Overlapping(d)) warnings.Add("WEIGHTS OVERLAP: NOT ENOUGH ROOM FOR THEM ALL");
    }

    // ------------------------------------------------------------------ driver

    private static DesignReport EvaluateDriver(HeadDesign d)
    {
        var head = HeadBuilder.Build(EquipmentType.Driver, d);
        var reference = ReferenceHead(EquipmentType.Driver);
        var refDesign = ReferenceDesigns.Driver();
        var ball = ReferenceBall.Value;
        var face = Materials.Get(d.FaceMaterial);
        var vft = d.Techs.Contains(TechTree.VariableFace);
        const double rigid = 0.76;
        var cor = CenterCor(rigid, head.FlexAreaMm2, face, d.FaceThicknessMm, vft);

        var dragArea = DragArea(head, d);
        var speedFactor = SpeedFactor(head.Mass.MassG, reference.Mass.MassG, dragArea, DragArea(reference, refDesign));
        // A deep CG bends the shaft forward through impact: more dynamic loft.
        var loftFromCg = 0.08 * (head.CgDepthMm - 35);

        ShotSet Run(SwingProfile swing, int n, int seed) => Hit(head, d, swing, n, seed,
            new HitSetup(swing.DriverMph, swing.DriverLoftAdd, swing.DriverAttack, rigid, cor, 200, speedFactor,
                ball.DriverSpinFactor, 305, 254, loftFromCg, true), ball);

        var tour = Run(SwingProfile.Tour, TourSamples, 11);
        var am = Run(SwingProfile.Amateur, AmateurSamples, 12);

        var centre = tour.Launches[0];
        var centreShot = tour.Shots[0];
        var safety = FaceSafety(face, d.FaceThicknessMm, head.FlexAreaMm2, centre.BallSpeedMs * 1.04, vft);

        var rules = new List<string>();
        if (cor > CorLimit) rules.Add($"COR {cor:0.000} IS OVER THE {CorLimit:0.000} LIMIT");
        if (head.VolumeCc > VolumeLimitCc) rules.Add($"{head.VolumeCc:0} CC IS OVER THE 460 CC LIMIT");
        if (head.Mass.IzzGcm2 > MoiLimitGcm2) rules.Add($"MOI {head.Mass.IzzGcm2:0} IS OVER THE 5900 LIMIT");
        if (head.WidthMm > MaxHeadWidthMm) rules.Add($"HEAD IS {head.WidthMm:0} MM HEEL TO TOE (MAX 127)");
        if (head.HeightMm > MaxHeadHeightMm) rules.Add($"HEAD IS {head.HeightMm:0} MM TALL (MAX 71)");
        if (head.DepthMm > head.WidthMm) rules.Add("HEAD IS DEEPER THAN IT IS WIDE");

        var warnings = head.Problems.ToList();
        CheckWeights(d, warnings);
        if (safety < 1.4) warnings.Add(safety < 1 ? "FACE CRACKS IN TESTING" : "FACE MAY CRACK: RETURNS LIKELY");
        if (head.Mass.MassG < 180) warnings.Add("HEAD IS LIGHT: HARD TO TIME");
        if (head.Mass.MassG > 220) warnings.Add("HEAD IS HEAVY: SLOWS THE SWING");

        var tourSide = tour.Shots.Select(s => s.FinalRightM).ToList();
        var amSide = am.Shots.Select(s => s.FinalRightM).ToList();
        var values = new Dictionary<string, double>
        {
            ["TourTotal"] = tour.Shots.Average(s => s.TotalM),
            ["TourSide"] = StdDev(tourSide),
            ["TourFairway"] = tour.Shots.Count(s => Math.Abs(s.FinalRightM) <= 16) * 100.0 / tour.Shots.Count,
            ["AmTotal"] = am.Shots.Average(s => s.TotalM),
            ["AmSide"] = StdDev(amSide),
            ["AmDistanceSpread"] = StdDev(am.Shots.Select(s => s.TotalM).ToList()),
            ["AmFairway"] = am.Shots.Count(s => Math.Abs(s.FinalRightM) <= 16) * 100.0 / am.Shots.Count
        };

        var crownMat = Materials.Get(d.CrownMaterial);
        var bodyMat = Materials.Get(d.BodyMaterial);
        var process = 45m + crownMat.Process + (bodyMat.Id != crownMat.Id ? bodyMat.Process : 0) + (vft ? 6m : 0) + PortCost(d);

        return new DesignReport
        {
            Type = EquipmentType.Driver,
            Head = head,
            Specs =
            [
                new("VOLUME", $"{head.VolumeCc:0} CC"),
                new("HEAD MASS", $"{head.Mass.MassG:0.0} G"),
                new("CG BACK / HIGH", $"{head.CgDepthMm:0.0} / {head.CgHeightMm:0.0} MM"),
                new("MOI TWIST / TILT", $"{head.Mass.IzzGcm2:0} / {head.Mass.IxxGcm2:0}"),
                new("FACE COR", $"{cor:0.000}"),
                new("FACE STRENGTH", $"{safety:0.00}X"),
                new("DRAG AREA", $"{dragArea * 1e4:0.0} CM2")
            ],
            Tour =
            [
                new("CLUB / BALL SPEED", $"{SwingProfile.Tour.DriverMph * speedFactor:0.0} / {centre.BallSpeedMs * 2.23694:0.0} MPH"),
                new("LAUNCH / SPIN", $"{centre.LaunchDeg:0.0} DEG / {centre.BackspinRpm:0} RPM"),
                new("CARRY / TOTAL", $"{centreShot.CarryM * Yards:0} / {centreShot.TotalM * Yards:0} YD"),
                new("AVG TOTAL", Yd(values["TourTotal"])),
                new("SPREAD (1 SD)", Yd(values["TourSide"]))
            ],
            Amateur =
            [
                new("AVG TOTAL", Yd(values["AmTotal"])),
                new("SPREAD (1 SD)", Yd(values["AmSide"])),
                new("FAIRWAYS HIT", $"{values["AmFairway"]:0}%")
            ],
            RuleBreaks = rules,
            Warnings = warnings,
            DurabilitySafety = safety,
            Cor = cor,
            UnitCost = decimal.Round(MaterialCost(head) + process, 2),
            Values = values,
            TourShot = centreShot,
            AmateurShots = am.Shots.Take(30).ToList()
        };
    }

    // ------------------------------------------------------------------ irons and wedges

    private static DesignReport EvaluateIron(EquipmentType type, HeadDesign d)
    {
        var wedge = type == EquipmentType.Wedges;
        var head = HeadBuilder.Build(type, d);
        var reference = ReferenceHead(type);
        var ball = ReferenceBall.Value;
        var face = Materials.Get(d.FaceMaterial);
        var vft = d.Techs.Contains(TechTree.VariableFace);
        const double rigid = 0.775;
        var cor = CenterCor(rigid, head.FlexAreaMm2, face, d.FaceThicknessMm, vft);
        var speedFactor = SpeedFactor(head.Mass.MassG, reference.Mass.MassG);
        var spinFactor = d.Techs.Contains(TechTree.MilledGrooves) ? 1.06 : 1;
        // A CG below the strike adds launch (relative to the reference head).
        var loftFromCg = 0.15 * ((head.FaceCenterZ - head.CgHeightMm) - (reference.FaceCenterZ - reference.CgHeightMm));

        ShotSet Run(SwingProfile swing, int n, int seed) => Hit(head, d, swing, n, seed,
            new HitSetup(wedge ? swing.WedgeMph : swing.IronMph, wedge ? swing.WedgeLoftAdd : swing.IronLoftAdd,
                wedge ? swing.WedgeAttack : swing.IronAttack, rigid, cor, reference.Mass.MassG, speedFactor, spinFactor,
                0, 0, loftFromCg, true), ball);

        var tour = Run(SwingProfile.Tour, TourSamples, wedge ? 31 : 21);
        var am = Run(SwingProfile.Amateur, AmateurSamples, wedge ? 32 : 22);
        var centre = tour.Launches[0];
        var centreShot = tour.Shots[0];
        var safety = FaceSafety(face, d.FaceThicknessMm, head.FlexAreaMm2, centre.BallSpeedMs * 1.3, vft);

        // Approach quality: how tightly shots finish around the average landing spot, and how well they stop.
        static double Proximity(ShotSet set)
        {
            var totals = set.Shots.Select(s => s.TotalM).ToList();
            var side = set.Shots.Select(s => s.FinalRightM).ToList();
            var roll = set.Shots.Average(s => s.TotalM - s.CarryM);
            return Math.Sqrt(Math.Pow(StdDev(totals), 2) + Math.Pow(StdDev(side), 2)) * 0.8 + Math.Max(0, roll) * 0.5;
        }

        static double GreenPct(ShotSet set)
        {
            var mean = set.Shots.Average(s => s.TotalM);
            return set.Shots.Count(s => Math.Sqrt(Math.Pow(s.TotalM - mean, 2) + Math.Pow(s.FinalRightM, 2)) <= 12) * 100.0 / set.Shots.Count;
        }

        // Turf: how far the leading edge sits off the ground. Too low digs, too high bounces off firm turf.
        var turfTour = 1 - Math.Abs(head.LeadingEdgeHeightMm - 3.0) / 5;
        var turfAm = 1 - Math.Abs(head.LeadingEdgeHeightMm - 4.5) / 6 + (head.SoleWidthMm - 20) / 60;
        // Soft forged steels feel best; a hollow head rings unless the steel itself is soft.
        var body = Materials.Get(d.BodyMaterial);
        var feel = d.Techs.Contains(TechTree.HollowBody) && body.Feel < 1 ? body.Feel - 0.2 : body.Feel;

        var values = new Dictionary<string, double>
        {
            ["TourProximity"] = Proximity(tour),
            ["TourSpin"] = tour.Launches.Average(l => l.BackspinRpm),
            ["TourLand"] = centreShot.LandAngleDeg,
            ["TourTurf"] = turfTour,
            ["AmCarry"] = am.Shots.Average(s => s.CarryM),
            ["AmGreen"] = GreenPct(am),
            ["AmSpin"] = am.Launches.Average(l => l.BackspinRpm),
            ["AmTurf"] = turfAm,
            ["Feel"] = feel
        };

        var rules = new List<string>();
        if (cor > CorLimit) rules.Add($"COR {cor:0.000} IS OVER THE {CorLimit:0.000} LIMIT");

        var warnings = head.Problems.ToList();
        CheckWeights(d, warnings);
        if (safety < 1.4) warnings.Add(safety < 1 ? "FACE CRACKS IN TESTING" : "FACE MAY CRACK: RETURNS LIKELY");
        if (Math.Abs(head.Mass.MassG - reference.Mass.MassG) > reference.Mass.MassG * 0.08)
            warnings.Add("HEAD WEIGHT IS FAR FROM A NORMAL SWING WEIGHT");
        if (wedge && head.LeadingEdgeHeightMm < 1.5) warnings.Add("LEADING EDGE DIGS");

        var heads = wedge ? 1 : 7;
        var process = heads * (wedge ? 22m : 14m)
                      + heads * body.Process
                      + (d.Techs.Contains(TechTree.HollowBody) ? heads * 6m : 0)
                      + (d.Techs.Contains(TechTree.MilledGrooves) ? 6m : 0)
                      + (wedge ? 8m : 60m); // shafts and grips

        var specs = new List<Metric>
        {
            new("HEAD MASS", $"{head.Mass.MassG:0.0} G"),
            new("CG BACK / HIGH", $"{head.CgDepthMm:0.0} / {head.CgHeightMm:0.0} MM"),
            new("MOI TWIST", $"{head.Mass.IzzGcm2:0}"),
            new("FACE COR", $"{cor:0.000}"),
            new("FACE STRENGTH", $"{safety:0.00}X")
        };
        if (wedge)
        {
            specs.Add(new("BOUNCE / SOLE", $"{d.BounceDeg:0} DEG / {head.SoleWidthMm:0} MM"));
            specs.Add(new("LEADING EDGE", $"{head.LeadingEdgeHeightMm:0.0} MM UP"));
        }

        return new DesignReport
        {
            Type = type,
            Head = head,
            Specs = specs,
            Tour =
            [
                new("BALL SPEED", $"{centre.BallSpeedMs * 2.23694:0.0} MPH"),
                new("LAUNCH / SPIN", $"{centre.LaunchDeg:0.0} DEG / {centre.BackspinRpm:0} RPM"),
                new("CARRY / PEAK", $"{centreShot.CarryM * Yards:0} / {centreShot.ApexM * Yards:0} YD"),
                new("LANDING ANGLE", $"{centreShot.LandAngleDeg:0} DEG"),
                new("PROXIMITY", Yd(values["TourProximity"]))
            ],
            Amateur =
            [
                new("AVG CARRY", Yd(values["AmCarry"])),
                new("ON THE GREEN", $"{values["AmGreen"]:0}%"),
                new("AVG SPIN", $"{values["AmSpin"]:0} RPM")
            ],
            RuleBreaks = rules,
            Warnings = warnings,
            DurabilitySafety = safety,
            Cor = cor,
            UnitCost = decimal.Round(MaterialCost(head) * heads + process, 2),
            Values = values,
            TourShot = centreShot,
            AmateurShots = am.Shots.Take(30).ToList()
        };
    }

    // ------------------------------------------------------------------ putter

    private const double GreenDecel = 0.5;        // m/s2, about stimp 11
    private const double HoleRadius = 0.054;
    private const double CaptureSpeed = 1.63;     // m/s at the hole's centre

    private static DesignReport EvaluatePutter(HeadDesign d)
    {
        var head = HeadBuilder.Build(EquipmentType.Putter, d);
        var insert = Materials.Find(d.InsertMaterial);
        var cor = insert?.Resilience ?? 0.80;
        // With no insert the strike is on the body: soft milled steel or copper feels better than 17-4.
        var feel = insert?.Feel ?? Math.Max(0.5, Materials.Get(d.BodyMaterial).Feel - 0.15);
        var izz = Math.Max(head.Mass.IzzGcm2, 50) * 1e-7;
        var m = head.Mass.MassG / 1000;
        var ballMass = ReferenceBall.Value.MassG / 1000;
        // A long head (front to back) gives a sight line that helps aim.
        var alignment = 1 - 0.15 * Math.Clamp((head.DepthMm - 25) / 70, 0, 1);
        var steadiness = 1 + Math.Max(0, Math.Abs(m - 0.355) - 0.03) * 3;

        double MakePct(SwingProfile swing, int seed, out double lagError)
        {
            var random = new Random(seed);
            var made = 0;
            var total = 0;
            var lag = new List<double>();
            foreach (var distance in new[] { 2.0, 3.5, 6.0, 12.0 })
            {
                // The golfer is used to this putter: they stroke it to finish 43 cm past on a centred hit.
                var target = Math.Sqrt(2 * GreenDecel * (distance + 0.43));
                var stroke = target / ((1 + cor) / (1 + ballMass / m));
                for (var i = 0; i < 200; i++)
                {
                    var toe = Gaussian(random) * swing.PuttToeSigmaMm / 1000;
                    var effective = 1 / (1 / m + toe * toe / izz);
                    var v = stroke * (1 + Gaussian(random) * swing.PuttSpeedSigma * steadiness) * (1 + cor) / (1 + ballMass / effective);
                    var twist = ballMass * v * toe / izz * 0.001 / 2; // radians over a 1 ms contact
                    var aim = Gaussian(random) * swing.PuttAimSigmaDeg * alignment * Math.PI / 180 + 0.9 * twist;
                    var rollout = v * v / (2 * GreenDecel);
                    if (distance >= 12)
                    {
                        var endX = rollout * Math.Cos(aim) - distance;
                        var endY = rollout * Math.Sin(aim);
                        lag.Add(Math.Sqrt(endX * endX + endY * endY));
                        continue;
                    }

                    total++;
                    var offset = distance * Math.Tan(aim);
                    var vHoleSq = v * v - 2 * GreenDecel * distance;
                    if (vHoleSq <= 0 || Math.Abs(offset) >= HoleRadius) continue;
                    var capture = CaptureSpeed * Math.Sqrt(1 - Math.Pow(offset / HoleRadius, 2));
                    if (Math.Sqrt(vHoleSq) <= capture) made++;
                }
            }

            lagError = lag.Average();
            return made * 100.0 / total;
        }

        var tourMake = MakePct(SwingProfile.Tour, 41, out var tourLag);
        var amMake = MakePct(SwingProfile.Amateur, 42, out var amLag);

        var values = new Dictionary<string, double>
        {
            ["TourMake"] = tourMake,
            ["TourLag"] = tourLag,
            ["AmMake"] = amMake,
            ["AmLag"] = amLag,
            ["Feel"] = feel
        };

        var warnings = head.Problems.ToList();
        CheckWeights(d, warnings);
        if (head.Mass.MassG < 300) warnings.Add("HEAD IS LIGHT: SPEED CONTROL SUFFERS");
        if (head.Mass.MassG > 420) warnings.Add("HEAD IS HEAVY: SPEED CONTROL SUFFERS");

        var rules = new List<string>();
        if (head.WidthMm > 178) rules.Add("HEAD IS OVER 7 INCHES HEEL TO TOE");
        if (head.DepthMm > head.WidthMm) rules.Add("HEAD IS DEEPER THAN IT IS WIDE");

        var process = 30m + (d.CavityBandMm > 0 ? 25m : 0) + (insert is null ? 0 : 8m) + PortCost(d);

        return new DesignReport
        {
            Type = EquipmentType.Putter,
            Head = head,
            Specs =
            [
                new("HEAD MASS", $"{head.Mass.MassG:0} G"),
                new("MOI TWIST", $"{head.Mass.IzzGcm2:0}"),
                new("CG BACK", $"{head.CgDepthMm:0.0} MM"),
                new("FACE", insert?.Name ?? "MILLED METAL"),
                new("FACE COR", $"{cor:0.00}")
            ],
            Tour =
            [
                new("MAKES (2-6 M)", $"{tourMake:0.0}%"),
                new("12 M LAG ERROR", $"{tourLag * 100:0} CM")
            ],
            Amateur =
            [
                new("MAKES (2-6 M)", $"{amMake:0.0}%"),
                new("12 M LAG ERROR", $"{amLag * 100:0} CM")
            ],
            RuleBreaks = rules,
            Warnings = warnings,
            DurabilitySafety = 9.99,
            Cor = cor,
            UnitCost = decimal.Round(MaterialCost(head) + process, 2),
            Values = values
        };
    }

    // ------------------------------------------------------------------ ball

    private static DesignReport EvaluateBall(BallDesign d)
    {
        var ball = BallModel.Build(d);
        var driver = ReferenceHead(EquipmentType.Driver);
        var driverDesign = ReferenceDesigns.Driver();
        var wedge = ReferenceHead(EquipmentType.Wedges);
        var wedgeDesign = ReferenceDesigns.Wedges();
        var driverCor = CenterCor(0.76, driver.FlexAreaMm2, Materials.Get(driverDesign.FaceMaterial), driverDesign.FaceThicknessMm, false);
        var loftFromCg = 0.08 * (driver.CgDepthMm - 35);

        ShotSet Drive(SwingProfile swing, int n, int seed) => Hit(driver, driverDesign, swing, n, seed,
            new HitSetup(swing.DriverMph, swing.DriverLoftAdd, swing.DriverAttack, 0.76, driverCor, 200, 1,
                ball.DriverSpinFactor, 305, 254, loftFromCg, true), ball);

        ShotSet Pitch(SwingProfile swing, int n, int seed) => Hit(wedge, wedgeDesign, swing, n, seed,
            new HitSetup(swing.WedgeMph, swing.WedgeLoftAdd, swing.WedgeAttack, 0.775, 0.775, wedge.Mass.MassG, 1,
                ball.WedgeSpinFactor / ReferenceBall.Value.WedgeSpinFactor, 0, 0, 0, false), ball);

        var tour = Drive(SwingProfile.Tour, TourSamples, 51);
        var am = Drive(SwingProfile.Amateur, AmateurSamples, 52);
        var tourWedge = Pitch(SwingProfile.Tour, 60, 53);
        var amWedge = Pitch(SwingProfile.Amateur, 80, 54);

        // Overall distance standard: a fixed 120 mph robot swing, judged against the reference ball's result.
        var ods = OverallDistance(ball, driver, driverDesign, driverCor, loftFromCg);
        var refOds = OverallDistance(ReferenceBall.Value, driver, driverDesign, driverCor, loftFromCg);

        var rules = new List<string>();
        if (ball.MassG > BallMassLimitG) rules.Add($"BALL WEIGHS {ball.MassG:0.00} G (MAX 45.93)");
        if (ods > refOds * 1.025) rules.Add($"FLIES {ods * Yards:0} YD IN THE DISTANCE TEST (MAX {refOds * 1.025 * Yards:0})");
        if (ball.SpeedFactor > 1.02) rules.Add("INITIAL VELOCITY IS OVER THE LIMIT");

        var warnings = ball.Problems.ToList();
        if (ball.Compression > 100) warnings.Add("FEELS VERY HARD TO CLUB GOLFERS");

        var values = new Dictionary<string, double>
        {
            ["TourTotal"] = tour.Shots.Average(s => s.TotalM),
            ["TourSide"] = StdDev(tour.Shots.Select(s => s.FinalRightM).ToList()),
            ["TourWedgeSpin"] = tourWedge.Launches.Average(l => l.BackspinRpm),
            ["AmTotal"] = am.Shots.Average(s => s.TotalM),
            ["AmWedgeSpin"] = amWedge.Launches.Average(l => l.BackspinRpm),
            ["Compression"] = ball.Compression
        };

        var core = Materials.Get(d.CoreMaterial);
        var cover = Materials.Get(d.CoverMaterial);
        var mantle = Materials.Find(d.MantleMaterial);
        var averageCost = (core.CostPerKg + cover.CostPerKg + (mantle?.CostPerKg ?? 0)) / (mantle is null ? 2 : 3);
        var dozenMaterial = (decimal)(ball.MassG * 12 / 1000) * averageCost;
        var process = 9m + (mantle is null ? 0 : 2m) + cover.Process;

        var centre = tour.Launches[0];
        return new DesignReport
        {
            Type = EquipmentType.Ball,
            Ball = ball,
            Specs =
            [
                new("WEIGHT", $"{ball.MassG:0.00} G"),
                new("COMPRESSION", $"{ball.Compression:0}"),
                new("SPEED (COR)", $"{ball.SpeedFactor * 100:0.0}%"),
                new("DRAG / LIFT", $"{ball.Aero.CdBase:0.000} / {ball.Aero.LiftScale:0.00}"),
                new("DISTANCE TEST", $"{ods * Yards:0} YD")
            ],
            Tour =
            [
                new("BALL SPEED", $"{centre.BallSpeedMs * 2.23694:0.0} MPH"),
                new("DRIVER SPIN", $"{centre.BackspinRpm:0} RPM"),
                new("AVG TOTAL", Yd(values["TourTotal"])),
                new("WEDGE SPIN", $"{values["TourWedgeSpin"]:0} RPM")
            ],
            Amateur =
            [
                new("AVG TOTAL", Yd(values["AmTotal"])),
                new("WEDGE SPIN", $"{values["AmWedgeSpin"]:0} RPM"),
                new("FEEL", ball.Compression < 75 ? "SOFT" : ball.Compression < 92 ? "MEDIUM" : "FIRM")
            ],
            RuleBreaks = rules,
            Warnings = warnings,
            DurabilitySafety = 9.99,
            Cor = ball.SpeedFactor,
            UnitCost = decimal.Round(dozenMaterial + process, 2),
            Values = values,
            TourShot = tour.Shots[0],
            AmateurShots = am.Shots.Take(30).ToList()
        };
    }

    private static double OverallDistance(BallModel ball, HeadModel driver, HeadDesign design, double cor, double loftFromCg)
    {
        var input = new StrikeInput(120 / 2.23694, driver.Mass.MassG / 1000, driver.Mass.IzzGcm2 * 1e-7,
            driver.Mass.IxxGcm2 * 1e-7, driver.CgDepthMm, cor, design.LoftDeg + 1 + loftFromCg, 0, 0, 0,
            driver.FaceCenterX - driver.Mass.CgX, driver.FaceCenterZ - driver.CgHeightMm, 0, 0, 305, 254,
            ball.DriverSpinFactor, ball.MassG / 1000, ball.SpeedFactor);
        var launch = Impact.Strike(input);
        return BallFlight.Fly(launch.BallSpeedMs, launch.LaunchDeg, 0, launch.BackspinRpm, 0, ball.Aero, ball.MassG / 1000).TotalM;
    }
}
