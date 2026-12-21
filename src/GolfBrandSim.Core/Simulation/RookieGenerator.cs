using GolfBrandSim.Core.Domain;

namespace GolfBrandSim.Core.Simulation;

/// <summary>Invents the young golfers who take the places of those who retire.</summary>
public static class RookieGenerator
{
    private static readonly (string Country, string[] First, string[] Last)[] Nations =
    [
        ("USA", ["Tyler", "Mason", "Caleb", "Hunter", "Wyatt", "Austin", "Blake", "Garrett", "Trent", "Logan", "Dalton", "Reid"],
            ["Whitlock", "Harmon", "Pruitt", "Lockhart", "Sutter", "Bridger", "Calloway", "Fenwick", "Haskell", "Merritt", "Tolliver", "Yates"]),
        ("ENG", ["Oliver", "Harry", "Alfie", "Freddie", "Toby", "Rupert"], ["Ashworth", "Pemberton", "Langley", "Thornbury", "Wickham", "Redfern"]),
        ("SCO", ["Callum", "Fraser", "Hamish", "Lewis"], ["Drummond", "Kincaid", "Lennox", "Abernethy"]),
        ("IRL", ["Cormac", "Declan", "Eoin", "Ronan"], ["Brannigan", "Tierney", "Mulcahy", "Devlin"]),
        ("ESP", ["Alvaro", "Diego", "Hugo", "Iker"], ["Belmonte", "Quintana", "Salvatierra", "Montoro"]),
        ("FRA", ["Lucas", "Antoine", "Bastien", "Remy"], ["Delacourt", "Fournel", "Marchetti", "Vasseur"]),
        ("GER", ["Lukas", "Jonas", "Felix", "Moritz"], ["Brandauer", "Eichler", "Hollmann", "Reinhardt"]),
        ("SWE", ["Elias", "Axel", "Viktor", "Oskar"], ["Lindqvist", "Sandell", "Bergstrand", "Hallgren"]),
        ("RSA", ["Pieter", "Johan", "Ruan", "Christo"], ["Van Wyk", "Botha", "Kruger", "Steenkamp"]),
        ("AUS", ["Lachlan", "Jarrod", "Cooper", "Brodie"], ["Mitchell", "Thornton", "Gillard", "Paterson"]),
        ("JPN", ["Haruto", "Sota", "Kaito", "Yuma"], ["Morishita", "Okabe", "Hayakawa", "Nishimura"]),
        ("KOR", ["Min-Jun", "Do-Yun", "Seo-Jun", "Ha-Joon"], ["Bae", "Hwang", "Noh", "Seong"]),
        ("CAN", ["Liam", "Nolan", "Everett", "Brody"], ["Tremblay", "Mackenzie", "Rousseau", "Desjardins"]),
        ("ARG", ["Joaquin", "Tomas", "Facundo", "Nicolas"], ["Ferreyra", "Ledesma", "Sosa", "Villalba"])
    ];

    /// <summary>A golfer of 19 to 23, usually near the bottom of the tour, with a name not in <paramref name="takenNames"/>.</summary>
    public static Golfer Create(ISet<string> takenNames, Random random)
    {
        var (name, country) = PickName(takenNames, random);
        var age = random.Next(19, 24);
        // Older rookies arrive a little more finished.
        var level = 60 + (age - 19) * 0.8 + random.NextDouble() * 6;
        // Each has a lean: long hitters give up accuracy, and so on.
        int Skill(double lean = 4) => Math.Clamp((int)Math.Round(level + (random.NextDouble() - 0.5) * 2 * lean), 50, 80);
        var length = (random.NextDouble() - 0.5) * 12;

        var golfer = new Golfer(NewId(random), name, country, age,
            Math.Clamp((int)Math.Round(level + length), 50, 85),
            Math.Clamp((int)Math.Round(level - length * 0.7), 50, 80),
            Skill(), Skill(), Skill(), Skill(), Skill(),
            random.Next(26, 40), random.Next(26, 40));
        return golfer.WithPotential(GolferDevelopment.RollPotential(age, golfer.Overall, random));
    }

    private static (string Name, string Country) PickName(ISet<string> taken, Random random)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            // The tour is based in the USA, so more newcomers come from there than anywhere else.
            var nation = Nations[random.NextDouble() < 0.4 ? 0 : random.Next(1, Nations.Length)];
            var name = $"{nation.First[random.Next(nation.First.Length)]} {nation.Last[random.Next(nation.Last.Length)]}";
            if (taken.Add(name))
                return (name, nation.Country);
        }

        // Names are only reused with a suffix, so no two golfers on tour ever share one.
        var fallback = Nations[random.Next(Nations.Length)];
        var baseName = $"{fallback.First[random.Next(fallback.First.Length)]} {fallback.Last[random.Next(fallback.Last.Length)]}";
        var number = 2;
        while (!taken.Add($"{baseName} {number}"))
            number++;
        return ($"{baseName} {number}", fallback.Country);
    }

    /// <summary>An id from the same random stream, so a seeded game is repeatable.</summary>
    private static Guid NewId(Random random)
    {
        var bytes = new byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }
}
