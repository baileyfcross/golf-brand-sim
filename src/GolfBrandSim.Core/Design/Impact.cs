namespace GolfBrandSim.Core.Design;

/// <summary>One strike: club delivery plus where on the face it was hit.</summary>
public readonly record struct StrikeInput(
    double ClubSpeedMs,
    double HeadMassKg,
    double IzzKgM2,
    double IxxKgM2,
    double CgDepthMm,
    double Cor,
    double DynamicLoftDeg,
    double AttackDeg,
    double FaceDeg,
    double PathDeg,
    double ToeFromCgMm,
    double AboveCgMm,
    double ToeFromCentreMm,
    double AboveCentreMm,
    double BulgeRadiusMm,
    double RollRadiusMm,
    double SpinFactor,
    double BallMassKg,
    double BallSpeedFactor);

/// <summary>What leaves the face.</summary>
public readonly record struct LaunchConditions(
    double BallSpeedMs,
    double LaunchDeg,
    double DirectionDeg,
    double BackspinRpm,
    double TiltDeg,
    double SpinLoftDeg);

/// <summary>
/// Oblique impact of a club head on a ball. Normal speed from momentum and the face's coefficient of restitution
/// (using the head's effective mass at the impact point, so off-centre hits lose speed according to MOI);
/// face twist from the angular impulse; gear-effect spin from the CG offset.
/// </summary>
public static class Impact
{
    private const double ContactSeconds = 0.00045;

    /// <summary>Tour-measured backspin per mph of club speed, by spin loft (degrees), centred strike.</summary>
    private static readonly (double Loft, double RpmPerMph)[] SpinTable =
    [
        (5, 8), (10, 17), (13, 22), (15, 27), (20, 52), (25, 79), (30, 98), (35, 110), (45, 128), (55, 140), (65, 146)
    ];

    /// <summary>Gear-effect constants: rpm per (mm offset x mm CG depth / MOI in g*cm2).</summary>
    public const double VerticalGear = 2600;
    public const double HorizontalGear = 4000;

    public static LaunchConditions Strike(in StrikeInput s)
    {
        var m = s.BallMassKg;
        var dx = s.ToeFromCgMm / 1000;
        var dz = s.AboveCgMm / 1000;
        var effectiveMass = 1 / (1 / s.HeadMassKg + dx * dx / s.IzzKgM2 + dz * dz / s.IxxKgM2);

        // Face roll: hitting high on a curved face adds loft.
        var loft = s.DynamicLoftDeg + (s.RollRadiusMm > 0 ? s.AboveCentreMm / s.RollRadiusMm * 180 / Math.PI : 0);
        var spinLoft = Math.Max(1, loft - s.AttackDeg);
        var sl = spinLoft * Math.PI / 180;

        var e = s.Cor * s.BallSpeedFactor;
        var vn = s.ClubSpeedMs * Math.Cos(sl) * (1 + e) / (1 + m / effectiveMass);
        var vt = s.ClubSpeedMs * Math.Sin(sl) * (2.0 / 7) / (1 + 2.0 / 7 * m / effectiveMass);
        var ballSpeed = Math.Sqrt(vn * vn + vt * vt);
        var launch = loft - Math.Atan2(vt, vn) * 180 / Math.PI;

        // Backspin: tour table, scaled by grooves/ball, minus vertical gear effect for strikes above the CG.
        var mph = s.ClubSpeedMs * 2.23694;
        var izzG = s.IzzKgM2 * 1e7;
        var ixxG = s.IxxKgM2 * 1e7;
        var backspin = SpinPerMph(spinLoft) * mph * s.SpinFactor
                       - VerticalGear * s.AboveCgMm * s.CgDepthMm / ixxG * (mph / 100);

        // Face twist from the off-centre angular impulse (toe hits open the face).
        var impulse = m * ballSpeed;
        var twistDeg = impulse * dx / s.IzzKgM2 * ContactSeconds / 2 * 180 / Math.PI;
        var bulgeDeg = s.BulgeRadiusMm > 0 ? s.ToeFromCentreMm / s.BulgeRadiusMm * 180 / Math.PI : 0;
        var face = s.FaceDeg + twistDeg + bulgeDeg;
        var direction = 0.85 * face + 0.15 * s.PathDeg;

        // D-plane spin-axis tilt plus horizontal gear effect (toe hits draw back).
        var faceToPath = (face - s.PathDeg) * Math.PI / 180;
        var tilt = Math.Atan2(Math.Sin(faceToPath), Math.Sin(sl));
        var sideSpin = backspin * Math.Tan(tilt) - HorizontalGear * s.ToeFromCgMm * s.CgDepthMm / izzG * (mph / 100);
        backspin = Math.Max(200, backspin);
        var tiltDeg = Math.Atan2(sideSpin, backspin) * 180 / Math.PI;
        var totalSpin = Math.Sqrt(backspin * backspin + sideSpin * sideSpin);

        return new LaunchConditions(ballSpeed, launch, direction, totalSpin, tiltDeg, spinLoft);
    }

    public static double SpinPerMph(double spinLoft)
    {
        if (spinLoft <= SpinTable[0].Loft) return SpinTable[0].RpmPerMph * spinLoft / SpinTable[0].Loft;
        for (var i = 1; i < SpinTable.Length; i++)
        {
            if (spinLoft <= SpinTable[i].Loft)
            {
                var (l0, r0) = SpinTable[i - 1];
                var (l1, r1) = SpinTable[i];
                return r0 + (r1 - r0) * (spinLoft - l0) / (l1 - l0);
            }
        }

        return SpinTable[^1].RpmPerMph;
    }

    /// <summary>Peak impact force (N) from the ball's momentum change over the contact time.</summary>
    public static double PeakForce(double ballMassKg, double ballSpeedMs) => 1.6 * ballMassKg * ballSpeedMs / ContactSeconds;
}

/// <summary>How a type of player swings: club speeds, delivery and how much their strikes scatter.</summary>
public sealed record SwingProfile(
    string Name,
    double DriverMph, double IronMph, double WedgeMph,
    double DriverAttack, double IronAttack, double WedgeAttack,
    double DriverLoftAdd, double IronLoftAdd, double WedgeLoftAdd,
    double SigmaToeMm, double SigmaHighMm, double MeanToeMm, double MeanHighMm,
    double FaceSigmaDeg, double PathSigmaDeg, double SpeedSigma,
    double PuttAimSigmaDeg, double PuttSpeedSigma, double PuttToeSigmaMm)
{
    public static SwingProfile Tour { get; } = new("TOUR PRO",
        117, 90, 80,
        -1.0, -4.3, -5.0,
        2.5, -13, -12,
        6, 4, 0, 2,
        0.9, 1.3, 0.015,
        0.65, 0.06, 3.5);

    public static SwingProfile Amateur { get; } = new("CLUB GOLFER",
        93, 76, 64,
        -2.0, -2.5, -3.0,
        3.5, -8, -8,
        13, 8, -2, -3,
        2.2, 3.2, 0.04,
        1.2, 0.11, 7);
}
