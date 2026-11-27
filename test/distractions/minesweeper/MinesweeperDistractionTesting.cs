using Godot;
using GdUnit4;

// TestSuite for testing of the Minesweeper class against the Distraction contract
[TestSuite]
[RequireGodotRuntime]
public class MinesweeperDistractionTesting : DistractionTesting
{
    protected override Distraction CreateDistraction()
    {
        // Barebones stand-in tree matching only what Setup() requires (Stage, and Stage/Board with a TileSet holding
        // the tiles it draws) - not the full production scene. No catalog, so Setup() plays the fallback board
        var minesweeper = new Minesweeper();
        var stage = new Node2D { Name = "Stage" };
        minesweeper.AddChild(stage);
        stage.AddChild(new MinesweeperBoard { Name = "Board", TileSet = BuildTileSet() });
        return minesweeper;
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

    [TestCase]
    public override void VictoryInvoked() { base.VictoryInvoked(); }

    [TestCase]
    public override void NonZeroExpectedViewport() { base.NonZeroExpectedViewport(); }

    [TestCase]
    public override void SetupAssignsDifficulty() { base.SetupAssignsDifficulty(); }

    [TestCase]
    public override void VictoryDoesNotThrowWhenOnVictoryUnset() { base.VictoryDoesNotThrowWhenOnVictoryUnset(); }

    // 16x16 tiles in one row: hidden, flag, mine, exploded, then revealed 0..8
    private static TileSet BuildTileSet()
    {
        var source = new TileSetAtlasSource
        {
            Texture = new PlaceholderTexture2D { Size = new Vector2(13 * 16, 16) },
            TextureRegionSize = new Vector2I(16, 16)
        };
        for (int x = 0; x < 13; x++) { source.CreateTile(new Vector2I(x, 0)); }
        var tileSet = new TileSet { TileSize = new Vector2I(16, 16) };
        tileSet.AddSource(source, 0);
        return tileSet;
    }
}
