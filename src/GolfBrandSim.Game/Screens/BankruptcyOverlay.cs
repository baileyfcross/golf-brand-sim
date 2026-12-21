using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace GolfBrandSim.Game.Screens;

/// <summary>The end of a game: the brand ran out of money. Shows what it achieved; the screens stay open to look at.</summary>
public sealed class BankruptcyOverlay
{
    private readonly Hotspots _hot = new();
    private readonly Action? _openMenu;

    public BankruptcyOverlay(Action? openMenu) => _openMenu = openMenu;

    public bool IsOpen { get; private set; }

    public void Open() => IsOpen = true;

    public void HandleInput(InputState input)
    {
        if (input.IsNewKeyPress(Keys.Escape))
        {
            IsOpen = false;
            return;
        }

        _hot.Handle(input);
    }

    public static Rectangle PanelBounds(Rectangle frame)
    {
        const int width = 820;
        const int height = 400;
        return new Rectangle((frame.Width - width) / 2, (frame.Height - height) / 2, width, height);
    }

    /// <summary>The menu button; public so tests can click it.</summary>
    public static Rectangle MenuButton(Rectangle frame)
    {
        var panel = PanelBounds(frame);
        return new Rectangle(panel.Right - 24 - 300, panel.Bottom - 64, 300, 44);
    }

    public void Draw(UiContext ui, GameState state)
    {
        _hot.Clear();
        var frame = ui.ViewportBounds;
        ui.FillRectangle(frame, Color.Black * 0.7f);
        var panel = PanelBounds(frame);
        var brand = state.PlayerBrand;
        UiToolkit.DrawPanel(ui, panel, "BANKRUPT");
        var x = panel.X + 24;
        var width = panel.Width - 48;

        ui.DrawText(ui.FitText($"{brand.Name.ToUpperInvariant()} HAS CLOSED", width, 2), new Vector2(x, panel.Y + 64), Theme.Negative, 2);
        ui.DrawText($"CASH STAYED BELOW ZERO FOR {BankService.WeeksToRecover} WEEKS IN A ROW AND THE BANK CALLED TIME.",
            new Vector2(x, panel.Y + 100), Theme.TextPrimary, 1);

        // Finished seasons are in the history; the one being played (or just played) is still on the brand.
        var strip = new Rectangle(x, panel.Y + 136, width, 100);
        var seasons = state.History.Count + 1;
        var wins = state.History.Sum(r => r.BrandWins) + brand.SeasonWins;
        var majors = state.History.Sum(r => r.BrandMajors) + brand.SeasonMajors;
        var topTens = state.History.Sum(r => r.BrandTopTens) + brand.SeasonTopTens;
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(strip, 4, 0), "LASTED", $"{state.TotalWeek - 1} WEEKS", seasons == 1 ? "1 SEASON" : $"{seasons} SEASONS");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(strip, 4, 1), "WINS", wins.ToString(), $"{majors} IN MAJORS");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(strip, 4, 2), "TOP TENS", topTens.ToString(), "BY YOUR GOLFERS");
        UiToolkit.DrawSummaryCard(ui, UiToolkit.CardSlot(strip, 4, 3), "FINAL CASH", Formatters.Money(brand.CashBalance),
            $"LOANS {Formatters.Money(BankService.Owed(brand))}");

        ui.DrawText("START A NEW GAME FROM THE MENU, OR LOOK BACK THROUGH THIS ONE.", new Vector2(x, panel.Bottom - 104), Theme.TextMuted, 1);
        var menu = MenuButton(frame);
        Button(ui, menu, "MAIN MENU", true, () => _openMenu?.Invoke());
        Button(ui, new Rectangle(x, menu.Y, 260, menu.Height), "LOOK AROUND", false, () => IsOpen = false);
    }

    private void Button(UiContext ui, Rectangle bounds, string label, bool primary, Action click)
    {
        var hovered = _hot.IsHovered(bounds);
        ui.FillRectangle(bounds, hovered ? Theme.AccentHighlight : primary ? Theme.Accent : Theme.PanelRaised);
        ui.DrawBorder(bounds, hovered || primary ? Theme.AccentHighlight : Theme.PanelBorder, 2);
        ui.DrawCenteredText(label, bounds, hovered || primary ? Theme.Header : Theme.TextPrimary, 2);
        _hot.Click(bounds, click);
    }
}
