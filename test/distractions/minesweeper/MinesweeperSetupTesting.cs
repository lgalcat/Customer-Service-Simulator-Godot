using Godot;
using GdUnit4;
using static GdUnit4.Assertions;
using System;

// Suite for Minesweeper.Setup(): choosing the board (LevelOverride, else a catalog roll, else the fallback exports),
// the guards on what it finds, and laying the window out around the board. Split from MinesweeperBehaviourTesting as
// a cohesive sub-area
// Everything is hand-built and never enters a tree, as Setup() runs before tree entry. Mines are placed at random, so
// the chosen board is read back through the board's field (width, height, mine count). The TileSet has 10x12 tiles,
// not the 16x16 assumed before Setup(), so a window computed from the wrong tile size would show
// The override notice is a GD.Print with no observable outcome; the override path itself is covered below
[TestSuite]
[RequireGodotRuntime]
public class MinesweeperSetupTesting
{
    private static readonly Vector2I TileSize = new(10, 12);
    private const int Margin = 6;
    private const int HudHeight = 14;

    // ---- Choosing the board ----

    // The override also ignores the difficulty: it has no band, so it plays its MinMines
    [TestCase]
    public void LevelOverrideWinsOverTheCatalogWithItsMinMines()
    {
        Minesweeper shell = BuildShell();
        shell.Set("_levelCatalog", Catalog((Level(5, 5, 3, 3), 1, 9)));
        shell.LevelOverride = Level(4, 3, 2, 5);

        shell.Setup(9);

        AssertBoard(shell, 4, 3, 2);
    }

    // The bands don't overlap, so only the right difficulty leads to the second level
    [TestCase]
    public void CatalogRollUsesTheSetupDifficulty()
    {
        Minesweeper shell = BuildShell();
        shell.Set("_levelCatalog", Catalog((Level(4, 3, 2, 2), 1, 1), (Level(6, 5, 4, 4), 5, 5)));

        shell.Setup(5);

        AssertBoard(shell, 6, 5, 4);
    }

    // 3 to 7 mines over the band 1..3: the middle difficulty gets 5
    [TestCase]
    public void CatalogMineCountFollowsTheEntrysBand()
    {
        Minesweeper shell = BuildShell();
        shell.Set("_levelCatalog", Catalog((Level(5, 5, 3, 7), 1, 3)));

        shell.Setup(2);

        AssertBoard(shell, 5, 5, 5);
    }

    // The fallback values are set here, so the case doesn't depend on the authored ones
    [TestCase(false)]
    [TestCase(true)]
    public void FallbackIsKeptWithoutAnOverrideOrCatalogPick(bool emptyCatalog)
    {
        Minesweeper shell = BuildShell();
        SetFallback(shell, 5, 4, 3);
        if (emptyCatalog) { shell.Set("_levelCatalog", new MinesweeperLevelCatalog()); }

        shell.Setup(1);

        AssertBoard(shell, 5, 4, 3);
    }

    // ---- Guards ----

    // The override and a catalog pick are each validated before use
    [TestCase(false)]
    [TestCase(true)]
    public void MisAuthoredLevelFailsSetup(bool fromCatalog)
    {
        Minesweeper shell = BuildShell();
        MinesweeperLevel level = Level(1, 3, 1, 1);
        level.ResourceName = "fixture_level";
        if (fromCatalog) { shell.Set("_levelCatalog", Catalog((level, 1, 1))); }
        else { shell.LevelOverride = level; }

        AssertThrown(() => shell.Setup(1))
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage("MinesweeperLevel 'fixture_level': Width 1 must be at least 2");
    }

    // The fallback isn't validated by Setup() itself: building the field guards it
    [TestCase]
    public void BadFallbackFailsSetup()
    {
        Minesweeper shell = BuildShell();
        SetFallback(shell, 5, 4, 20);

        AssertThrown(() => shell.Setup(1))
            .IsInstanceOf<ArgumentOutOfRangeException>()
            .HasMessage("MinesweeperField: 20 mines must be between 0 and 19 on a 5x4 board (Parameter 'mines')");
    }

    [TestCase]
    public void MissingStageThrows()
    {
        Minesweeper shell = BuildShell(stage: null, board: null);

        AssertThrown(() => shell.Setup(1))
            .IsInstanceOf<NullReferenceException>()
            .HasMessage("Minesweeper: missing required child 'Stage'");
    }

    [TestCase]
    public void MissingBoardThrows()
    {
        Minesweeper shell = BuildShell(new Node2D(), board: null);

        AssertThrown(() => shell.Setup(1))
            .IsInstanceOf<NullReferenceException>()
            .HasMessage("Minesweeper: missing required child 'Stage/Board'");
    }

    // GetNode<T>() throws its own cast exception for a present-but-wrong-type child, before the guard
    [TestCase(true)]
    [TestCase(false)]
    public void WrongTypedRequiredChildThrows(bool wrongStage)
    {
        Minesweeper shell = wrongStage ? BuildShell(new Node(), Board()) : BuildShell(new Node2D(), new TileMapLayer());

        AssertThrown(() => shell.Setup(1)).IsInstanceOf<InvalidCastException>();
    }

    [TestCase]
    public void BoardWithoutTileSetThrows()
    {
        Minesweeper shell = BuildShell(new Node2D(), new MinesweeperBoard());

        AssertThrown(() => shell.Setup(1))
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage("MinesweeperBoard: no TileSet assigned");
    }

    // ---- Window layout ----

    // A 4x3 board of 10x12 tiles is 40x36; the window adds a margin on every side and the counter strip on top
    [TestCase]
    public void WindowIsSizedToTheChosenBoard()
    {
        Minesweeper shell = BuildShell();
        shell.LevelOverride = Level(4, 3, 2, 2);

        shell.Setup(1);

        AssertThat(shell.ViewportX).IsEqual(40 + 2 * Margin);
        AssertThat(shell.ViewportY).IsEqual(36 + HudHeight + 2 * Margin);
    }

    // Positions are read in window coordinates (Stage position plus the child's own), as nothing is in a tree
    // Only the counter's width is checked: a Label never shrinks below its font's minimum height, so a strip thinner
    // than the font leaves the Label taller than _hudHeight
    [TestCase]
    public void WindowIsLaidOutAroundTheCentredStage()
    {
        Minesweeper shell = BuildShell();
        shell.LevelOverride = Level(4, 3, 2, 2);

        shell.Setup(1);

        var window = new Vector2(52, 62);
        Node2D stage = shell.GetNode<Node2D>("Stage");
        Label counter = shell.GetNode<Label>("Stage/MinesCounter");
        Control background = shell.GetNode<Control>("Stage/Background");
        AssertThat(stage.Position).IsEqual(window / 2);
        AssertThat(stage.Position + shell.GetNode<Node2D>("Stage/Board").Position).IsEqual(new Vector2(Margin, Margin + HudHeight));
        AssertThat(stage.Position + counter.Position).IsEqual(new Vector2(Margin, Margin));
        AssertThat(counter.Size.X).IsEqual(40f);
        AssertThat(stage.Position + background.Position).IsEqual(Vector2.Zero);
        AssertThat(background.Size).IsEqual(window);
    }

    // Before Setup() nothing is chosen yet: the fallback board, at the 16 px tiles the real TileSet uses
    [TestCase]
    public void WindowBeforeSetupFitsTheFallbackBoard()
    {
        Minesweeper shell = BuildShell();
        SetFallback(shell, 5, 4, 3);

        AssertThat(shell.ViewportX).IsEqual(5 * 16 + 2 * Margin);
        AssertThat(shell.ViewportY).IsEqual(4 * 16 + HudHeight + 2 * Margin);
    }

    // ---- Optional children ----

    [TestCase]
    public void CounterStartsAtTheMineCount()
    {
        Minesweeper shell = BuildShell();
        shell.LevelOverride = Level(4, 3, 2, 2);

        shell.Setup(1);

        AssertThat(shell.GetNode<Label>("Stage/MinesCounter").Text).IsEqual("2");
    }

    // The counter and background aren't core to the game: missing or of the wrong type, they count as absent and
    // Setup() still binds the board and sizes the window
    [TestCase("MinesCounter", false)]
    [TestCase("MinesCounter", true)]
    [TestCase("Background", false)]
    [TestCase("Background", true)]
    public void OptionalChildIsNotRequired(string child, bool wrongType)
    {
        Node? replacement = wrongType ? new Node2D() : null;
        Minesweeper shell = child == "MinesCounter"
            ? BuildShell(new Node2D(), Board(), counter: replacement, background: new ColorRect())
            : BuildShell(new Node2D(), Board(), counter: new Label(), background: replacement);
        shell.LevelOverride = Level(4, 3, 2, 2);

        shell.Setup(1);

        AssertBoard(shell, 4, 3, 2);
        AssertThat(shell.ViewportX).IsEqual(52);
    }

    // Full shell: Stage, a Board with the hand-built TileSet, a counter Label and a background ColorRect
    private static Minesweeper BuildShell() => BuildShell(new Node2D(), Board(), new Label(), new ColorRect());

    // Shell with "stage" (if any) as Stage, and under it "board", "counter" and "background" (each if any) as
    // Board, MinesCounter and Background. The window margins are set here, so no case depends on the authored ones
    private static Minesweeper BuildShell(Node? stage, Node? board, Node? counter = null, Node? background = null)
    {
        Minesweeper shell = AutoFree(new Minesweeper())!;
        shell.Set("_margin", Margin);
        shell.Set("_hudHeight", HudHeight);
        if (stage == null) { return shell; }
        stage.Name = "Stage";
        shell.AddChild(stage);
        AddNamed(stage, background, "Background");
        AddNamed(stage, counter, "MinesCounter");
        AddNamed(stage, board, "Board");
        return shell;
    }

    private static void AddNamed(Node parent, Node? child, string name)
    {
        if (child == null) { return; }
        child.Name = name;
        parent.AddChild(child);
    }

    private static MinesweeperBoard Board() => new() { TileSet = BuildTileSet() };

    // 10x12 tiles in one row: hidden, flag, mine, exploded, then revealed 0..8
    private static TileSet BuildTileSet()
    {
        var source = new TileSetAtlasSource
        {
            Texture = new PlaceholderTexture2D { Size = new Vector2(13 * TileSize.X, TileSize.Y) },
            TextureRegionSize = TileSize
        };
        for (int x = 0; x < 13; x++) { source.CreateTile(new Vector2I(x, 0)); }
        var tileSet = new TileSet { TileSize = TileSize };
        tileSet.AddSource(source, 0);
        return tileSet;
    }

    private static void SetFallback(Minesweeper shell, int width, int height, int mines)
    {
        shell.Set("_fallbackWidth", width);
        shell.Set("_fallbackHeight", height);
        shell.Set("_fallbackMines", mines);
    }

    private static MinesweeperLevel Level(int width, int height, int minMines, int maxMines)
        => new() { Width = width, Height = height, MinMines = minMines, MaxMines = maxMines };

    private static MinesweeperLevelCatalog Catalog(params (MinesweeperLevel level, int min, int max)[] entries)
    {
        var catalog = new MinesweeperLevelCatalog();
        foreach (var (level, min, max) in entries)
        {
            catalog.Entries.Add(new MinesweeperLevelEntry { Level = level, MinDifficulty = min, MaxDifficulty = max });
        }
        return catalog;
    }

    // The field Setup() bound to the board, hidden throughout
    private static void AssertBoard(Minesweeper shell, int width, int height, int mines)
    {
        MinesweeperField? field = shell.GetNode<MinesweeperBoard>("Stage/Board").Field;
        AssertThat(field).IsNotNull();
        AssertThat(field!.Width).IsEqual(width);
        AssertThat(field.Height).IsEqual(height);
        AssertThat(field.MineCount).IsEqual(mines);
        AssertThat(field.IsFinished).IsFalse();
    }
}
