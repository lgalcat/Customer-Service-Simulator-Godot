using Godot;
using System;

/// <summary>
/// Main script of the Snake minigame
/// <para>Eating every fruit wins; all of them are on the board from the start. The body waits for a direction key,
/// then moves one cell per step at a constant speed, turning on the direction keys (up to two buffered). Running into
/// a wall or into itself freezes it for a short delay, then it respawns at a random spot at its current length and
/// waits again, with the remaining fruits where they were. The round comes from a <see cref="SnakeLevel"/> picked by
/// difficulty, and the window is sized to its board in <see cref="Setup"/></para>
/// </summary>
public partial class Snake : Distraction
{
    private enum SnakeState { err, waiting, moving, dead, won }
    private SnakeState _state = SnakeState.err;

    // Round played when no level is chosen (no override, null or empty catalog); validated like any level
    [Export] private int _fallbackWidth = 16;
    [Export] private int _fallbackHeight = 12;
    [Export] private int _fallbackStartLength = 4;
    [Export] private int _fallbackFruits = 5;
    [Export] private float _fallbackStepsPerSecond = 7f;

    // Level presets rolled from during "Setup" by difficulty; null or empty keeps the fallback round
    [Export] private SnakeLevelCatalog? _levelCatalog;

    /// <summary>
    /// Forces this level instead of rolling one from the catalog; must be set before <see cref="Setup"/>
    /// <para>Meant for tests and playtesting: leave it empty in the saved scene, or the real game always plays it</para>
    /// </summary>
    [Export] public SnakeLevel? LevelOverride { get; set; }

    // Cells straight ahead of the starting head kept free of fruit, so the first fruits aren't free
    [Export] private int _freeRun = 3;

    // Window layout around the board, in pixels: a margin on every side plus the counter strip above the board
    [Export] private int _margin = 8;
    [Export] private int _hudHeight = 16;

    // Seconds the crashed body stays on screen before it respawns
    [Export] private float _deathDelay = 1.0f;

    // Tile size assumed for the window before Setup (matches snake_tiles_wip); Setup reads the real one
    private const int DefaultTileSize = 16;

    // Window size computed in Setup; null until then
    private Vector2I? _windowSize;

    /// <summary>
    /// Expected viewport width by the minigame: the chosen board plus margins (the fallback board before Setup).
    /// </summary>
    public override int ViewportX { get => WindowSize.X; }

    /// <summary>
    /// Expected viewport height by the minigame: the chosen board, the counter strip and margins (the fallback
    /// board before Setup).
    /// </summary>
    public override int ViewportY { get => WindowSize.Y; }

    /// <summary>
    /// Emitted when a step eats a fruit (not the last one: eating that wins the round instead).
    /// </summary>
    [Signal] public delegate void FruitEatenEventHandler();

    /// <summary>
    /// Emitted when a step runs the body into a wall or into itself.
    /// </summary>
    [Signal] public delegate void CrashedEventHandler();

    // Child node references found during "Setup"
    private SnakeBoard _board = null!;
    private SnakeField _field = null!;
    // Not core to the game loop: a missing or wrong-typed counter, hint or background doesn't throw
    private Label? _fruitCounter;
    private Label? _startHint;
    private Control? _background;

    // Created in _Ready (needs the tree)
    private Timer? _deathTimer;

    // Seconds per step, and the time gathered towards the next one
    private double _stepInterval;
    private double _stepClock;

    private Vector2I WindowSize => _windowSize ?? WindowSizeFor(new Vector2I(_fallbackWidth, _fallbackHeight), new Vector2I(DefaultTileSize, DefaultTileSize));

    // Called when the node enters the scene tree for the first time.
    public override void _Ready()
    {
        _deathTimer = new Timer
        {
            OneShot = true,
            WaitTime = _deathDelay
        };
        AddChild(_deathTimer);
        _deathTimer.Timeout += EndDeath;
    }

    /// <summary>
    /// Sets up the minigame instance before it enters the scene tree.
    /// </summary>
    public override void Setup(int difficulty)
    {
        Difficulty = difficulty;

        Node2D stage = GetNode<Node2D>("Stage");
        if (stage == null) { throw new NullReferenceException("Snake: missing required child 'Stage'"); }
        _board = GetNode<SnakeBoard>("Stage/Board");
        if (_board == null) { throw new NullReferenceException("Snake: missing required child 'Stage/Board'"); }

        // Pick the round: the override, else a roll from the catalog, else the fallback values
        SnakeLevel level;
        if (LevelOverride != null)
        {
            GD.Print($"Snake: LevelOverride forces '{LevelOverride.ResourcePath}'");
            level = LevelOverride;
        }
        else { level = _levelCatalog?.Pick(difficulty) ?? FallbackLevel(); }
        // Every path is validated, so a respawn always finds room (see SnakeLevel.Validate)
        level.Validate();

        _stepInterval = 1.0 / level.StepsPerSecond;
        // CreateRandom still guards the free run, which isn't part of a level
        _field = SnakeField.CreateRandom(level.Width, level.Height, level.StartLength, level.Fruits, _freeRun);
        _board.Bind(_field);

        // GetNodeOrNull<T> gives null without an engine error for a missing node, and for a wrong-typed one too
        _fruitCounter = GetNodeOrNull<Label>("Stage/FruitCounter");
        _startHint = GetNodeOrNull<Label>("Stage/StartHint");
        _background = GetNodeOrNull<Control>("Stage/Background");
        LayOut(stage);
        RefreshFruitCounter();

        EnterWaiting();
    }

    /// <summary>
    /// Invoked when the win condition has been met, notifies relevant systems upstream.
    /// </summary>
    public override void Victory()
    {
        _state = SnakeState.won;
        _deathTimer?.Stop();
        if (_startHint != null) { _startHint.Visible = false; }

        GD.Print("Snake Completed!!!");
        OnVictory?.Invoke();
    }

    // The fallback exports as a level, so they go through the same validation as a preset
    private SnakeLevel FallbackLevel()
    {
        return new SnakeLevel
        {
            ResourceName = "fallback",
            Width = _fallbackWidth,
            Height = _fallbackHeight,
            StartLength = _fallbackStartLength,
            Fruits = _fallbackFruits,
            StepsPerSecond = _fallbackStepsPerSecond
        };
    }

    // Called for input events not already consumed elsewhere in the pipeline
    public override void _UnhandledInput(InputEvent @event)
    {
        if (_state != SnakeState.waiting && _state != SnakeState.moving) { return; }
        Vector2I? direction = DirectionFor(@event);
        if (direction == null) { return; }

        GetViewport().SetInputAsHandled();
        if (!_field.QueueTurn(direction.Value) || _state != SnakeState.waiting) { return; }

        // The first accepted direction starts the body; its first step comes one interval later
        _state = SnakeState.moving;
        _stepClock = 0;
        if (_startHint != null) { _startHint.Visible = false; }
    }

    // Called every frame. 'delta' is the elapsed time since the previous frame.
    public override void _Process(double delta)
    {
        if (_state != SnakeState.moving) { return; }

        _stepClock += delta;
        if (_stepClock < _stepInterval) { return; }
        _stepClock -= _stepInterval;
        // At most one step per frame: time left over from a long frame is dropped, not caught up in a burst
        if (_stepClock >= _stepInterval) { _stepClock = 0; }

        Advance();
    }

    // Simulate one step of the field, and update game state
    private void Advance()
    {
        SnakeField.StepResult result = _field.Step();
        if (result == SnakeField.StepResult.Ignored) { return; }

        _board.Refresh();
        if (result == SnakeField.StepResult.Ate || result == SnakeField.StepResult.Cleared) { RefreshFruitCounter(); }

        if (result == SnakeField.StepResult.Ate) { EmitSignalFruitEaten(); }
        if (result == SnakeField.StepResult.Died) { OnDied(); }
        else if (result == SnakeField.StepResult.Cleared) { Victory(); }
    }

    // Called when "snake" steps out of bounds or into itself, freezes then respawns snake once the delay runs out
    private void OnDied()
    {
        _state = SnakeState.dead;
        EmitSignalCrashed();
        // Without a tree there's no timer to wait on, so the respawn happens at once
        if (_deathTimer != null) { _deathTimer.Start(); }
        else { EndDeath(); }
    }

    // Puts the body back at a random spot, waiting for a direction
    private void EndDeath()
    {
        if (_state != SnakeState.dead) { return; }
        _field.Respawn();
        _board.Refresh();
        EnterWaiting();
    }

    // Setup "awaiting" state for any valid input
    private void EnterWaiting()
    {
        _state = SnakeState.waiting;
        _stepClock = 0;
        if (_startHint != null) { _startHint.Visible = true; }
    }

    // The direction a fresh (non-echo) press of a direction action asks for; null for anything else
    private static Vector2I? DirectionFor(InputEvent @event)
    {
        if (@event.IsActionPressed("MoveUpKey")) { return Vector2I.Up; }
        if (@event.IsActionPressed("MoveDownKey")) { return Vector2I.Down; }
        if (@event.IsActionPressed("MoveLeftKey")) { return Vector2I.Left; }
        if (@event.IsActionPressed("MoveRightKey")) { return Vector2I.Right; }
        return null;
    }

    // Sizes the window to the board and places everything around the Stage, which sits at the window's centre:
    // the counter strip on top (fruit counter on the left, start hint on the right), the board centred below it,
    // the background covering the whole window
    private void LayOut(Node2D stage)
    {
        Vector2I boardPixels = _board.BoardPixelSize;
        Vector2I window = WindowSizeFor(new Vector2I(_field.Width, _field.Height), _board.TileSet.TileSize);
        _windowSize = window;

        Vector2 half = (Vector2)window / 2;
        stage.Position = half;
        _board.Position = new Vector2(-boardPixels.X / 2f, -half.Y + _margin + _hudHeight);

        var strip = new Vector2(-boardPixels.X / 2f, -half.Y + _margin);
        if (_fruitCounter != null)
        {
            _fruitCounter.Position = strip;
            _fruitCounter.Size = new Vector2(boardPixels.X, _hudHeight);
        }
        if (_startHint != null)
        {
            _startHint.Position = strip;
            _startHint.Size = new Vector2(boardPixels.X, _hudHeight);
        }
        if (_background != null)
        {
            _background.Position = -half;
            _background.Size = window;
        }
    }

    // Helper to calculate window size in pixels for a "cells" sized board and "tileSize" sized sprites.
    private Vector2I WindowSizeFor(Vector2I cells, Vector2I tileSize)
    {
        return new Vector2I(cells.X * tileSize.X + 2 * _margin, cells.Y * tileSize.Y + _hudHeight + 2 * _margin);
    }

    // Shows the fruits still to eat on the counter (if existing)
    private void RefreshFruitCounter()
    {
        if (_fruitCounter != null) { _fruitCounter.Text = _field.FruitsLeft.ToString(); }
    }
}
