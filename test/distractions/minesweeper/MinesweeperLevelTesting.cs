using GdUnit4;
using static GdUnit4.Assertions;
using System;

// Component suite for MinesweeperLevel: its validation and the mine count it gives across a difficulty band
// Levels are in-memory with chosen values (never a saved preset, whose values are WIP content)
[TestSuite]
[RequireGodotRuntime]
public class MinesweeperLevelTesting
{
    [TestCase]
    public void DefaultLevelIsValid()
    {
        // Any exception fails the case
        new MinesweeperLevel().Validate();
    }

    // Every value on its valid boundary at once: the smallest board, one mine, and one safe cell left at the most mines
    [TestCase]
    public void BoundaryValuesAreValid()
    {
        var level = new MinesweeperLevel { Width = 2, Height = 2, MinMines = 1, MaxMines = 3 };

        // Any exception fails the case
        level.Validate();
    }

    // One row per guard, each just past its boundary; every other value stays valid (a 4x3 board, 2 to 5 mines)
    [TestCase("Width", 1, "Width 1 must be at least 2")]
    [TestCase("Height", 1, "Height 1 must be at least 2")]
    [TestCase("MinMines", 0, "MinMines 0 must be at least 1")]
    [TestCase("MinMines", 6, "MinMines 6 is above MaxMines 5")]
    [TestCase("MaxMines", 12, "MaxMines 12 leaves no safe cell on a 4x3 board (at most 11)")]
    public void MisAuthoredLevelThrows(string property, int value, string reason)
    {
        MinesweeperLevel level = ValidLevel();
        level.ResourceName = "fixture_level";
        switch (property)
        {
            case "Width": level.Width = value; break;
            case "Height": level.Height = value; break;
            case "MinMines": level.MinMines = value; break;
            case "MaxMines": level.MaxMines = value; break;
            default: throw new ArgumentException($"Unknown property '{property}'");
        }

        AssertThrown(() => level.Validate())
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage($"MinesweeperLevel 'fixture_level': {reason}");
    }

    // A saved level is named by its file (which is what a designer needs to find it); an in-memory one by its name
    [TestCase(false)]
    [TestCase(true)]
    public void LevelIsNamedByPathElseByName(bool withPath)
    {
        const string path = "res://test/fixtures/minesweeper_level.tres";
        MinesweeperLevel level = ValidLevel();
        level.ResourceName = "fixture_level";
        if (withPath) { level.TakeOverPath(path); }
        level.Width = 1;

        AssertThrown(() => level.Validate())
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage($"MinesweeperLevel '{(withPath ? path : "fixture_level")}': Width 1 must be at least 2");
    }

    // 10 to 16 mines over the band 1..4: 2 mines per difficulty step, clamped outside the band
    [TestCase(-3, 10)]
    [TestCase(0, 10)]
    [TestCase(1, 10)]
    [TestCase(2, 12)]
    [TestCase(3, 14)]
    [TestCase(4, 16)]
    [TestCase(5, 16)]
    [TestCase(9, 16)]
    public void MinesFollowTheDifficultyAcrossTheBand(int difficulty, int expected)
    {
        var level = new MinesweeperLevel { Width = 9, Height = 9, MinMines = 10, MaxMines = 16 };

        AssertThat(level.MinesFor(difficulty, 1, 4)).IsEqual(expected);
    }

    // Halfway through 10 to 11 is 10.5: rounded away from zero it's 11, where banker's rounding would give 10
    [TestCase]
    public void HalfwayMineCountRoundsUp()
    {
        var level = new MinesweeperLevel { Width = 9, Height = 9, MinMines = 10, MaxMines = 11 };

        AssertThat(level.MinesFor(2, 1, 3)).IsEqual(11);
    }

    // A band with no width has nothing to scale across (and an inverted one is the catalog's to reject)
    [TestCase(3, 3)]
    [TestCase(5, 3)]
    public void BandWithoutWidthGivesMinMines(int bandMin, int bandMax)
    {
        var level = new MinesweeperLevel { Width = 9, Height = 9, MinMines = 10, MaxMines = 16 };

        AssertThat(level.MinesFor(bandMax, bandMin, bandMax)).IsEqual(10);
        AssertThat(level.MinesFor(bandMin, bandMin, bandMax)).IsEqual(10);
    }

    private static MinesweeperLevel ValidLevel() => new() { Width = 4, Height = 3, MinMines = 2, MaxMines = 5 };
}
