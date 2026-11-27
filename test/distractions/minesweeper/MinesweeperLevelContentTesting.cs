using Godot;
using GdUnit4;
using static GdUnit4.Assertions;
using System;
using System.Collections.Generic;
using System.Linq;

// Level-content checks on every board the real game can play: the saved catalog's levels plus the fallback (catalog
// cleared), read from the shell itself, so a new level is covered without editing this suite. Also the scene-wide
// content every board relies on: the TileSet, the window before Setup(), and nothing over the board taking clicks
// Each level plays through the real shell (LevelOverride + Setup), loaded in a live tree. Each case collects
// "<level>: <reason>" for every failing level and asserts the list is empty, so one broken level doesn't hide the
// others. No frames are simulated
[TestSuite]
[RequireGodotRuntime]
public class MinesweeperLevelContentTesting
{
    private const string ScenePath = "res://assets/scenes/distractions/minesweeper/minesweeper.tscn";
    private const string FallbackLabel = "fallback (no level)";

    // Covers each level's own values (Validate) and the board it builds: its size, and its MinMines (an override has
    // no band to scale across)
    [TestCase]
    public void EveryLevelSetsUp()
    {
        var failures = new List<string>();
        ForEachLoadedLevel(failures, (label, level, minesweeper) =>
        {
            MinesweeperField? field = minesweeper.GetNode<MinesweeperBoard>("Stage/Board").Field;
            if (field == null) { failures.Add($"{label}: no field bound to the board"); return; }
            (int width, int height, int mines) = level == null
                ? (minesweeper.Get("_fallbackWidth").AsInt32(), minesweeper.Get("_fallbackHeight").AsInt32(), minesweeper.Get("_fallbackMines").AsInt32())
                : (level.Width, level.Height, level.MinMines);
            if (field.Width != width || field.Height != height || field.MineCount != mines)
            {
                failures.Add($"{label}: board is {field.Width}x{field.Height} with {field.MineCount} mines, expected {width}x{height} with {mines}");
            }
        });

        AssertNoFailures(failures);
    }

    // The window is sized to the board, so a large board must still fit the screen it pops up over
    [TestCase]
    public void EveryLevelsWindowFitsTheScreen()
    {
        var screen = new Vector2I(
            ProjectSettings.GetSetting("display/window/size/viewport_width").AsInt32(),
            ProjectSettings.GetSetting("display/window/size/viewport_height").AsInt32());
        var failures = new List<string>();
        ForEachLoadedLevel(failures, (label, _, minesweeper) =>
        {
            Vector2I window = minesweeper.ViewportSize;
            if (window.X > screen.X || window.Y > screen.Y) { failures.Add($"{label}: window {window} doesn't fit the {screen} screen"); }
        });

        AssertNoFailures(failures);
    }

    // The board reads its clicks in _UnhandledInput, after the GUI stage, so a Control over the board that doesn't
    // ignore the mouse takes every click first. Rects that only touch (the counter strip above) don't overlap
    [TestCase]
    public void NothingOverTheBoardTakesClicks()
    {
        var failures = new List<string>();
        ForEachLoadedLevel(failures, (label, _, minesweeper) =>
        {
            MinesweeperBoard board = minesweeper.GetNode<MinesweeperBoard>("Stage/Board");
            var boardRect = new Rect2(board.GlobalPosition, board.BoardPixelSize);
            foreach (Control control in Descendants(minesweeper).OfType<Control>())
            {
                if (control.MouseFilter != Control.MouseFilterEnum.Ignore && control.GetGlobalRect().Intersects(boardRect))
                {
                    failures.Add($"{label}: {minesweeper.GetPathTo(control)} lies over the board with mouse_filter {control.MouseFilter}");
                }
            }
        });

        AssertNoFailures(failures);
    }

    // Before Setup() the window assumes 16 px tiles; the saved TileSet must agree, or the size the window reports
    // before Setup() differs from the one it gets
    [TestCase]
    public void WindowBeforeSetupMatchesTheFallbackBoard()
    {
        Minesweeper minesweeper = AutoFree(GD.Load<PackedScene>(ScenePath).Instantiate<Minesweeper>())!;
        minesweeper.Set("_levelCatalog", new Variant());
        minesweeper.LevelOverride = null;
        Vector2I before = minesweeper.ViewportSize;

        minesweeper.Setup(1);

        AssertThat(minesweeper.ViewportSize).IsEqual(before);
    }

    // Every tile the board draws: hidden, flag, mine, exploded, then revealed 0..8, in row 0 of its atlas source
    [TestCase]
    public void SavedTileSetHoldsEveryTileTheBoardDraws()
    {
        MinesweeperBoard board = AutoFree(GD.Load<PackedScene>(ScenePath).Instantiate<Minesweeper>())!.GetNode<MinesweeperBoard>("Stage/Board");
        int sourceId = board.Get("_atlasSourceId").AsInt32();
        AssertThat(board.TileSet).IsNotNull();
        AssertThat(board.TileSet.HasSource(sourceId)).IsTrue();

        var source = (TileSetAtlasSource)board.TileSet.GetSource(sourceId);
        List<int> missing = Enumerable.Range(0, 13).Where(x => !source.HasTile(new Vector2I(x, 0))).ToList();

        AssertThat(missing)
            .OverrideFailureMessage($"atlas source {sourceId} has no tile at x = {string.Join(", ", missing)} in row 0")
            .IsEmpty();
    }

    // The roll checks every entry whatever the difficulty, so one pick checks the whole saved catalog: an empty slot,
    // an entry with no level or an inverted band. The catalog itself is optional (none means the fallback)
    [TestCase]
    public void SavedCatalogIsWellFormed()
    {
        MinesweeperLevelCatalog? catalog = SavedCatalog();
        if (catalog == null) { return; }

        string? failure = null;
        try { catalog.PickEntry(1); }
        catch (Exception exception) { failure = exception.Message; }

        AssertThat(failure).IsNull();
    }

    // LevelOverride is for tests and playtesting only: saved in the shell, the real game would always play that level
    [TestCase]
    public void SavedShellHasNoLevelOverride()
    {
        Minesweeper minesweeper = AutoFree(GD.Load<PackedScene>(ScenePath).Instantiate<Minesweeper>())!;

        AssertThat(minesweeper.LevelOverride)
            .OverrideFailureMessage($"minesweeper.tscn is saved with LevelOverride = '{minesweeper.LevelOverride?.ResourcePath}'; clear it")
            .IsNull();
    }

    // A plain IsEmpty() only reports the list's size; this lists every "<level>: <reason>" in the failure
    private static void AssertNoFailures(List<string> failures)
    {
        AssertThat(failures)
            .OverrideFailureMessage($"{failures.Count} level failure(s):\n{string.Join("\n", failures)}")
            .IsEmpty();
    }

    private static MinesweeperLevelCatalog? SavedCatalog()
    {
        Minesweeper minesweeper = GD.Load<PackedScene>(ScenePath).Instantiate<Minesweeper>();
        var catalog = minesweeper.Get("_levelCatalog").As<MinesweeperLevelCatalog>();
        minesweeper.Free();
        return catalog;
    }

    // The saved catalog's levels, each once, plus null for the fallback
    private static List<MinesweeperLevel?> PlayableLevels()
    {
        var levels = new List<MinesweeperLevel?> { null };
        MinesweeperLevelCatalog? catalog = SavedCatalog();
        if (catalog != null)
        {
            levels.AddRange(catalog.Entries.Where(entry => entry?.Level != null).Select(entry => entry.Level).Distinct());
        }
        return levels;
    }

    // Sets each playable level up through the real shell, loads it in a live tree and hands it to "check" (with the
    // level, null for the fallback). A level whose Setup() fails is reported here and skipped
    private static void ForEachLoadedLevel(List<string> failures, Action<string, MinesweeperLevel?, Minesweeper> check)
    {
        foreach (MinesweeperLevel? level in PlayableLevels())
        {
            string label = level == null ? FallbackLabel : level.ResourcePath;
            Minesweeper minesweeper = GD.Load<PackedScene>(ScenePath).Instantiate<Minesweeper>();
            if (level == null) { minesweeper.Set("_levelCatalog", new Variant()); }
            minesweeper.LevelOverride = level;
            try { minesweeper.Setup(1); }
            catch (Exception exception)
            {
                failures.Add($"{label}: {exception.Message}");
                minesweeper.Free();
                continue;
            }
            using ISceneRunner runner = ISceneRunner.Load(minesweeper, true, true);
            check(label, level, minesweeper);
        }
    }

    private static IEnumerable<Node> Descendants(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            yield return child;
            foreach (Node descendant in Descendants(child)) { yield return descendant; }
        }
    }
}
