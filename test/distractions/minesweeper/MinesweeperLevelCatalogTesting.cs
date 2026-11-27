using GdUnit4;
using static GdUnit4.Assertions;
using System;

// Component suite for MinesweeperLevelCatalog and MinesweeperLevelEntry: the catalog's own payload check, what it
// hands back from the shared roll (the roll itself is DifficultyBandsTesting's), and the entry's band-driven mine count
// The catalogs are in-memory, so their ResourcePath is empty
[TestSuite]
[RequireGodotRuntime]
public class MinesweeperLevelCatalogTesting
{
    private const string Owner = "MinesweeperLevelCatalog ''";

    // The whole entry comes back, not just its level, because the entry's band sets the mine count
    [TestCase]
    public void PickEntryReturnsTheEntry()
    {
        MinesweeperLevelEntry entry = Entry(new MinesweeperLevel(), 1, 3);
        var catalog = new MinesweeperLevelCatalog();
        catalog.Entries.Add(entry);

        AssertThat(catalog.PickEntry(2)).IsSame(entry);
    }

    [TestCase]
    public void EmptyCatalogPicksNothing()
    {
        AssertThat(new MinesweeperLevelCatalog().PickEntry(1)).IsNull();
    }

    // The broken entry is the second one, so a hardcoded index can't pass
    [TestCase]
    public void EntryWithoutLevelThrows()
    {
        var catalog = new MinesweeperLevelCatalog();
        catalog.Entries.Add(Entry(new MinesweeperLevel(), 1, 1));
        catalog.Entries.Add(Entry(null, 1, 1));

        AssertThrown(() => catalog.PickEntry(1))
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage($"{Owner}: entry 1 has no Level");
    }

    // The payload check skips empty slots and leaves them to the shared roll, which reports them by index
    // instead of the payload check dereferencing them
    [TestCase]
    public void EmptySlotIsReportedAsEmpty()
    {
        var catalog = new MinesweeperLevelCatalog();
        catalog.Entries.Add(null!);

        AssertThrown(() => catalog.PickEntry(1))
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage($"{Owner}: entry 0 is empty");
    }

    // 18 to 26 mines over the entry's band 3..5; outside it the count clamps
    [TestCase(1, 18)]
    [TestCase(3, 18)]
    [TestCase(4, 22)]
    [TestCase(5, 26)]
    [TestCase(7, 26)]
    public void EntryScalesItsLevelAcrossItsOwnBand(int difficulty, int expected)
    {
        var level = new MinesweeperLevel { Width = 12, Height = 12, MinMines = 18, MaxMines = 26 };

        AssertThat(Entry(level, 3, 5).MinesFor(difficulty)).IsEqual(expected);
    }

    [TestCase]
    public void EntryWithoutLevelGivesNoMines()
    {
        AssertThat(Entry(null, 1, 3).MinesFor(2)).IsEqual(0);
    }

    private static MinesweeperLevelEntry Entry(MinesweeperLevel? level, int min, int max)
        => new() { Level = level, MinDifficulty = min, MaxDifficulty = max };
}
