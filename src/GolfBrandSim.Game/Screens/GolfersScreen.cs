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

    private readonly TableScroller _scroller = new();
    private GolferSortField _sortField = GolferSortField.Skill;

    public string TabLabel => "GOLFERS";

    public void HandleInput(InputState input, GameSession session, Rectangle bounds)
    {
        _scroller.HandleWheel(input, GetTableBounds(bounds));

        if (input.IsNewLeftClick())
        {
            var previousSort = _sortField;
            TrySetSortFromButtonClick(input.MousePosition, bounds);
            TrySetSortFromClick(input.MousePosition, bounds);

            // A new sort order starts back at the top of the list.
            if (_sortField != previousSort)
                _scroller.Reset();
        }
    }

    public void Draw(UiContext ui, GameSession session, Rectangle bounds)
    {
        UiToolkit.DrawPanel(ui, bounds, "GOLFER DATABASE");
        DrawSortButtons(ui, bounds);
        var hintButton = GetSortButtonBounds(bounds, 2);
        ui.DrawText("OR CLICK THE OVR / MKT HEADERS", new Vector2(hintButton.Right + 16, hintButton.Y + 12), Theme.TextMuted, 1);

        var contracts = session.State.PlayerBrand.Contracts.ToDictionary(contract => contract.GolferId);
        var competitorOwners = session.State.CompetitorBrands
            .SelectMany(brand => brand.SponsoredGolferIds.Select(golferId => new { golferId, brand.Name }))
            .GroupBy(entry => entry.golferId)
            .ToDictionary(group => group.Key, group => group.First().Name);

        var orderedGolfers = OrderGolfers(session.State.Golfers, contracts);
        var tableBounds = GetTableBounds(bounds);
        var rows = _scroller.Window(
            orderedGolfers.Select(golfer => BuildRow(golfer, contracts, competitorOwners)).ToArray(),
            tableBounds);

        UiToolkit.DrawTable(
            ui,
            tableBounds,
            ["NAME", "CTR", "AGE", "OVR", "DRIVE", "APP", "PUT", "MKT", "STATUS"],
            ColumnWidths,
            rows);
        _scroller.DrawHint(ui, tableBounds);
    }

    private void DrawSortButtons(UiContext ui, Rectangle bounds)
    {
        DrawSortButton(ui, GetSortButtonBounds(bounds, 0), "SORT RATING", _sortField == GolferSortField.Skill);
        DrawSortButton(ui, GetSortButtonBounds(bounds, 1), "SORT POPULARITY", _sortField == GolferSortField.Popularity);
        DrawSortButton(ui, GetSortButtonBounds(bounds, 2), "SORT SHARE", _sortField == GolferSortField.ContractShare);
    }

    private static void DrawSortButton(UiContext ui, Rectangle buttonBounds, string label, bool active)
    {
        var fill = active ? Theme.Accent : Theme.PanelRaised;
        var text = active ? Theme.Header : Theme.TextPrimary;
        ui.FillRectangle(buttonBounds, fill);
        ui.DrawBorder(buttonBounds, active ? Theme.AccentHighlight : Theme.PanelBorder, 2);
        ui.DrawCenteredText(label, buttonBounds, text, 2);
    }

    private void TrySetSortFromButtonClick(Point point, Rectangle bounds)
    {
        if (GetSortButtonBounds(bounds, 0).Contains(point))
        {
            _sortField = GolferSortField.Skill;
            return;
        }

        if (GetSortButtonBounds(bounds, 1).Contains(point))
        {
            _sortField = GolferSortField.Popularity;
            return;
        }

        if (GetSortButtonBounds(bounds, 2).Contains(point))
        {
            _sortField = GolferSortField.ContractShare;
        }
    }

    private void TrySetSortFromClick(Point point, Rectangle bounds)
    {
        var tableBounds = GetTableBounds(bounds);
        var headerBounds = new Rectangle(tableBounds.X, tableBounds.Y, tableBounds.Width, UiToolkit.TableHeaderHeight);
        if (!headerBounds.Contains(point))
        {
            return;
        }

        var widths = UiToolkit.FitColumns(ColumnWidths, tableBounds.Width);
        var cursorX = tableBounds.X;
        for (var index = 0; index < widths.Length; index++)
        {
            var cellBounds = new Rectangle(cursorX, tableBounds.Y, widths[index], UiToolkit.TableHeaderHeight);
            if (!cellBounds.Contains(point))
            {
                cursorX += widths[index];
                continue;
            }

            _sortField = index switch
            {
                3 => GolferSortField.Skill,
                7 => GolferSortField.Popularity,
                _ => _sortField
            };

            return;
        }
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