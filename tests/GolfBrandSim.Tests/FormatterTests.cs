using GolfBrandSim.Core.Enums;
using GolfBrandSim.Game.UI;

namespace GolfBrandSim.Tests;

public sealed class FormatterTests
{
    [Fact]
    public void LedgerType_GivesEveryEntryTypeAReadableLabel()
    {
        foreach (var type in Enum.GetValues<FinanceEntryType>())
        {
            var label = Formatters.LedgerType(type);

            // A new enum value without its own label would fall through to the raw name, e.g. "OPERATINGEXPENSE".
            Assert.NotEqual(type.ToString().ToUpperInvariant(), label);
            Assert.All(label, c => Assert.True(PixelFont.IsSupported(c), $"'{c}' in {label}"));
        }
    }
}
