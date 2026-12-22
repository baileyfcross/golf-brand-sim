using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;

namespace GolfBrandSim.Core.Design;

public enum SkinRarity
{
    Common,
    Uncommon,
    Rare,
    Epic,
    Legendary
}

/// <summary>How a skin's surface catches the light in the 3D preview.</summary>
public enum SkinFinish
{
    Matte,
    Gloss,
    Chrome,
    Iridescent
}

public readonly record struct SkinColor(byte R, byte G, byte B);

/// <summary>
/// A paint job for one kind of equipment. Primary covers the body (or ball cover), Secondary the crown, face and
/// cavity, Accent the weights and inserts. Rarer skins sell a little better.
/// </summary>
public sealed record Skin(
    string Id,
    string Name,
    EquipmentType Type,
    SkinRarity Rarity,
    SkinFinish Finish,
    SkinColor Primary,
    SkinColor Secondary,
    SkinColor Accent)
{
    /// <summary>The factory finish every design starts with.</summary>
    public bool IsStock => Id.EndsWith(":STOCK", StringComparison.Ordinal);
}

/// <summary>One card out of a pack.</summary>
public sealed record PackCard(Skin Skin, bool IsNew, int DuplicatePoints);

/// <summary>All skins (12 for each kind of equipment), pack odds and the sales bonus by rarity.</summary>
public static class SkinCatalog
{
    public const int CardsPerPack = 3;
    /// <summary>Fan points needed to buy a pack.</summary>
    public const int PackPointCost = 250;

    private sealed record Look(string Key, string Name, SkinRarity Rarity, SkinFinish Finish, SkinColor P, SkinColor S, SkinColor A);

    private static SkinColor C(int r, int g, int b) => new((byte)r, (byte)g, (byte)b);

    // Each kind of equipment gets these twelve looks.
    private static readonly Look[] Looks =
    [
        new("STOCK", "FACTORY", SkinRarity.Common, SkinFinish.Gloss, C(178, 182, 190), C(150, 154, 162), C(212, 176, 92)),
        new("MIDNIGHT", "MIDNIGHT MATTE", SkinRarity.Common, SkinFinish.Matte, C(38, 40, 48), C(28, 30, 36), C(120, 124, 136)),
        new("ARCTIC", "ARCTIC WHITE", SkinRarity.Common, SkinFinish.Gloss, C(236, 238, 242), C(200, 206, 214), C(90, 150, 220)),
        new("OLIVE", "FIELD OLIVE", SkinRarity.Common, SkinFinish.Matte, C(96, 108, 66), C(70, 80, 48), C(200, 180, 120)),
        new("CRIMSON", "CRIMSON FURY", SkinRarity.Uncommon, SkinFinish.Gloss, C(178, 28, 40), C(40, 20, 24), C(240, 240, 240)),
        new("COBALT", "COBALT STORM", SkinRarity.Uncommon, SkinFinish.Gloss, C(30, 74, 190), C(16, 30, 80), C(250, 210, 60)),
        new("TOXIC", "TOXIC LIME", SkinRarity.Uncommon, SkinFinish.Gloss, C(150, 230, 40), C(24, 28, 24), C(255, 255, 255)),
        new("GUNMETAL", "GUNMETAL CHROME", SkinRarity.Rare, SkinFinish.Chrome, C(110, 116, 128), C(70, 74, 84), C(230, 70, 60)),
        new("SUNSET", "SUNSET BLAZE", SkinRarity.Rare, SkinFinish.Gloss, C(250, 120, 40), C(200, 40, 90), C(255, 220, 120)),
        new("ROSEGOLD", "ROSE GOLD", SkinRarity.Epic, SkinFinish.Chrome, C(232, 160, 140), C(190, 120, 110), C(255, 236, 220)),
        new("AURORA", "AURORA SHIFT", SkinRarity.Epic, SkinFinish.Iridescent, C(80, 220, 200), C(150, 90, 230), C(255, 255, 255)),
        new("MOLTEN", "MOLTEN GOLD", SkinRarity.Legendary, SkinFinish.Iridescent, C(255, 190, 40), C(230, 120, 20), C(255, 250, 220))
    ];

    public static IReadOnlyList<Skin> All { get; } =
        Enum.GetValues<EquipmentType>()
            .SelectMany(type => Looks.Select(look => new Skin(
                $"{type.ToString().ToUpperInvariant()}:{look.Key}",
                $"{look.Name} {TypeWord(type)}",
                type, look.Rarity, look.Finish, look.P, look.S, look.A)))
            .ToList();

    private static readonly Dictionary<string, Skin> ById = All.ToDictionary(s => s.Id);

    public static Skin? Find(string? id) => id is null ? null : ById.GetValueOrDefault(id);

    public static Skin Stock(EquipmentType type) => ById[$"{type.ToString().ToUpperInvariant()}:STOCK"];

    /// <summary>The skin with this id, or the stock skin for the type if there is none.</summary>
    public static Skin For(EquipmentType type, string? id) => Find(id) is { } skin && skin.Type == type ? skin : Stock(type);

    public static IReadOnlyList<Skin> ForType(EquipmentType type) => All.Where(s => s.Type == type).ToList();

    private static string TypeWord(EquipmentType type) => type switch
    {
        EquipmentType.Driver => "DRIVER",
        EquipmentType.Irons => "IRONS",
        EquipmentType.Wedges => "WEDGE",
        EquipmentType.Putter => "PUTTER",
        _ => "BALL"
    };

    /// <summary>Extra sales a product gets from wearing a skin of this rarity (stock skins add nothing).</summary>
    public static double SalesBonus(Skin skin) => skin.IsStock ? 0 : skin.Rarity switch
    {
        SkinRarity.Common => 0.02,
        SkinRarity.Uncommon => 0.04,
        SkinRarity.Rare => 0.06,
        SkinRarity.Epic => 0.09,
        _ => 0.12
    };

    /// <summary>Fan points back for a skin you already own.</summary>
    public static int DuplicatePoints(SkinRarity rarity) => rarity switch
    {
        SkinRarity.Common => 5,
        SkinRarity.Uncommon => 10,
        SkinRarity.Rare => 20,
        SkinRarity.Epic => 40,
        _ => 80
    };

    /// <summary>
    /// Fan points a sponsored golfer earns the brand for one finish: win 100, top 5 40, top 10 20, top 25 8,
    /// made cut 3 (majors count double).
    /// </summary>
    public static int FanPointsFor(TournamentStanding standing, bool major)
    {
        var points = standing.Place switch
        {
            1 => 100,
            <= 5 => 40,
            <= 10 => 20,
            <= 25 => 8,
            _ => standing.MadeCut ? 3 : 0
        };
        return major ? points * 2 : points;
    }

    /// <summary>Chance of each rarity per card (percent). The last card in a pack is at least uncommon.</summary>
    public static int Weight(SkinRarity rarity) => rarity switch
    {
        SkinRarity.Common => 55,
        SkinRarity.Uncommon => 25,
        SkinRarity.Rare => 12,
        SkinRarity.Epic => 6,
        _ => 2
    };

    public static SkinRarity RollRarity(Random random, bool atLeastUncommon)
    {
        var rarities = Enum.GetValues<SkinRarity>().Where(r => !atLeastUncommon || r != SkinRarity.Common).ToList();
        var roll = random.Next(rarities.Sum(Weight));
        foreach (var rarity in rarities)
        {
            roll -= Weight(rarity);
            if (roll < 0) return rarity;
        }

        return rarities[^1];
    }

    /// <summary>
    /// Opens one of the brand's packs: three random skins (never stock). New skins join the collection; duplicates are
    /// turned into fan points. Returns no cards if the brand has no packs.
    /// </summary>
    public static IReadOnlyList<PackCard> OpenPack(Brand brand, Random random)
    {
        if (!brand.UsePack())
            return [];

        var cards = new List<PackCard>();
        for (var i = 0; i < CardsPerPack; i++)
        {
            var rarity = RollRarity(random, atLeastUncommon: i == CardsPerPack - 1);
            var pool = All.Where(s => s.Rarity == rarity && !s.IsStock).ToList();
            var skin = pool[random.Next(pool.Count)];
            var isNew = brand.AddSkin(skin.Id);
            var points = isNew ? 0 : DuplicatePoints(rarity);
            brand.AddFanPoints(points);
            cards.Add(new PackCard(skin, isNew, points));
        }

        return cards;
    }
}
