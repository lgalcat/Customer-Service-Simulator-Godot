using Godot;
using GdUnit4;
using static GdUnit4.Assertions;
using System.Collections.Generic;
using System.Linq;

// Behaviour suite for Minesweeper over the real scene: the counter, the detonation beat and the wipe after it, and the
// win. Level choice and layout are MinesweeperSetupTesting's; clicks themselves are MinesweeperBoardTesting's
// The scene is pinned to its fallback board (catalog and override cleared), so no case rolls a random preset. Mines
// are still placed at random: each case reads them from the board's field and clicks cells it chose from that
// Clicks are crafted InputEventMouseButtons handed straight to the board's _UnhandledInput, in a live tree with no
// frame simulated, so the suite isn't input-sensitive. The detonation Timer is driven by emitting its Timeout
[TestSuite]
[RequireGodotRuntime]
public class MinesweeperBehaviourTesting : DistractionTesting
{
    private const string ScenePath = "res://assets/scenes/distractions/minesweeper/minesweeper.tscn";

    // Not in a tree: used only by the case about having no tree
    protected override Distraction CreateDistraction()
    {
        return InstantiateOnFallback();
    }

    [BeforeTest]
    public override void Setup()
    {
        base.Setup();
    }

    [AfterTest]
    public override void Teardown()
    {
        base.Teardown();
    }

    // Flags placed on hidden cells, right or wrong, until there's one more flag than mines
    [TestCase]
    public void CounterFollowsFlagsBelowZero()
    {
        using ISceneRunner runner = LoadOnFallback(out Minesweeper minesweeper, out MinesweeperBoard board);
        MinesweeperField field = board.Field!;
        List<Vector2I> cells = AllCells(field).Take(field.MineCount + 1).ToList();

        Flag(board, cells[0]);
        AssertThat(Counter(minesweeper)).IsEqual((field.MineCount - 1).ToString());

        foreach (Vector2I cell in cells.Skip(1)) { Flag(board, cell); }
        AssertThat(Counter(minesweeper)).IsEqual("-1");
    }

    // Only the hit mine shows: the other mines stay hidden (the layout carries over), safe cells already found stay
    // revealed, and clicks are refused while the beat lasts
    [TestCase]
    public void MineHitShowsOnlyThatMineAndPausesInput()
    {
        using ISceneRunner runner = LoadOnFallback(out Minesweeper minesweeper, out MinesweeperBoard board);
        MinesweeperField field = board.Field!;
        Vector2I number = NumberedSafeCell(field);
        Vector2I mine = AllCells(field).First(field.IsMine);
        Click(board, number);

        Click(board, mine);

        AssertThat(field.DetonatedCell).IsEqual(mine);
        AssertThat(AllCells(field).Where(cell => field.IsMine(cell) && cell != mine)
            .All(cell => field.GetState(cell) != MinesweeperField.CellState.Revealed)).IsTrue();
        AssertThat(field.GetState(number)).IsEqual(MinesweeperField.CellState.Revealed);
        AssertThat(board.InputEnabled).IsFalse();
        AssertThat(DetonationTimer(minesweeper).IsStopped()).IsFalse();
        AssertThat(Counter(minesweeper)).IsEqual(field.MineCount.ToString());
    }

    [TestCase]
    public void DetonationLastsTheDetonationDelay()
    {
        Minesweeper minesweeper = InstantiateOnFallback();
        minesweeper.Set("_detonationDelay", 2.5f);
        minesweeper.Setup(1);
        using ISceneRunner runner = ISceneRunner.Load(minesweeper, true, true);

        AssertThat(DetonationTimer(minesweeper).WaitTime).IsEqual(2.5d);
    }

    // The wipe hides every cell and clears every flag, keeps the mines where they were, and gives input back
    [TestCase]
    public void DetonationEndsInAWipeThatKeepsTheMines()
    {
        using ISceneRunner runner = LoadOnFallback(out Minesweeper minesweeper, out MinesweeperBoard board);
        MinesweeperField field = board.Field!;
        List<Vector2I> mines = AllCells(field).Where(field.IsMine).ToList();
        Vector2I number = NumberedSafeCell(field);
        Flag(board, mines[1]);
        Click(board, number);
        Click(board, mines[0]);

        DetonationTimer(minesweeper).EmitSignal(Timer.SignalName.Timeout);

        AssertThat(AllCells(field).All(cell => field.GetState(cell) == MinesweeperField.CellState.Hidden)).IsTrue();
        // The board is redrawn too: every cell shows the hidden tile, atlas (0, 0)
        AssertThat(AllCells(field).All(cell => board.GetCellAtlasCoords(cell) == Vector2I.Zero)).IsTrue();
        AssertThat(field.DetonatedCell).IsNull();
        AssertThat(AllCells(field).Where(field.IsMine).ToList()).IsEqual(mines);
        AssertThat(Counter(minesweeper)).IsEqual(field.MineCount.ToString());
        AssertThat(board.InputEnabled).IsTrue();

        Click(board, number);
        AssertThat(field.GetState(number)).IsEqual(MinesweeperField.CellState.Revealed);
    }

    [TestCase]
    public void TimeoutOutsideADetonationChangesNothing()
    {
        using ISceneRunner runner = LoadOnFallback(out Minesweeper minesweeper, out MinesweeperBoard board);
        MinesweeperField field = board.Field!;
        Vector2I number = NumberedSafeCell(field);
        Vector2I mine = AllCells(field).First(field.IsMine);
        Click(board, number);
        Flag(board, mine);

        DetonationTimer(minesweeper).EmitSignal(Timer.SignalName.Timeout);

        AssertThat(field.GetState(number)).IsEqual(MinesweeperField.CellState.Revealed);
        AssertThat(field.GetState(mine)).IsEqual(MinesweeperField.CellState.Flagged);
        AssertThat(Counter(minesweeper)).IsEqual((field.MineCount - 1).ToString());
    }

    [TestCase]
    public void RevealingEverySafeCellWins()
    {
        using ISceneRunner runner = LoadOnFallback(out Minesweeper minesweeper, out MinesweeperBoard board);
        int victories = 0;
        minesweeper.OnVictory = () => { victories++; };

        ClearBoard(board);

        AssertThat(victories).IsEqual(1);
        AssertThat(board.InputEnabled).IsFalse();
    }

    // Victory unsubscribes from the board: a stray Cleared doesn't win twice, a stray MineHit starts no detonation
    [TestCase]
    public void BoardEventsAfterTheWinAreIgnored()
    {
        using ISceneRunner runner = LoadOnFallback(out Minesweeper minesweeper, out MinesweeperBoard board);
        int victories = 0;
        minesweeper.OnVictory = () => { victories++; };
        ClearBoard(board);

        board.Cleared?.Invoke();
        board.MineHit?.Invoke(AllCells(board.Field!).First(board.Field!.IsMine));

        AssertThat(victories).IsEqual(1);
        AssertThat(DetonationTimer(minesweeper).IsStopped()).IsTrue();
    }

    // Victory from outside during the beat ends it: the timer stops, and a late Timeout no longer wipes the board
    [TestCase]
    public void VictoryDuringADetonationCancelsTheWipe()
    {
        using ISceneRunner runner = LoadOnFallback(out Minesweeper minesweeper, out MinesweeperBoard board);
        MinesweeperField field = board.Field!;
        Vector2I mine = AllCells(field).First(field.IsMine);
        Click(board, mine);

        minesweeper.Victory();

        AssertThat(DetonationTimer(minesweeper).IsStopped()).IsTrue();
        DetonationTimer(minesweeper).EmitSignal(Timer.SignalName.Timeout);
        AssertThat(field.DetonatedCell).IsEqual(mine);
    }

    // Without a tree, _Ready() never made the timer, so there's no beat to wait out
    [TestCase]
    public void WithoutATreeAMineWipesAtOnce()
    {
        distraction.Setup(1);
        MinesweeperBoard board = distraction.GetNode<MinesweeperBoard>("Stage/Board");
        MinesweeperField field = board.Field!;
        Vector2I mine = AllCells(field).First(field.IsMine);
        field.Reveal(mine);

        board.MineHit!.Invoke(mine);

        AssertThat(field.DetonatedCell).IsNull();
        AssertThat(AllCells(field).All(cell => field.GetState(cell) == MinesweeperField.CellState.Hidden)).IsTrue();
        AssertThat(board.InputEnabled).IsTrue();
    }

    // The real scene with its level catalog and override cleared, so Setup() plays the fallback board
    private static Minesweeper InstantiateOnFallback()
    {
        Minesweeper minesweeper = GD.Load<PackedScene>(ScenePath).Instantiate<Minesweeper>();
        minesweeper.Set("_levelCatalog", new Variant());
        minesweeper.LevelOverride = null;
        return minesweeper;
    }

    private static ISceneRunner LoadOnFallback(out Minesweeper minesweeper, out MinesweeperBoard board)
    {
        minesweeper = InstantiateOnFallback();
        minesweeper.Setup(1);
        board = minesweeper.GetNode<MinesweeperBoard>("Stage/Board");
        return ISceneRunner.Load(minesweeper, true, true);
    }

    // Left-clicks every safe cell still hidden (a cascade may already have revealed the next one)
    private static void ClearBoard(MinesweeperBoard board)
    {
        MinesweeperField field = board.Field!;
        foreach (Vector2I cell in AllCells(field).Where(cell => !field.IsMine(cell)))
        {
            if (field.GetState(cell) == MinesweeperField.CellState.Hidden) { Click(board, cell); }
        }
    }

    // A safe cell next to a mine reveals only itself; one always exists, as a board with a mine and a safe cell has a
    // safe cell touching a mine
    private static Vector2I NumberedSafeCell(MinesweeperField field)
        => AllCells(field).First(cell => !field.IsMine(cell) && field.AdjacentMines(cell) > 0);

    private static string Counter(Minesweeper minesweeper) => minesweeper.GetNode<Label>("Stage/MinesCounter").Text;

    // _Ready() adds it as the root's only Timer
    private static Timer DetonationTimer(Minesweeper minesweeper) => minesweeper.GetChildren().OfType<Timer>().Single();

    private static void Click(MinesweeperBoard board, Vector2I cell)
    {
        Send(board, MouseButton.Left, true, cell);
        Send(board, MouseButton.Left, false, cell);
    }

    private static void Flag(MinesweeperBoard board, Vector2I cell) => Send(board, MouseButton.Right, true, cell);

    // Centre of "cell" in viewport coordinates, from the board's own tile size
    private static void Send(MinesweeperBoard board, MouseButton button, bool pressed, Vector2I cell)
    {
        Vector2I tile = board.TileSet.TileSize;
        Vector2 position = board.GetGlobalTransformWithCanvas() * new Vector2((cell.X + 0.5f) * tile.X, (cell.Y + 0.5f) * tile.Y);
        board._UnhandledInput(new InputEventMouseButton { ButtonIndex = button, Pressed = pressed, Position = position, GlobalPosition = position });
    }

    private static IEnumerable<Vector2I> AllCells(MinesweeperField field)
    {
        for (int y = 0; y < field.Height; y++)
        {
            for (int x = 0; x < field.Width; x++) { yield return new Vector2I(x, y); }
        }
    }
}
