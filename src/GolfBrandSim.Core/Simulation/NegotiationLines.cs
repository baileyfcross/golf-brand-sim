using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Simulation;

/// <summary>
/// What golfers say at the table. Every line hints at the golfer's hidden priorities.
/// Uppercase ASCII only: the game font covers ASCII 32-126.
/// </summary>
public static class NegotiationLines
{
    public static string Opening(NegotiationProfile profile) => (profile.Personality, profile.LineVariant) switch
    {
        (NegotiationPersonality.Security, 0) => "I'M LOOKING FOR A PARTNER FOR THE LONG HAUL.",
        (NegotiationPersonality.Security, _) => "I WANT TO KNOW WHAT I'M GETTING EVERY WEEK, FOR YEARS.",
        (NegotiationPersonality.CashNow, 0) => "LET'S TALK ABOUT WHAT YOU CAN PUT ON THE TABLE TODAY.",
        (NegotiationPersonality.CashNow, _) => "I'VE HEARD A LOT OF PROMISES. SHOW ME THE MONEY UP FRONT.",
        (NegotiationPersonality.Competitor, 0) => "I BACK MYSELF TO WIN. DON'T GET GREEDY WITH MY PURSE.",
        (NegotiationPersonality.Competitor, _) => "I'M HERE TO WIN TROPHIES. KEEP THE PAPERWORK SHORT.",
        (_, 0) => "SHOW ME A FAIR DEAL AND WE'LL GET THIS DONE.",
        _ => "I'VE DONE MY HOMEWORK ON WHAT I'M WORTH. LET'S HEAR IT."
    };

    public static string Complaint(NegotiationTerm term, double shortfall, bool durationTooLong) => term switch
    {
        NegotiationTerm.WeeklyRetainer => shortfall switch
        {
            > 0.35 => "THAT WEEKLY NUMBER IS AN INSULT.",
            > 0.12 => "I NEED MORE EACH WEEK TO MAKE THIS WORK.",
            _ => "BUMP THE RETAINER A LITTLE AND WE'RE CLOSE."
        },
        NegotiationTerm.SigningBonus => shortfall switch
        {
            > 0.35 => "WHERE'S THE MONEY UP FRONT?",
            > 0.12 => "THE SIGNING BONUS FEELS LIGHT.",
            _ => "A LITTLE MORE UP FRONT AND I'M IN."
        },
        NegotiationTerm.WinningsShare => shortfall switch
        {
            > 0.35 => "YOU WANT HOW MUCH OF MY WINNINGS?",
            > 0.12 => "THAT CUT OF MY WINNINGS IS TOO HIGH.",
            _ => "SHAVE A POINT OFF YOUR CUT."
        },
        _ => durationTooLong
            ? shortfall > 0.12 ? "I'M NOT TYING MYSELF DOWN THAT LONG." : "MAKE IT A FEW WEEKS SHORTER."
            : shortfall > 0.12 ? "THIS DEAL IS FAR TOO SHORT FOR ME." : "ADD A FEW MORE WEEKS TO THE DEAL."
    };

    public static string Praise(NegotiationTerm term) => term switch
    {
        NegotiationTerm.WeeklyRetainer => "THE WEEKLY MONEY IS GOOD.",
        NegotiationTerm.SigningBonus => "I LIKE THAT SIGNING BONUS.",
        NegotiationTerm.WinningsShare => "THAT CUT IS FAIR.",
        _ => "THE LENGTH WORKS FOR ME."
    };

    public static string RenewalOpening(NegotiationProfile profile) => profile.LineVariant == 0
        ? "MY DEAL IS NEARLY UP. SHOW ME YOU STILL WANT ME."
        : "I'VE PLAYED WELL FOR YOU. MY NEXT DEAL SHOULD REFLECT THAT.";

    public static string RivalMatchOpening(string rivalName) =>
        $"{rivalName.ToUpperInvariant()} MADE ME A BIG OFFER. MATCH IT OR I'M GONE.";

    public const string CloseOverall = "WE'RE CLOSE. SWEETEN IT A LITTLE.";

    public const string Insulted = "IS THIS A JOKE?";

    public const string Stalling = "YOU'RE NOT LISTENING.";

    public const string LowPatience = "MY PATIENCE IS WEARING THIN.";

    public const string Accepted = "YOU'VE GOT A DEAL.";

    public const string AcceptedEagerly = "WHERE DO I SIGN?";

    public const string WalkedAway = "I'M DONE HERE. CALL ME IN A FEW WEEKS.";

    public static string TermName(NegotiationTerm term) => term switch
    {
        NegotiationTerm.WeeklyRetainer => "WEEKLY RETAINER",
        NegotiationTerm.SigningBonus => "SIGNING BONUS",
        NegotiationTerm.WinningsShare => "BRAND CUT",
        _ => "CONTRACT LENGTH"
    };

    public static string PersonalityName(NegotiationPersonality personality) => personality switch
    {
        NegotiationPersonality.Security => "SECURITY",
        NegotiationPersonality.CashNow => "CASH NOW",
        NegotiationPersonality.Competitor => "COMPETITOR",
        _ => "BALANCED"
    };
}
