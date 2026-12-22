namespace GolfBrandSim.Core.Domain;

/// <summary>How one finished season went, kept for the history list.</summary>
public sealed record SeasonRecord(
    int Year,
    string ChampionName,
    int ChampionPoints,
    int BrandWins,
    int BrandMajors,
    int BrandTopTens,
    decimal CashChange,
    decimal BrandValue);
