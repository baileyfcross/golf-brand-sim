using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

/// <summary>
/// The skin vault, opened from the header: rip packs open (the pack shakes, bursts, and three cards fly out to be
/// flipped one by one) and browse the collection. Rarer pulls hit harder.
/// </summary>
public sealed class SkinVaultOverlay
{
    private enum Stage
    {
        Idle,
        Ripping,
        Cards
    }

    private sealed class Card
    {
        public required PackCard Pull;
        public float Arrive;        // seconds until it lands in its slot
        public float Flip = -1;     // flip progress 0..1, or -1 while face down
        public bool Revealed => Flip >= 1;
    }

    private const float RipSeconds = 0.75f;

    private readonly Hotspots _hot = new();
    private readonly Random _random = new();
    private readonly List<Card> _cards = [];
    private Stage _stage = Stage.Idle;
    private float _stageTime;
    private EquipmentType _collectionType = EquipmentType.Driver;
    private string _message = string.Empty;

    public bool IsOpen { get; private set; }

    public void Open()
    {
        IsOpen = true;
        _message = string.Empty;
    }

    public void HandleInput(InputState input, GameSession session)
    {
        if (input.IsNewKeyPress(Microsoft.Xna.Framework.Input.Keys.Escape) && _stage != Stage.Ripping)
        {
            IsOpen = false;
            return;
        }

        _hot.Handle(input);
    }

    public static Color RarityColor(SkinRarity rarity) => rarity switch
    {
        SkinRarity.Common => new Color(176, 182, 190),
        SkinRarity.Uncommon => new Color(96, 210, 112),
        SkinRarity.Rare => new Color(76, 146, 255),
        SkinRarity.Epic => new Color(186, 96, 255),
        _ => new Color(255, 176, 40)
    };

    public static Color ToColor(SkinColor c) => new(c.R, c.G, c.B);

    public void Draw(UiContext ui, GameSession session)
    {
        _hot.Clear();
        _session = session;
        var fx = Fx.Instance;
        _stageTime += fx.Delta;
        var screen = ui.ViewportBounds;
        _screen = screen;
        ui.FillRectangle(screen, Color.Black * 0.78f);

        var panel = new Rectangle(screen.X + 40, screen.Y + 30, screen.Width - 80, screen.Height - 60);
        ui.FillRectangle(panel, new Color(16, 22, 30));
        ui.DrawBorder(panel, Color.Lerp(Theme.Accent, Theme.AccentHighlight, fx.Pulse(3)), 3);
        ui.DrawText("SKIN VAULT", new Vector2(panel.X + 20, panel.Y + 14), Theme.AccentHighlight, 3);
        var brand = session.State.PlayerBrand;
        var collected = brand.OwnedSkins.Count;
        var total = SkinCatalog.All.Count(s => !s.IsStock);
        ui.DrawText($"{collected} / {total} COLLECTED", new Vector2(panel.X + 260, panel.Y + 26), Theme.TextMuted, 2);

        var close = new Rectangle(panel.Right - 130, panel.Y + 14, 110, 34);
        VaultButton(ui, close, "CLOSE", _stage == Stage.Ripping ? null : () => IsOpen = false, Theme.PanelRaised);

        var body = new Rectangle(panel.X + 20, panel.Y + 64, panel.Width - 40, panel.Height - 84);
        var packArea = new Rectangle(body.X, body.Y, body.Width * 58 / 100, body.Height);
        var collection = new Rectangle(packArea.Right + 20, body.Y, body.Right - packArea.Right - 20, body.Height);
        DrawPackArea(ui, session, packArea);
        DrawCollection(ui, session, collection);
    }

    // ---------------------------------------------------------------- packs

    private void DrawPackArea(UiContext ui, GameSession session, Rectangle area)
    {
        var fx = Fx.Instance;
        var brand = session.State.PlayerBrand;
        ui.FillRectangle(area, new Color(24, 32, 44));
        ui.DrawBorder(area, Theme.PanelBorder, 2);

        // Slow light rays behind the pack.
        var centre = new Vector2(area.Center.X, area.Y + area.Height * 0.44f);
        for (var i = 0; i < 12; i++)
        {
            var angle = fx.Time * 0.25f + i * MathF.Tau / 12;
            var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            ui.DrawLine(centre, centre + dir * area.Height * 0.42f, Theme.AccentHighlight * 0.05f, 40);
        }

        var buttonsY = area.Bottom - 54;
        switch (_stage)
        {
            case Stage.Idle:
                DrawPack(ui, centre, brand.Packs, shake: 0, scale: 1 + 0.03f * fx.Pulse(5));
                var rip = new Rectangle(area.Center.X - 250, buttonsY, 240, 40);
                var buy = new Rectangle(area.Center.X + 10, buttonsY, 240, 40);
                VaultButton(ui, rip, brand.Packs > 0 ? $"RIP A PACK ({brand.Packs})" : "NO PACKS",
                    brand.Packs > 0 ? StartRip : null, Theme.Accent, glow: brand.Packs > 0);
                var affordable = brand.FanPoints >= SkinCatalog.PackPointCost;
                VaultButton(ui, buy, $"BUY PACK - {SkinCatalog.PackPointCost} PTS", () =>
                {
                    if (session.TryBuyPack())
                    {
                        fx.Burst(new Vector2(buy.Center.X, buy.Y), Theme.AccentHighlight, 30, 260);
                        fx.Float($"-{SkinCatalog.PackPointCost} PTS", new Vector2(buy.Center.X, buy.Y - 20), Theme.AccentHighlight);
                        _message = "PACK ADDED";
                    }
                    else
                    {
                        fx.Shake(4);
                        _message = $"NEED {SkinCatalog.PackPointCost - brand.FanPoints} MORE FAN POINTS";
                    }
                }, affordable ? Theme.Accent : Theme.PanelRaised, glow: affordable && brand.Packs == 0);

                // Fan points: how many, and how far to the next pack.
                var meter = new Rectangle(area.X + 16, area.Bottom - 124, area.Width - 32, 12);
                var fill = Math.Min(1f, brand.FanPoints / (float)SkinCatalog.PackPointCost);
                var shownPoints = (int)fx.Counter("fanpoints", brand.FanPoints);
                ui.DrawText($"FAN POINTS: {shownPoints}", new Vector2(meter.X, meter.Y - 28), Theme.AccentHighlight, 2);
                ui.FillRectangle(meter, Theme.PanelBorder);
                ui.FillRectangle(new Rectangle(meter.X, meter.Y, (int)(meter.Width * fill), meter.Height),
                    fill >= 1 ? Color.Lerp(Theme.Accent, Theme.AccentHighlight, fx.Pulse(5)) : Theme.Accent);
                ui.DrawText(ui.FitText("PER FINISH: WIN 100, TOP 5 40, TOP 10 20, TOP 25 8, CUT 3", area.Width - 32, 1),
                    new Vector2(area.X + 16, area.Bottom - 104), Theme.TextMuted, 1);
                ui.DrawText(ui.FitText("MAJORS X2. LAUNCHES GIVE A FREE PACK. DUPES GIVE POINTS.", area.Width - 32, 1),
                    new Vector2(area.X + 16, area.Bottom - 84), Theme.TextMuted, 1);
                break;

            case Stage.Ripping:
                // The pack rattles harder and harder, then bursts.
                var progress = _stageTime / RipSeconds;
                DrawPack(ui, centre, brand.Packs + 1, shake: progress * progress * 14, scale: 1 + progress * 0.15f);
                if (_stageTime >= RipSeconds)
                    Burst(ui, session, centre);
                break;

            case Stage.Cards:
                DrawCards(ui, area, centre, buttonsY);
                break;
        }

        if (_message.Length > 0 && _stage == Stage.Idle)
            ui.DrawText(_message, new Vector2(area.X + 16, area.Y + 12), Theme.TextPrimary, 2);
    }

    private void StartRip()
    {
        _stage = Stage.Ripping;
        _stageTime = 0;
        _message = string.Empty;
    }

    private void Burst(UiContext ui, GameSession session, Vector2 centre)
    {
        var fx = Fx.Instance;
        var pulls = session.OpenPack(_random);
        _cards.Clear();
        for (var i = 0; i < pulls.Count; i++)
            _cards.Add(new Card { Pull = pulls[i], Arrive = 0.25f + i * 0.12f });

        _stage = Stage.Cards;
        _stageTime = 0;
        fx.Flash(Color.White, 0.55f);
        fx.Shake(10);
        fx.Burst(centre, Theme.AccentHighlight, 120, 700, 6, 300);
        fx.Burst(centre, Color.White, 60, 450, 4, 200);

        // A hint of what's inside: the best card's colour leaks out.
        if (pulls.Count > 0)
        {
            var best = pulls.Max(p => p.Skin.Rarity);
            if (best >= SkinRarity.Epic)
                fx.Burst(centre, RarityColor(best), 80, 600, 5, 150);
        }
    }

    private void DrawPack(UiContext ui, Vector2 centre, int count, float shake, float scale)
    {
        var fx = Fx.Instance;
        var offset = shake > 0 ? new Vector2(fx.Random(-shake, shake), fx.Random(-shake, shake)) : Vector2.Zero;
        var w = (int)(170 * scale);
        var h = (int)(240 * scale);
        var rect = new Rectangle((int)(centre.X - w / 2f + offset.X), (int)(centre.Y - h / 2f + offset.Y), w, h);

        // Glow, foil body, crimped ends and a moving shine.
        for (var g = 4; g >= 1; g--)
            ui.FillRectangle(Grow(rect, g * 5), Theme.AccentHighlight * (0.05f + 0.04f * fx.Pulse(4)));
        ui.FillRectangle(rect, new Color(150, 110, 40));
        ui.FillRectangle(Grow(rect, -6), new Color(212, 166, 70));
        for (var x = rect.X; x < rect.Right; x += 8)
        {
            ui.FillRectangle(new Rectangle(x, rect.Y, 4, 10), new Color(120, 86, 30));
            ui.FillRectangle(new Rectangle(x, rect.Bottom - 10, 4, 10), new Color(120, 86, 30));
        }

        var shine = rect.X + (int)((fx.Time * 160) % (rect.Width + 80)) - 40;
        ui.DrawLine(new Vector2(shine, rect.Bottom - 12), new Vector2(shine + 50, rect.Y + 12), Color.White * 0.35f, 16);
        ui.DrawTextScaled("SKIN", new Vector2(rect.Center.X, rect.Center.Y - 30 * scale), new Color(70, 40, 10), 1.1f * scale);
        ui.DrawTextScaled("PACK", new Vector2(rect.Center.X, rect.Center.Y + 6 * scale), new Color(70, 40, 10), 1.1f * scale);
        ui.DrawTextScaled($"3 CARDS", new Vector2(rect.Center.X, rect.Center.Y + 50 * scale), new Color(90, 60, 20), 0.55f * scale);

        if (count > 1)
        {
            var badge = new Rectangle(rect.Right - 22, rect.Y - 14, 44, 32);
            ui.FillRectangle(badge, Theme.Negative);
            ui.DrawBorder(badge, Color.White, 2);
            ui.DrawCenteredText($"X{count}", badge, Color.White, 2);
        }
    }

    private void DrawCards(UiContext ui, Rectangle area, Vector2 origin, int buttonsY)
    {
        var fx = Fx.Instance;
        const int cardW = 180;
        const int cardH = 250;
        var gap = Math.Min(40, (area.Width - 3 * cardW) / 4);
        var startX = area.Center.X - (3 * cardW + 2 * gap) / 2;

        for (var i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            var slot = new Vector2(startX + i * (cardW + gap) + cardW / 2f, origin.Y);

            // Fly from the pack to the slot with a small overshoot.
            var t = Math.Clamp((_stageTime - (card.Arrive - 0.25f)) / 0.35f, 0, 1);
            var eased = BackOut(t);
            var position = Vector2.Lerp(origin, slot, eased);
            var arrived = t >= 1;

            if (card.Flip >= 0 && card.Flip < 1)
            {
                card.Flip = Math.Min(1, card.Flip + fx.Delta * 3.2f);
                if (card.Flip >= 1)
                    OnReveal(card, position);
            }

            var squash = card.Flip < 0 ? 1 : MathF.Abs(MathF.Cos(card.Flip * MathF.PI));
            var faceUp = card.Flip >= 0.5f;
            var w = Math.Max(2, (int)(cardW * squash * (0.6f + 0.4f * eased)));
            var h = (int)(cardH * (0.6f + 0.4f * eased));
            var rect = new Rectangle((int)position.X - w / 2, (int)position.Y - h / 2, w, h);

            if (faceUp)
                DrawCardFront(ui, rect, card);
            else
                DrawCardBack(ui, rect, arrived && _hot.IsHovered(rect));

            if (arrived && card.Flip < 0)
            {
                var c = card;
                _hot.Click(rect, () => c.Flip = 0);
            }
        }

        var allRevealed = _cards.All(c => c.Revealed);
        var revealAll = new Rectangle(area.Center.X - 250, buttonsY, 240, 40);
        var next = new Rectangle(area.Center.X + 10, buttonsY, 240, 40);
        if (!allRevealed)
        {
            VaultButton(ui, revealAll, "FLIP ALL", () =>
            {
                foreach (var c in _cards.Where(c => c.Flip < 0)) c.Flip = 0;
            }, Theme.Accent);
            ui.DrawText("CLICK A CARD TO FLIP IT", new Vector2(area.X + 16, area.Y + 12), Theme.TextMuted, 2);
        }
        else
        {
            VaultButton(ui, revealAll, "DONE", () => _stage = Stage.Idle, Theme.PanelRaised);
            var packs = _session?.State.PlayerBrand.Packs ?? 0;
            VaultButton(ui, next, packs > 0 ? $"RIP ANOTHER ({packs})" : "NO PACKS LEFT", packs > 0 ? StartRip : null, Theme.Accent, glow: packs > 0);
        }
    }

    private GameSession? _session;
    private Rectangle _screen = new(0, 0, 1440, 900);

    private void OnReveal(Card card, Vector2 at)
    {
        var fx = Fx.Instance;
        var rarity = card.Pull.Skin.Rarity;
        var color = RarityColor(rarity);
        fx.Burst(at, color, 30 + (int)rarity * 30, 260 + (int)rarity * 90, 4 + (int)rarity);
        switch (rarity)
        {
            case SkinRarity.Rare:
                fx.Shake(4);
                break;
            case SkinRarity.Epic:
                fx.Shake(8);
                fx.Flash(color, 0.3f);
                fx.Announce("EPIC!", color, card.Pull.Skin.Name, 1.6f);
                break;
            case SkinRarity.Legendary:
                fx.Shake(16);
                fx.Flash(color, 0.65f);
                fx.Confetti(_screen, 220, [color, Color.White, new Color(255, 230, 140)]);
                fx.Announce("LEGENDARY!", color, card.Pull.Skin.Name, 2.4f);
                break;
        }

        fx.Float(card.Pull.IsNew ? "NEW!" : $"+{card.Pull.DuplicatePoints} PTS", at - new Vector2(0, 150),
            card.Pull.IsNew ? Color.White : Theme.Positive, 1.1f);
    }

    private static void DrawCardBack(UiContext ui, Rectangle rect, bool hover)
    {
        var fx = Fx.Instance;
        if (hover)
            ui.FillRectangle(Grow(rect, 6), Theme.AccentHighlight * 0.35f);
        ui.FillRectangle(rect, new Color(40, 48, 64));
        ui.DrawBorder(rect, Theme.AccentHighlight, 3);
        var inner = Grow(rect, -12);
        if (inner.Width <= 0) return;
        ui.FillRectangle(inner, new Color(28, 34, 46));
        for (var y = inner.Y; y < inner.Bottom; y += 14)
            ui.FillRectangle(new Rectangle(inner.X, y, inner.Width, 2), new Color(52, 62, 80));
        if (rect.Width > 60)
            ui.DrawTextScaled("?", rect.Center.ToVector2(), Theme.AccentHighlight * (0.6f + 0.4f * fx.Pulse(5)), 1.6f);
    }

    private static void DrawCardFront(UiContext ui, Rectangle rect, Card card)
    {
        var fx = Fx.Instance;
        var skin = card.Pull.Skin;
        var color = RarityColor(skin.Rarity);
        var glow = 0.15f + 0.2f * fx.Pulse(4 + (int)skin.Rarity);
        for (var g = 1 + (int)skin.Rarity; g >= 1; g--)
            ui.FillRectangle(Grow(rect, g * 4), color * glow);
        ui.FillRectangle(rect, new Color(22, 26, 34));
        ui.DrawBorder(rect, color, 4);
        if (rect.Width < 120) return;

        var swatch = new Rectangle(rect.X + 14, rect.Y + 34, rect.Width - 28, rect.Height / 2 - 10);
        DrawSwatch(ui, swatch, skin);
        ui.DrawCenteredText(skin.Rarity.ToString().ToUpperInvariant(), new Rectangle(rect.X, rect.Y + 6, rect.Width, 24), color, 2);
        ui.DrawCenteredText(ui.FitText(skin.Name, rect.Width - 12, 1), new Rectangle(rect.X, swatch.Bottom + 8, rect.Width, 20), Theme.TextPrimary, 1);
        ui.DrawCenteredText($"+{SkinCatalog.SalesBonus(skin) * 100:0}% SALES", new Rectangle(rect.X, swatch.Bottom + 30, rect.Width, 20), Theme.Positive, 1);
        var tag = card.Pull.IsNew ? "NEW!" : $"DUPLICATE +{card.Pull.DuplicatePoints} PTS";
        ui.DrawCenteredText(tag, new Rectangle(rect.X, rect.Bottom - 34, rect.Width, 24),
            card.Pull.IsNew ? Color.Lerp(Color.White, color, fx.Pulse(8)) : Theme.TextMuted, card.Pull.IsNew ? 2 : 1);
        if (skin.Rarity >= SkinRarity.Rare && fx.Random(0, 1) < 0.25f)
            fx.Sparkle(rect, color, 1);
    }

    /// <summary>The skin's three colours with a moving shine; iridescent skins shift colour.</summary>
    public static void DrawSwatch(UiContext ui, Rectangle rect, Skin skin)
    {
        var fx = Fx.Instance;
        var primary = ToColor(skin.Primary);
        var secondary = ToColor(skin.Secondary);
        if (skin.Finish == SkinFinish.Iridescent)
        {
            primary = Color.Lerp(primary, ToColor(skin.Secondary), fx.Pulse(1.5f));
            secondary = Color.Lerp(secondary, ToColor(skin.Accent), fx.Pulse(1.5f, 1));
        }

        var top = rect.Height * 55 / 100;
        ui.FillRectangle(new Rectangle(rect.X, rect.Y, rect.Width, top), primary);
        ui.FillRectangle(new Rectangle(rect.X, rect.Y + top, rect.Width, rect.Height - top - 8), secondary);
        ui.FillRectangle(new Rectangle(rect.X, rect.Bottom - 8, rect.Width, 8), ToColor(skin.Accent));
        if (skin.Finish != SkinFinish.Matte)
        {
            var strength = skin.Finish == SkinFinish.Gloss ? 0.18f : 0.38f;
            var x = rect.X + (int)((fx.Time * 90) % (rect.Width + 60)) - 30;
            var a = new Vector2(Math.Clamp(x, rect.X, rect.Right), rect.Bottom - 2);
            var b = new Vector2(Math.Clamp(x + 30, rect.X, rect.Right), rect.Y + 2);
            ui.DrawLine(a, b, Color.White * strength, 10);
        }

        ui.DrawBorder(rect, Color.Black * 0.5f, 1);
    }

    // ---------------------------------------------------------------- collection

    private void DrawCollection(UiContext ui, GameSession session, Rectangle area)
    {
        var brand = session.State.PlayerBrand;
        ui.FillRectangle(area, new Color(24, 32, 44));
        ui.DrawBorder(area, Theme.PanelBorder, 2);
        var ownedOfType = SkinCatalog.ForType(_collectionType).Count(s => !s.IsStock && brand.OwnsSkin(s));
        ui.DrawText($"COLLECTION - {DesignLabView.TypeName(_collectionType)} {ownedOfType}/11", new Vector2(area.X + 12, area.Y + 10), Theme.TextPrimary, 2);

        var types = Enum.GetValues<EquipmentType>();
        var tabW = (area.Width - 24 - 4 * 4) / types.Length;
        for (var i = 0; i < types.Length; i++)
        {
            var type = types[i];
            var tab = new Rectangle(area.X + 12 + i * (tabW + 4), area.Y + 40, tabW, 26);
            VaultButton(ui, tab, DesignLabView.TypeName(type), () => _collectionType = type,
                type == _collectionType ? Theme.Accent : Theme.PanelRaised, small: true);
        }

        var grid = new Rectangle(area.X + 12, area.Y + 76, area.Width - 24, area.Height - 110);
        const int columns = 3;
        var skins = SkinCatalog.ForType(_collectionType);
        var rows = (skins.Count + columns - 1) / columns;
        var tileW = (grid.Width - (columns - 1) * 8) / columns;
        var tileH = Math.Min(96, (grid.Height - (rows - 1) * 6) / rows);
        Skin? hovered = null;
        for (var i = 0; i < skins.Count; i++)
        {
            var skin = skins[i];
            var tile = new Rectangle(grid.X + i % columns * (tileW + 8), grid.Y + i / columns * (tileH + 6), tileW, tileH);
            var owned = brand.OwnsSkin(skin);
            var color = RarityColor(skin.Rarity);
            if (_hot.IsHovered(tile)) hovered = skin;
            ui.FillRectangle(tile, new Color(18, 22, 30));
            ui.DrawBorder(tile, owned ? color : color * 0.3f, 2);
            var swatch = new Rectangle(tile.X + 6, tile.Y + 6, tile.Width - 12, tile.Height - 28);
            if (owned)
            {
                DrawSwatch(ui, swatch, skin);
            }
            else
            {
                ui.FillRectangle(swatch, new Color(34, 38, 48));
                ui.DrawCenteredText("?", swatch, color * 0.5f, 2);
            }

            var name = owned ? skin.Name.Replace($" {DesignLabView.TypeName(skin.Type)}", "") : skin.Rarity.ToString().ToUpperInvariant();
            ui.DrawText(ui.FitText(name, tile.Width - 10, 1), new Vector2(tile.X + 6, tile.Bottom - 19), owned ? Theme.TextPrimary : Theme.TextMuted, 1);
            _hot.Click(tile, () => { });
        }

        var info = hovered is null
            ? "USE SKINS ON DESIGNS IN THE R&D LAB (PARTS TAB)"
            : brand.OwnsSkin(hovered)
                ? $"{hovered.Name}: {hovered.Finish.ToString().ToUpperInvariant()} FINISH, +{SkinCatalog.SalesBonus(hovered) * 100:0}% SALES"
                : $"NOT FOUND YET - {hovered.Rarity.ToString().ToUpperInvariant()} ({SkinCatalog.Weight(hovered.Rarity)}% PER CARD)";
        ui.DrawText(ui.FitText(info, area.Width - 24, 1), new Vector2(area.X + 12, area.Bottom - 26), Theme.TextMuted, 1);
    }

    // ---------------------------------------------------------------- helpers

    private void VaultButton(UiContext ui, Rectangle rect, string label, Action? click, Color fill, bool glow = false, bool small = false)
    {
        var fx = Fx.Instance;
        var hover = click is not null && _hot.IsHovered(rect);
        var drawn = hover ? Grow(rect, 2) : rect;
        if (glow)
            ui.FillRectangle(Grow(drawn, 4 + (int)(4 * fx.Pulse(5))), Theme.AccentHighlight * 0.25f);
        ui.FillRectangle(drawn, click is null ? Theme.Panel : hover ? Color.Lerp(fill, Color.White, 0.2f) : fill);
        ui.DrawBorder(drawn, click is null ? Theme.PanelBorder : Theme.AccentHighlight, 2);
        var dark = fill == Theme.Accent;
        ui.DrawCenteredText(label, drawn, click is null ? Theme.TextMuted : dark ? Theme.Header : Theme.TextPrimary, small ? 1 : 2);
        if (click is not null)
            _hot.Click(rect, click);
    }

    private static Rectangle Grow(Rectangle r, int by) => new(r.X - by, r.Y - by, r.Width + 2 * by, r.Height + 2 * by);

    private static float BackOut(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1;
        return 1 + c3 * MathF.Pow(t - 1, 3) + c1 * MathF.Pow(t - 1, 2);
    }
}
