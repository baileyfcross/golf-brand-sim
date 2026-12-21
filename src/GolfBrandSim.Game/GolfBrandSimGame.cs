using System.Text;
using GolfBrandSim.Core.Enums;
using GolfBrandSim.Game.App;
using GolfBrandSim.Game.Screens;
using GolfBrandSim.Game.UI;
using GolfBrandSim.Core.Simulation;
using GolfBrandSim.Infrastructure.Seed;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Media;

namespace GolfBrandSim.Game;

public sealed class GolfBrandSimGame : Microsoft.Xna.Framework.Game
{
    private readonly GraphicsDeviceManager _graphics;
    private readonly SaveSlots _saveSlots;
    private int _currentSlot = 1;
    private int _newGameSlot = 1;
    private SaveSlotScreen? _slotScreen;

    private readonly int _bootstrapSeed;

    private ScreenManager? _screenManager;
    private GameSession? _session;

    private SpriteBatch? _spriteBatch;
    private PrimitiveBatch? _primitiveBatch;
    private PixelFont? _pixelFont;
    private KeyboardState _previousKeyboardState;
    private MouseState _previousMouseState;

    private AppMode _mode = AppMode.MainMenu;
    private string _optionsPath = GameOptions.DefaultPath;
    private GameOptions _options = new();
    private string _menuMessage = "";
    private int _menuHoverIndex = -1;
    private int _optionsHoverIndex = -1;

    private BrandCreationState _brandCreationState = new();
    private readonly StringBuilder _brandNameBuffer = new("MY BRAND");

    public GolfBrandSimGame(int simulationSeed)
    {
        _bootstrapSeed = simulationSeed;
        _graphics = new GraphicsDeviceManager(this);
        _options = GameOptions.Load(_optionsPath);
        _graphics.PreferredBackBufferWidth = _options.SelectedResolution.X;
        _graphics.PreferredBackBufferHeight = _options.SelectedResolution.Y;
        _graphics.SynchronizeWithVerticalRetrace = true;
        _saveSlots = new SaveSlots();

        IsMouseVisible = true;
        IsFixedTimeStep = true;
        Window.AllowUserResizing = true;
        Window.Title = "Golf Brand Sim";
        Content.RootDirectory = "Content";
    }

    protected override void LoadContent()
    {
        _spriteBatch = new SpriteBatch(GraphicsDevice);
        _primitiveBatch = new PrimitiveBatch(GraphicsDevice);
        _pixelFont = new PixelFont(
            Content.Load<SpriteFont>("Fonts/RobotoSmall"),
            Content.Load<SpriteFont>("Fonts/RobotoBody"),
            Content.Load<SpriteFont>("Fonts/RobotoTitle"));

        _mode = AppMode.MainMenu;
        _menuMessage = _saveSlots.AnySaves() ? "SAVED GAME READY" : "NO SAVED GAME FOUND";
        ApplySoundOptions();
        Fx.Instance.Reduced = _options.ReducedEffects;
        if (_options.WindowMode != WindowMode.Windowed)
            ApplyDisplayOptions();

        Window.TextInput += (_, e) =>
        {
            if (_mode != AppMode.BrandCreation) return;
            if (e.Character == '\b')
            {
                if (_brandNameBuffer.Length > 0)
                    _brandNameBuffer.Remove(_brandNameBuffer.Length - 1, 1);
            }
            else if (_brandNameBuffer.Length < 20)
            {
                var upper = char.ToUpperInvariant(e.Character);
                if (PixelFont.IsSupported(upper))
                    _brandNameBuffer.Append(upper);
            }
        };
    }

    protected override void Update(GameTime gameTime)
    {
        var keyboardState = Keyboard.GetState();
        var mouseState = Mouse.GetState();
        var input = new InputState(keyboardState, _previousKeyboardState, mouseState, _previousMouseState);

        // Esc only ever backs out of the window or menu you are in; it never quits the game.
        // In a game, an open window (the skin vault) closes itself first; otherwise Esc pauses.
        if (_mode == AppMode.InGame && input.IsNewKeyPress(Keys.Escape) && _screenManager is { HasOpenWindow: false })
        {
            _mode = AppMode.MainMenu;
            _menuMessage = "PAUSED";
        }
        else if (_mode == AppMode.BrandCreation && input.IsNewKeyPress(Keys.Escape))
        {
            _mode = AppMode.MainMenu;
            _menuMessage = "";
        }
        else if ((_mode == AppMode.MainMenu || _mode == AppMode.Options) && input.IsNewKeyPress(Keys.Escape))
        {
            if (_mode == AppMode.Options)
            {
                _mode = AppMode.MainMenu;
            }
            else if (_session is not null)
            {
                // Closing the pause menu resumes the game. With no game loaded there is nothing to back out to.
                _mode = AppMode.InGame;
                _menuMessage = "";
            }
        }

        switch (_mode)
        {
            case AppMode.MainMenu:
                UpdateMainMenu(input);
                break;
            case AppMode.Options:
                UpdateOptionsMenu(input);
                break;
            case AppMode.SaveSlots:
                UpdateSaveSlots(input);
                break;
            case AppMode.BrandCreation:
                UpdateBrandCreation(input);
                break;
            case AppMode.InGame:
                if (_screenManager is not null)
                {
                    _screenManager.Update(input, GraphicsDevice.Viewport.Bounds);
                }

                break;
        }

        _previousKeyboardState = keyboardState;
        _previousMouseState = mouseState;

        Fx.Instance.Update((float)gameTime.ElapsedGameTime.TotalSeconds);
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        if (_spriteBatch is null || _primitiveBatch is null || _pixelFont is null)
        {
            return;
        }

        GraphicsDevice.Clear(Theme.Background);

        var shake = Fx.Instance.Transform;
        _spriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: shake);
        var ui = new UiContext(_spriteBatch, _primitiveBatch, _pixelFont, GraphicsDevice.Viewport.Bounds) { Transform = shake };
        switch (_mode)
        {
            case AppMode.MainMenu:
                DrawMainMenu(ui);
                break;
            case AppMode.Options:
                DrawOptionsMenu(ui);
                break;
            case AppMode.SaveSlots:
                _slotScreen?.Draw(ui);
                break;
            case AppMode.BrandCreation:
                DrawBrandCreation(ui);
                break;
            case AppMode.InGame:
                _screenManager?.Draw(ui);
                break;
        }

        Fx.Instance.Draw(ui);
        _spriteBatch.End();

        base.Draw(gameTime);
    }

    private void UpdateMainMenu(InputState input)
    {
        var items = GetMainMenuItems();
        _menuHoverIndex = GetHoveredMenuIndex(input.MousePosition, items.Count, MainMenuRowsTop());

        if (input.IsNewLeftClick() && _menuHoverIndex >= 0)
        {
            HandleMainMenuSelection(items[_menuHoverIndex]);
        }
    }

    private void HandleMainMenuSelection(string selected)
    {
        switch (selected)
        {
            case "CONTINUE GAME":
                if (_session is null)
                {
                    _menuMessage = "START OR LOAD A GAME FIRST";
                    return;
                }

                _mode = AppMode.InGame;
                break;
            case "SAVE GAME":
                if (_session is null)
                    return;

                _menuMessage = TrySave(_session)
                    ? $"SAVED TO SLOT {_currentSlot} - {ProgressLabel(_session.State)}"
                    : "SAVE FAILED - COULD NOT WRITE THE SAVE FILE";
                break;
            case "LOAD GAME":
                OpenSlots(forNewGame: false);
                break;
            case "NEW GAME":
                OpenSlots(forNewGame: true);
                break;
            case "OPTIONS":
                _mode = AppMode.Options;
                _menuMessage = "";
                break;
            case "EXIT":
                Exit();
                break;
        }
    }

    private void OpenSlots(bool forNewGame)
    {
        _slotScreen = new SaveSlotScreen(_saveSlots.Describe(), forNewGame);
        _menuMessage = "";
        _mode = AppMode.SaveSlots;
    }

    private void UpdateSaveSlots(InputState input)
    {
        if (_slotScreen is null)
            return;

        var (action, slot) = _slotScreen.Update(input, GraphicsDevice.Viewport.Bounds);
        switch (action)
        {
            case SaveSlotAction.Back:
                _mode = AppMode.MainMenu;
                break;
            case SaveSlotAction.Load:
                LoadSlot(slot);
                break;
            case SaveSlotAction.NewGame:
                // Nothing is written until START GAME, so backing out of the setup screen keeps the old save.
                _newGameSlot = slot;
                _brandCreationState = new BrandCreationState();
                _brandNameBuffer.Clear();
                _brandNameBuffer.Append("MY BRAND");
                _mode = AppMode.BrandCreation;
                break;
        }
    }

    private void LoadSlot(int slot)
    {
        var result = _saveSlots.Store(slot).Load();
        if (result.Session is null)
        {
            // It changed on disk since the menu opened.
            _slotScreen?.ShowMessage("THIS SAVE COULD NOT BE LOADED");
            return;
        }

        _currentSlot = slot;
        AttachSession(result.Session);
        _mode = AppMode.InGame;
        if (result.Status == SaveStatus.FromBackup)
            Fx.Instance.Announce("BACKUP LOADED", Theme.AccentHighlight,
                $"THE LAST SAVE WAS DAMAGED. YOU ARE BACK AT {ProgressLabel(result.Session.State)}", 4f);
    }

    private static string ProgressLabel(GolfBrandSim.Core.Domain.GameState state) =>
        state.IsBankrupt ? $"{state.SeasonSchedule.Year} BANKRUPT" : state.IsSeasonComplete ? $"{state.SeasonSchedule.Year} COMPLETE" : $"{state.SeasonSchedule.Year} {Formatters.WeekLabel(state.CurrentWeekNumber)}";

    /// <summary>Saves to the current slot. A full disk or locked file must never take the game down.</summary>
    private bool TrySave(GameSession session)
    {
        try
        {
            _saveSlots.Store(_currentSlot).Save(session);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void AutoSave(GameSession session)
    {
        if (!TrySave(session))
            Fx.Instance.Announce("AUTOSAVE FAILED", Theme.Negative, "COULD NOT WRITE THE SAVE FILE", 3f);
    }

    private void UpdateOptionsMenu(InputState input)
    {
        var rows = GetOptionsRows();
        _optionsHoverIndex = GetHoveredMenuIndex(input.MousePosition, rows.Count, OptionsRowsTop());

        if (!input.IsNewLeftClick() || _optionsHoverIndex < 0)
        {
            return;
        }

        var rowBounds = GetMenuRowBounds(_optionsHoverIndex, OptionsRowsTop());
        var (leftArrowBounds, rightArrowBounds) = GetOptionArrows(rowBounds);

        if (leftArrowBounds.Contains(input.MousePosition))
        {
            ApplyOptionsChange(_optionsHoverIndex, -1);
        }
        else if (rightArrowBounds.Contains(input.MousePosition))
        {
            ApplyOptionsChange(_optionsHoverIndex, 1);
        }
        else
        {
            ApplyOptionsChange(_optionsHoverIndex, 1);
        }
    }

    private void ApplyOptionsChange(int rowIndex, int direction)
    {
        switch (rowIndex)
        {
            case 0:
                // Fullscreen always uses the screen's own resolution.
                if (_options.WindowMode == WindowMode.Fullscreen)
                    return;

                if (direction < 0)
                {
                    _options.PreviousResolution();
                }
                else
                {
                    _options.NextResolution();
                }

                ApplyDisplayOptions();
                break;
            case 1:
                _options.WindowMode = direction < 0
                    ? (WindowMode)(((int)_options.WindowMode - 1 + 3) % 3)
                    : (WindowMode)(((int)_options.WindowMode + 1) % 3);
                ApplyDisplayOptions();
                break;
            case 2:
                AdjustVolume(value => _options.MasterVolume = value, _options.MasterVolume, direction);
                break;
            case 3:
                AdjustVolume(value => _options.MusicVolume = value, _options.MusicVolume, direction);
                break;
            case 4:
                AdjustVolume(value => _options.SfxVolume = value, _options.SfxVolume, direction);
                break;
            case 5:
                _options.ReducedEffects = !_options.ReducedEffects;
                Fx.Instance.Reduced = _options.ReducedEffects;
                break;
            case 6:
                _mode = AppMode.MainMenu;
                _menuMessage = "OPTIONS SAVED";
                break;
        }

        _options.Save(_optionsPath);
    }

    private void AdjustVolume(Action<float> setter, float current, int direction)
    {
        var updated = MathHelper.Clamp(current + 0.05f * direction, 0f, 1f);
        setter(updated);
        ApplySoundOptions();
    }

    /// <summary>
    /// Windowed and borderless use the chosen resolution; fullscreen always fills the screen at its own resolution.
    /// No mode ever switches the monitor's display mode or uses OpenGL exclusive fullscreen: on Windows an OpenGL
    /// window that exactly covers the monitor can stop showing new frames (the picture freezes on the last one).
    /// A window that fills the screen is therefore borderless and one pixel taller than it, which never freezes.
    /// </summary>
    private void ApplyDisplayOptions()
    {
        var screen = ScreenSize();
        var size = _options.WindowMode == WindowMode.Fullscreen
            ? screen
            : _options.SelectedResolution;
        var borderless = _options.WindowMode != WindowMode.Windowed;
        if (borderless)
        {
            // A borderless window can't be dragged, so keep it on the screen.
            size = new Point(Math.Min(size.X, screen.X), Math.Min(size.Y, screen.Y));
        }

        var fillsScreen = borderless && size == screen;
        _graphics.IsFullScreen = false;
        _graphics.PreferredBackBufferWidth = size.X;
        _graphics.PreferredBackBufferHeight = fillsScreen ? size.Y + 1 : size.Y;
        Window.IsBorderless = borderless;
        Window.AllowUserResizing = !borderless;
        _graphics.ApplyChanges();

        // Centre the window. A framed window keeps its title bar on the screen so it can still be dragged.
        var x = Math.Max(0, (screen.X - size.X) / 2);
        var y = (screen.Y - size.Y) / 2;
        Window.Position = new Point(x, borderless ? Math.Max(0, y) : Math.Max(TitleBarAllowance, y));
    }

    private const int TitleBarAllowance = 40;

    private static Point ScreenSize()
    {
        var mode = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
        return new Point(mode.Width, mode.Height);
    }

    private void ApplySoundOptions()
    {
        var master = MathHelper.Clamp(_options.MasterVolume, 0f, 1f);
        SoundEffect.MasterVolume = MathHelper.Clamp(master * _options.SfxVolume, 0f, 1f);
        MediaPlayer.Volume = MathHelper.Clamp(master * _options.MusicVolume, 0f, 1f);
    }

    private void DrawMainMenu(UiContext ui)
    {
        var panel = GetMainMenuPanel();
        UiToolkit.DrawPanel(ui, panel, "MAIN MENU");
        ui.DrawCenteredText("GOLF BRAND SIM", new Rectangle(panel.X + 20, panel.Y + 60, panel.Width - 40, 46), Theme.TextPrimary, 3);
        ui.DrawCenteredText("MANAGE YOUR BRAND, ROSTER, AND WEEKLY TOUR SEASON", new Rectangle(panel.X + 20, panel.Y + 110, panel.Width - 40, 22), Theme.TextMuted, 1);

        var items = GetMainMenuItems();
        for (var index = 0; index < items.Count; index++)
        {
            var rowBounds = GetMenuRowBounds(index, MainMenuRowsTop());
            var hovered = index == _menuHoverIndex;
            ui.FillRectangle(rowBounds, hovered ? Theme.Accent : Theme.PanelRaised);
            ui.DrawBorder(rowBounds, hovered ? Theme.AccentHighlight : Theme.PanelBorder, 2);
            ui.DrawCenteredText(items[index], rowBounds, hovered ? Theme.Header : Theme.TextPrimary, 2);
        }

        if (!string.IsNullOrWhiteSpace(_menuMessage))
        {
            ui.DrawCenteredText(_menuMessage, new Rectangle(panel.X + 20, panel.Bottom - 52, panel.Width - 40, 36), Theme.TextMuted, 2);
        }

        ui.DrawCenteredText(_session is null ? "CLICK TO SELECT." : "CLICK TO SELECT. ESC TO RESUME.", new Rectangle(panel.X, panel.Bottom + 12, panel.Width, 30), Theme.TextMuted, 1);
    }

    private void DrawOptionsMenu(UiContext ui)
    {
        var panel = GetOptionsPanel();
        UiToolkit.DrawPanel(ui, panel, "OPTIONS");
        ui.DrawCenteredText("DISPLAY AND AUDIO", new Rectangle(panel.X + 20, panel.Y + 54, panel.Width - 40, 36), Theme.TextPrimary, 2);

        var rows = GetOptionsRows();
        for (var index = 0; index < rows.Count; index++)
        {
            var rowBounds = GetMenuRowBounds(index, OptionsRowsTop());
            var hovered = index == _optionsHoverIndex;
            ui.FillRectangle(rowBounds, hovered ? Theme.HighlightRow : Theme.PanelRaised);
            ui.DrawBorder(rowBounds, Theme.PanelBorder, 2);

            // Label on the left; value right-aligned just before the arrows (or the row's edge for BACK).
            var textY = rowBounds.Y + (rowBounds.Height - ui.PixelFont.LineHeight(2)) / 2;
            var (leftArrowBounds, rightArrowBounds) = GetOptionArrows(rowBounds);
            var valueRight = rows[index].IsBack ? rowBounds.Right - 18 : leftArrowBounds.X - 14;
            var value = ui.FitText(rows[index].Value, valueRight - (rowBounds.X + 220), 2);
            ui.DrawText(rows[index].Label, new Vector2(rowBounds.X + 18, textY), Theme.TextPrimary, 2);
            ui.DrawText(value, new Vector2(valueRight - ui.MeasureText(value, 2).X, textY), Theme.TextMuted, 2);

            if (!rows[index].IsBack)
            {

                ui.FillRectangle(leftArrowBounds, Theme.Panel);
                ui.DrawBorder(leftArrowBounds, Theme.PanelBorder, 1);
                ui.DrawCenteredText("<", leftArrowBounds, Theme.TextPrimary, 2);

                ui.FillRectangle(rightArrowBounds, Theme.Panel);
                ui.DrawBorder(rightArrowBounds, Theme.PanelBorder, 1);
                ui.DrawCenteredText(">", rightArrowBounds, Theme.TextPrimary, 2);
            }
        }

        ui.DrawCenteredText(_options.WindowMode == WindowMode.Fullscreen
                ? "FULLSCREEN USES YOUR SCREEN'S RESOLUTION. ESC OR BACK TO RETURN."
                : "CLICK ARROWS TO CHANGE SETTINGS. ESC OR BACK TO RETURN.", new Rectangle(panel.X, panel.Bottom + 12, panel.Width, 30), Theme.TextMuted, 1);
    }

    private int GetHoveredMenuIndex(Point mousePosition, int rowCount, int top)
    {
        for (var index = 0; index < rowCount; index++)
        {
            if (GetMenuRowBounds(index, top).Contains(mousePosition))
            {
                return index;
            }
        }

        return -1;
    }

    private Rectangle GetMenuRowBounds(int index, int top)
    {
        var frame = GraphicsDevice.Viewport.Bounds;
        return new Rectangle(frame.Width / 2 - 260, top + index * MenuRowStep, 520, MenuRowHeight);
    }

    private const int MenuRowHeight = 46;
    private const int MenuRowStep = 56;

    /// <summary>A panel just tall enough for its contents, centred on screen (nudged up to leave room for the hint).</summary>
    private Rectangle CenteredPanel(int width, int height)
    {
        var frame = GraphicsDevice.Viewport.Bounds;
        var top = Math.Max(24, (frame.Height - height) / 2 - 16);
        return new Rectangle(frame.Width / 2 - width / 2, top, width, height);
    }

    // Title, subtitle, five buttons, then the save-slot message.
    private Rectangle GetMainMenuPanel() => CenteredPanel(720, 170 + GetMainMenuItems().Count * MenuRowStep + 60);

    private int MainMenuRowsTop() => GetMainMenuPanel().Y + 160;

    // Subtitle, then seven setting rows.
    private Rectangle GetOptionsPanel() => CenteredPanel(720, 110 + 7 * MenuRowStep + 24);

    private int OptionsRowsTop() => GetOptionsPanel().Y + 106;

    private static (Rectangle Left, Rectangle Right) GetOptionArrows(Rectangle row) =>
        (new Rectangle(row.Right - 112, row.Y + 5, 44, row.Height - 10),
         new Rectangle(row.Right - 56, row.Y + 5, 44, row.Height - 10));

    private IReadOnlyList<string> GetMainMenuItems()
    {
        // SAVE GAME only appears once there is a game to save, i.e. when this is the pause menu.
        return _session is null
            ? ["CONTINUE GAME", "LOAD GAME", "NEW GAME", "OPTIONS", "EXIT"]
            :
        [
            "CONTINUE GAME",
            "SAVE GAME",
            "LOAD GAME",
            "NEW GAME",
            "OPTIONS",
            "EXIT"
        ];
    }

    private IReadOnlyList<(string Label, string Value, bool IsBack)> GetOptionsRows()
    {
        var resolution = _options.SelectedResolution;
        return
        [
            ("RESOLUTION", _options.WindowMode == WindowMode.Fullscreen
                ? $"{ScreenSize().X} x {ScreenSize().Y}"
                : $"{resolution.X} x {resolution.Y}", false),
            ("WINDOW MODE", _options.WindowMode.ToString().ToUpperInvariant(), false),
            ("MASTER VOLUME", ToPercentText(_options.MasterVolume), false),
            ("MUSIC VOLUME", ToPercentText(_options.MusicVolume), false),
            ("SFX VOLUME", ToPercentText(_options.SfxVolume), false),
            ("EFFECTS", _options.ReducedEffects ? "REDUCED" : "FULL", false),
            ("BACK", "RETURN TO MAIN MENU", true)
        ];
    }

    private static string ToPercentText(float value)
    {
        return $"{Math.Round(value * 100f):0}%";
    }

    private void StartNewGame(string brandName, ProductCategory specialization, GameDifficulty difficulty)
    {
        var seed = Environment.TickCount;
        var session = InitialGameStateFactory.Create(brandName, specialization, difficulty, seed);
        _currentSlot = _newGameSlot;
        AttachSession(session);
        AutoSave(session);
    }

    private void AttachSession(GameSession session)
    {
        Fx.Instance.Clear();
        _session = session;
        _screenManager = new ScreenManager(session, () => AutoSave(session), OpenMenuFromGame);
    }

    private void OpenMenuFromGame()
    {
        _mode = AppMode.MainMenu;
        _menuMessage = "";
    }

    private void UpdateBrandCreation(InputState input)
    {
        var frame = GraphicsDevice.Viewport.Bounds;
        _brandCreationState.SpecializationHoverIndex = -1;
        _brandCreationState.DifficultyHoverIndex = -1;

        var categories = Enum.GetValues<ProductCategory>();
        for (var i = 0; i < categories.Length; i++)
        {
            if (GetSpecializationCardBounds(frame, i).Contains(input.MousePosition))
                _brandCreationState.SpecializationHoverIndex = i;
        }

        var difficulties = Enum.GetValues<GameDifficulty>();
        for (var i = 0; i < difficulties.Length; i++)
        {
            if (GetDifficultyCardBounds(frame, i).Contains(input.MousePosition))
                _brandCreationState.DifficultyHoverIndex = i;
        }

        _brandCreationState.ConfirmHovered = GetBrandConfirmBounds(frame).Contains(input.MousePosition);

        var difficultyIndex = Array.IndexOf(difficulties, _brandCreationState.SelectedDifficulty);
        if (input.IsNewKeyPress(Keys.Left) && difficultyIndex > 0)
            _brandCreationState.SelectedDifficulty = difficulties[difficultyIndex - 1];
        else if (input.IsNewKeyPress(Keys.Right) && difficultyIndex < difficulties.Length - 1)
            _brandCreationState.SelectedDifficulty = difficulties[difficultyIndex + 1];

        if (input.IsNewLeftClick())
        {
            for (var i = 0; i < categories.Length; i++)
            {
                if (GetSpecializationCardBounds(frame, i).Contains(input.MousePosition))
                    _brandCreationState.SelectedSpecialization = categories[i];
            }

            for (var i = 0; i < difficulties.Length; i++)
            {
                if (GetDifficultyCardBounds(frame, i).Contains(input.MousePosition))
                    _brandCreationState.SelectedDifficulty = difficulties[i];
            }

            if (_brandCreationState.ConfirmHovered && _brandNameBuffer.Length > 0)
            {
                StartNewGame(
                    _brandNameBuffer.ToString(),
                    _brandCreationState.SelectedSpecialization,
                    _brandCreationState.SelectedDifficulty);
                _mode = AppMode.InGame;
            }
        }
    }

    private void DrawBrandCreation(UiContext ui)
    {
        var frame = ui.ViewportBounds;
        var panel = GetBrandPanel(frame);
        var top = panel.Y;
        UiToolkit.DrawPanel(ui, panel, "NEW BRAND SETUP");

        ui.DrawText("BRAND NAME", new Vector2(frame.Width / 2 - 370, top + 52), Theme.TextMuted, 2);
        var nameFieldBounds = new Rectangle(frame.Width / 2 - 370, top + 84, 740, 44);
        ui.FillRectangle(nameFieldBounds, Theme.Panel);
        ui.DrawBorder(nameFieldBounds, Theme.Accent, 2);
        var displayName = _brandNameBuffer.Length > 0 ? _brandNameBuffer.ToString() + "_" : "_";
        ui.DrawText(displayName, new Vector2(nameFieldBounds.X + 14, nameFieldBounds.Y + (nameFieldBounds.Height - ui.PixelFont.LineHeight(2)) / 2), Theme.TextPrimary, 2);

        ui.DrawText("SPECIALIZATION", new Vector2(frame.Width / 2 - 370, top + 150), Theme.TextMuted, 2);

        var categories = Enum.GetValues<ProductCategory>();
        for (var i = 0; i < categories.Length; i++)
        {
            var cat = categories[i];
            var cardBounds = GetSpecializationCardBounds(frame, i);
            var selected = _brandCreationState.SelectedSpecialization == cat;
            var hovered = _brandCreationState.SpecializationHoverIndex == i;
            ui.FillRectangle(cardBounds, selected ? Theme.Accent : hovered ? Theme.HighlightRow : Theme.PanelRaised);
            ui.DrawBorder(cardBounds, selected ? Theme.AccentHighlight : Theme.PanelBorder, 2);
            ui.DrawCenteredText(cat.ToString().ToUpperInvariant(), new Rectangle(cardBounds.X, cardBounds.Y + 16, cardBounds.Width, 30), selected ? Theme.Header : Theme.TextPrimary, 2);
            var desc = cat switch
            {
                ProductCategory.Apparel => "FASHION FORWARD\nHIGH ENGAGEMENT",
                ProductCategory.Accessories => "STRONG MARGINS\nBALANCED REVENUE",
                _ => "PERFORMANCE GEAR\nHIGH REVENUE BASE"
            };
            ui.DrawCenteredText(desc.Split('\n')[0], new Rectangle(cardBounds.X, cardBounds.Y + 54, cardBounds.Width, 20), selected ? Theme.Header : Theme.TextMuted, 1);
            ui.DrawCenteredText(desc.Split('\n')[1], new Rectangle(cardBounds.X, cardBounds.Y + 72, cardBounds.Width, 20), selected ? Theme.Header : Theme.TextMuted, 1);
        }

        ui.DrawText("DIFFICULTY", new Vector2(frame.Width / 2 - 370, top + 306), Theme.TextMuted, 2);

        for (var i = 0; i < 3; i++)
        {
            var difficulty = (GameDifficulty)i;
            var cardBounds = GetDifficultyCardBounds(frame, i);
            var selected = _brandCreationState.SelectedDifficulty == difficulty;
            var hovered = _brandCreationState.DifficultyHoverIndex == i;

            ui.FillRectangle(cardBounds, selected ? Theme.Accent : hovered ? Theme.HighlightRow : Theme.PanelRaised);
            ui.DrawBorder(cardBounds, selected ? Theme.AccentHighlight : Theme.PanelBorder, 2);
            ui.DrawCenteredText(difficulty.ToString().ToUpperInvariant(), cardBounds, selected ? Theme.Header : Theme.TextPrimary, 2);
        }

        ui.DrawCenteredText("LEFT/RIGHT OR CLICK TO CHANGE DIFFICULTY", new Rectangle(frame.Width / 2 - 370, top + 392, 740, 20), Theme.TextMuted, 1);

        ui.DrawCenteredText("CLICK A SPECIALIZATION, PICK DIFFICULTY, ENTER BRAND NAME, THEN CONFIRM.", new Rectangle(frame.Width / 2 - 370, top + 414, 740, 20), Theme.TextMuted, 1);

        var confirmBounds = GetBrandConfirmBounds(frame);
        var ready = _brandNameBuffer.Length > 0;
        ui.FillRectangle(confirmBounds, ready && _brandCreationState.ConfirmHovered ? Theme.AccentHighlight : ready ? Theme.Accent : Theme.PanelRaised);
        ui.DrawBorder(confirmBounds, Theme.PanelBorder, 2);
        ui.DrawCenteredText("START GAME", confirmBounds, ready ? Theme.Header : Theme.TextMuted, 2);

        ui.DrawCenteredText("ESC TO RETURN TO MAIN MENU", new Rectangle(panel.X, panel.Bottom + 12, panel.Width, 30), Theme.TextMuted, 1);
    }

    /// <summary>The setup panel, just tall enough for its contents and centred on screen.</summary>
    private static Rectangle GetBrandPanel(Rectangle frame)
    {
        const int height = 520;
        var top = Math.Max(24, (frame.Height - height) / 2 - 16);
        return new Rectangle(frame.Width / 2 - 400, top, 800, height);
    }

    private static Rectangle GetSpecializationCardBounds(Rectangle frame, int index)
    {
        const int cardWidth = 226;
        const int cardHeight = 100;
        var startY = GetBrandPanel(frame).Y + 182;
        var totalWidth = cardWidth * 3 + 16 * 2;
        var startX = frame.Width / 2 - totalWidth / 2;
        return new Rectangle(startX + index * (cardWidth + 16), startY, cardWidth, cardHeight);
    }

    private static Rectangle GetBrandConfirmBounds(Rectangle frame)
    {
        return new Rectangle(frame.Width / 2 - 140, GetBrandPanel(frame).Y + 450, 280, 46);
    }

    private static Rectangle GetDifficultyCardBounds(Rectangle frame, int index)
    {
        const int cardWidth = 226;
        const int cardHeight = 44;
        var startY = GetBrandPanel(frame).Y + 338;
        var totalWidth = cardWidth * 3 + 16 * 2;
        var startX = frame.Width / 2 - totalWidth / 2;
        return new Rectangle(startX + index * (cardWidth + 16), startY, cardWidth, cardHeight);
    }
}