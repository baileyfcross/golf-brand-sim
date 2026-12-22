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

    // Research list filter: one product, or null for everything. General = lab-wide projects (facilities).
    private EquipmentType? _itemFilter;
    private bool _generalFilter;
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
        ui.DrawText(ui.FitText("$5K = +1 POINT.", left.Width, 1), new Vector2(left.X, left.Y + 28), Theme.TextMuted, 1);
        ui.DrawText(ui.FitText("UNLOCKING ADDS A STARTER LINE.", left.Width, 1), new Vector2(left.X, left.Y + 46), Theme.TextMuted, 1);
        var y = left.Y + 70;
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
        if (result == ResearchInvestmentResult.Unlocked)
        {
            Fx.Instance.Confetti(new Rectangle(0, 0, 1400, 900), 160);
            Fx.Instance.Announce($"{categoryName} UNLOCKED!", Theme.Positive, category == ProductCategory.Equipment ? "THE DESIGN LAB IS OPEN" : null, 2f);
        }
        else if (result == ResearchInvestmentResult.Invested)
        {
            Fx.Instance.Float($"+{amountLabel}", _hot.Mouse.ToVector2() - new Vector2(0, 16), Theme.AccentHighlight, 0.7f);
        }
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

        // Item tabs: which product the projects are for.
        y += 4;
        y = DrawItemTabs(ui, lab, new Rectangle(area.X, y, area.Width, 26)) + 8;

        var columns = new[] { ("PROJECT", 0), ("FOR", 230), ("COST", 330), ("WEEKS", 410), ("STATUS", 482) };
        foreach (var (title, x) in columns)
            ui.DrawText(title, new Vector2(area.X + 8 + x, y), Theme.TextMuted, 1);
        y += 18;

        // Projects grouped by category under section headers; a null node is a header row.
        var entries = new List<(TechKind Kind, TechNode? Node)>();
        foreach (var kind in Enum.GetValues<TechKind>())
        {
            var group = TechTree.All.Where(n => n.Kind == kind && Matches(n)).ToList();
            if (group.Count == 0)
                continue;
            entries.Add((kind, null));
            entries.AddRange(group.Select(n => (kind, (TechNode?)n)));
        }

        var listArea = new Rectangle(area.X, y, area.Width, area.Bottom - y - 40);
        var visible = Math.Max(1, listArea.Height / RowHeight);
        _techScroll = Math.Clamp(_techScroll, 0, Math.Max(0, entries.Count - visible));
        _hot.Scroll(listArea, n => _techScroll -= n);

        TechNode? hovered = null;
        for (var i = 0; i < visible && i + _techScroll < entries.Count; i++)
        {
            var (kind, entry) = entries[i + _techScroll];
            var row = new Rectangle(listArea.X, listArea.Y + i * RowHeight, listArea.Width, RowHeight - 2);
            if (entry is null)
            {
                DrawSectionHeader(ui, row, kind, lab);
                continue;
            }

            var node = entry;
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
            ui.DrawText(ui.FitText(ItemsLabel(node), 96, 1), new Vector2(row.X + 238, row.Y + 6), Theme.TextMuted, 1);
            ui.DrawText(node.Cost == 0 ? "FREE" : Formatters.Money(node.Cost), new Vector2(row.X + 338, row.Y + 6), Theme.TextPrimary, 1);
            ui.DrawText(node.Weeks.ToString(), new Vector2(row.X + 418, row.Y + 6), Theme.TextPrimary, 1);

            // A compact button at the row's right edge, rather than one stretched across the leftover space.
            var actionWidth = Math.Clamp(row.Width - 486, 80, 170);
            var action = new Rectangle(row.Right - 8 - actionWidth, row.Y + 3, actionWidth, row.Height - 6);
            if (status == TechStatus.Available)
            {
                var id = node.Id;
                var reason = brand.EquipmentUnlocked ? lab.WhyNot(node.Id, brand.CashBalance) : "UNLOCK EQUIPMENT FIRST";
                var at = action.Center.ToVector2();
                SmallButton(ui, action, reason ?? "START", reason is null ? () =>
                {
                    Start(brand, id);
                    Fx.Instance.Burst(at, Theme.AccentHighlight, 40, 300, 4);
                    Fx.Instance.Float($"-{Formatters.Money(node.Cost)}", at - new Vector2(0, 20), Theme.Negative, 0.7f);
                } : null);
            }
            else
            {
                var label = status switch
                {
                    TechStatus.Done => "DONE",
                    TechStatus.Active => "IN PROGRESS",
                    _ => "NEEDS " + string.Join(" + ", node.Requires.Select(r => TechTree.Get(r).Name))
                };
                var statusArea = row.Right - 8 - (row.X + 490);
                ui.DrawText(ui.FitText(label, statusArea, 1), new Vector2(row.X + 490, row.Y + 6), colour, 1);
            }
        }

        if (entries.Count > visible)
        {
            var hint = $"SCROLL FOR MORE ({_techScroll + 1}-{Math.Min(entries.Count, _techScroll + visible)} OF {entries.Count})";
            ui.DrawText(hint, new Vector2(area.Right - ui.MeasureText(hint, 1).X, area.Y + 26), Theme.TextMuted, 1);
        }

        var description = hovered is null ? "HOVER A PROJECT TO SEE WHAT IT DOES" : $"{hovered.Name}: {hovered.Description}";
        ui.DrawText(ui.FitText(description, area.Width, 1), new Vector2(area.X, area.Bottom - 30), hovered is null ? Theme.TextMuted : Theme.TextPrimary, 1);
    }

    private bool Matches(TechNode node) =>
        _generalFilter ? node.IsGeneral : _itemFilter is not { } type || node.AppliesTo(type);

    /// <summary>ALL, one tab per product, and LAB for lab-wide projects. Each shows how many are done. Returns the bottom.</summary>
    private int DrawItemTabs(UiContext ui, ResearchLab lab, Rectangle strip)
    {
        var tabs = new List<(string Label, EquipmentType? Item, bool General)> { ("ALL", null, false) };
        tabs.AddRange(Enum.GetValues<EquipmentType>().Select(t => (DesignLabView.TypeName(t), (EquipmentType?)t, false)));
        tabs.Add(("LAB", null, true));

        const int gap = 6;
        var width = (strip.Width - gap * (tabs.Count - 1)) / tabs.Count;
        for (var i = 0; i < tabs.Count; i++)
        {
            var (label, item, general) = tabs[i];
            var nodes = TechTree.All.Where(n => general ? n.IsGeneral : item is not { } t || n.AppliesTo(t)).ToList();
            var done = nodes.Count(n => lab.Has(n.Id));
            var rect = new Rectangle(strip.X + i * (width + gap), strip.Y, width, strip.Height);
            var active = _generalFilter == general && _itemFilter == item;
            var hover = _hot.IsHovered(rect);
            ui.FillRectangle(rect, active ? Theme.Accent : hover ? Theme.HighlightRow : Theme.PanelRaised);
            ui.DrawBorder(rect, active ? Theme.AccentHighlight : Theme.PanelBorder, 1);
            ui.DrawCenteredText(ui.FitText($"{label} {done}/{nodes.Count}", rect.Width - 6, 1), rect,
                active ? Theme.Header : Theme.TextPrimary, 1);
            _hot.Click(rect, () =>
            {
                _itemFilter = item;
                _generalFilter = general;
                _techScroll = 0;
            });
        }

        return strip.Bottom;
    }

    private static void DrawSectionHeader(UiContext ui, Rectangle row, TechKind kind, ResearchLab lab)
    {
        var title = kind switch
        {
            TechKind.ProductLine => "PRODUCT LINES",
            TechKind.Material => "MATERIALS",
            TechKind.Technique => "TECHNIQUES",
            _ => "FACILITIES"
        };
        ui.DrawText(title, new Vector2(row.X + 4, row.Y + 5), Theme.AccentHighlight, 1);
        var lineX = row.X + 12 + (int)ui.MeasureText(title, 1).X;
        ui.FillRectangle(new Rectangle(lineX, row.Center.Y, row.Right - lineX, 1), Theme.PanelBorder);
    }

    /// <summary>"DRIVER" for one product, short codes for several ("DR/IR"), "ALL CLUBS" or "WHOLE LAB".</summary>
    private static string ItemsLabel(TechNode node)
    {
        var items = node.ForItems;
        if (items.Count == 0) return "WHOLE LAB";
        if (items.Count >= 4 && !items.Contains(EquipmentType.Ball)) return "ALL CLUBS";
        if (items.Count == 1) return DesignLabView.TypeName(items[0]);
        return string.Join("/", items.Select(t => t switch
        {
            EquipmentType.Driver => "DR",
            EquipmentType.Irons => "IR",
            EquipmentType.Wedges => "WD",
            EquipmentType.Putter => "PT",
            _ => "BL"
        }));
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
