namespace GolfBrandSim.Core.Domain;

/// <summary>
/// A rival brand's offer for one of the player's golfers. The player must match it (re-sign the golfer)
/// or let them go before advancing past <see cref="AnswerByWeek"/>, or the golfer leaves.
/// </summary>
/// <param name="BidFactor">How far above the golfer's market value the rival bid (1.2 = 20% more).</param>
public sealed record RivalBid(Guid GolferId, Guid RivalBrandId, decimal BidFactor, int AnswerByWeek);
