using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

/// <summary>
/// R&amp;D: the design lab (shape and test equipment, then launch it) and research (unlock product categories, and
/// run lab projects that open new product types, materials and techniques).
/// </summary>
public sealed class ResearchScreen : IScreen
{
    private const int RowHeight = 26;

    private readonly Hotspots _hot = new();
    private readonly DesignLabView _lab = new();
    private bool _labMode = true;
    private int _techScroll;
    private string _statusMessage = string.Empty;
    private Color _statusColor = Theme.TextPrimary;

    public string TabLabel => "R&D";

    public void HandleInput(InputState input, GameSession session, Rectangle bounds) => _hot.Handle(input);

    public void Draw(UiContext ui, GameSession session, Rectangle bounds)
    {
        _hot.Clear();
        UiToolkit.DrawPanel(ui, bounds, "RESEARCH & DEVELOPMENT");

        var brand = session.State.PlayerBrand;
        var labMode = _labMode && brand.EquipmentUnlocked;
        const int modeWidth = 150;
        var labButton = new Rectangle(bounds.Right - 2 * (modeWidth + 8) - 6, bounds.Y + 7, modeWidth, 30);
        var researchButton = new Rectangle(labButton.Right + 8, bounds.Y + 7, modeWidth, 30);
        ModeButton(ui, labButton, "DESIGN LAB", labMode, brand.EquipmentUnlocked ? () => _labMode = true : null);
        ModeButton(ui, researchButton, "RESEARCH", !labMode, () => _labMode = false);

        var frame = new Rectangle(bounds.X + 14, bounds.Y + 54, bounds.Width - 28, bounds.Height - 64);
        if (labMode)
            _lab.Draw(ui, _hot, session, frame);
        else
            DrawResearch(ui, brand, frame);
    }

    private void ModeButton(UiContext ui, Rectangle rect, string label, bool active, Action? click)
    {
        var hover = click is not null && _hot.IsHovered(rect);
        ui.FillRectangle(rect, active ? Theme.Accent : hover ? Theme.HighlightRow : Theme.Panel);
        ui.DrawBorder(rect, active ? Theme.AccentHighlight : Theme.PanelBorder, 2);
        ui.DrawCenteredText(label, rect, active ? Theme.Header : click is null ? Theme.TextMuted : Theme.TextPrimary, 2);
        if (click is not null)
            _hot.Click(rect, click);
    }

    // ---------------------------------------------------------------- research mode

    private void DrawResearch(UiContext ui, Brand brand, Rectangle frame)
    {
        var left = new Rectangle(frame.X, frame.Y, Math.Min(380, frame.Width / 3), frame.Height);
        var right = new Rectangle(left.Right + 20, frame.Y, frame.Right - left.Right - 20, frame.Height);

        ui.DrawText("PRODUCT CATEGORIES", new Vector2(left.X, left.Y), Theme.TextMuted, 2);
        ui.DrawText(ui.FitText("$5K = +1 POINT. UNLOCKING ADDS A STARTER LINE.", left.Width, 1), new Vector2(left.X, left.Y + 26), Theme.TextMuted, 1);
        var y = left.Y + 48;
        foreach (var track in brand.ResearchTracks)
        {
            DrawTrack(ui, brand, track, new Rectangle(left.X, y, left.Width, 96));
            y += 106;
        }

        if (_statusMessage.Length > 0)
            ui.DrawText(ui.FitText(_statusMessage, left.Width, 2), new Vector2(left.X, Math.Min(y + 4, left.Bottom - 24)), _statusColor, 2);

        DrawLab(ui, brand, right);
    }

    private void DrawTrack(UiContext ui, Brand brand, ResearchState track, Rectangle panel)
    {
        ui.FillRectangle(panel, Theme.PanelRaised);
        ui.DrawBorder(panel, Theme.PanelBorder, 2);
        ui.DrawText(track.Category.ToString().ToUpperInvariant(), new Vector2(panel.X + 12, panel.Y + 8),
            track.IsUnlocked ? Theme.AccentHighlight : Theme.TextPrimary, 2);
        var status = track.IsUnlocked
            ? track.Category == ProductCategory.Equipment ? "UNLOCKED - DESIGN IN THE LAB" : "UNLOCKED"
            : $"{track.ProgressPoints} / {track.UnlockThreshold} PTS";
        ui.DrawText(status, new Vector2(panel.X + 12, panel.Y + 36), Theme.TextMuted, 1);

        var bar = new Rectangle(panel.X + 12, panel.Y + 54, panel.Width - 24, 10);
        ui.FillRectangle(bar, Theme.PanelBorder);
        var pct = track.IsUnlocked ? 1f : Math.Min(1f, (float)track.ProgressPoints / track.UnlockThreshold);
        if (pct > 0)
            ui.FillRectangle(new Rectangle(bar.X, bar.Y, (int)(bar.Width * pct), bar.Height), track.IsUnlocked ? Theme.AccentHighlight : Theme.Accent);

        if (track.IsUnlocked)
            return;

        var small = new Rectangle(panel.X + 12, panel.Y + 68, 80, 22);
        var big = new Rectangle(small.Right + 8, small.Y, 80, 22);
        SmallButton(ui, small, "+$5K", () => Invest(brand, track.Category, 5_000m, "5K"));
        SmallButton(ui, big, "+$25K", () => Invest(brand, track.Category, 25_000m, "25K"));
    }

    private void Invest(Brand brand, ProductCategory category, decimal amount, string amountLabel)
    {
        var categoryName = category.ToString().ToUpperInvariant();
        var result = brand.InvestInResearch(category, amount);
        _statusColor = result is ResearchInvestmentResult.Invested or ResearchInvestmentResult.Unlocked ? Theme.TextPrimary : Theme.Negative;
        _statusMessage = result switch
        {
            ResearchInvestmentResult.Invested => $"+{amountLabel} TO {categoryName}",
            ResearchInvestmentResult.Unlocked when category == ProductCategory.Equipment => "EQUIPMENT UNLOCKED - THE DESIGN LAB IS OPEN",
            ResearchInvestmentResult.Unlocked => $"{categoryName} UNLOCKED!",
            ResearchInvestmentResult.InsufficientCash => "NOT ENOUGH CASH",
            ResearchInvestmentResult.AlreadyUnlocked => $"{categoryName} IS ALREADY UNLOCKED",
            _ => "INVALID AMOUNT"
        };
    }

    private void DrawLab(UiContext ui, Brand brand, Rectangle area)
    {
        var lab = brand.Lab;
        ui.DrawText("EQUIPMENT LAB PROJECTS", new Vector2(area.X, area.Y), Theme.TextMuted, 2);
        var slots = brand.EquipmentUnlocked
            ? $"PROJECTS RUNNING: {lab.Active.Count} OF {lab.Slots}"
            : "UNLOCK EQUIPMENT TO OPEN THE LAB";
        ui.DrawText(slots, new Vector2(area.X, area.Y + 26), brand.EquipmentUnlocked ? Theme.TextPrimary : Theme.Negative, 1);

        var y = area.Y + 46;
        foreach (var project in lab.Active)
        {
            var node = TechTree.Get(project.TechId);
            var row = new Rectangle(area.X, y, area.Width, 24);
            ui.FillRectangle(row, Theme.PanelRaised);
            var done = 1f - project.WeeksLeft / (float)Math.Max(1, node.Weeks);
            ui.FillRectangle(new Rectangle(row.X, row.Y, (int)(row.Width * done), row.Height), Theme.HighlightRow);
            ui.DrawBorder(row, Theme.PanelBorder, 1);
            ui.DrawText($"{node.Name}: {project.WeeksLeft} WEEK{(project.WeeksLeft == 1 ? "" : "S")} LEFT", new Vector2(row.X + 8, row.Y + 5),
                Theme.AccentHighlight, 1);
            y += 28;
        }

        y += 4;
        var columns = new[] { ("PROJECT", 0), ("FOR", 230), ("COST", 330), ("WEEKS", 410) };
        foreach (var (title, x) in columns)
            ui.DrawText(title, new Vector2(area.X + 8 + x, y), Theme.TextMuted, 1);
        y += 18;

        var listArea = new Rectangle(area.X, y, area.Width, area.Bottom - y - 40);
        var nodes = TechTree.All;
        var visible = Math.Max(1, listArea.Height / RowHeight);
        _techScroll = Math.Clamp(_techScroll, 0, Math.Max(0, nodes.Count - visible));
        _hot.Scroll(listArea, n => _techScroll -= n);

        TechNode? hovered = null;
        for (var i = 0; i < visible && i + _techScroll < nodes.Count; i++)
        {
            var node = nodes[i + _techScroll];
            var row = new Rectangle(listArea.X, listArea.Y + i * RowHeight, listArea.Width, RowHeight - 2);
            var status = lab.Status(node.Id);
            if (_hot.IsHovered(row))
            {
                hovered = node;
                ui.FillRectangle(row, Theme.HighlightRow);
            }
            else if (i % 2 == 0)
            {
                ui.FillRectangle(row, Theme.PanelRaised);
            }

            var colour = status switch
            {
                TechStatus.Done => Theme.Positive,
                TechStatus.Active => Theme.AccentHighlight,
                TechStatus.Locked => Theme.TextMuted,
                _ => Theme.TextPrimary
            };
            ui.DrawText(ui.FitText(node.Name, 220, 1), new Vector2(row.X + 8, row.Y + 6), colour, 1);
            ui.DrawText(node.ProductType is { } type ? DesignLabView.TypeName(type) : "ALL", new Vector2(row.X + 238, row.Y + 6), Theme.TextMuted, 1);
            ui.DrawText(node.Cost == 0 ? "FREE" : Formatters.Money(node.Cost), new Vector2(row.X + 338, row.Y + 6), Theme.TextPrimary, 1);
            ui.DrawText(node.Weeks.ToString(), new Vector2(row.X + 418, row.Y + 6), Theme.TextPrimary, 1);

            var action = new Rectangle(row.X + 478, row.Y + 2, Math.Max(80, row.Width - 486), row.Height - 4);
            if (status == TechStatus.Available)
            {
                var id = node.Id;
                var reason = brand.EquipmentUnlocked ? lab.WhyNot(node.Id, brand.CashBalance) : "UNLOCK EQUIPMENT FIRST";
                SmallButton(ui, action, reason ?? "START", reason is null ? () => Start(brand, id) : null);
            }
            else
            {
                var label = status switch
                {
                    TechStatus.Done => "DONE",
                    TechStatus.Active => "IN PROGRESS",
                    _ => "NEEDS " + string.Join(" + ", node.Requires.Select(r => TechTree.Get(r).Name))
                };
                ui.DrawText(ui.FitText(label, action.Width, 1), new Vector2(action.X + 4, action.Y + 4), colour, 1);
            }
        }

        if (nodes.Count > visible)
        {
            var hint = $"SCROLL FOR MORE ({_techScroll + 1}-{Math.Min(nodes.Count, _techScroll + visible)} OF {nodes.Count})";
            ui.DrawText(hint, new Vector2(area.Right - ui.MeasureText(hint, 1).X, area.Y + 26), Theme.TextMuted, 1);
        }

        var description = hovered is null ? "HOVER A PROJECT TO SEE WHAT IT DOES" : $"{hovered.Name}: {hovered.Description}";
        ui.DrawText(ui.FitText(description, area.Width, 1), new Vector2(area.X, area.Bottom - 30), hovered is null ? Theme.TextMuted : Theme.TextPrimary, 1);
    }

    private void Start(Brand brand, string techId)
    {
        var node = TechTree.Get(techId);
        var reason = brand.StartResearch(techId);
        _statusColor = reason is null ? Theme.TextPrimary : Theme.Negative;
        _statusMessage = reason ?? (node.Weeks == 0 ? $"{node.Name} DONE" : $"{node.Name}: READY IN {node.Weeks} WEEKS");
    }

    private void SmallButton(UiContext ui, Rectangle rect, string label, Action? click)
    {
        var hover = click is not null && _hot.IsHovered(rect);
        ui.FillRectangle(rect, click is null ? Theme.Panel : hover ? Theme.AccentHighlight : Theme.Accent);
        ui.DrawBorder(rect, Theme.AccentHighlight, 1);
        ui.DrawCenteredText(ui.FitText(label, rect.Width - 6, 1), rect, click is null ? Theme.TextMuted : Theme.Header, 1);
        if (click is not null)
            _hot.Click(rect, click);
    }
}
