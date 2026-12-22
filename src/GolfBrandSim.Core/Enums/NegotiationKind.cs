namespace GolfBrandSim.Core.Enums;

/// <summary>Why the talks are happening.</summary>
public enum NegotiationKind
{
    /// <summary>Signing a free agent.</summary>
    NewSigning,

    /// <summary>Extending one of your golfers whose contract is about to end.</summary>
    Renewal,

    /// <summary>A rival has bid for one of your golfers; match it or lose them.</summary>
    RivalMatch
}
