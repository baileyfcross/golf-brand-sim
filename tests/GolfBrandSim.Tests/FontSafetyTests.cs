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
    public void NegotiationLines_AreDrawableAscii()
    {
        var session = InitialGameStateFactory.Create("TEST BRAND", ProductCategory.Equipment, 1234);
        var state = session.State;
        var service = new ContractNegotiationService(new Random(5));

        var lines = new HashSet<string>();
        foreach (var golfer in state.Golfers)
        {
            foreach (var factor in new[] { 0.3m, 0.8m, 0.95m, 1.0m, 1.1m, 1.6m })
            {
                var negotiation = service.Start(golfer, state.SeasonStandings, 1);
                var market = negotiation.Market;
                for (var round = 0; round < 8 && negotiation.Status == NegotiationStatus.Open; round++)
                {
                    var step = factor + round * 0.03m;
                    service.Submit(negotiation, new ContractOffer(Guid.NewGuid(), golfer.Id,
                        market.MinSigningBonus * step, market.MinWeeklyRetainer * step,
                        market.MaxWinningsShare * (2m - step), 8 + round * 12, 1));
                }

                foreach (var exchange in negotiation.History)
                    lines.Add(exchange.GolferLine);
            }
        }

        Assert.Contains(NegotiationLines.WalkedAway, lines);
        Assert.Contains(lines, l => l.Contains(NegotiationLines.Accepted) || l.Contains(NegotiationLines.AcceptedEagerly));
        Assert.All(lines, l => Assert.All(l, c => Assert.True(IsDrawable(c), $"'{c}' (U+{(int)c:X4}) in \"{l}\"")));
    }
}
