using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Design;

/// <summary>
/// How a design compares with tour-standard gear: a sales score (50 = as good as what's on the shelves at the start
/// of the season) driven by club-golfer results, and skill points for tour golfers who play it.
/// </summary>
public sealed record DesignRating(double SalesScore, SkillDelta Skills, IReadOnlyList<Metric> VersusStandard);

public static class DesignRatings
{
    /// <summary>The market's gear improves through the season: sales score points lost per week.</summary>
    public const double SalesCreepPerWeek = 0.25;

    /// <summary>Tour-standard gear improves too: skill points lost per week in each skill a product touches.</summary>
    public const double SkillCreepPerWeek = 0.03;

    private static readonly Dictionary<EquipmentType, DesignReport> References = new();
    private static readonly object Sync = new();

    public static DesignReport Reference(EquipmentType type)
    {
        lock (Sync)
        {
            if (!References.TryGetValue(type, out var report))
            {
                report = DesignEvaluator.Evaluate(ReferenceDesigns.For(type, "TOUR STANDARD", 1));
                References[type] = report;
            }

            return report;
        }
    }

    public static DesignRating Rate(DesignReport report)
    {
        var reference = Reference(report.Type);
        double D(string key) => report.Values[key] - reference.Values[key];
        const double yd = DesignEvaluator.Yards;

        double sales;
        SkillDelta skills;
        var versus = new List<Metric>();

        switch (report.Type)
        {
            case EquipmentType.Driver:
                skills = new SkillDelta(
                    DrivingDistance: D("TourTotal") * yd / 2.0,
                    DrivingAccuracy: -D("TourSide") * yd * 1.0 + D("TourFairway") * 0.2,
                    Approach: 0, ShortGame: 0, Putting: 0);
                sales = 50 + D("AmTotal") * yd * 2 + D("AmFairway") - D("AmDistanceSpread") * yd;
                versus.Add(new("TOUR DISTANCE", Signed(D("TourTotal") * yd, "YD")));
                versus.Add(new("TOUR SPREAD", Signed(D("TourSide") * yd, "YD")));
                versus.Add(new("CLUB DISTANCE", Signed(D("AmTotal") * yd, "YD")));
                versus.Add(new("CLUB FAIRWAYS", Signed(D("AmFairway"), "%")));
                break;

            case EquipmentType.Irons:
                skills = new SkillDelta(0, 0,
                    Approach: -D("TourProximity") * yd * 0.8 + D("Feel") * 2,
                    ShortGame: 0, Putting: 0);
                sales = 50 + D("AmCarry") * yd + D("AmGreen") * 0.8 + D("Feel") * 5;
                versus.Add(new("TOUR PROXIMITY", Signed(D("TourProximity") * yd, "YD")));
                versus.Add(new("CLUB CARRY", Signed(D("AmCarry") * yd, "YD")));
                versus.Add(new("CLUB GREENS", Signed(D("AmGreen"), "%")));
                break;

            case EquipmentType.Wedges:
                skills = new SkillDelta(0, 0, 0,
                    ShortGame: D("TourSpin") / 350 + D("TourTurf") * 8 - D("TourProximity") * yd * 0.8,
                    Putting: 0);
                sales = 50 + D("AmSpin") / 250 + D("AmTurf") * 20 + D("AmGreen") * 0.2 + D("Feel") * 5;
                versus.Add(new("TOUR SPIN", Signed(D("TourSpin"), "RPM")));
                versus.Add(new("CLUB SPIN", Signed(D("AmSpin"), "RPM")));
                versus.Add(new("TURF (TOUR / CLUB)", $"{Signed(D("TourTurf") * 10, "")} / {Signed(D("AmTurf") * 10, "")}"));
                break;

            case EquipmentType.Putter:
                skills = new SkillDelta(0, 0, 0, 0,
                    Putting: D("TourMake") * 0.8 - D("TourLag") * 8);
                sales = 50 + D("AmMake") * 1.5 - D("AmLag") * 10 + D("Feel") * 8;
                versus.Add(new("TOUR MAKES", Signed(D("TourMake"), "%")));
                versus.Add(new("CLUB MAKES", Signed(D("AmMake"), "%")));
                versus.Add(new("CLUB LAG", Signed(D("AmLag") * 100, "CM")));
                break;

            default:
                skills = new SkillDelta(
                    DrivingDistance: D("TourTotal") * yd / 2.0,
                    DrivingAccuracy: 0, Approach: 0,
                    ShortGame: D("TourWedgeSpin") / 450,
                    Putting: 0);
                sales = 50 + D("AmTotal") * yd * 1.5 + D("AmWedgeSpin") / 250 - D("Compression") * 0.15;
                versus.Add(new("TOUR DISTANCE", Signed(D("TourTotal") * yd, "YD")));
                versus.Add(new("TOUR WEDGE SPIN", Signed(D("TourWedgeSpin"), "RPM")));
                versus.Add(new("CLUB DISTANCE", Signed(D("AmTotal") * yd, "YD")));
                break;
        }

        return new DesignRating(Math.Clamp(sales, 0, 100), skills.Clamped(), versus);
    }

    /// <summary>
    /// How far the tour standard has moved by a week, counted from the start of the game. Steady through the first
    /// season, then slower and slower toward a limit: the game never ends, so a standard that kept rising at full speed
    /// would leave every possible design worthless.
    /// </summary>
    public static double WeeksOfProgress(int totalWeek)
    {
        const int steady = 36;
        const double laterLimit = 54;
        var weeks = Math.Max(0, totalWeek - 1);
        return weeks <= steady ? weeks : steady + laterLimit * (1 - Math.Exp(-(weeks - steady) / laterLimit));
    }

    /// <summary>Sales score after the market has moved on for some weeks (<paramref name="week"/> counts from the start of the game).</summary>
    public static double SalesScoreAt(double score, int week) => Math.Clamp(score - SalesCreepPerWeek * WeeksOfProgress(week), 0, 100);

    /// <summary>Skill points after tour-standard gear has improved for some weeks (never flips a gain into a loss twice).</summary>
    public static SkillDelta SkillsAt(SkillDelta skills, int week)
    {
        var creep = SkillCreepPerWeek * WeeksOfProgress(week);
        static double Apply(double value, double creep) => value == 0 ? 0 : value - creep;
        return new SkillDelta(
            Apply(skills.DrivingDistance, creep), Apply(skills.DrivingAccuracy, creep), Apply(skills.Approach, creep),
            Apply(skills.ShortGame, creep), Apply(skills.Putting, creep)).Clamped();
    }

    private static string Signed(double value, string unit) =>
        $"{(value >= 0 ? "+" : "")}{value:0.0}{(unit.Length > 0 ? " " + unit : "")}";
}
