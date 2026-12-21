using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Infrastructure.Seed;

namespace GolfBrandSim.Tests;

/// <summary>
/// The SpriteFont only covers ASCII 32-126, so any string the game can draw must stay in that range.
/// </summary>
public sealed class FontSafetyTests
{
    private static bool IsDrawable(char c) => c >= ' ' && c <= '~';

    [Theory]
    [InlineData(typeof(Brand))]                      // GolfBrandSim.Core
    [InlineData(typeof(InitialGameStateFactory))]    // GolfBrandSim.Infrastructure
    [InlineData(typeof(GolfBrandSim.Game.App.SaveGameStore))] // GolfBrandSim.Game
    public void AllStringLiterals_AreDrawableAscii(Type typeInAssembly)
    {
        using var stream = File.OpenRead(typeInAssembly.Assembly.Location);
        using var peReader = new PEReader(stream);
        var reader = peReader.GetMetadataReader();

        var offenders = new List<string>();
        var scanned = 0;
        var handle = MetadataTokens.UserStringHandle(1);
        while (!handle.IsNil)
        {
            var value = reader.GetUserString(handle);
            scanned++;
            if (value.Any(c => !IsDrawable(c) && c != '\n' && c != '\r' && c != '\t'))
                offenders.Add(value);
            handle = reader.GetNextHandle(handle);
        }

        Assert.True(scanned > 0, "no string literals found - scan is broken");
        Assert.Empty(offenders);
    }

    [Fact]
    public void ContractDecisionMessages_AreDrawableAscii()
    {
        var session = InitialGameStateFactory.Create("TEST BRAND", ProductCategory.Equipment, 1234);
        var state = session.State;
        var golfer = state.Golfers.OrderByDescending(g => g.Overall).First();
        var market = GolferMarketValueService.Calculate(golfer, state.SeasonStandings);
        var service = new ContractNegotiationService(new Random(5));

        var messages = new HashSet<string>();
        foreach (var factor in new[] { 0.1m, 0.5m, 0.75m, 0.9m, 1.0m, 1.2m, 1.5m })
        {
            for (var attempt = 0; attempt < 20; attempt++)
            {
                var offer = new ContractOffer(Guid.NewGuid(), golfer.Id,
                    market.MinSigningBonus * factor, market.MinWeeklyRetainer * factor,
                    market.MaxWinningsShare, 26, state.CurrentWeekNumber);
                messages.Add(service.Evaluate(offer, golfer, state.SeasonStandings, state.PlayerBrand, state.CurrentWeekNumber).Message);
            }
        }

        Assert.Contains(messages, m => m.StartsWith("OFFER REJECTED"));
        Assert.All(messages, m => Assert.All(m, c => Assert.True(IsDrawable(c), $"'{c}' (U+{(int)c:X4}) in \"{m}\"")));
    }
}
