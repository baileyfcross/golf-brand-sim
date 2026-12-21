using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

public sealed class GolfersScreen : IScreen
{
    private static readonly int[] ColumnWidths = [230, 55, 50, 60, 65, 65, 60, 65, 280];
    private const int SortButtonWidth = 250;
    private const int SortButtonHeight = 40;

    private readonly SortableTable _table = new();
    private readonly Action<Guid>? _openGolfer;
    private GolferSortField _sortField = GolferSortField.Skill;

    public GolfersScreen(Action<Guid>? openGolfer = null) => _openGolfer = openGolfer;

    public string TabLabel => "GOLFERS";

    public void HandleInput(InputState input, GameSession session, Rectangle bounds)
    {
        if (_table.HandleInput(input) is { } golferId)
        {
            _openGolfer?.Invoke(golferId);
            return;
        }

        // The buttons pick the base order; a header sort sits on top of it until a button is pressed.
        if (input.IsNewLeftClick() && TrySetSortFromButtonClick(input.MousePosition, bounds))
            _table.ClearSort();
    }

    public void Draw(UiContext ui, GameSession session, Rectangle bounds)
    {
        UiToolkit.DrawPanel(ui, bounds, "GOLFER DATABASE");
        DrawSortButtons(ui, bounds);
        var hintButton = GetSortButtonBounds(bounds, 2);
        ui.DrawText(ui.FitText("OR CLICK ANY HEADER. CLICK A GOLFER TO OPEN THEM IN THE MARKET.", bounds.Right - 16 - hintButton.Right - 16, 1),
            new Vector2(hintButton.Right + 16, hintButton.Y + 12), Theme.TextMuted, 1);

        var contracts = session.State.PlayerBrand.Contracts
            .Where(contract => contract.IsActiveForWeek(session.State.CurrentWeekNumber))
            .ToDictionary(contract => contract.GolferId);
        var competitorOwners = session.State.CompetitorBrands
            .SelectMany(brand => brand.SponsoredGolferIds.Select(golferId => new { golferId, brand.Name }))
            .GroupBy(entry => entry.golferId)
            .ToDictionary(group => group.Key, group => group.First().Name);

        var rows = OrderGolfers(session.State.Golfers, contracts)
            .Select(golfer => new TableRow(BuildRow(golfer, contracts, competitorOwners), golfer.Id))
            .ToArray();

        _table.Draw(ui, GetTableBounds(bounds), ["NAME", "CTR", "AGE", "OVR", "DRIVE", "APP", "PUT", "MKT", "STATUS"],
            ColumnWidths, rows);
    }

    private void DrawSortButtons(UiContext ui, Rectangle bounds)
    {
        // No button is lit while a header sort is in charge.
        var byButton = _table.SortColumn < 0;
        DrawSortButton(ui, GetSortButtonBounds(bounds, 0), "SORT RATING", byButton && _sortField == GolferSortField.Skill);
        DrawSortButton(ui, GetSortButtonBounds(bounds, 1), "SORT POPULARITY", byButton && _sortField == GolferSortField.Popularity);
        DrawSortButton(ui, GetSortButtonBounds(bounds, 2), "SORT SHARE", byButton && _sortField == GolferSortField.ContractShare);
    }

    private static void DrawSortButton(UiContext ui, Rectangle buttonBounds, string label, bool active)
    {
        var fill = active ? Theme.Accent : Theme.PanelRaised;
        var text = active ? Theme.Header : Theme.TextPrimary;
        ui.FillRectangle(buttonBounds, fill);
        ui.DrawBorder(buttonBounds, active ? Theme.AccentHighlight : Theme.PanelBorder, 2);
        ui.DrawCenteredText(label, buttonBounds, text, 2);
    }

    private bool TrySetSortFromButtonClick(Point point, Rectangle bounds)
    {
        for (var index = 0; index < 3; index++)
        {
            if (!GetSortButtonBounds(bounds, index).Contains(point))
                continue;

            _sortField = (GolferSortField)index;
            return true;
        }

        return false;
    }

    private static Rectangle GetTableBounds(Rectangle bounds)
    {
        return new Rectangle(bounds.X + 16, bounds.Y + 108, bounds.Width - 32, bounds.Height - 124 - TableScroller.HintHeight);
    }

    private static Rectangle GetSortButtonBounds(Rectangle bounds, int index)
    {
        return new Rectangle(bounds.X + 16 + index * (SortButtonWidth + 12), bounds.Y + 52, SortButtonWidth, SortButtonHeight);
    }

    private IEnumerable<Golfer> OrderGolfers(IReadOnlyList<Golfer> golfers, IReadOnlyDictionary<Guid, SponsorshipContract> contracts)
    {
        return _sortField switch
        {
            GolferSortField.Popularity => golfers.OrderByDescending(golfer => golfer.Popularity).ThenByDescending(golfer => golfer.Overall),
            GolferSortField.ContractShare => golfers.OrderByDescending(golfer => contracts.TryGetValue(golfer.Id, out var contract) ? contract.WinningsShareRate : -1m)
                .ThenByDescending(golfer => golfer.Overall),
            _ => golfers.OrderByDescending(golfer => golfer.Overall).ThenByDescending(golfer => golfer.Consistency)
        };
    }

    private static string[] BuildRow(
        Golfer golfer,
        IReadOnlyDictionary<Guid, SponsorshipContract> contracts,
        IReadOnlyDictionary<Guid, string> competitorOwners)
    {
        var playerSponsored = contracts.TryGetValue(golfer.Id, out _);
        var competitorSponsored = competitorOwners.TryGetValue(golfer.Id, out var competitorName);
        var competitorTag = competitorName is null ? "RIVAL" : $"RIVAL: {competitorName.ToUpperInvariant()}";
        var status = playerSponsored
            ? "CONTRACTED"
            : competitorSponsored
            ? competitorTag
                : "SIGN";

        return
        [
            golfer.FullName.ToUpperInvariant(),
            golfer.CountryCode,
            golfer.Age.ToString(),
            golfer.Overall.ToString(),
            golfer.DrivingDistance.ToString(),
            golfer.Approach.ToString(),
            golfer.Putting.ToString(),
            golfer.Marketability.ToString(),
            status
        ];
    }

    private enum GolferSortField
    {
        Skill,
        Popularity,
        ContractShare
    }
}