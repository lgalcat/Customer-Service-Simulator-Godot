using Godot;
using GdUnit4;
using static GdUnit4.Assertions;
using System;
using System.Collections.Generic;

// Component suite for MinesweeperBoard: drawing a field as tiles, and turning mouse buttons into moves and events
// The TileSet is hand-built with a non-square 10x12 tile (not the real 16x16), so cell maths that assumed square
// or 16 px tiles would show. Drawn tiles are decoded into rows by Tiles(), the one place pinning the atlas layout
// Clicks are crafted InputEventMouseButtons handed straight to _UnhandledInput: MakeInputLocal and
// SetInputAsHandled need the board in a live tree, but no frame is simulated and the global Input singleton is never
// touched, so the suite isn't input-sensitive. The board sits at an offset, so a click read without MakeInputLocal
// would land on the wrong cell
[TestSuite]
[RequireGodotRuntime]
public class MinesweeperBoardTesting
{
    private static readonly Vector2I TileSize = new(10, 12);
    private static readonly Vector2 BoardOffset = new(37, 23);

    // Atlas columns in row 0: hidden, flag, mine, exploded, then revealed 0..8
    private const int AtlasColumns = 13;

    // ---- Binding and drawing ----

    [TestCase]
    public void BindWithoutTileSetThrows()
    {
        MinesweeperBoard board = AutoFree(new MinesweeperBoard())!;

        AssertThrown(() => board.Bind(Field("*...", "....")))
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage("MinesweeperBoard: no TileSet assigned");
    }

    [TestCase]
    public void BindDrawsEveryCellHidden()
    {
        MinesweeperBoard board = BuildBoard();
        MinesweeperField field = Field(
            "*...",
            "....",
            "..*.");

        board.Bind(field);

        AssertThat(board.Field).IsSame(field);
        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows(
            "####",
            "####",
            "####"));
    }

    [TestCase]
    public void BindingASmallerFieldClearsTheRest()
    {
        MinesweeperBoard board = BuildBoard();
        board.Bind(Field("*...", "....", "...."));

        board.Bind(Field("*.", ".."));

        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows(
            "##..",
            "##..",
            "...."));
    }

    [TestCase]
    public void RefreshWithoutAFieldDrawsNothing()
    {
        MinesweeperBoard board = BuildBoard();

        board.Refresh();

        AssertThat(board.GetUsedCells().Count).IsEqual(0);
    }

    [TestCase]
    public void BoardPixelSizeIsTheFieldInTiles()
    {
        MinesweeperBoard board = BuildBoard();
        AssertThat(board.BoardPixelSize).IsEqual(Vector2I.Zero);

        board.Bind(Field("*...", "....", "...."));

        AssertThat(board.BoardPixelSize).IsEqual(new Vector2I(40, 36));
    }

    // (0,0) flagged, (1,1) revealed (3 around it), (2,2) detonated; the mine at (2,0) stays hidden
    [TestCase]
    public void EachCellStateDrawsItsTile()
    {
        MinesweeperBoard board = BuildBoard();
        MinesweeperField field = Field(
            "*.*",
            "...",
            "..*");
        board.Bind(field);
        field.ToggleFlag(new Vector2I(0, 0));
        field.Reveal(new Vector2I(1, 1));
        field.Reveal(new Vector2I(2, 2));

        board.Refresh();

        AssertThat(Tiles(board, 3, 3)).IsEqual(Rows(
            "F##",
            "#3#",
            "##X"));
    }

    // Revealed counts 0, 2, 3 and 8, enough to pin both ends of the "4 + count" column mapping
    [TestCase]
    public void RevealedCellsDrawTheirAdjacentCount()
    {
        MinesweeperBoard board = BuildBoard();
        MinesweeperField field = Field(
            "***...",
            "*.*...",
            "***...");
        board.Bind(field);
        field.Reveal(new Vector2I(5, 1));
        field.Reveal(new Vector2I(1, 1));

        board.Refresh();

        AssertThat(Tiles(board, 6, 3)).IsEqual(Rows(
            "###200",
            "#8#300",
            "###200"));
    }

    // ---- Left clicks ----

    [TestCase]
    public void LeftClickRevealsTheCell()
    {
        using ISceneRunner runner = LoadBoard(Field("*...", "....", "...."), out MinesweeperBoard board);
        List<string> events = RecordEvents(board);

        Click(board, MouseButton.Left, new Vector2I(1, 1));

        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows(
            "####",
            "#1##",
            "####"));
        AssertThat(events).ContainsExactly("changed");
    }

    // The far corner, so a wrong tile height or width would miss it
    [TestCase]
    public void LeftClickReachesTheFarCorner()
    {
        using ISceneRunner runner = LoadBoard(Field("*...", "....", "...."), out MinesweeperBoard board);

        Click(board, MouseButton.Left, new Vector2I(3, 2));

        AssertThat(board.Field!.GetState(new Vector2I(3, 2))).IsEqual(MinesweeperField.CellState.Revealed);
    }

    // Released over another cell, or off the board to the left or below
    [TestCase(2, 1)]
    [TestCase(-1, 1)]
    [TestCase(1, 3)]
    public void DraggingOffTheCellCancelsTheClick(int releaseX, int releaseY)
    {
        using ISceneRunner runner = LoadBoard(Field("*...", "....", "...."), out MinesweeperBoard board);
        List<string> events = RecordEvents(board);

        Send(board, MouseButton.Left, true, new Vector2I(1, 1));
        Send(board, MouseButton.Left, false, new Vector2I(releaseX, releaseY));

        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows("####", "####", "####"));
        AssertThat(events).IsEmpty();
    }

    [TestCase]
    public void PressOffTheBoardIsNotFinishedOnACell()
    {
        using ISceneRunner runner = LoadBoard(Field("*...", "....", "...."), out MinesweeperBoard board);
        List<string> events = RecordEvents(board);

        Send(board, MouseButton.Left, true, new Vector2I(4, 1));
        Send(board, MouseButton.Left, false, new Vector2I(1, 1));

        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows("####", "####", "####"));
        AssertThat(events).IsEmpty();
    }

    // The flagged mine around (1,1)'s 1 lets the click chord, and the chord clears the board
    [TestCase]
    public void LeftClickOnARevealedNumberChords()
    {
        MinesweeperField field = Field("*...", "....", "....");
        using ISceneRunner runner = LoadBoard(field, out MinesweeperBoard board);
        field.Reveal(new Vector2I(1, 1));
        field.ToggleFlag(new Vector2I(0, 0));
        board.Refresh();
        List<string> events = RecordEvents(board);

        Click(board, MouseButton.Left, new Vector2I(1, 1));

        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows(
            "F100",
            "1100",
            "0000"));
        AssertThat(events).ContainsExactly("changed", "cleared");
    }

    // An ignored reveal (the flag on (3,1)) or chord (no flag around (1,1)'s 1) changes nothing, so nothing is reported
    [TestCase(3, 1)]
    [TestCase(1, 1)]
    public void IgnoredLeftClickReportsNothing(int x, int y)
    {
        MinesweeperField field = Field("*...", "....", "....");
        using ISceneRunner runner = LoadBoard(field, out MinesweeperBoard board);
        field.Reveal(new Vector2I(1, 1));
        field.ToggleFlag(new Vector2I(3, 1));
        board.Refresh();
        string before = Tiles(board, 4, 3);
        List<string> events = RecordEvents(board);

        Click(board, MouseButton.Left, new Vector2I(x, y));

        AssertThat(Tiles(board, 4, 3)).IsEqual(before);
        AssertThat(events).IsEmpty();
    }

    [TestCase]
    public void MineHitIsReportedAfterTheChange()
    {
        using ISceneRunner runner = LoadBoard(Field("....", "..*.", "...."), out MinesweeperBoard board);
        List<string> events = RecordEvents(board);

        Click(board, MouseButton.Left, new Vector2I(2, 1));

        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows(
            "####",
            "##X#",
            "####"));
        AssertThat(events).ContainsExactly("changed", "mine (2, 1)");
    }

    [TestCase]
    public void WinningRevealIsReportedAfterTheChange()
    {
        using ISceneRunner runner = LoadBoard(Field("*..", "...", "..."), out MinesweeperBoard board);
        List<string> events = RecordEvents(board);

        Click(board, MouseButton.Left, new Vector2I(2, 2));

        AssertThat(events).ContainsExactly("changed", "cleared");
    }

    // ---- Right clicks and other buttons ----

    [TestCase]
    public void RightPressTogglesAFlag()
    {
        using ISceneRunner runner = LoadBoard(Field("*...", "....", "...."), out MinesweeperBoard board);
        List<string> events = RecordEvents(board);

        Send(board, MouseButton.Right, true, new Vector2I(2, 1));
        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows("####", "##F#", "####"));

        Send(board, MouseButton.Right, true, new Vector2I(2, 1));
        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows("####", "####", "####"));
        AssertThat(events).ContainsExactly("changed", "changed");
    }

    // A revealed cell can't be flagged, and a press off the board has no cell to flag
    [TestCase(1, 1)]
    [TestCase(1, 3)]
    public void RightPressWithNothingToFlagReportsNothing(int x, int y)
    {
        MinesweeperField field = Field("*...", "....", "....");
        using ISceneRunner runner = LoadBoard(field, out MinesweeperBoard board);
        field.Reveal(new Vector2I(1, 1));
        board.Refresh();
        List<string> events = RecordEvents(board);

        Send(board, MouseButton.Right, true, new Vector2I(x, y));

        AssertThat(field.FlagCount).IsEqual(0);
        AssertThat(events).IsEmpty();
    }

    [TestCase(MouseButton.Right, false)]
    [TestCase(MouseButton.Middle, true)]
    [TestCase(MouseButton.Middle, false)]
    public void OtherButtonEdgesDoNothing(MouseButton button, bool pressed)
    {
        using ISceneRunner runner = LoadBoard(Field("*...", "....", "...."), out MinesweeperBoard board);
        List<string> events = RecordEvents(board);

        Send(board, button, pressed, new Vector2I(2, 1));

        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows("####", "####", "####"));
        AssertThat(events).IsEmpty();
    }

    // ---- Events the board doesn't act on ----

    // Any exception fails the case
    [TestCase]
    public void NonButtonEventsAreIgnored()
    {
        using ISceneRunner runner = LoadBoard(Field("*...", "....", "...."), out MinesweeperBoard board);
        List<string> events = RecordEvents(board);

        board._UnhandledInput(new InputEventMouseMotion { Position = At(board, new Vector2I(1, 1)) });
        board._UnhandledInput(new InputEventKey { Keycode = Key.Space, Pressed = true });

        AssertThat(events).IsEmpty();
    }

    // Any exception fails the case
    [TestCase]
    public void BoardWithoutAFieldIgnoresClicks()
    {
        using ISceneRunner runner = LoadBoard(null, out MinesweeperBoard board);

        Click(board, MouseButton.Left, new Vector2I(1, 1));
        Send(board, MouseButton.Right, true, new Vector2I(1, 1));

        AssertThat(board.GetUsedCells().Count).IsEqual(0);
    }

    [TestCase]
    public void DisabledInputIgnoresClicks()
    {
        using ISceneRunner runner = LoadBoard(Field("*...", "....", "...."), out MinesweeperBoard board);
        List<string> events = RecordEvents(board);
        board.InputEnabled = false;

        Click(board, MouseButton.Left, new Vector2I(1, 1));
        Send(board, MouseButton.Right, true, new Vector2I(2, 1));

        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows("####", "####", "####"));
        AssertThat(events).IsEmpty();
    }

    // Input comes back on before the release, so only the dropped press can stop the reveal
    [TestCase]
    public void DisablingInputDropsAPendingPress()
    {
        using ISceneRunner runner = LoadBoard(Field("*...", "....", "...."), out MinesweeperBoard board);
        List<string> events = RecordEvents(board);

        Send(board, MouseButton.Left, true, new Vector2I(1, 1));
        board.InputEnabled = false;
        board.InputEnabled = true;
        Send(board, MouseButton.Left, false, new Vector2I(1, 1));

        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows("####", "####", "####"));
        AssertThat(events).IsEmpty();
    }

    // The press belonged to the old field, so releasing over the same cell of the new one does nothing
    [TestCase]
    public void BindingDropsAPendingPress()
    {
        using ISceneRunner runner = LoadBoard(Field("*...", "....", "...."), out MinesweeperBoard board);

        Send(board, MouseButton.Left, true, new Vector2I(1, 1));
        board.Bind(Field("*...", "....", "...."));
        List<string> events = RecordEvents(board);
        Send(board, MouseButton.Left, false, new Vector2I(1, 1));

        AssertThat(Tiles(board, 4, 3)).IsEqual(Rows("####", "####", "####"));
        AssertThat(events).IsEmpty();
    }

    // Board with the hand-built TileSet, out of the tree
    private static MinesweeperBoard BuildBoard() => AutoFree(new MinesweeperBoard { TileSet = BuildTileSet() })!;

    // The board (bound to "field", if any) at BoardOffset under a wrapper at the origin, in a live tree
    private static ISceneRunner LoadBoard(MinesweeperField? field, out MinesweeperBoard board)
    {
        var wrapper = new Node2D();
        board = new MinesweeperBoard { TileSet = BuildTileSet(), Position = BoardOffset };
        wrapper.AddChild(board);
        if (field != null) { board.Bind(field); }
        return ISceneRunner.Load(wrapper, true, true);
    }

    private static TileSet BuildTileSet()
    {
        var source = new TileSetAtlasSource
        {
            Texture = new PlaceholderTexture2D { Size = new Vector2(AtlasColumns * TileSize.X, TileSize.Y) },
            TextureRegionSize = TileSize
        };
        for (int x = 0; x < AtlasColumns; x++) { source.CreateTile(new Vector2I(x, 0)); }
        var tileSet = new TileSet { TileSize = TileSize };
        tileSet.AddSource(source, 0);
        return tileSet;
    }

    // Centre of "cell" in viewport coordinates, worked out from the tile size by hand
    private static Vector2 At(MinesweeperBoard board, Vector2I cell)
        => board.GetGlobalTransformWithCanvas() * new Vector2((cell.X + 0.5f) * TileSize.X, (cell.Y + 0.5f) * TileSize.Y);

    private static void Send(MinesweeperBoard board, MouseButton button, bool pressed, Vector2I cell)
    {
        Vector2 position = At(board, cell);
        board._UnhandledInput(new InputEventMouseButton { ButtonIndex = button, Pressed = pressed, Position = position, GlobalPosition = position });
    }

    private static void Click(MinesweeperBoard board, MouseButton button, Vector2I cell)
    {
        Send(board, button, true, cell);
        Send(board, button, false, cell);
    }

    // Every board event in the order it fires
    private static List<string> RecordEvents(MinesweeperBoard board)
    {
        var events = new List<string>();
        board.FieldChanged += () => events.Add("changed");
        board.MineHit += cell => events.Add($"mine {cell}");
        board.Cleared += () => events.Add("cleared");
        return events;
    }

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

    // The drawn tiles over width x height cells: '#' hidden, 'F' flag, 'M' mine, 'X' exploded, '0'..'8' a revealed
    // count, '.' no tile, '?' a tile from another source or outside the atlas row
    private static string Tiles(MinesweeperBoard board, int width, int height)
    {
        var rows = new string[height];
        for (int y = 0; y < height; y++)
        {
            var row = new char[width];
            for (int x = 0; x < width; x++)
            {
                var cell = new Vector2I(x, y);
                int source = board.GetCellSourceId(cell);
                Vector2I atlas = board.GetCellAtlasCoords(cell);
                row[x] = source == -1 ? '.'
                    : source != 0 || atlas.Y != 0 ? '?'
                    : atlas.X switch
                    {
                        0 => '#',
                        1 => 'F',
                        2 => 'M',
                        3 => 'X',
                        >= 4 and <= 12 => (char)('0' + atlas.X - 4),
                        _ => '?'
                    };
            }
            rows[y] = new string(row);
        }
        return string.Join("\n", rows);
    }
}
