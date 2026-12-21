namespace GolfBrandSim.Core.Design;

/// <summary>
/// Ball aerodynamics. Drag rises with spin ratio S = r*omega/v; lift saturates with S (see <see cref="BallFlight"/>).
/// Constants are fitted to tour launch-monitor averages (driver to pitching wedge, within about 3% carry).
/// </summary>
public sealed record BallAero(double CdBase, double CdSpin, double LiftScale)
{
    public static BallAero Reference { get; } = new(0.220, 0.30, 1.0);

    /// <summary>Coverage and depth of the dimples. Shallow dimples lift more (balloon); deep ones knuckle.</summary>
    public static BallAero FromDimples(int count, double depthMm, bool optimised)
    {
        const double refCoverage = 0.8746; // 1 - exp(-332/160)
        var coverage = 1 - Math.Exp(-count / 160.0);
        var depth = (depthMm - 0.21) / 0.21;
        var cd = Reference.CdBase * (1 + 0.55 * depth * depth + 0.6 * (refCoverage - coverage))
                 + 0.00012 * Math.Max(0, count - 420);
        if (optimised) cd *= 0.96;
        var lift = Reference.LiftScale * (1 - 0.35 * depth) * (1 + 0.3 * (coverage - refCoverage));
        return new BallAero(cd, Reference.CdSpin, lift);
    }
}

public readonly record struct FlightPoint(double X, double Right, double Z);

/// <summary>Where a shot ended up. Distances in metres; Right is positive to the right of the target line.</summary>
public sealed record FlightResult(
    double CarryM,
    double TotalM,
    double ApexM,
    double CarryRightM,
    double FinalRightM,
    double LandAngleDeg,
    double FlightTimeS,
    IReadOnlyList<FlightPoint> Path);

/// <summary>Integrates a golf shot through the air (drag, Magnus lift, gravity, spin decay), then rolls it out.</summary>
public static class BallFlight
{
    public const double AirDensity = 1.194;
    public const double BallRadiusM = 0.021335;
    public const double ReferenceBallMassKg = 0.04593;
    private const double Gravity = 9.81;
    private const double SpinDecaySeconds = 25;

    /// <summary>Lift saturates with spin ratio: Cl = LiftMax * S / (S + LiftHalf). Fitted to tour launch-monitor averages.</summary>
    public const double LiftMax = 0.45;
    public const double LiftHalf = 0.15;

    public static FlightResult Fly(double speedMs, double launchDeg, double directionDeg, double backspinRpm, double tiltDeg,
        BallAero aero, double ballMassKg = ReferenceBallMassKg, bool keepPath = false, double groundFirmness = 1.0)
    {
        var launch = launchDeg * Math.PI / 180;
        var dir = directionDeg * Math.PI / 180;
        var tilt = tiltDeg * Math.PI / 180;

        // x forward, y left, z up. Backspin axis points to the right (-y); tilt rotates it to curve the ball.
        double x = 0, y = 0, z = 0;
        var vx = speedMs * Math.Cos(launch) * Math.Cos(dir);
        var vy = -speedMs * Math.Cos(launch) * Math.Sin(dir);
        var vz = speedMs * Math.Sin(launch);
        var ax = 0.0;
        var ay = -Math.Cos(tilt);
        var az = -Math.Sin(tilt);
        var omega0 = Math.Abs(backspinRpm) * 2 * Math.PI / 60;
        var k = 0.5 * AirDensity * Math.PI * BallRadiusM * BallRadiusM / ballMassKg;

        var path = keepPath ? new List<FlightPoint> { new(0, 0, 0) } : null;
        double t = 0, apex = 0;
        const double dt = 0.01;
        double px = 0, py = 0, pz = 0, pvx = vx, pvy = vy, pvz = vz;

        void Accel(double vxi, double vyi, double vzi, double time, out double axo, out double ayo, out double azo)
        {
            var v = Math.Sqrt(vxi * vxi + vyi * vyi + vzi * vzi);
            var omega = omega0 * Math.Exp(-time / SpinDecaySeconds);
            var s = v > 0.1 ? BallRadiusM * omega / v : 0;
            var cd = aero.CdBase + aero.CdSpin * s;
            var cl = aero.LiftScale * LiftMax * s / (s + LiftHalf);
            // lift direction = axis x v
            var lx = ay * vzi - az * vyi;
            var ly = az * vxi - ax * vzi;
            var lz = ax * vyi - ay * vxi;
            axo = -k * cd * v * vxi + k * cl * v * lx;
            ayo = -k * cd * v * vyi + k * cl * v * ly;
            azo = -k * cd * v * vzi + k * cl * v * lz - Gravity;
        }

        var steps = 0;
        while (steps++ < 3000)
        {
            px = x; py = y; pz = z; pvx = vx; pvy = vy; pvz = vz;
            // Midpoint (RK2) step.
            Accel(vx, vy, vz, t, out var a1x, out var a1y, out var a1z);
            var mvx = vx + a1x * dt / 2;
            var mvy = vy + a1y * dt / 2;
            var mvz = vz + a1z * dt / 2;
            Accel(mvx, mvy, mvz, t + dt / 2, out var a2x, out var a2y, out var a2z);
            x += mvx * dt;
            y += mvy * dt;
            z += mvz * dt;
            vx += a2x * dt;
            vy += a2y * dt;
            vz += a2z * dt;
            t += dt;
            apex = Math.Max(apex, z);
            if (path is not null && steps % 5 == 0) path.Add(new FlightPoint(x, -y, Math.Max(0, z)));
            if (z < 0 && t > 0.05) break;
        }

        // Interpolate the landing point.
        var f = pz / Math.Max(1e-9, pz - z);
        var landX = px + (x - px) * f;
        var landY = py + (y - py) * f;
        var landVx = pvx + (vx - pvx) * f;
        var landVy = pvy + (vy - pvy) * f;
        var landVz = pvz + (vz - pvz) * f;
        var horizontal = Math.Sqrt(landVx * landVx + landVy * landVy);
        var landAngle = Math.Atan2(-landVz, horizontal) * 180 / Math.PI;
        var spinAtLanding = backspinRpm * Math.Exp(-t / SpinDecaySeconds);

        // Roll-out: steep landings and backspin kill the bounce.
        var roll = Math.Max(0, horizontal * (0.9 - landAngle / 90) * 2.2 * groundFirmness - spinAtLanding / 1000 * 1.5);
        var heading = Math.Atan2(landVy, landVx);
        var finalX = landX + roll * Math.Cos(heading);
        var finalY = landY + roll * Math.Sin(heading);
        path?.Add(new FlightPoint(landX, -landY, 0));

        return new FlightResult(
            CarryM: Math.Sqrt(landX * landX + landY * landY) * Math.Sign(landX),
            TotalM: Math.Sqrt(finalX * finalX + finalY * finalY) * Math.Sign(finalX),
            ApexM: apex,
            CarryRightM: -landY,
            FinalRightM: -finalY,
            LandAngleDeg: landAngle,
            FlightTimeS: t,
            Path: (IReadOnlyList<FlightPoint>?)path ?? []);
    }
}
