namespace GolfBrandSim.Core.Enums;

/// <summary>Hidden negotiating style of a golfer. Decides which contract terms they care about most.</summary>
public enum NegotiationPersonality
{
    /// <summary>Weighs terms roughly like the market does.</summary>
    Balanced,

    /// <summary>Wants a steady weekly retainer and a long contract; barely cares about the signing bonus.</summary>
    Security,

    /// <summary>Wants money up front; flexible on the weekly retainer.</summary>
    CashNow,

    /// <summary>Backs themselves to win: hates giving up a cut of winnings and prefers short deals.</summary>
    Competitor
}
