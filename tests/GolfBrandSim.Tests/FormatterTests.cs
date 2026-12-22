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

    [Theory]
    [InlineData(950, "950")]
    [InlineData(25_000, "25K")]
    [InlineData(999_400, "999K")]
    [InlineData(999_600, "1M")]
    [InlineData(1_400_000, "1.4M")]
    [InlineData(1_939_000, "1.9M")]
    [InlineData(8_200_000, "8.2M")]
    [InlineData(14_000_000, "14M")]
    [InlineData(-6_000, "-6K")]
    [InlineData(-1_250_000, "-1.3M")]
    public void Money_ShowsThousandsAsK_AndMillionsWithOneDecimal(int amount, string expected)
    {
        Assert.Equal(expected, Formatters.Money(amount));
    }

    [Theory]
    [InlineData(0.06, "6%")]
    [InlineData(0.055, "6%")]
    [InlineData(0.12, "12%")]
    public void Percent_UsesAPercentSign(double rate, string expected)
    {
        Assert.Equal(expected, Formatters.Percent((decimal)rate));
    }
}
