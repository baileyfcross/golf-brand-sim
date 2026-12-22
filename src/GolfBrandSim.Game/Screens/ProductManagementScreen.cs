using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

public sealed class ProductManagementScreen : IScreen
{
    private ProductCategory _selectedCategory = ProductCategory.Apparel;
    private ProductQualityTier _selectedTier = ProductQualityTier.Standard;
    private bool _confirmHovered;
    private string _statusMessage = string.Empty;
    private readonly SortableTable _table = new();
    private readonly Hotspots _hot = new();
    private BrandProduct? _selectedProduct;

    public string TabLabel => "PRODUCTS";

    public void HandleInput(InputState input, GameSession session, Rectangle bounds)
    {
        var frame = GetFrameBounds(bounds);
        _confirmHovered = GetConfirmBounds(frame).Contains(input.MousePosition);
        _hot.Handle(input);
        if (_table.HandleInput(input) is { } row)
            _selectedProduct = session.State.PlayerBrand.Products.ElementAtOrDefault(RowNumber(row));

        if (input.IsNewLeftClick())
        {
            TryCategoryClick(input.MousePosition, frame);
            TryTierClick(input.MousePosition, frame);

            if (_confirmHovered)
                TryLaunchProduct(session);
        }
    }

    public void Draw(UiContext ui, GameSession session, Rectangle bounds)
    {
        UiToolkit.DrawPanel(ui, bounds, "PRODUCT MANAGEMENT");

        var state = session.State;
        var brand = state.PlayerBrand;
        var frame = GetFrameBounds(bounds);

        // Current products table
        // Designed equipment shows its type, sales score, retail price and last week's sales.
        var productRows = brand.Products
            .Select((p, index) => new TableRow(p.Equipment is { } line
                ? new[]
                {
                    p.Name.ToUpperInvariant(),
                    p.Category.ToString().ToUpperInvariant(),
                    $"{DesignLabView.TypeName(line.Type)} {DesignRatings.SalesScoreAt(line.SalesScore, state.TotalWeek):0}",
                    $"{Formatters.Money(line.Price)} RETAIL",
                    $"{line.UnitsLastWeek} {ProductDemandService.UnitName(line.Type)}",
                    p.IsActive ? "ON SALE" : "OFF SALE"
                }
                : new[]
                {
                    p.Name.ToUpperInvariant(),
                    p.Category.ToString().ToUpperInvariant(),
                    p.QualityTier.ToString().ToUpperInvariant(),
                    Formatters.Money(p.WeeklyRevenueBase),
                    "-",
                    p.IsActive ? "ON SALE" : "OFF SALE"
                }, RowId(index), p == _selectedProduct))
            .ToArray();

        var tableRect = GetProductTableBounds(frame);
        _table.Draw(ui, tableRect, ["PRODUCT", "CATEGORY", "TIER / SCORE", "BASE / PRICE", "SOLD LAST WK", "STATUS"],
            [260, 130, 140, 160, 140, 100], productRows);

        DrawSelectedProduct(ui, state, frame);

        // Launch new product panel
        var launchTop = frame.Y + 220;
        ui.DrawText("LAUNCH NEW PRODUCT", new Vector2(frame.X, launchTop), Theme.TextPrimary, 2);

        // Category selector
        ui.DrawText("CATEGORY", new Vector2(frame.X, launchTop + 36), Theme.TextMuted, 1);
        var categories = Enum.GetValues<ProductCategory>();
        for (var i = 0; i < categories.Length; i++)
        {
            var cat = categories[i];
            var catBounds = GetCategoryBounds(frame, i, launchTop);
            var track = brand.ResearchTracks.FirstOrDefault(t => t.Category == cat);
            var unlocked = track?.IsUnlocked == true;
            var selected = _selectedCategory == cat;
            var fillColor = selected ? Theme.Accent : (unlocked ? Theme.PanelRaised : Theme.PanelBorder);
            var textColor = selected ? Theme.Header : (unlocked ? Theme.TextPrimary : Theme.TextMuted);
            ui.FillRectangle(catBounds, fillColor);
            ui.DrawBorder(catBounds, selected ? Theme.AccentHighlight : Theme.PanelBorder, 1);
            ui.DrawCenteredText(cat.ToString().ToUpperInvariant() + (unlocked ? "" : " (LOCKED)"), catBounds, textColor, 2);
        }

        // Tier selector
        ui.DrawText("QUALITY TIER", new Vector2(frame.X, launchTop + 108), Theme.TextMuted, 1);
        var tiers = Enum.GetValues<ProductQualityTier>();
        for (var i = 0; i < tiers.Length; i++)
        {
            var tier = tiers[i];
            var tierBounds = GetTierBounds(frame, i, launchTop);
            var selected = _selectedTier == tier;
            var fill = selected ? Theme.Accent : Theme.PanelRaised;
            var text = selected ? Theme.Header : Theme.TextPrimary;
            var cost = BrandProduct.GetLaunchCost(tier);
            ui.FillRectangle(tierBounds, fill);
            ui.DrawBorder(tierBounds, selected ? Theme.AccentHighlight : Theme.PanelBorder, 1);
            ui.DrawCenteredText($"{tier.ToString().ToUpperInvariant()} {Formatters.Money(cost)}", tierBounds, text, 2);
        }

        // Confirm button
        var confirmBounds = GetConfirmBounds(frame);
        var confirmFill = _confirmHovered ? Theme.AccentHighlight : Theme.Accent;
        ui.FillRectangle(confirmBounds, confirmFill);
        ui.DrawBorder(confirmBounds, Theme.Header, 2);
        ui.DrawCenteredText("LAUNCH PRODUCT", confirmBounds, Theme.Header, 2);

        if (_selectedCategory == ProductCategory.Equipment && _statusMessage.Length == 0)
            ui.DrawText("EQUIPMENT IS DESIGNED, TESTED AND LAUNCHED IN THE R&D TAB'S DESIGN LAB.",
                new Vector2(confirmBounds.Right + 20, confirmBounds.Y + 14), Theme.AccentHighlight, 1);

        // Status
        if (_statusMessage.Length > 0)
            ui.DrawText(ui.FitText(_statusMessage, frame.Right - confirmBounds.Right - 20, 2),
                new Vector2(confirmBounds.Right + 20, confirmBounds.Y + 10), Theme.TextPrimary, 2);
    }

    // Products have no id, so a row is known by its place in the brand's list.
    private static Guid RowId(int index) => new(index + 1, 0, 0, new byte[8]);

    private static int RowNumber(Guid id) => BitConverter.ToInt32(id.ToByteArray(), 0) - 1;

    /// <summary>One line under the table: what the clicked product brings in, and the button to stop or restart selling it.</summary>
    private void DrawSelectedProduct(UiContext ui, GameState state, Rectangle frame)
    {
        _hot.Clear();
        var brand = state.PlayerBrand;
        var button = new Rectangle(frame.Right - 220, GetProductTableBounds(frame).Bottom + 6, 220, 30);
        if (_selectedProduct is not { } product || !brand.Products.Contains(product) || state.IsBankrupt)
        {
            const string hint = "CLICK A PRODUCT TO TAKE IT OFF SALE OR PUT IT BACK";
            ui.DrawText(hint, new Vector2(frame.Right - ui.MeasureText(hint, 1).X, button.Y + 6), Theme.TextMuted, 1);
            return;
        }

        var marketing = BrandValueService.MarketingCost(product.QualityTier);
        var profit = ProductDemandService.RecentProfit(product, ProductDemandService.GolferDemand(brand, state.Golfers, state.CurrentWeekNumber));
        var text = product.IsActive
            ? $"MAKES {Formatters.Money(profit)} A WEEK, MARKETING COSTS {Formatters.Money(marketing)}"
            : $"NO SALES AND NO COSTS. MARKETING IS {Formatters.Money(marketing)} A WEEK ON SALE";
        // A product launched this week hasn't sold anything yet, which isn't the same as selling badly.
        if (product is { IsActive: true, Equipment.UnitsLastWeek: 0 })
            text = $"NO SALES YET. MARKETING COSTS {Formatters.Money(marketing)} A WEEK";
        var color = product.IsActive && profit < marketing ? Theme.Negative : Theme.TextPrimary;
        ui.DrawText(text, new Vector2(button.X - 14 - ui.MeasureText(text, 1).X, button.Y + 6), color, 1);

        var hovered = _hot.IsHovered(button);
        ui.FillRectangle(button, hovered ? Theme.AccentHighlight : Theme.Accent);
        ui.DrawBorder(button, Theme.AccentHighlight, 1);
        ui.DrawCenteredText(product.IsActive ? "TAKE OFF SALE" : "PUT BACK ON SALE", button, Theme.Header, 1);
        _hot.Click(button, () =>
        {
            product.SetOnSale(!product.IsActive);
            _statusMessage = $"{product.Name.ToUpperInvariant()} IS {(product.IsActive ? "BACK ON SALE" : "OFF SALE")}";
        });
    }

    private void TryCategoryClick(Point point, Rectangle frame)
    {
        var categories = Enum.GetValues<ProductCategory>();
        for (var i = 0; i < categories.Length; i++)
        {
            if (GetCategoryBounds(frame, i, frame.Y + 220).Contains(point))
            {
                _selectedCategory = categories[i];
                _statusMessage = string.Empty;
                return;
            }
        }
    }

    private void TryTierClick(Point point, Rectangle frame)
    {
        var tiers = Enum.GetValues<ProductQualityTier>();
        for (var i = 0; i < tiers.Length; i++)
        {
            if (GetTierBounds(frame, i, frame.Y + 220).Contains(point))
            {
                _selectedTier = tiers[i];
                return;
            }
        }
    }

    private void TryLaunchProduct(GameSession session)
    {
        var brand = session.State.PlayerBrand;
        if (_selectedCategory == ProductCategory.Equipment)
        {
            _statusMessage = "DESIGN EQUIPMENT IN THE R&D LAB, THEN LAUNCH IT THERE";
            return;
        }

        var productName = $"{brand.Name} {_selectedTier} {_selectedCategory}".ToUpperInvariant();
        var success = brand.LaunchProduct(productName, _selectedCategory, _selectedTier);
        _statusMessage = success ? $"LAUNCHED: {productName}" : "CANNOT LAUNCH: CHECK CASH OR RESEARCH STATUS";
    }

    // Five rows tall, leaving room for the scroll hint above "LAUNCH NEW PRODUCT".
    private static Rectangle GetProductTableBounds(Rectangle frame) =>
        new(frame.X, frame.Y, frame.Width, UiToolkit.TableHeaderHeight + 5 * UiToolkit.TableRowHeight + 2);

    private static Rectangle GetFrameBounds(Rectangle bounds) =>
        new(bounds.X + 16, bounds.Y + 52, bounds.Width - 32, bounds.Height - 68);

    private static Rectangle GetCategoryBounds(Rectangle frame, int index, int top) =>
        new(frame.X + index * 310, top + 58, 300, 44);

    private static Rectangle GetTierBounds(Rectangle frame, int index, int top) =>
        new(frame.X + index * 270, top + 130, 260, 44);

    private static Rectangle GetConfirmBounds(Rectangle frame) =>
        new(frame.X, frame.Y + 220 + 194, 280, 44);
}
