using GolfBrandSim.Core.Domain;

namespace GolfBrandSim.Core.Enums;

/// <summary>Outcome of <see cref="Brand.InvestInResearch"/>.</summary>
public enum ResearchInvestmentResult
{
    /// <summary>Cash was spent and progress added; the track is still locked.</summary>
    Invested,

    /// <summary>Cash was spent and the track unlocked.</summary>
    Unlocked,

    /// <summary>Nothing charged: the brand cannot afford the investment.</summary>
    InsufficientCash,

    /// <summary>Nothing charged: the track was already unlocked.</summary>
    AlreadyUnlocked,

    /// <summary>Nothing charged: the amount was zero or negative.</summary>
    InvalidAmount
}
