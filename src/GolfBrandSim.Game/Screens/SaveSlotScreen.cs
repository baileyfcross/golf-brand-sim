using System.Globalization;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace GolfBrandSim.Game.Screens;

public enum SaveSlotAction
{
    None,
    Back,
    Load,
    NewGame
}

/// <summary>
/// Picks a save slot, either to load it or to start a new game in it. A new game in a slot that holds anything,
/// even a damaged save, needs a second, separate yes.
/// </summary>
public sealed class SaveSlotScreen
{
    private const int RowHeight = 62;
    private const int RowStep = 74;

    private readonly IReadOnlyList<SaveSlotInfo> _slots;
    private readonly bool _forNewGame;
    private int _hovered = -1;
    private SaveSlotInfo? _confirming;
    private string _message = "";

    public SaveSlotScreen(IReadOnlyList<SaveSlotInfo> slots, bool forNewGame)
    {
        _slots = slots;
        _forNewGame = forNewGame;
    }

    public bool IsConfirming => _confirming is not null;

    public string Message => _message;

    public (SaveSlotAction Action, int Slot) Update(InputState input, Rectangle frame)
    {
        // While confirming, only the last two rows are in use: KEEP IT, then OVERWRITE where BACK was. No slot is ever
        // drawn there, so a double-click on a slot can't also press OVERWRITE.
        var last = _slots.Count;
        _hovered = -1;
        for (var i = _confirming is null ? 0 : last - 1; i <= last; i++)
        {
            if (RowBounds(frame, i).Contains(input.MousePosition))
                _hovered = i;
        }

        if (input.IsNewKeyPress(Keys.Escape))
            return StepBack();

        if (!input.IsNewLeftClick() || _hovered < 0)
            return (SaveSlotAction.None, 0);

        if (_confirming is not null)
            return _hovered == last ? (SaveSlotAction.NewGame, _confirming.Slot) : StepBack();

        if (_hovered == last)
            return StepBack();

        var slot = _slots[_hovered];
        _message = "";
        if (!_forNewGame)
        {
            if (slot.CanLoad)
                return (SaveSlotAction.Load, slot.Slot);

            _message = WhyNotLoad(slot);
            return (SaveSlotAction.None, 0);
        }

        if (slot.IsEmpty)
            return (SaveSlotAction.NewGame, slot.Slot);

        _confirming = slot;
        return (SaveSlotAction.None, 0);
    }

    public void ShowMessage(string message) => _message = message;

    private (SaveSlotAction, int) StepBack()
    {
        if (_confirming is null)
            return (SaveSlotAction.Back, 0);

        _confirming = null;
        return (SaveSlotAction.None, 0);
    }

    public static string WhyNotLoad(SaveSlotInfo slot) => slot.Status switch
    {
        SaveStatus.Empty => $"SLOT {slot.Slot} IS EMPTY",
        SaveStatus.NewerVersion => "THIS SAVE NEEDS A NEWER VERSION OF THE GAME",
        SaveStatus.CannotOpen => "WINDOWS COULD NOT OPEN THIS SAVE FILE",
        _ => "THIS SAVE IS DAMAGED AND HAS NO WORKING BACKUP"
    };

    public static Rectangle PanelBounds(Rectangle frame)
    {
        const int height = 120 + (SaveSlots.Count + 1) * RowStep + 48;
        return new Rectangle(frame.Width / 2 - 400, Math.Max(24, (frame.Height - height) / 2 - 16), 800, height);
    }

    /// <summary>Row on screen; public so tests can click it.</summary>
    public static Rectangle RowBounds(Rectangle frame, int index)
    {
        var panel = PanelBounds(frame);
        return new Rectangle(panel.X + 40, panel.Y + 112 + index * RowStep, panel.Width - 80, RowHeight);
    }

    public void Draw(UiContext ui)
    {
        var frame = ui.ViewportBounds;
        var panel = PanelBounds(frame);
        UiToolkit.DrawPanel(ui, panel, _forNewGame ? "NEW GAME" : "LOAD GAME");

        var heading = new Rectangle(panel.X + 20, panel.Y + 52, panel.Width - 40, 28);
        var detail = new Rectangle(panel.X + 20, panel.Y + 82, panel.Width - 40, 20);
        if (_confirming is { } slot)
        {
            ui.DrawCenteredText($"OVERWRITE SLOT {slot.Slot}?", heading, Theme.Negative, 2);
            ui.DrawCenteredText($"{Title(slot)} ({Detail(slot)})", detail, Theme.TextPrimary, 1);
            detail.Offset(0, 24);
            ui.DrawCenteredText("IT WILL BE REPLACED WHEN YOU PRESS START GAME.", detail, Theme.TextMuted, 1);
            DrawRow(ui, frame, _slots.Count - 1, "KEEP IT", "");
            DrawRow(ui, frame, _slots.Count, "OVERWRITE", "");
        }
        else
        {
            ui.DrawCenteredText(_forNewGame ? "CHOOSE A SLOT FOR THE NEW GAME" : "CHOOSE A GAME TO LOAD", heading, Theme.TextPrimary, 2);
            for (var i = 0; i < _slots.Count; i++)
                DrawRow(ui, frame, i, $"{_slots[i].Slot}. {Title(_slots[i])}", Detail(_slots[i]));
            DrawRow(ui, frame, _slots.Count, "BACK", "");
        }

        if (_message.Length > 0)
            ui.DrawCenteredText(_message, new Rectangle(panel.X + 20, panel.Bottom - 48, panel.Width - 40, 32), Theme.Negative, 2);
        ui.DrawCenteredText("CLICK TO SELECT. ESC TO GO BACK.", new Rectangle(panel.X, panel.Bottom + 12, panel.Width, 30), Theme.TextMuted, 1);
    }

    private void DrawRow(UiContext ui, Rectangle frame, int index, string title, string detail)
    {
        var bounds = RowBounds(frame, index);
        var hovered = index == _hovered;
        ui.FillRectangle(bounds, hovered ? Theme.Accent : Theme.PanelRaised);
        ui.DrawBorder(bounds, hovered ? Theme.AccentHighlight : Theme.PanelBorder, 2);
        var titleColor = hovered ? Theme.Header : Theme.TextPrimary;
        if (detail.Length == 0)
        {
            ui.DrawCenteredText(title, bounds, titleColor, 2);
            return;
        }

        var detailSize = ui.MeasureText(detail, 1);
        var titleY = bounds.Y + (bounds.Height - ui.PixelFont.LineHeight(2)) / 2;
        var detailX = bounds.Right - 18 - detailSize.X;
        ui.DrawText(ui.FitText(title, detailX - bounds.X - 36, 2), new Vector2(bounds.X + 18, titleY), titleColor, 2);
        ui.DrawText(detail, new Vector2(detailX, bounds.Y + (bounds.Height - ui.PixelFont.LineHeight(1)) / 2),
            hovered ? Theme.Header : Theme.TextMuted, 1);
    }

    private static string Title(SaveSlotInfo slot) => slot.Status switch
    {
        SaveStatus.Empty => "EMPTY",
        SaveStatus.Damaged => "DAMAGED SAVE",
        SaveStatus.NewerVersion => "NEWER VERSION",
        SaveStatus.CannotOpen => "CAN'T OPEN",
        _ => slot.BrandName
    };

    private static string Detail(SaveSlotInfo slot)
    {
        var saved = slot.SavedAt is { } at
            ? at.ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture).ToUpperInvariant()
            : "";
        if (!slot.CanLoad)
            return saved;

        var progress = slot.Bankrupt ? $"{slot.Year} BANKRUPT" : slot.SeasonComplete ? $"{slot.Year} COMPLETE" : $"{slot.Year} {Formatters.WeekLabel(slot.Week)}";
        return slot.Status == SaveStatus.FromBackup ? $"{progress} - BACKUP FROM {saved}" : $"{progress} - {saved}";
    }
}
