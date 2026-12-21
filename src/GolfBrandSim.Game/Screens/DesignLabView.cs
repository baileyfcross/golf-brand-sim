using GolfBrandSim.Core.Design;
using GolfBrandSim.Core.Domain;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Game.UI;
using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.Screens;

/// <summary>
/// The equipment design lab: shape a product in two 2D views, pick materials and parts, and see it built in 3D and
/// tested (physics in <see cref="DesignEvaluator"/>) as you go. Finished designs are launched as products.
/// </summary>
public sealed class DesignLabView
{
    private enum SideTab
    {
        Parts,
        Report,
        Launch
    }

    private const int RowHeight = 22;

    private readonly MeshRenderer _renderer = new();
    private EquipmentType _type = EquipmentType.Driver;
    private ProductDesign? _design;
    private SideTab _tab = SideTab.Parts;
    private int _selectedWeight = -1;
    private int _listScroll;
    private int _sideScroll;
    private bool _confirmDelete;
    private bool _spin = true;
    private decimal _price;
    private string _status = string.Empty;
    private Color _statusColor = Theme.TextMuted;

    // Testing runs in the background; the latest edit wins.
    private int _version;
    private int _testedVersion = -1;
    private Guid _testedId;
    private Task<(int Version, Guid Id, DesignReport Report, DesignRating Rating)>? _test;
    private DesignReport? _report;
    private DesignRating? _rating;

    private bool UpToDate => _design is not null && _report is not null && _testedId == _design.Id && _testedVersion == _version;

    public void Draw(UiContext ui, Hotspots hot, GameSession session, Rectangle frame)
    {
        var brand = session.State.PlayerBrand;
        var week = session.State.CurrentWeekNumber;
        EnsureSelection(brand);
        PumpTesting();

        if (_spin && !hot.IsDragging)
            _renderer.Yaw += 0.008f;

        var left = new Rectangle(frame.X, frame.Y, 180, frame.Height);
        var rightWidth = Math.Clamp(frame.Width * 30 / 100, 330, 430);
        var right = new Rectangle(frame.Right - rightWidth, frame.Y, rightWidth, frame.Height);
        var middle = new Rectangle(left.Right + 10, frame.Y, right.X - left.Right - 20, frame.Height);
        var viewsWidth = middle.Width * 55 / 100;
        var views = new Rectangle(middle.X, middle.Y, viewsWidth, middle.Height);
        var preview = new Rectangle(views.Right + 10, middle.Y, middle.Right - views.Right - 10, middle.Height);

        DrawProductColumn(ui, hot, brand, week, left);

        if (_design is null)
        {
            var empty = new Rectangle(middle.X, middle.Y, right.Right - middle.X, middle.Height);
            ui.FillRectangle(empty, Theme.PanelRaised);
            ui.DrawBorder(empty, Theme.PanelBorder, 2);
            var message = brand.CanDesign(_type)
                ? "NO DESIGNS YET - PRESS NEW DESIGN TO START FROM A TOUR-STANDARD MODEL"
                : $"RESEARCH {TypeName(_type)} DESIGN FIRST (RESEARCH TAB ABOVE)";
            ui.DrawCenteredText(message, empty, Theme.TextMuted, 2);
            return;
        }

        var viewA = new Rectangle(views.X, views.Y, views.Width, views.Height * 56 / 100);
        var viewB = new Rectangle(views.X, viewA.Bottom + 8, views.Width, views.Bottom - viewA.Bottom - 8);
        var locked = IsLocked(brand, _design);
        DrawEditorViews(ui, hot, viewA, viewB, locked);

        var model = new Rectangle(preview.X, preview.Y, preview.Width, preview.Height * 52 / 100);
        var flight = new Rectangle(preview.X, model.Bottom + 8, preview.Width, preview.Bottom - model.Bottom - 8);
        DrawPreview(ui, hot, model);
        DrawFlight(ui, flight);

        DrawSide(ui, hot, session, brand, week, right, locked);
    }

    // ---------------------------------------------------------------- selection and testing

    private void EnsureSelection(Brand brand)
    {
        if (_design is not null && brand.Designs.Contains(_design) && _design.Type == _type)
            return;

        Select(brand.Designs.LastOrDefault(d => d.Type == _type));
    }

    private void Select(ProductDesign? design)
    {
        _design = design;
        _selectedWeight = -1;
        _confirmDelete = false;
        _sideScroll = 0;
        _price = ProductDemandService.ReferencePrice(_type);
        Touch();
    }

    /// <summary>The design changed: test it again.</summary>
    private void Touch() => _version++;

    private void PumpTesting()
    {
        if (_test is { IsCompleted: true } finished)
        {
            _test = null;
            if (finished.IsCompletedSuccessfully)
            {
                var (testedVersion, id, report, rating) = finished.Result;
                _report = report;
                _rating = rating;
                _testedVersion = testedVersion;
                _testedId = id;
                _renderer.Finish = SkinCatalog.For(_type, _design?.SkinId).Finish;
                _renderer.SetMesh(report.Head?.Mesh ?? report.Ball?.Mesh, ColourFor);
            }
            else
            {
                _testedVersion = _version;
                SetStatus("THE TEST RIG FAILED ON THIS SHAPE - TRY ANOTHER", Theme.Negative);
            }
        }

        if (_test is not null || _design is null || UpToDate)
            return;

        var snapshot = new ProductDesign(_design.Id, _design.Name, _design.Type, _design.Head?.Clone(), _design.Ball?.Clone(), _design.CreatedWeek);
        var version = _version;
        _test = Task.Run(() =>
        {
            var report = DesignEvaluator.Evaluate(snapshot);
            return (version, snapshot.Id, report, DesignRatings.Rate(report));
        });
    }

    private static bool IsLocked(Brand brand, ProductDesign design) =>
        brand.Products.Any(p => p.Equipment?.DesignId == design.Id);

    private void SetStatus(string text, Color color)
    {
        _status = text;
        _statusColor = color;
    }

    // ---------------------------------------------------------------- left column

    private void DrawProductColumn(UiContext ui, Hotspots hot, Brand brand, int week, Rectangle area)
    {
        ui.DrawText("PRODUCT", new Vector2(area.X, area.Y), Theme.TextMuted, 1);
        var y = area.Y + 18;
        foreach (var type in Enum.GetValues<EquipmentType>())
        {
            var rect = new Rectangle(area.X, y, area.Width, 24);
            var unlocked = brand.CanDesign(type);
            var label = unlocked ? TypeName(type) : $"{TypeName(type)} - LOCKED";
            var chosen = type;
            Button(ui, hot, rect, label, () =>
            {
                _type = chosen;
                _listScroll = 0;
                Select(brand.Designs.LastOrDefault(d => d.Type == chosen));
                if (!brand.CanDesign(chosen))
                    SetStatus($"START {TechTree.Get(TechTree.ForProductType(chosen)).Name} IN THE RESEARCH TAB", Theme.AccentHighlight);
            }, active: type == _type, dim: !unlocked);
            y += 28;
        }

        y += 8;
        ui.DrawText("DESIGNS", new Vector2(area.X, y), Theme.TextMuted, 1);
        y += 18;

        var buttonsTop = area.Bottom - 2 * 28;
        var list = new Rectangle(area.X, y, area.Width, buttonsTop - y - 6);
        ui.FillRectangle(list, Theme.PanelRaised);
        ui.DrawBorder(list, Theme.PanelBorder, 1);

        var designs = brand.Designs.Where(d => d.Type == _type).ToList();
        var visible = Math.Max(1, (list.Height - 4) / RowHeight);
        _listScroll = Math.Clamp(_listScroll, 0, Math.Max(0, designs.Count - visible));
        hot.Scroll(list, n => _listScroll -= n);
        for (var i = 0; i < visible && i + _listScroll < designs.Count; i++)
        {
            var design = designs[i + _listScroll];
            var row = new Rectangle(list.X + 2, list.Y + 2 + i * RowHeight, list.Width - 4, RowHeight);
            var selected = design == _design;
            if (selected || hot.IsHovered(row))
                ui.FillRectangle(row, selected ? Theme.Accent : Theme.HighlightRow);
            var onSale = IsLocked(brand, design);
            var label = ui.FitText(design.Name, row.Width - (onSale ? 44 : 10), 1);
            ui.DrawText(label, new Vector2(row.X + 5, row.Y + 4), selected ? Theme.Header : Theme.TextPrimary, 1);
            if (onSale)
                ui.DrawText("SALE", new Vector2(row.Right - 36, row.Y + 4), selected ? Theme.Header : Theme.Positive, 1);
            hot.Click(row, () => Select(design));
        }

        if (designs.Count == 0)
            ui.DrawText("NONE YET", new Vector2(list.X + 6, list.Y + 6), Theme.TextMuted, 1);

        var canDesign = brand.CanDesign(_type);
        var half = (area.Width - 6) / 2;
        Button(ui, hot, new Rectangle(area.X, buttonsTop, half, 24), "NEW", canDesign ? () =>
        {
            var design = ReferenceDesigns.For(_type, NextName(brand, _type), week);
            brand.Designs.Add(design);
            Select(design);
            SetStatus("NEW DESIGN FROM THE TOUR-STANDARD MODEL", Theme.TextMuted);
        } : null);
        Button(ui, hot, new Rectangle(area.X + half + 6, buttonsTop, half, 24), "COPY", canDesign && _design is not null ? () =>
        {
            var copy = _design!.Copy(NextName(brand, _type), week);
            brand.Designs.Add(copy);
            Select(copy);
            SetStatus("COPIED - EDIT THE COPY AND LAUNCH IT AS A NEW MODEL", Theme.TextMuted);
        } : null);

        var deletable = _design is not null && !IsLocked(brand, _design);
        Button(ui, hot, new Rectangle(area.X, buttonsTop + 28, area.Width, 24), _confirmDelete ? "CLICK AGAIN TO DELETE" : "DELETE DESIGN",
            deletable ? () =>
            {
                if (!_confirmDelete)
                {
                    _confirmDelete = true;
                    return;
                }

                brand.Designs.Remove(_design!);
                Select(brand.Designs.LastOrDefault(d => d.Type == _type));
                SetStatus("DESIGN DELETED", Theme.TextMuted);
            } : null, warn: _confirmDelete);
    }

    private static string NextName(Brand brand, EquipmentType type)
    {
        var n = brand.Designs.Count(d => d.Type == type) + 1;
        string name;
        do
        {
            name = $"{TypeName(type)} MK{n++}";
        } while (brand.Designs.Any(d => d.Name == name));

        return name;
    }

    // ---------------------------------------------------------------- 2D editor views

    /// <summary>Maps design millimetres into a screen rectangle at one scale, with Y up.</summary>
    private readonly record struct ViewMap(Rectangle Screen, double MinX, double MaxX, double MinY, double MaxY)
    {
        private double Scale => Math.Min((Screen.Width - 24) / (MaxX - MinX), (Screen.Height - 40) / (MaxY - MinY));

        private Vector2 Origin => new(
            (float)(Screen.Center.X - (MinX + MaxX) / 2 * Scale),
            (float)(Screen.Y + 24 + (Screen.Height - 32) / 2.0 + (MinY + MaxY) / 2 * Scale));

        public Vector2 ToScreen(double x, double y) => new((float)(Origin.X + x * Scale), (float)(Origin.Y - y * Scale));

        public (double X, double Y) ToModel(Point p) => (
            Math.Clamp((p.X - Origin.X) / Scale, MinX, MaxX),
            Math.Clamp((Origin.Y - p.Y) / Scale, MinY, MaxY));

        public double PixelsPerMm => Scale;
    }

    private void DrawEditorViews(UiContext ui, Hotspots hot, Rectangle viewA, Rectangle viewB, bool locked)
    {
        var design = _design!;
        if (design.Ball is { } ball)
        {
            DrawBallSection(ui, viewA, ball);
            DrawBallLayers(ui, viewB, ball);
            return;
        }

        var head = design.Head!;
        var poly = Curves.SampleClosed(head.Outline, 10);
        var (minX, minY, maxX, maxY) = Curves.Bounds(poly);
        var faceView = _type is EquipmentType.Irons or EquipmentType.Wedges;
        var cg = UpToDate ? _report!.Head?.Mass : null;

        // View A: top view (drivers, putters) or face view (irons, wedges).
        var mapA = _type switch
        {
            EquipmentType.Driver => new ViewMap(viewA, -72, 72, -14, 136),
            EquipmentType.Putter => new ViewMap(viewA, -78, 78, -12, 112),
            _ => new ViewMap(viewA, -56, 56, -6, 72)
        };
        DrawViewFrame(ui, viewA, faceView ? "FACE VIEW - DRAG POINTS TO SHAPE" : "TOP VIEW - DRAG POINTS TO SHAPE");
        if (faceView)
        {
            DrawGround(ui, mapA, minY);
        }
        else
        {
            var face = mapA.ToScreen(mapA.MinX, minY);
            ui.DrawText("FACE", new Vector2(viewA.X + 8, face.Y - 6), Theme.TextMuted, 1);
        }

        ui.DrawPolyline(poly.Select(p => mapA.ToScreen(p.X, p.Y)).ToList(), Theme.AccentHighlight, 2, closed: true);
        if (_type == EquipmentType.Irons && head.CavityBandMm > 0 && !head.Techs.Contains(TechTree.HollowBody))
            ui.DrawText($"CAVITY BACK, {head.CavityBandMm:0} MM RIM", new Vector2(viewA.X + 8, viewA.Bottom - 18), Theme.TextMuted, 1);

        for (var i = 0; i < head.Outline.Count; i++)
        {
            var index = i;
            var p = mapA.ToScreen(head.Outline[i].X, head.Outline[i].Y);
            var handle = new Rectangle((int)p.X - 6, (int)p.Y - 6, 12, 12);
            var hover = hot.IsHovered(handle);
            ui.FillRectangle(new Rectangle((int)p.X - 4, (int)p.Y - 4, 8, 8), hover ? Theme.TextPrimary : Theme.Accent);
            if (!locked)
            {
                var map = mapA;
                hot.Drag(handle, m =>
                {
                    var (x, y) = map.ToModel(m);
                    head.Outline[index] = new Pt(Math.Round(x, 1), Math.Round(y, 1));
                    Touch();
                });
            }
        }

        for (var i = 0; i < head.Weights.Count; i++)
        {
            var index = i;
            var w = head.Weights[i];
            var p = mapA.ToScreen(w.X, w.Y);
            var size = (int)Math.Clamp(6 + w.Grams / 3, 8, 20);
            var rect = new Rectangle((int)p.X - size / 2, (int)p.Y - size / 2, size, size);
            ui.FillRectangle(rect, i == _selectedWeight ? Theme.TextPrimary : new Color(120, 124, 132));
            ui.DrawBorder(rect, Theme.Header, 1);
            ui.DrawText($"{w.Grams:0}G", new Vector2(rect.Right + 3, rect.Y - 2), Theme.TextPrimary, 1);
            if (!locked)
            {
                var map = mapA;
                hot.Drag(rect, m =>
                {
                    var (x, y) = map.ToModel(m);
                    head.Weights[index] = head.Weights[index] with { X = Math.Round(x), Y = Math.Round(y) };
                    _selectedWeight = index;
                    _tab = SideTab.Parts;
                    Touch();
                });
            }
        }

        if (cg is not null)
        {
            var cgPoint = faceView ? mapA.ToScreen(cg.CgX, cg.CgZ + minY) : mapA.ToScreen(cg.CgX, cg.CgY + minY);
            DrawCgMarker(ui, cgPoint);
        }

        // View B: side profile (crown and sole heights) or the back profile of an iron.
        DrawViewFrame(ui, viewB, faceView ? "BACK PROFILE - DRAG FOR THICKNESS" : "SIDE VIEW - DRAG CROWN / SOLE");
        if (faceView)
            DrawBackProfile(ui, hot, viewB, head, minY, maxY, cg, locked);
        else
            DrawSideProfile(ui, hot, viewB, head, minY, maxY, cg, locked);

        ui.DrawText(locked ? "ON SALE - COPY IT TO CHANGE IT" : "", new Vector2(viewA.Right - 210, viewA.Y + 6), Theme.Negative, 1);
    }

    private void DrawSideProfile(UiContext ui, Hotspots hot, Rectangle view, HeadDesign head, double minY, double maxY,
        MassProperties? cg, bool locked)
    {
        var depth = Math.Max(1, maxY - minY);
        var map = _type == EquipmentType.Driver
            ? new ViewMap(view, -8, 140, -6, 78)
            : new ViewMap(view, -8, 116, -4, 46);
        DrawGround(ui, map, 0);

        const int samples = 40;
        var crown = new List<Vector2>();
        var sole = new List<Vector2>();
        for (var i = 0; i <= samples; i++)
        {
            var u = i / (double)samples;
            crown.Add(map.ToScreen(u * depth, Curves.SampleProfile(head.Upper, u)));
            sole.Add(map.ToScreen(u * depth, head.Lower.Count > 0 ? Curves.SampleProfile(head.Lower, u) : 0));
        }

        ui.DrawPolyline(crown, Theme.AccentHighlight, 2);
        ui.DrawPolyline(sole, Theme.AccentHighlight, 2);
        ui.DrawLine(crown[0], sole[0], Theme.TextPrimary, 3);
        ui.DrawLine(crown[^1], sole[^1], Theme.AccentHighlight, 2);

        // Loft: the face leans back from the ground line.
        var faceBottom = sole[0];
        var loft = head.LoftDeg * Math.PI / 180;
        var faceHeight = (crown[0] - sole[0]).Length();
        var faceTop = faceBottom + new Vector2((float)(Math.Sin(loft) * faceHeight), -(float)(Math.Cos(loft) * faceHeight));
        ui.DrawLine(faceBottom, faceTop, Theme.Positive, 1);
        ui.DrawText($"LOFT {head.LoftDeg:0.#}", new Vector2(view.X + 8, view.Bottom - 18), Theme.Positive, 1);

        DrawStations(ui, hot, map, head.Upper, depth, locked, vertical: true);
        if (head.Lower.Count > 0)
            DrawStations(ui, hot, map, head.Lower, depth, locked, vertical: true);

        if (cg is not null)
            DrawCgMarker(ui, map.ToScreen(cg.CgY, cg.CgZ));
    }

    private void DrawBackProfile(UiContext ui, Hotspots hot, Rectangle view, HeadDesign head, double minY, double maxY,
        MassProperties? cg, bool locked)
    {
        var height = Math.Max(1, maxY - minY);
        var map = new ViewMap(view, -6, 48, -4, 72);
        DrawGround(ui, map, 0);

        var back = new List<Vector2>();
        for (var i = 0; i <= 40; i++)
        {
            var u = i / 40.0;
            back.Add(map.ToScreen(Math.Max(head.FaceThicknessMm, Curves.SampleProfile(head.Upper, u)), u * height));
        }

        ui.DrawLine(map.ToScreen(0, 0), map.ToScreen(0, height), Theme.TextPrimary, 3);
        ui.DrawPolyline(back, Theme.AccentHighlight, 2);
        ui.DrawLine(map.ToScreen(0, 0), back[0], Theme.AccentHighlight, 2);
        ui.DrawLine(map.ToScreen(0, height), back[^1], Theme.AccentHighlight, 2);
        var faceFoot = map.ToScreen(0, 0);
        ui.DrawText("FACE", new Vector2(faceFoot.X - 36, faceFoot.Y - 16), Theme.TextMuted, 1);
        ui.DrawText(_type == EquipmentType.Wedges ? $"LOFT {head.LoftDeg:0}  BOUNCE {head.BounceDeg:0}" : $"LOFT {head.LoftDeg:0}",
            new Vector2(view.X + 8, view.Bottom - 18), Theme.Positive, 1);

        // Thickness stations run from the sole (u = 0) to the top line (u = 1); drag sideways.
        for (var i = 0; i < head.Upper.Count; i++)
        {
            var index = i;
            var u = head.Upper.Count == 1 ? 0 : i / (double)(head.Upper.Count - 1);
            var p = map.ToScreen(head.Upper[i], u * height);
            var handle = new Rectangle((int)p.X - 6, (int)p.Y - 6, 12, 12);
            ui.FillRectangle(new Rectangle((int)p.X - 4, (int)p.Y - 4, 8, 8), hot.IsHovered(handle) ? Theme.TextPrimary : Theme.Accent);
            if (locked) continue;
            hot.Drag(handle, m =>
            {
                var (x, _) = map.ToModel(m);
                head.Upper[index] = Math.Round(Math.Clamp(x, 3, 45), 1);
                Touch();
            });
        }

        if (cg is not null)
            DrawCgMarker(ui, map.ToScreen(cg.CgY, cg.CgZ));
    }

    /// <summary>Profile heights at evenly spaced stations from face (u = 0) to back (u = 1); dragged up and down.</summary>
    private void DrawStations(UiContext ui, Hotspots hot, ViewMap map, List<double> stations, double depth, bool locked, bool vertical)
    {
        for (var i = 0; i < stations.Count; i++)
        {
            var index = i;
            var u = stations.Count == 1 ? 0 : i / (double)(stations.Count - 1);
            var p = map.ToScreen(u * depth, stations[i]);
            var handle = new Rectangle((int)p.X - 6, (int)p.Y - 6, 12, 12);
            ui.FillRectangle(new Rectangle((int)p.X - 4, (int)p.Y - 4, 8, 8), hot.IsHovered(handle) ? Theme.TextPrimary : Theme.Accent);
            if (locked || !vertical) continue;
            hot.Drag(handle, m =>
            {
                var (_, y) = map.ToModel(m);
                stations[index] = Math.Round(Math.Max(0, y), 1);
                Touch();
            });
        }
    }

    private static void DrawViewFrame(UiContext ui, Rectangle view, string title)
    {
        ui.FillRectangle(view, new Color(26, 44, 34));
        ui.DrawBorder(view, Theme.PanelBorder, 2);
        ui.DrawText(title, new Vector2(view.X + 8, view.Y + 6), Theme.TextMuted, 1);
    }

    private static void DrawGround(UiContext ui, ViewMap map, double y)
    {
        var a = map.ToScreen(map.MinX, y);
        var b = map.ToScreen(map.MaxX, y);
        ui.DrawLine(a, b, Theme.PanelBorder, 1);
    }

    private static void DrawCgMarker(UiContext ui, Vector2 p)
    {
        ui.DrawLine(p - new Vector2(7, 0), p + new Vector2(7, 0), Theme.Negative, 2);
        ui.DrawLine(p - new Vector2(0, 7), p + new Vector2(0, 7), Theme.Negative, 2);
        ui.DrawText("CG", p + new Vector2(6, 4), Theme.Negative, 1);
    }

    private static void DrawBallSection(UiContext ui, Rectangle view, BallDesign ball)
    {
        DrawViewFrame(ui, view, "CROSS SECTION");
        var radius = Math.Min(view.Width - 40, view.Height - 80) / 2f;
        var centre = new Vector2(view.Center.X, view.Y + 26 + radius);
        var scale = radius / (float)BallDesign.RadiusMm;

        DrawDisc(ui, centre, radius, new Color(235, 235, 228));
        var mantle = ball.MantleMaterial != Materials.None;
        if (mantle)
            DrawDisc(ui, centre, (float)(ball.CoreRadiusMm + ball.MantleThicknessMm) * scale, new Color(96, 132, 168));
        DrawDisc(ui, centre, (float)ball.CoreRadiusMm * scale, new Color(214, 120, 56));

        ui.DrawText($"COVER {ball.CoverThicknessMm:0.0} MM", new Vector2(view.X + 8, view.Bottom - 48), Theme.TextPrimary, 1);
        if (mantle)
            ui.DrawText($"MANTLE {ball.MantleThicknessMm:0.0} MM", new Vector2(view.X + 8, view.Bottom - 33), new Color(140, 176, 210), 1);
        ui.DrawText($"CORE {ball.CoreRadiusMm * 2:0.0} MM ACROSS", new Vector2(view.X + 8, view.Bottom - 18), new Color(236, 150, 90), 1);
    }

    /// <summary>A filled circle made of horizontal strips.</summary>
    private static void DrawDisc(UiContext ui, Vector2 centre, float radius, Color color)
    {
        for (var dy = -(int)radius; dy <= (int)radius; dy++)
        {
            var half = (int)MathF.Sqrt(radius * radius - dy * dy);
            ui.FillRectangle(new Rectangle((int)centre.X - half, (int)centre.Y + dy, half * 2, 1), color);
        }
    }

    private static void DrawBallLayers(UiContext ui, Rectangle view, BallDesign ball)
    {
        DrawViewFrame(ui, view, "DIMPLE PATTERN");
        var radius = Math.Min(view.Width - 40, view.Height - 56) / 2f;
        var centre = new Vector2(view.Center.X, view.Y + 26 + radius);
        DrawDisc(ui, centre, radius, new Color(235, 235, 228));

        // A golden-angle spiral gives an even spread of dimples over the visible half of the ball; deeper dimples
        // are drawn darker.
        var visible = ball.DimpleCount / 2;
        var dimple = Math.Max(2, (int)(radius * 1.3 / Math.Sqrt(visible)));
        var depth = (float)Math.Clamp((ball.DimpleDepthMm - 0.12) / 0.2, 0, 1);
        var shade = Color.Lerp(new Color(214, 214, 206), new Color(150, 150, 142), depth);
        for (var i = 0; i < visible; i++)
        {
            var r = (radius - dimple) * MathF.Sqrt((i + 0.5f) / visible);
            var a = i * 2.39996f;
            var x = centre.X + r * MathF.Cos(a);
            var y = centre.Y + r * MathF.Sin(a);
            ui.FillRectangle(new Rectangle((int)x - dimple / 2, (int)y - dimple / 2, dimple, dimple), shade);
        }

        ui.DrawText($"{ball.DimpleCount} DIMPLES, {ball.DimpleDepthMm:0.000} MM DEEP", new Vector2(view.X + 8, view.Bottom - 18), Theme.TextPrimary, 1);
    }

    // ---------------------------------------------------------------- 3D preview and flight chart

    private Rectangle _previewArea;

    private void DrawPreview(UiContext ui, Hotspots hot, Rectangle area)
    {
        _previewArea = area;
        // Legendary and epic skins glint in the preview.
        if (_design is not null && SkinCatalog.For(_design.Type, _design.SkinId) is { Rarity: >= SkinRarity.Epic } fancy
            && Fx.Instance.Random(0, 1) < 0.15f)
            Fx.Instance.Sparkle(area, SkinVaultOverlay.RarityColor(fancy.Rarity), 1);
        ui.FillRectangle(area, new Color(14, 24, 19));
        ui.DrawBorder(area, Theme.PanelBorder, 2);
        var inner = new Rectangle(area.X + 2, area.Y + 22, area.Width - 4, area.Height - 24);
        if (_renderer.HasMesh)
            ui.Draw3D(inner, _renderer.Draw);
        ui.DrawText("3D - DRAG TO TURN", new Vector2(area.X + 8, area.Y + 6), Theme.TextMuted, 1);

        var spin = new Rectangle(area.Right - 58, area.Y + 4, 52, 18);
        Button(ui, hot, spin, _spin ? "STOP" : "SPIN", () => _spin = !_spin);

        hot.Drag(inner, _ =>
        {
            _spin = false;
            _renderer.Yaw += hot.MouseDelta.X * 0.012f;
            _renderer.Pitch = Math.Clamp(_renderer.Pitch + hot.MouseDelta.Y * 0.012f, -1.4f, 1.4f);
        });

        if (_test is not null || !UpToDate)
            ui.DrawText("TESTING...", new Vector2(area.X + 8, area.Bottom - 18), Theme.AccentHighlight, 1);
    }

    private void DrawFlight(UiContext ui, Rectangle area)
    {
        DrawViewFrame(ui, area, _type == EquipmentType.Putter ? "PUTTING TEST" : "BALL FLIGHT - TOUR SWING");
        if (_report is null)
            return;

        var reference = DesignRatings.Reference(_type);
        if (_type == EquipmentType.Putter || _report.TourShot is null || reference.TourShot is null)
        {
            var y = area.Y + 26;
            foreach (var (title, metrics) in new[] { ("TOUR PRO", _report.Tour), ("CLUB GOLFERS", _report.Amateur) })
            {
                ui.DrawText(title, new Vector2(area.X + 8, y), Theme.Accent, 1);
                y += 17;
                foreach (var metric in metrics)
                {
                    if (y > area.Bottom - 16) break;
                    DrawMetric(ui, new Vector2(area.X + 8, y), area.Width - 16, metric, Theme.TextPrimary);
                    y += 17;
                }

                y += 6;
            }

            return;
        }

        var shot = _report.TourShot;
        var refShot = reference.TourShot;
        var chart = new Rectangle(area.X + 8, area.Y + 24, area.Width - 16, (area.Height - 30) * 55 / 100);
        var maxX = Math.Max(shot.TotalM, refShot.TotalM) * 1.05;
        var maxZ = Math.Max(shot.ApexM, refShot.ApexM) * 1.25;
        Vector2 Side(double x, double z) => new(
            chart.X + (float)(x / maxX * chart.Width),
            chart.Bottom - (float)(z / maxZ * chart.Height));

        ui.DrawLine(new Vector2(chart.X, chart.Bottom), new Vector2(chart.Right, chart.Bottom), Theme.PanelBorder, 1);
        ui.DrawPolyline(PathPoints(refShot, Side), Theme.TextMuted, 1);
        ui.DrawLine(Side(refShot.CarryM, 0), Side(refShot.TotalM, 0), Theme.TextMuted, 1);
        ui.DrawPolyline(PathPoints(shot, Side), Theme.AccentHighlight, 2);
        ui.DrawLine(Side(shot.CarryM, 0), Side(shot.TotalM, 0), Theme.AccentHighlight, 2);

        const double yd = DesignEvaluator.Yards;
        ui.DrawText($"CARRY {shot.CarryM * yd:0}  TOTAL {shot.TotalM * yd:0} YD", new Vector2(chart.X, chart.Y), Theme.AccentHighlight, 1);
        ui.DrawText($"STANDARD {refShot.TotalM * yd:0}", new Vector2(chart.X, chart.Y + 15), Theme.TextMuted, 1);

        // Where club golfers' shots finish, seen from above.
        var spread = new Rectangle(chart.X, chart.Bottom + 8, chart.Width, area.Bottom - chart.Bottom - 14);
        ui.DrawText(ui.FitText("CLUB GOLFERS - WHERE SHOTS FINISH", spread.Width, 1), new Vector2(spread.X, spread.Y), Theme.TextMuted, 1);
        var plot = new Rectangle(spread.X, spread.Y + 16, spread.Width, spread.Height - 30);
        if (plot.Height < 20 || _report.AmateurShots.Count == 0)
            return;

        ui.FillRectangle(plot, new Color(30, 52, 38));

        var widthM = _type is EquipmentType.Driver or EquipmentType.Ball ? 60.0 : 40.0;
        var centreY = plot.Center.Y;
        ui.DrawLine(new Vector2(plot.X, centreY), new Vector2(plot.Right, centreY), Theme.PanelBorder, 1);
        var band = _type is EquipmentType.Driver or EquipmentType.Ball ? 15.0 : 8.0;
        var bandHalf = (int)(band / widthM * plot.Height);
        ui.FillRectangle(new Rectangle(plot.X, centreY - bandHalf, plot.Width, bandHalf * 2), new Color(40, 70, 50));

        // Downrange from the shortest to the longest shot, so the spread of distances shows.
        var shortest = _report.AmateurShots.Min(s => s.TotalM);
        var longest = Math.Max(shortest + 20, _report.AmateurShots.Max(s => s.TotalM));
        var lo = shortest - (longest - shortest) * 0.1;
        var hi = longest + (longest - shortest) * 0.1;
        ui.DrawText($"{lo * yd:0} YD", new Vector2(plot.X, plot.Bottom + 1), Theme.TextMuted, 1);
        var far = $"{hi * yd:0} YD";
        ui.DrawText(far, new Vector2(plot.Right - ui.MeasureText(far, 1).X, plot.Bottom + 1), Theme.TextMuted, 1);
        foreach (var s in _report.AmateurShots)
        {
            var x = plot.X + (int)((s.TotalM - lo) / (hi - lo) * plot.Width);
            var y = Math.Clamp(centreY + (int)(s.FinalRightM / widthM * plot.Height), plot.Y + 2, plot.Bottom - 3);
            ui.FillRectangle(new Rectangle(x - 1, y - 1, 3, 3), Theme.TextPrimary);
        }
    }

    private static List<Vector2> PathPoints(FlightResult shot, Func<double, double, Vector2> map)
    {
        var step = Math.Max(1, shot.Path.Count / 60);
        var points = new List<Vector2>();
        for (var i = 0; i < shot.Path.Count; i += step)
            points.Add(map(shot.Path[i].X, shot.Path[i].Z));
        points.Add(map(shot.CarryM, 0));
        return points;
    }

    // ---------------------------------------------------------------- right column

    private void DrawSide(UiContext ui, Hotspots hot, GameSession session, Brand brand, int week, Rectangle area, bool locked)
    {
        var design = _design!;
        ui.DrawText(ui.FitText(design.Name, area.Width, 2), new Vector2(area.X, area.Y - 2), Theme.TextPrimary, 2);
        var y = area.Y + 26;

        if (_rating is not null && _report is not null && _testedId == design.Id)
        {
            var score = DesignRatings.SalesScoreAt(_rating.SalesScore, week);
            var standard = DesignRatings.SalesScoreAt(50, week);
            var scoreColor = score >= standard + 2 ? Theme.Positive : score <= standard - 2 ? Theme.Negative : Theme.TextPrimary;
            var scoreText = $"SALES SCORE {score:0.0}";
            ui.DrawText(scoreText, new Vector2(area.X, y), scoreColor, 2);
            ui.DrawText(ui.FitText($"MARKET {standard:0.0}", area.Width - ui.MeasureText(scoreText, 2).X - 12, 1),
                new Vector2(area.X + ui.MeasureText(scoreText, 2).X + 12, y + 6), Theme.TextMuted, 1);
            y += 26;
            ui.DrawText(ui.FitText($"TOUR SKILLS  {SkillsText(DesignRatings.SkillsAt(_rating.Skills, week))}", area.Width, 1),
                new Vector2(area.X, y), Theme.TextPrimary, 1);
            y += 17;
            var rules = _report.Conforming ? "CONFORMS TO THE RULES" : "NONCONFORMING - TOUR PLAYERS CAN'T USE IT";
            ui.DrawText(ui.FitText($"{rules}  |  UNIT COST {Formatters.Money(_report.UnitCost)}", area.Width, 1), new Vector2(area.X, y),
                _report.Conforming ? Theme.Positive : Theme.Negative, 1);
        }
        else
        {
            ui.DrawText("TESTING...", new Vector2(area.X, y), Theme.AccentHighlight, 2);
        }

        y += 22;
        var tabWidth = (area.Width - 8) / 3;
        var tabs = new[] { (SideTab.Parts, "PARTS"), (SideTab.Report, "TEST REPORT"), (SideTab.Launch, "LAUNCH") };
        for (var i = 0; i < tabs.Length; i++)
        {
            var (tab, label) = tabs[i];
            Button(ui, hot, new Rectangle(area.X + i * (tabWidth + 4), y, tabWidth, 24), label, () =>
            {
                _tab = tab;
                _sideScroll = 0;
            }, active: _tab == tab);
        }

        y += 30;
        var statusHeight = _status.Length > 0 ? 20 : 0;
        var body = new Rectangle(area.X, y, area.Width, area.Bottom - y - statusHeight);
        ui.FillRectangle(body, Theme.PanelRaised);
        ui.DrawBorder(body, Theme.PanelBorder, 1);

        var rows = _tab switch
        {
            SideTab.Parts => PartRows(brand, locked),
            SideTab.Report => ReportRows(),
            _ => LaunchRows(session, brand, week, locked)
        };

        var inner = new Rectangle(body.X + 6, body.Y + 4, body.Width - 12, body.Height - 8);
        var visible = Math.Max(1, inner.Height / RowHeight);
        if (rows.Count > visible)
            visible = Math.Max(1, visible - 1); // keep the last line for the scroll hint
        _sideScroll = Math.Clamp(_sideScroll, 0, Math.Max(0, rows.Count - visible));
        hot.Scroll(body, n => _sideScroll -= n);
        for (var i = 0; i < visible && i + _sideScroll < rows.Count; i++)
            rows[i + _sideScroll](ui, hot, new Rectangle(inner.X, inner.Y + i * RowHeight, inner.Width, RowHeight));

        if (rows.Count > visible)
        {
            var hint = $"SCROLL FOR MORE ({_sideScroll + 1}-{Math.Min(rows.Count, _sideScroll + visible)} OF {rows.Count})";
            ui.DrawText(hint, new Vector2(inner.Right - ui.MeasureText(hint, 1).X, inner.Y + visible * RowHeight + 4), Theme.TextMuted, 1);
        }

        if (statusHeight > 0)
            ui.DrawText(ui.FitText(_status, area.Width, 1), new Vector2(area.X, area.Bottom - 15), _statusColor, 1);
    }

    private delegate void Row(UiContext ui, Hotspots hot, Rectangle row);

    private static Row Heading(string text) => (ui, _, r) =>
        ui.DrawText(text, new Vector2(r.X, r.Y + 6), Theme.Accent, 1);

    private static Row Text(string text, Color color) => (ui, _, r) =>
        ui.DrawText(ui.FitText(text, r.Width, 1), new Vector2(r.X, r.Y + 4), color, 1);

    private static Row MetricRow(Metric metric, Color color) => (ui, _, r) =>
        DrawMetric(ui, new Vector2(r.X, r.Y + 4), r.Width, metric, color);

    private static void DrawMetric(UiContext ui, Vector2 at, int width, Metric metric, Color color)
    {
        var valueWidth = ui.MeasureText(metric.Value, 1).X;
        ui.DrawText(ui.FitText(metric.Label, width - valueWidth - 8, 1), at, Theme.TextMuted, 1);
        ui.DrawText(metric.Value, new Vector2(at.X + width - valueWidth, at.Y), color, 1);
    }

    /// <summary>A labelled value with step buttons.</summary>
    private Row Stepper(string label, string value, Action? down, Action? up) => (ui, hot, r) =>
    {
        ui.DrawText(label, new Vector2(r.X, r.Y + 4), Theme.TextMuted, 1);
        var valueWidth = ui.MeasureText(value, 1).X;
        ui.DrawText(value, new Vector2(r.Right - 54 - valueWidth, r.Y + 4), Theme.TextPrimary, 1);
        Button(ui, hot, new Rectangle(r.Right - 46, r.Y + 1, 21, RowHeight - 3), "<", down);
        Button(ui, hot, new Rectangle(r.Right - 21, r.Y + 1, 21, RowHeight - 3), ">", up);
    };

    private Row NumberRow(string label, Func<double> get, Action<double> set, double step, double min, double max, string format,
        bool locked, string unit = "") =>
        Stepper(label, get().ToString(format) + unit,
            locked || get() <= min + 1e-9 ? null : () => { set(Math.Round(Math.Max(min, get() - step), 4)); Touch(); },
            locked || get() >= max - 1e-9 ? null : () => { set(Math.Round(Math.Min(max, get() + step), 4)); Touch(); });

    private Row MaterialRow(string label, MaterialRole role, Func<string> get, Action<string> set, Brand brand, bool locked,
        bool allowNone = false)
    {
        var options = Materials.ForRole(role, _type)
            .Where(m => m.RequiredTech is null || brand.Lab.Has(m.RequiredTech))
            .Select(m => m.Id)
            .ToList();
        if (allowNone)
            options.Insert(0, Materials.None);

        var current = get();
        var index = Math.Max(0, options.IndexOf(current));
        var name = current == Materials.None ? "NONE" : Materials.Find(current)?.Name ?? current;
        Action? Step(int delta) => locked || options.Count < 2 ? null : () =>
        {
            set(options[(index + delta + options.Count) % options.Count]);
            Touch();
        };

        return Stepper(label, name, Step(-1), Step(1));
    }

    /// <summary>Cycles through the skins the brand owns for this kind of product (allowed even once on sale).</summary>
    private Row SkinRow(Brand brand)
    {
        var design = _design!;
        var owned = SkinCatalog.ForType(design.Type).Where(brand.OwnsSkin).ToList();
        var current = SkinCatalog.For(design.Type, design.SkinId);
        var index = Math.Max(0, owned.IndexOf(current));
        Action? Step(int delta) => owned.Count < 2 ? null : () =>
        {
            var next = owned[(index + delta + owned.Count) % owned.Count];
            brand.ApplySkin(design, next);
            _renderer.Finish = next.Finish;
            _renderer.SetMesh(_report?.Head?.Mesh ?? _report?.Ball?.Mesh, ColourFor);
            var fx = Fx.Instance;
            fx.Sparkle(_previewArea, SkinVaultOverlay.RarityColor(next.Rarity), 10 + 6 * (int)next.Rarity);
        };

        return (ui, hot, r) =>
        {
            var color = SkinVaultOverlay.RarityColor(current.Rarity);
            ui.FillRectangle(r, color * 0.12f);
            ui.DrawText("SKIN", new Vector2(r.X + 2, r.Y + 4), Theme.TextMuted, 1);
            SkinVaultOverlay.DrawSwatch(ui, new Rectangle(r.X + 44, r.Y + 3, 26, RowHeight - 6), current);
            var bonus = SkinCatalog.SalesBonus(current);
            var text = bonus > 0 ? $"{current.Name.Replace($" {TypeName(design.Type)}", "")} +{bonus * 100:0}%" : "FACTORY FINISH";
            ui.DrawText(ui.FitText(text, r.Width - 78 - 96, 1), new Vector2(r.X + 78, r.Y + 4), color, 1);
            if (owned.Count < 2)
            {
                // Nothing to cycle through yet: point at the vault instead of showing dead arrows.
                const string hint = "OPEN PACKS";
                ui.DrawText(hint, new Vector2(r.Right - 4 - ui.MeasureText(hint, 1).X, r.Y + 4), Theme.TextMuted, 1);
            }
            else
            {
                Button(ui, hot, new Rectangle(r.Right - 46, r.Y + 1, 21, RowHeight - 3), "<", Step(-1));
                Button(ui, hot, new Rectangle(r.Right - 21, r.Y + 1, 21, RowHeight - 3), ">", Step(1));
            }
        };
    }

    private Row TechRow(string techId, HashSet<string> techs, Brand brand, bool locked)
    {
        var node = TechTree.Get(techId);
        if (!brand.Lab.Has(techId))
            return Text($"{node.Name}: NOT RESEARCHED", Theme.TextMuted);

        var on = techs.Contains(techId);
        return Stepper(node.Name, on ? "ON" : "OFF", locked ? null : () =>
        {
            if (!techs.Remove(techId)) techs.Add(techId);
            Touch();
        }, locked ? null : () =>
        {
            if (!techs.Remove(techId)) techs.Add(techId);
            Touch();
        });
    }

    private List<Row> PartRows(Brand brand, bool locked)
    {
        var rows = new List<Row>();
        rows.Add(SkinRow(brand));
        if (locked)
            rows.Add(Text("ON SALE: PARTS ARE LOCKED (SKIN CAN CHANGE). COPY IT TO EDIT.", Theme.Negative));

        if (_design!.Ball is { } ball)
        {
            rows.Add(Heading("LAYERS"));
            rows.Add(MaterialRow("CORE", MaterialRole.Core, () => ball.CoreMaterial, v => ball.CoreMaterial = v, brand, locked));
            rows.Add(NumberRow("CORE FILLER (G/CC)", () => ball.CoreFillerDensity, v => ball.CoreFillerDensity = v, 0.01, 0, 0.2, "0.00", locked));
            if (brand.Lab.Has(TechTree.MultiLayer))
            {
                rows.Add(MaterialRow("MANTLE", MaterialRole.Mantle, () => ball.MantleMaterial, v =>
                {
                    ball.MantleMaterial = v;
                    if (v != Materials.None && ball.MantleThicknessMm < 0.6) ball.MantleThicknessMm = 1.2;
                }, brand, locked, allowNone: true));
                if (ball.MantleMaterial != Materials.None)
                    rows.Add(NumberRow("MANTLE THICKNESS", () => ball.MantleThicknessMm, v => ball.MantleThicknessMm = v, 0.1, 0.5, 2.5, "0.0", locked, " MM"));
            }
            else
            {
                rows.Add(Text("MANTLE: RESEARCH MULTI-LAYER BALLS", Theme.TextMuted));
            }

            rows.Add(MaterialRow("COVER", MaterialRole.Cover, () => ball.CoverMaterial, v => ball.CoverMaterial = v, brand, locked));
            rows.Add(NumberRow("COVER THICKNESS", () => ball.CoverThicknessMm, v => ball.CoverThicknessMm = v, 0.1, 0.5, 2.5, "0.0", locked, " MM"));
            rows.Add(Heading("AERODYNAMICS"));
            rows.Add(NumberRow("DIMPLES", () => ball.DimpleCount, v => ball.DimpleCount = (int)v, 8, 250, 450, "0", locked));
            rows.Add(NumberRow("DIMPLE DEPTH", () => ball.DimpleDepthMm, v => ball.DimpleDepthMm = v, 0.005, 0.15, 0.3, "0.000", locked, " MM"));
            foreach (var tech in TechTree.TechniquesFor(EquipmentType.Ball))
                rows.Add(TechRow(tech, ball.Techs, brand, locked));
            return rows;
        }

        var head = _design.Head!;
        rows.Add(Heading("MATERIALS"));
        rows.Add(MaterialRow("BODY", MaterialRole.Body, () => head.BodyMaterial, v => head.BodyMaterial = v, brand, locked));
        if (_type == EquipmentType.Driver)
            rows.Add(MaterialRow("CROWN", MaterialRole.Crown, () => head.CrownMaterial, v => head.CrownMaterial = v, brand, locked));
        if (_type == EquipmentType.Putter)
            rows.Add(MaterialRow("FACE INSERT", MaterialRole.Insert, () => head.InsertMaterial, v => head.InsertMaterial = v, brand, locked, allowNone: true));
        else
            rows.Add(MaterialRow("FACE", MaterialRole.Face, () => head.FaceMaterial, v => head.FaceMaterial = v, brand, locked));

        rows.Add(Heading("SHAPE AND FACE"));
        switch (_type)
        {
            case EquipmentType.Driver:
                rows.Add(NumberRow("FACE THICKNESS", () => head.FaceThicknessMm, v => head.FaceThicknessMm = v, 0.05, 2.0, 4.0, "0.00", locked, " MM"));
                rows.Add(NumberRow("LOFT", () => head.LoftDeg, v => head.LoftDeg = v, 0.5, 7, 14, "0.0", locked, " DEG"));
                rows.Add(NumberRow("SQUARENESS", () => head.Squareness, v => head.Squareness = v, 0.1, 2, 4, "0.0", locked));
                break;
            case EquipmentType.Irons:
                rows.Add(NumberRow("FACE THICKNESS", () => head.FaceThicknessMm, v => head.FaceThicknessMm = v, 0.1, 1.8, 4.0, "0.0", locked, " MM"));
                rows.Add(NumberRow("7-IRON LOFT", () => head.LoftDeg, v => head.LoftDeg = v, 1, 26, 40, "0", locked, " DEG"));
                rows.Add(NumberRow("CAVITY RIM (0 = BLADE)", () => head.CavityBandMm, v => head.CavityBandMm = v, 1, 0, 15, "0", locked, " MM"));
                break;
            case EquipmentType.Wedges:
                rows.Add(NumberRow("FACE THICKNESS", () => head.FaceThicknessMm, v => head.FaceThicknessMm = v, 0.1, 2.5, 4.5, "0.0", locked, " MM"));
                rows.Add(NumberRow("LOFT", () => head.LoftDeg, v => head.LoftDeg = v, 1, 46, 64, "0", locked, " DEG"));
                rows.Add(NumberRow("BOUNCE", () => head.BounceDeg, v => head.BounceDeg = v, 1, 0, 18, "0", locked, " DEG"));
                rows.Add(NumberRow("CAVITY RIM (0 = SOLID)", () => head.CavityBandMm, v => head.CavityBandMm = v, 1, 0, 15, "0", locked, " MM"));
                break;
            case EquipmentType.Putter:
                rows.Add(NumberRow("LOFT", () => head.LoftDeg, v => head.LoftDeg = v, 0.5, 0, 6, "0.0", locked, " DEG"));
                rows.Add(NumberRow("SQUARENESS", () => head.Squareness, v => head.Squareness = v, 0.5, 2, 8, "0.0", locked));
                rows.Add(NumberRow("MILLED POCKET RIM", () => head.CavityBandMm, v => head.CavityBandMm = v, 1, 0, 15, "0", locked, " MM"));
                break;
        }

        var techniques = TechTree.TechniquesFor(_type);
        if (techniques.Count > 0)
        {
            rows.Add(Heading("TECHNIQUES"));
            foreach (var tech in techniques)
                rows.Add(TechRow(tech, head.Techs, brand, locked));
        }

        var maxWeights = TechTree.MaxWeights(_type, brand.Lab.Completed);
        rows.Add(Heading($"WEIGHTS ({head.Weights.Count} OF {maxWeights}) - DRAG THEM IN THE VIEW"));
        for (var i = 0; i < head.Weights.Count; i++)
        {
            var index = i;
            var w = head.Weights[i];
            var material = Materials.Find(w.MaterialId)?.Name ?? w.MaterialId;
            rows.Add((ui, hot, r) =>
            {
                var selected = index == _selectedWeight;
                if (selected) ui.FillRectangle(r, Theme.HighlightRow);
                ui.DrawText(ui.FitText($"WEIGHT {index + 1}: {w.Grams:0} G {material}", r.Width - 8, 1), new Vector2(r.X + 2, r.Y + 4),
                    selected ? Theme.TextPrimary : Theme.TextMuted, 1);
                hot.Click(r, () => _selectedWeight = selected ? -1 : index);
            });

            if (index != _selectedWeight) continue;
            var maxGrams = _type == EquipmentType.Putter ? 60 : _type == EquipmentType.Driver ? 40 : 20;
            rows.Add(NumberRow("  GRAMS", () => head.Weights[index].Grams, v => head.Weights[index] = head.Weights[index] with { Grams = v },
                1, 1, maxGrams, "0", locked, " G"));
            rows.Add(MaterialRow("  MATERIAL", MaterialRole.Weight, () => head.Weights[index].MaterialId,
                v => head.Weights[index] = head.Weights[index] with { MaterialId = v }, brand, locked));
            rows.Add((ui, hot, r) => Button(ui, hot, new Rectangle(r.X, r.Y + 1, r.Width, RowHeight - 3), "REMOVE THIS WEIGHT", locked ? null : () =>
            {
                head.Weights.RemoveAt(index);
                _selectedWeight = -1;
                Touch();
            }));
        }

        if (head.Weights.Count < maxWeights)
        {
            rows.Add((ui, hot, r) => Button(ui, hot, new Rectangle(r.X, r.Y + 1, r.Width, RowHeight - 3), "ADD A WEIGHT", locked ? null : () =>
            {
                var (minX, minY, maxX, maxY) = Curves.Bounds(Curves.SampleClosed(head.Outline, 10));
                var y = _type is EquipmentType.Irons or EquipmentType.Wedges ? minY + (maxY - minY) * 0.25 : minY + (maxY - minY) * 0.7;
                head.Weights.Add(new WeightPort(Math.Round((minX + maxX) / 2), Math.Round(y), 8, Materials.Steel174.Id));
                _selectedWeight = head.Weights.Count - 1;
                Touch();
            }));
        }
        else if (!brand.Lab.Has(TechTree.AdjustableWeights))
        {
            rows.Add(Text("MORE WEIGHTS: RESEARCH ADJUSTABLE WEIGHTS", Theme.TextMuted));
        }

        return rows;
    }

    private List<Row> ReportRows()
    {
        var rows = new List<Row>();
        if (_report is null || _testedId != _design!.Id)
        {
            rows.Add(Text("TESTING...", Theme.AccentHighlight));
            return rows;
        }

        rows.Add(Heading("RULES OF GOLF"));
        if (_report.Conforming)
            rows.Add(Text("CONFORMS: TOUR PLAYERS CAN USE IT", Theme.Positive));
        rows.AddRange(_report.RuleBreaks.Select(r => Text(r, Theme.Negative)));
        if (_report.Warnings.Count > 0)
        {
            rows.Add(Heading("WARNINGS"));
            rows.AddRange(_report.Warnings.Select(w => Text(w, Theme.AccentHighlight)));
        }

        rows.Add(Heading("SPECIFICATIONS"));
        rows.AddRange(_report.Specs.Select(m => MetricRow(m, Theme.TextPrimary)));
        rows.Add(Heading("TOUR PRO (VS TOUR STANDARD)"));
        rows.AddRange(_report.Tour.Select(m => MetricRow(m, Theme.TextPrimary)));
        rows.Add(Heading("CLUB GOLFERS (VS TOUR STANDARD)"));
        rows.AddRange(_report.Amateur.Select(m => MetricRow(m, Theme.TextPrimary)));
        if (_rating is not null && _rating.VersusStandard.Count > 0)
        {
            rows.Add(Heading("COMPARED WITH TOUR STANDARD"));
            rows.AddRange(_rating.VersusStandard.Select(m => MetricRow(m, m.Value.StartsWith('-') ? Theme.Negative : Theme.Positive)));
        }

        return rows;
    }

    private List<Row> LaunchRows(GameSession session, Brand brand, int week, bool locked)
    {
        var rows = new List<Row>();
        var design = _design!;
        if (locked)
        {
            var product = brand.Products.First(p => p.Equipment?.DesignId == design.Id);
            var line = product.Equipment!;
            rows.Add(Text(product.IsActive ? "ON SALE" : "RETIRED", product.IsActive ? Theme.Positive : Theme.TextMuted));
            rows.Add(MetricRow(new Metric("PRICE", Formatters.Money(line.Price)), Theme.TextPrimary));
            rows.Add(MetricRow(new Metric("LAUNCHED", Formatters.WeekLabel(line.LaunchWeek)), Theme.TextPrimary));
            rows.Add(MetricRow(new Metric("SOLD LAST WEEK", $"{line.UnitsLastWeek} {ProductDemandService.UnitName(line.Type)}"), Theme.TextPrimary));
            rows.Add(MetricRow(new Metric("SALES SCORE NOW", $"{DesignRatings.SalesScoreAt(line.SalesScore, week):0.0}"), Theme.TextPrimary));
            rows.Add(Text("COPY THIS DESIGN TO MAKE AN UPDATED MODEL.", Theme.TextMuted));
            return rows;
        }

        if (_report is null || _rating is null || !UpToDate)
        {
            rows.Add(Text("TESTING...", Theme.AccentHighlight));
            return rows;
        }

        var report = _report;
        var rating = _rating;
        var type = design.Type;
        var reference = ProductDemandService.ReferencePrice(type);
        var minPrice = Math.Ceiling(report.UnitCost / ProductDemandService.WholesaleShare) + 1;
        var step = PriceStep(type);
        _price = Math.Clamp(_price, minPrice, reference * 3);

        rows.Add(Heading("PRICE"));
        rows.Add(Stepper("RETAIL PRICE", Formatters.Money(_price),
            _price - step >= minPrice ? () => _price -= step : null,
            _price + step <= reference * 3 ? () => _price += step : null));
        rows.Add(MetricRow(new Metric("MARKET PRICE", Formatters.Money(reference)), Theme.TextMuted));
        var margin = _price * ProductDemandService.WholesaleShare - report.UnitCost;
        rows.Add(MetricRow(new Metric("YOU GET (60% WHOLESALE) - UNIT COST", $"{Formatters.Money(_price * ProductDemandService.WholesaleShare)} - {Formatters.Money(report.UnitCost)}"), Theme.TextPrimary));
        rows.Add(MetricRow(new Metric("PROFIT PER UNIT", Formatters.Money(margin)), margin > 0 ? Theme.Positive : Theme.Negative));

        var tooling = ProductDemandService.ToolingCost(type);
        var demand = ProductDemandService.GolferDemand(brand, session.State.Golfers, week);
        var trial = new EquipmentLine(design.Id, type, _price, report.UnitCost, rating.SalesScore, rating.Skills, report.Conforming,
            report.DurabilitySafety, week, tooling);
        var firstWeek = ProductDemandService.Units(trial, week, demand);
        var later = ProductDemandService.Units(trial, week + 8, demand);
        rows.Add(Heading("FORECAST (WITH YOUR CURRENT GOLFERS)"));
        rows.Add(MetricRow(new Metric("LAUNCH WEEK", $"{firstWeek} {ProductDemandService.UnitName(type)} = {Formatters.Money(ProductDemandService.Profit(trial, firstWeek))}"), Theme.TextPrimary));
        rows.Add(MetricRow(new Metric("TWO MONTHS IN", $"{later} {ProductDemandService.UnitName(type)} = {Formatters.Money(ProductDemandService.Profit(trial, later))}"), Theme.TextPrimary));
        rows.Add(MetricRow(new Metric("GOLFER DEMAND", $"X{demand:0.00}"), Theme.TextMuted));
        var sponsored = brand.Contracts.Count(c => c.IsActiveForWeek(week));
        rows.Add(Text(report.Conforming
            ? $"YOUR {sponsored} SPONSORED GOLFERS WILL PLAY IT ON TOUR"
            : "NONCONFORMING: SALES CUT, GOLFERS WON'T PLAY IT", report.Conforming ? Theme.TextMuted : Theme.Negative));
        if (report.DurabilitySafety < 1.4)
            rows.Add(Text(report.FaceCracks ? "THE FACE CRACKS - IT CAN'T BE SOLD" : "WEAK FACE: RETURNS WILL CUT SALES", Theme.Negative));

        rows.Add(Heading($"TOOLING AND LAUNCH: {Formatters.Money(tooling)}"));
        rows.Add((ui, hot, r) => Button(ui, hot, new Rectangle(r.X, r.Y + 1, r.Width, RowHeight - 3), "LAUNCH THIS PRODUCT", () =>
        {
            var reason = brand.LaunchEquipment(design, report, rating, _price, week);
            var fx = Fx.Instance;
            if (reason is null)
            {
                _tab = SideTab.Launch;
                SetStatus($"{design.Name} IS ON SALE AT {Formatters.Money(_price)}", Theme.Positive);
                fx.Confetti(ui.ViewportBounds, 180);
                fx.Burst(r.Center.ToVector2(), Theme.AccentHighlight, 80, 500, 5);
                fx.Shake(10);
                fx.Announce("PRODUCT LAUNCHED!", new Color(255, 196, 60), $"{design.Name} - +1 SKIN PACK", 2.2f);
            }
            else
            {
                SetStatus(reason, Theme.Negative);
                fx.Shake(5);
            }
        }));
        return rows;
    }

    private static decimal PriceStep(EquipmentType type) => type switch
    {
        EquipmentType.Irons => 20m,
        EquipmentType.Wedges => 5m,
        EquipmentType.Ball => 1m,
        _ => 10m
    };

    // ---------------------------------------------------------------- helpers

    private static string SkillsText(SkillDelta s)
    {
        var parts = new List<string>();
        void Add(string label, double value)
        {
            if (Math.Abs(value) >= 0.05) parts.Add($"{label} {value:+0.0;-0.0}");
        }

        Add("DIST", s.DrivingDistance);
        Add("ACC", s.DrivingAccuracy);
        Add("APP", s.Approach);
        Add("SHORT", s.ShortGame);
        Add("PUTT", s.Putting);
        return parts.Count == 0 ? "NO CHANGE" : string.Join("  ", parts);
    }

    public static string TypeName(EquipmentType type) => type switch
    {
        EquipmentType.Driver => "DRIVER",
        EquipmentType.Irons => "IRONS",
        EquipmentType.Wedges => "WEDGE",
        EquipmentType.Putter => "PUTTER",
        _ => "BALL"
    };

    private Color ColourFor(MeshTriangle t)
    {
        var head = _design?.Head;
        if (_design is not null && SkinCatalog.For(_design.Type, _design.SkinId) is { IsStock: false } skin)
        {
            var primary = SkinVaultOverlay.ToColor(skin.Primary);
            var secondary = SkinVaultOverlay.ToColor(skin.Secondary);
            var accent = SkinVaultOverlay.ToColor(skin.Accent);
            return t.Part switch
            {
                MeshPart.Crown => primary,
                MeshPart.Body => _design.Type == EquipmentType.Driver ? secondary : primary,
                MeshPart.Face or MeshPart.Cavity => secondary,
                MeshPart.Weight or MeshPart.Insert => accent,
                MeshPart.Cover => primary,
                MeshPart.Core => new Color(222, 128, 60),
                MeshPart.Mantle => new Color(100, 140, 180),
                _ => primary
            };
        }

        return t.Part switch
        {
            MeshPart.Crown => MaterialColour(head?.CrownMaterial),
            MeshPart.Face => MaterialColour(head?.FaceMaterial) * 1.1f,
            MeshPart.Weight => new Color(212, 176, 92),
            MeshPart.Insert => head?.InsertMaterial == Materials.AluminiumInsert.Id ? new Color(214, 216, 222) : new Color(40, 44, 60),
            MeshPart.Cavity => MaterialColour(head?.BodyMaterial) * 0.7f,
            MeshPart.Core => new Color(222, 128, 60),
            MeshPart.Mantle => new Color(100, 140, 180),
            MeshPart.Cover => new Color(240, 240, 234),
            _ => MaterialColour(head?.BodyMaterial)
        };
    }

    private static Color MaterialColour(string? id) => id switch
    {
        "TI_64" => new Color(176, 180, 188),
        "BETA_TI" => new Color(150, 166, 190),
        "STEEL_174" => new Color(204, 208, 212),
        "CARBON_1025" => new Color(186, 186, 184),
        "MARAGING" => new Color(150, 156, 168),
        "CARBON_COMP" => new Color(48, 50, 56),
        "AL_7075" => new Color(214, 214, 220),
        "TUNGSTEN" => new Color(112, 112, 120),
        _ => new Color(180, 180, 184)
    };

    private static void Button(UiContext ui, Hotspots hot, Rectangle rect, string label, Action? onClick, bool active = false,
        bool dim = false, bool warn = false)
    {
        var enabled = onClick is not null;
        var hover = enabled && hot.IsHovered(rect);
        var fill = active ? Theme.Accent : warn ? Theme.Negative : hover ? Theme.HighlightRow : Theme.Panel;
        ui.FillRectangle(rect, fill);
        ui.DrawBorder(rect, active ? Theme.AccentHighlight : Theme.PanelBorder, 1);
        var text = active ? Theme.Header : !enabled || dim ? Theme.TextMuted * 0.8f : Theme.TextPrimary;
        ui.DrawCenteredText(ui.FitText(label, rect.Width - 6, 1), rect, text, 1);
        if (enabled)
            hot.Click(rect, onClick!);
    }
}
