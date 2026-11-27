using Godot;
using GdUnit4;
using static GdUnit4.Assertions;
using System;
using System.Collections.Generic;
using System.Linq;

// Component suite for MinesweeperField, the plain C# rule set: placement, adjacency, reveals and cascades, chords,
// flags, the win, the finished state and the reset
// Boards are drawn as rows ('*' is a mine) and built through the deterministic constructor; the player's view is
// asserted as rows too ('#' hidden, 'F' flagged, '_' revealed)
// The suite needs the runtime only for CreateRandom (GD.RandRange)
[TestSuite]
[RequireGodotRuntime]
public class MinesweeperFieldTesting
{
    // Enough rolls that a reachable cell is missed with negligible probability (9 * (8/9)^200, about 5e-10)
    private const int Rolls = 200;

    // A blank top-left corner walled off by mines; the open area to the right and below is all blank or numbered.
    // Adjacent counts: (0,0) 0, (1,0) 2, (0,1) 2, (1,1) 5; column 4 and row 4 are blank; 20 safe cells
    private static readonly string[] WalledCorner =
    {
        "..*..",
        "..*..",
        "***..",
        ".....",
        "....."
    };

    // ---- Construction ----

    // Non-square, with a mine on the right edge: a neighbour scan that wraps rows would count (3,0) for (0,1)
    [TestCase]
    public void AdjacentCountsCoverCentreEdgesAndCorners()
    {
        MinesweeperField field = Field(
            "...*",
            "*...",
            "....");

        AssertThat(field.Width).IsEqual(4);
        AssertThat(field.Height).IsEqual(3);
        AssertThat(field.MineCount).IsEqual(2);
        AssertThat(Counts(field)).IsEqual(Rows(
            "1110",
            "0111",
            "1100"));
    }

    [TestCase]
    public void CellRingedByMinesCountsEight()
    {
        MinesweeperField field = Field(
            "***",
            "*.*",
            "***");

        AssertThat(field.AdjacentMines(new Vector2I(1, 1))).IsEqual(8);
    }

    [TestCase(0, 3, "width", "MinesweeperField: width 0 must be at least 1")]
    [TestCase(4, 0, "height", "MinesweeperField: height 0 must be at least 1")]
    public void SizeBelowOneThrows(int width, int height, string parameter, string message)
    {
        AssertThrown(() => new MinesweeperField(width, height, Array.Empty<Vector2I>()))
            .IsInstanceOf<ArgumentOutOfRangeException>()
            .HasMessage($"{message} (Parameter '{parameter}')");
    }

    // One row per side of the 4x3 board
    [TestCase(-1, 0)]
    [TestCase(4, 0)]
    [TestCase(0, -1)]
    [TestCase(0, 3)]
    public void MineOutsideTheBoardThrows(int x, int y)
    {
        var mine = new Vector2I(x, y);

        AssertThrown(() => new MinesweeperField(4, 3, new[] { mine }))
            .IsInstanceOf<ArgumentOutOfRangeException>()
            .HasMessage($"MinesweeperField: mine {mine} is outside the 4x3 board (Parameter 'mineCells')");
    }

    [TestCase]
    public void MineListedTwiceThrows()
    {
        var mine = new Vector2I(1, 1);

        AssertThrown(() => new MinesweeperField(4, 3, new[] { new Vector2I(0, 0), mine, mine }))
            .IsInstanceOf<ArgumentException>()
            .HasMessage($"MinesweeperField: mine {mine} is listed twice (Parameter 'mineCells')");
    }

    [TestCase]
    public void BoardWithoutSafeCellThrows()
    {
        AssertThrown(() => Field("**", "**"))
            .IsInstanceOf<ArgumentException>()
            .HasMessage("MinesweeperField: 4 mines leave no safe cell on a 2x2 board (Parameter 'mineCells')");
    }

    // ---- Random placement ----

    // One safe cell left, so a duplicate pick would show (the constructor rejects it) and every mine must be on the board
    [TestCase]
    public void RandomFieldPlacesExactlyTheMinesAsked()
    {
        for (int i = 0; i < 50; i++)
        {
            MinesweeperField field = MinesweeperField.CreateRandom(4, 3, 11);

            AssertThat(field.MineCount).IsEqual(11);
            AssertThat(AllCells(field).Count(field.IsMine)).IsEqual(11);
        }
    }

    [TestCase]
    public void RandomFieldMayHaveNoMines()
    {
        MinesweeperField field = MinesweeperField.CreateRandom(4, 3, 0);

        AssertThat(AllCells(field).Count(field.IsMine)).IsEqual(0);
    }

    // A shuffle range that skips the first or last cell would never put the mine there
    [TestCase]
    public void RandomMineCanLandOnEveryCell()
    {
        var seen = new HashSet<Vector2I>();
        for (int i = 0; i < Rolls; i++)
        {
            MinesweeperField field = MinesweeperField.CreateRandom(3, 3, 1);
            seen.Add(AllCells(field).Single(field.IsMine));
        }

        AssertThat(seen.Count).IsEqual(9);
    }

    [TestCase(0, 3, 1, "width", "MinesweeperField: width 0 must be at least 1")]
    [TestCase(4, 0, 1, "height", "MinesweeperField: height 0 must be at least 1")]
    [TestCase(4, 3, -1, "mines", "MinesweeperField: -1 mines must be between 0 and 11 on a 4x3 board")]
    [TestCase(4, 3, 12, "mines", "MinesweeperField: 12 mines must be between 0 and 11 on a 4x3 board")]
    public void RandomFieldGuardsItsArguments(int width, int height, int mines, string parameter, string message)
    {
        AssertThrown(() => MinesweeperField.CreateRandom(width, height, mines))
            .IsInstanceOf<ArgumentOutOfRangeException>()
            .HasMessage($"{message} (Parameter '{parameter}')");
    }

    // ---- Cell access ----

    [TestCase("GetState")]
    [TestCase("IsMine")]
    [TestCase("AdjacentMines")]
    [TestCase("Reveal")]
    [TestCase("Chord")]
    [TestCase("ToggleFlag")]
    public void CellOutsideTheBoardThrows(string method)
    {
        MinesweeperField field = Field(WalledCorner);
        var cell = new Vector2I(5, 0);
        Action call = method switch
        {
            "GetState" => () => field.GetState(cell),
            "IsMine" => () => field.IsMine(cell),
            "AdjacentMines" => () => field.AdjacentMines(cell),
            "Reveal" => () => field.Reveal(cell),
            "Chord" => () => field.Chord(cell),
            "ToggleFlag" => () => field.ToggleFlag(cell),
            _ => throw new ArgumentException($"Unknown method '{method}'")
        };

        AssertThrown(call)
            .IsInstanceOf<ArgumentOutOfRangeException>()
            .HasMessage($"MinesweeperField: cell {cell} is outside the 5x5 board (Parameter 'cell')");
    }

    // ---- Reveal ----

    [TestCase]
    public void NumberedCellRevealsOnlyItself()
    {
        MinesweeperField field = Field(WalledCorner);

        AssertThat(field.Reveal(new Vector2I(3, 3))).IsEqual(MinesweeperField.RevealResult.Safe);
        AssertThat(States(field)).IsEqual(Rows(
            "#####",
            "#####",
            "#####",
            "###_#",
            "#####"));
    }

    // (1,1) touches the blank (0,0) only diagonally (its other neighbours there are numbers), so it needs 8-way spread
    [TestCase]
    public void BlankCellCascadesUpToTheNumberedBorder()
    {
        MinesweeperField field = Field(WalledCorner);

        AssertThat(field.Reveal(new Vector2I(0, 0))).IsEqual(MinesweeperField.RevealResult.Safe);
        AssertThat(States(field)).IsEqual(Rows(
            "__###",
            "__###",
            "#####",
            "#####",
            "#####"));
    }

    [TestCase]
    public void CascadeSpreadsThroughEveryConnectedBlank()
    {
        MinesweeperField field = Field(WalledCorner);

        field.Reveal(new Vector2I(4, 4));

        AssertThat(States(field)).IsEqual(Rows(
            "###__",
            "###__",
            "###__",
            "_____",
            "_____"));
    }

    // (4,2) is blank: flagged, it stays flagged and the cells only reachable through it stay hidden
    [TestCase]
    public void FlagStopsTheCascade()
    {
        MinesweeperField field = Field(WalledCorner);
        field.ToggleFlag(new Vector2I(4, 2));

        field.Reveal(new Vector2I(4, 4));

        AssertThat(States(field)).IsEqual(Rows(
            "#####",
            "#####",
            "###_F",
            "_____",
            "_____"));
        AssertThat(field.FlagCount).IsEqual(1);
    }

    [TestCase]
    public void RevealingARevealedOrFlaggedCellIsIgnored()
    {
        MinesweeperField field = Field(WalledCorner);
        field.Reveal(new Vector2I(3, 3));
        field.ToggleFlag(new Vector2I(4, 4));
        string before = States(field);

        AssertThat(field.Reveal(new Vector2I(3, 3))).IsEqual(MinesweeperField.RevealResult.Ignored);
        AssertThat(field.Reveal(new Vector2I(4, 4))).IsEqual(MinesweeperField.RevealResult.Ignored);
        AssertThat(States(field)).IsEqual(before);
    }

    // The other mines are never revealed on a loss: the layout carries over to the next attempt
    [TestCase]
    public void RevealingAMineDetonatesOnlyThatMine()
    {
        MinesweeperField field = Field(WalledCorner);

        AssertThat(field.Reveal(new Vector2I(2, 0))).IsEqual(MinesweeperField.RevealResult.Mine);
        AssertThat(field.DetonatedCell).IsEqual(new Vector2I(2, 0));
        AssertThat(field.IsFinished).IsTrue();
        AssertThat(States(field)).IsEqual(Rows(
            "##_##",
            "#####",
            "#####",
            "#####",
            "#####"));
    }

    // ---- Win ----

    // Each step stays short of the win until the very last safe cell; no flag is ever placed
    [TestCase]
    public void BoardIsClearedOnlyByTheLastSafeCell()
    {
        MinesweeperField field = Field(WalledCorner);
        AssertThat(field.IsCleared).IsFalse();

        field.Reveal(new Vector2I(4, 4));
        AssertThat(field.IsCleared).IsFalse();
        foreach (Vector2I number in new[] { new Vector2I(1, 1), new Vector2I(1, 0), new Vector2I(0, 1) })
        {
            field.Reveal(number);
            AssertThat(field.IsCleared).IsFalse();
        }

        field.Reveal(new Vector2I(0, 0));
        AssertThat(field.IsCleared).IsTrue();
        AssertThat(field.IsFinished).IsTrue();
        AssertThat(field.DetonatedCell).IsNull();
    }

    [TestCase]
    public void BoardWithoutMinesIsClearedByOneReveal()
    {
        MinesweeperField field = Field("...", "...");

        AssertThat(field.Reveal(new Vector2I(2, 1))).IsEqual(MinesweeperField.RevealResult.Safe);
        AssertThat(field.IsCleared).IsTrue();
    }

    // ---- Chord ----

    // (1,1) shows 1 and its mine is flagged: the chord reveals its other neighbours, and the blank ones cascade on
    // to column 4, outside the chorded neighbourhood
    [TestCase]
    public void ChordWithTheRightFlagsRevealsAndCascades()
    {
        MinesweeperField field = Field(
            "*....",
            ".....",
            ".....");
        field.Reveal(new Vector2I(1, 1));
        field.ToggleFlag(new Vector2I(0, 0));

        AssertThat(field.Chord(new Vector2I(1, 1))).IsEqual(MinesweeperField.RevealResult.Safe);
        AssertThat(States(field)).IsEqual(Rows(
            "F____",
            "_____",
            "_____"));
        AssertThat(field.IsCleared).IsTrue();
    }

    // (1,1) shows 1: no flag, or two, is the wrong count
    [TestCase(0)]
    [TestCase(2)]
    public void ChordWithAnotherFlagCountIsIgnored(int flags)
    {
        MinesweeperField field = Field(
            "*....",
            ".....",
            ".....");
        field.Reveal(new Vector2I(1, 1));
        if (flags >= 1) { field.ToggleFlag(new Vector2I(0, 0)); }
        if (flags >= 2) { field.ToggleFlag(new Vector2I(2, 0)); }
        string before = States(field);

        AssertThat(field.Chord(new Vector2I(1, 1))).IsEqual(MinesweeperField.RevealResult.Ignored);
        AssertThat(States(field)).IsEqual(before);
    }

    // The mine is (1,1)'s last neighbour in scan order, so revealing neighbours before the mine check would show
    [TestCase]
    public void ChordWithAWrongFlagDetonatesBeforeRevealingAnything()
    {
        MinesweeperField field = Field(
            "...",
            "...",
            "..*");
        field.Reveal(new Vector2I(1, 1));
        field.ToggleFlag(new Vector2I(0, 0));

        AssertThat(field.Chord(new Vector2I(1, 1))).IsEqual(MinesweeperField.RevealResult.Mine);
        AssertThat(field.DetonatedCell).IsEqual(new Vector2I(2, 2));
        AssertThat(States(field)).IsEqual(Rows(
            "F##",
            "#_#",
            "##_"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ChordOnAnUnrevealedCellIsIgnored(bool flagged)
    {
        MinesweeperField field = Field(
            "*....",
            ".....",
            ".....");
        field.ToggleFlag(new Vector2I(0, 0));
        if (flagged) { field.ToggleFlag(new Vector2I(1, 1)); }
        string before = States(field);

        AssertThat(field.Chord(new Vector2I(1, 1))).IsEqual(MinesweeperField.RevealResult.Ignored);
        AssertThat(States(field)).IsEqual(before);
    }

    // A revealed blank whose neighbour was flagged during the cascade, then unflagged: zero flags match its zero,
    // but a blank is never chorded, so the neighbour stays hidden
    [TestCase]
    public void ChordOnABlankIsIgnored()
    {
        MinesweeperField field = Field(
            "*....",
            ".....",
            ".....");
        field.ToggleFlag(new Vector2I(3, 2));
        field.Reveal(new Vector2I(4, 2));
        field.ToggleFlag(new Vector2I(3, 2));

        AssertThat(field.Chord(new Vector2I(4, 2))).IsEqual(MinesweeperField.RevealResult.Ignored);
        AssertThat(field.GetState(new Vector2I(3, 2))).IsEqual(MinesweeperField.CellState.Hidden);
    }

    // The wrong flag on (3,1) keeps the board from being cleared, so the second chord isn't stopped by the win
    [TestCase]
    public void ChordWithNothingLeftToRevealIsIgnored()
    {
        MinesweeperField field = Field(
            "*...",
            "....",
            "....");
        field.ToggleFlag(new Vector2I(0, 0));
        field.ToggleFlag(new Vector2I(3, 1));
        field.Reveal(new Vector2I(1, 1));
        AssertThat(field.Chord(new Vector2I(1, 1))).IsEqual(MinesweeperField.RevealResult.Safe);
        AssertThat(field.IsFinished).IsFalse();

        AssertThat(field.Chord(new Vector2I(1, 1))).IsEqual(MinesweeperField.RevealResult.Ignored);
    }

    // ---- Flags ----

    [TestCase]
    public void FlagTogglesOnAndOff()
    {
        MinesweeperField field = Field(WalledCorner);
        var cell = new Vector2I(4, 4);

        AssertThat(field.ToggleFlag(cell)).IsTrue();
        AssertThat(field.GetState(cell)).IsEqual(MinesweeperField.CellState.Flagged);
        AssertThat(field.FlagCount).IsEqual(1);

        AssertThat(field.ToggleFlag(cell)).IsTrue();
        AssertThat(field.GetState(cell)).IsEqual(MinesweeperField.CellState.Hidden);
        AssertThat(field.FlagCount).IsEqual(0);
    }

    [TestCase]
    public void RevealedCellCannotBeFlagged()
    {
        MinesweeperField field = Field(WalledCorner);
        var cell = new Vector2I(3, 3);
        field.Reveal(cell);

        AssertThat(field.ToggleFlag(cell)).IsFalse();
        AssertThat(field.GetState(cell)).IsEqual(MinesweeperField.CellState.Revealed);
        AssertThat(field.FlagCount).IsEqual(0);
    }

    // Flags aren't checked against the mines, so the counter goes below zero
    [TestCase]
    public void RemainingMinesGoesNegativeWithMoreFlagsThanMines()
    {
        MinesweeperField field = Field(
            "*..",
            "...");
        AssertThat(field.RemainingMines).IsEqual(1);

        field.ToggleFlag(new Vector2I(1, 0));
        field.ToggleFlag(new Vector2I(2, 0));
        field.ToggleFlag(new Vector2I(2, 1));

        AssertThat(field.RemainingMines).IsEqual(-2);
    }

    // ---- Finished ----

    // (1,1) shows 1 with its mine flagged, so without the finished state each move here would change the board
    [TestCase("Reveal")]
    [TestCase("Chord")]
    [TestCase("ToggleFlag")]
    public void MovesAreIgnoredAfterADetonation(string move)
    {
        MinesweeperField field = Field(
            "*...",
            "....",
            "...*");
        field.Reveal(new Vector2I(1, 1));
        field.ToggleFlag(new Vector2I(0, 0));
        field.Reveal(new Vector2I(3, 2));
        string before = States(field);

        AssertThat(Play(field, move, new Vector2I(1, 1), new Vector2I(2, 0))).IsFalse();
        AssertThat(States(field)).IsEqual(before);
    }

    // A chord after the win has nothing left to reveal either way, so only reveal and flag can show the finished state
    [TestCase("Reveal")]
    [TestCase("ToggleFlag")]
    public void MovesAreIgnoredAfterTheWin(string move)
    {
        MinesweeperField field = Field(
            "*..",
            "...",
            "...");
        field.Reveal(new Vector2I(2, 2));
        AssertThat(field.IsCleared).IsTrue();
        string before = States(field);

        AssertThat(Play(field, move, new Vector2I(0, 0), new Vector2I(0, 0))).IsFalse();
        AssertThat(States(field)).IsEqual(before);
        AssertThat(field.DetonatedCell).IsNull();
    }

    // ---- Reset ----

    [TestCase]
    public void ResetHidesTheBoardAndKeepsTheMines()
    {
        MinesweeperField field = Field(WalledCorner);
        string mines = Mines(field);
        string counts = Counts(field);
        field.Reveal(new Vector2I(4, 4));
        field.ToggleFlag(new Vector2I(0, 0));
        field.Reveal(new Vector2I(2, 0));

        field.Reset();

        AssertThat(States(field)).IsEqual(Rows("#####", "#####", "#####", "#####", "#####"));
        AssertThat(field.FlagCount).IsEqual(0);
        AssertThat(field.DetonatedCell).IsNull();
        AssertThat(field.IsFinished).IsFalse();
        AssertThat(Mines(field)).IsEqual(mines);
        AssertThat(Counts(field)).IsEqual(counts);
    }

    // The safe cells revealed before the reset no longer count towards the win
    [TestCase]
    public void ResetStartsTheWinCountAgain()
    {
        MinesweeperField field = Field(WalledCorner);
        field.Reveal(new Vector2I(4, 4));
        field.Reveal(new Vector2I(2, 0));
        field.Reset();

        field.Reveal(new Vector2I(4, 4));
        AssertThat(field.IsCleared).IsFalse();

        field.Reveal(new Vector2I(1, 1));
        field.Reveal(new Vector2I(1, 0));
        field.Reveal(new Vector2I(0, 1));
        field.Reveal(new Vector2I(0, 0));
        AssertThat(field.IsCleared).IsTrue();
    }

    [TestCase]
    public void ResetAfterTheWinReopensTheBoard()
    {
        MinesweeperField field = Field("...", "...");
        field.Reveal(new Vector2I(0, 0));

        field.Reset();

        AssertThat(field.IsCleared).IsFalse();
        AssertThat(field.IsFinished).IsFalse();
        AssertThat(field.Reveal(new Vector2I(0, 0))).IsEqual(MinesweeperField.RevealResult.Safe);
    }

    // Plays one move; true when it was taken (a changed board, a non-ignored reveal or chord, an accepted flag)
    private static bool Play(MinesweeperField field, string move, Vector2I numberCell, Vector2I hiddenCell)
        => move switch
        {
            "Reveal" => field.Reveal(hiddenCell) != MinesweeperField.RevealResult.Ignored,
            "Chord" => field.Chord(numberCell) != MinesweeperField.RevealResult.Ignored,
            "ToggleFlag" => field.ToggleFlag(hiddenCell),
            _ => throw new ArgumentException($"Unknown move '{move}'")
        };

    // A field from rows of '*' (mine) and '.' (safe), row 0 at the top
    private static MinesweeperField Field(params string[] rows)
    {
        var mines = new List<Vector2I>();
        for (int y = 0; y < rows.Length; y++)
        {
            for (int x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][x] == '*') { mines.Add(new Vector2I(x, y)); }
            }
        }
        return new MinesweeperField(rows[0].Length, rows.Length, mines);
    }

    private static string Rows(params string[] rows) => string.Join("\n", rows);

    // The player's view: '#' hidden, 'F' flagged, '_' revealed
    private static string States(MinesweeperField field) => Map(field, cell => field.GetState(cell) switch
    {
        MinesweeperField.CellState.Flagged => 'F',
        MinesweeperField.CellState.Revealed => '_',
        _ => '#'
    });

    private static string Counts(MinesweeperField field) => Map(field, cell => (char)('0' + field.AdjacentMines(cell)));

    private static string Mines(MinesweeperField field) => Map(field, cell => field.IsMine(cell) ? '*' : '.');

    private static string Map(MinesweeperField field, Func<Vector2I, char> symbol)
    {
        var rows = new string[field.Height];
        for (int y = 0; y < field.Height; y++)
        {
            var row = new char[field.Width];
            for (int x = 0; x < field.Width; x++) { row[x] = symbol(new Vector2I(x, y)); }
            rows[y] = new string(row);
        }
        return string.Join("\n", rows);
    }

    private static IEnumerable<Vector2I> AllCells(MinesweeperField field)
    {
        for (int y = 0; y < field.Height; y++)
        {
            for (int x = 0; x < field.Width; x++) { yield return new Vector2I(x, y); }
        }
    }
}
