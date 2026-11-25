using Godot;
using GdUnit4;
using static GdUnit4.Assertions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

// Level-content invariants checked on every layout the real game can play: the shell's catalog entries plus its
// authored Stage, read from the scenes themselves, so a new layout is covered without editing this suite
// Each layout plays through the real shell (LayoutOverride + Setup), loaded in a live tree for its real _Ready()s
// Each case collects "<layout>: <reason>" for every failing layout and asserts the list is empty, so one broken
// layout doesn't hide the others
// Ground is read per cell: a cell is solid when its tile has a collision polygon on physics layer 0. One-way
// polygons let the player through from below, so they count as open for the sealed boundary (the outer shell must
// be fully solid tiles) but as a surface to stand on beneath the Goal
[TestSuite]
[RequireGodotRuntime]
public class PlatformerLayoutContentTesting
{
    private const string ScenePath = "res://assets/scenes/distractions/platformer/platformer.tscn";
    // Frame budgets - generous, a budget running out reads as the failure it guards against
    private const int SpawnSettleFrames = 30;
    private const int MaxSettleFrames = 90;
    private const int MaxJumpFrames = 120;

    // Flags this run as input/timing-sensitive (see InputSensitiveNotice) - fires once per test
    // process, from whichever sensitive suite runs first
    [Before]
    public void AnnounceInputSensitivity() => InputSensitiveNotice.AnnounceOnce(nameof(PlatformerLayoutContentTesting));

    // The reach case presses JumpKey on the global Input singleton; a failure mid-case could leave it pressed
    [AfterTest]
    public void Teardown()
    {
        Input.ActionRelease("JumpKey");
    }

    // Covers the layout files themselves: a root that is a PlatformerLayout, the children Setup() needs and camera
    // limits that enclose the spawn and the Goal (PlatformerLayout.Validate)
    [TestCase]
    public void EveryLayoutSetsUp()
    {
        var failures = new List<string>();
        foreach (PackedScene layout in PlayableLayouts())
        {
            Platformer platformer = InstantiateShell(layout);
            try { platformer.Setup(1); }
            catch (Exception exception) { failures.Add($"{layout.ResourcePath}: {exception.Message}"); }
            finally { platformer.Free(); }
        }

        AssertNoFailures(failures);
    }

    // Soft-lock guard: the player must be standing on solid ground at spawn, not falling or embedded in geometry
    [TestCase]
    public async Task PlayerSpawnsAboveSolidGround()
    {
        var failures = new List<string>();
        await ForEachLoadedLayout(async (layout, stage, runner) =>
        {
            Player player = stage.GetNode<Player>("Player");
            Vector2 spawn = player.Position;
            await runner.SimulateFrames(SpawnSettleFrames);
            if (!player.IsOnFloor()) { failures.Add($"{layout}: the Player isn't on the floor {SpawnSettleFrames} frames after spawning at {spawn}"); }
        });

        AssertNoFailures(failures);
    }

    // Authoring rule: the Goal is within one held jump of the platform beneath it. The player is placed on that
    // platform, straight under the Goal, and holds JumpKey through the apex; the real Goal must report Reached, so
    // the real shapes decide. Says nothing about getting to that platform (full connectivity is deferred)
    [TestCase]
    public async Task GoalIsReachableByAHeldJumpFromThePlatformBeneathIt()
    {
        var failures = new List<string>();
        await ForEachLoadedLayout(async (layout, stage, runner) =>
        {
            TileMapLayer ground = stage.GetNode<TileMapLayer>("Ground");
            Player player = stage.GetNode<Player>("Player");
            Goal goal = stage.GetNode<Goal>("Goal");
            Camera2D camera = player.GetNode<Camera2D>("MainCamera");
            if (GroundProblem(ground) is string problem) { failures.Add($"{layout}: {problem}"); return; }

            Vector2I goalCell = CellAt(ground, goal.GlobalPosition);
            if (IsSolid(ground, goalCell)) { failures.Add($"{layout}: the Goal sits in solid cell {goalCell}"); return; }
            int lowestRow = CellAt(ground, new Vector2(camera.LimitLeft, camera.LimitBottom - 0.5f)).Y;
            int row = goalCell.Y;
            while (row <= lowestRow && !IsStandable(ground, new Vector2I(goalCell.X, row))) { row++; }
            if (row > lowestRow) { failures.Add($"{layout}: no platform beneath the Goal within the camera limits"); return; }

            // Rest the player's shape just above the platform's top edge
            float tileHeight = ground.TileSet.TileSize.Y;
            float platformTop = ground.ToGlobal(ground.MapToLocal(new Vector2I(goalCell.X, row))).Y - tileHeight / 2f;
            CollisionShape2D shape = player.GetChildren().OfType<CollisionShape2D>().First();
            float shapeBottom = shape.Position.Y + shape.Shape.GetRect().End.Y;
            player.GlobalPosition = new Vector2(goal.GlobalPosition.X, platformTop - shapeBottom - 1f);
            player.Velocity = Vector2.Zero;

            bool reached = false;
            goal.Reached += () => { reached = true; };
            for (int i = 0; i < MaxSettleFrames && !reached && !player.IsOnFloor(); i++) { await runner.SimulateFrames(1); }
            if (!reached && !player.IsOnFloor()) { failures.Add($"{layout}: the Player found no floor at the platform beneath the Goal"); return; }

            // A simulated event, not Input.ActionPress, which only counts as just pressed until the next frame begins
            // The previous layout's press was released, so this one registers as just pressed
            runner.SimulateActionPress("JumpKey");
            bool rising = false;
            for (int i = 0; i < MaxJumpFrames && !reached; i++)
            {
                await runner.SimulateFrames(1);
                if (player.Velocity.Y < 0) { rising = true; }
                else if (rising) { break; }
            }
            Input.ActionRelease("JumpKey");

            if (!reached) { failures.Add($"{layout}: a held jump from the platform beneath the Goal (top at y {platformTop}) doesn't reach it"); }
        });

        AssertNoFailures(failures);
    }

    // There's no respawn, so a gap that lets the player leave the camera limits is a softlock. Flood-fills the open
    // cells reachable from the spawn (4-connected, so corner-touching tiles seal) and fails at the first open cell
    // lying wholly outside the limits
    [TestCase]
    public async Task BoundaryIsSealed()
    {
        var failures = new List<string>();
        await ForEachLoadedLayout((layout, stage, _) =>
        {
            OpenRegion region = FillFromSpawn(stage);
            if (region.Problem != null) { failures.Add($"{layout}: {region.Problem}"); }
            else if (region.EscapeCell is Vector2I escape) { failures.Add($"{layout}: the playspace leaks out of the camera limits at cell {escape}"); }
            return Task.CompletedTask;
        });

        AssertNoFailures(failures);
    }

    // The Goal must be in open space connected to the spawn: not inside a wall, not in a sealed-off pocket. A cheap
    // necessary condition, not jump reachability
    [TestCase]
    public async Task GoalSharesTheSpawnsOpenRegion()
    {
        var failures = new List<string>();
        await ForEachLoadedLayout((layout, stage, _) =>
        {
            OpenRegion region = FillFromSpawn(stage);
            // BoundaryIsSealed reports a region that couldn't be filled
            if (region.Problem != null) { return Task.CompletedTask; }

            TileMapLayer ground = stage.GetNode<TileMapLayer>("Ground");
            Vector2I goalCell = CellAt(ground, stage.GetNode<Node2D>("Goal").GlobalPosition);
            if (!region.Cells.Contains(goalCell)) { failures.Add($"{layout}: the Goal's cell {goalCell} isn't in the open space connected to the spawn"); }
            return Task.CompletedTask;
        });

        AssertNoFailures(failures);
    }

    // The roll checks every entry whatever the difficulty, so one pick checks the whole saved catalog: an empty slot,
    // an entry with no layout or an inverted band. PlayableLayouts() skips such entries and the behaviour suite clears
    // the catalog, so nothing else would notice. The catalog itself is optional (none means the authored Stage)
    [TestCase]
    public void SavedCatalogIsWellFormed()
    {
        Platformer platformer = GD.Load<PackedScene>(ScenePath).Instantiate<Platformer>();
        var catalog = platformer.Get("_layoutCatalog").As<PlatformerLayoutCatalog>();
        platformer.Free();
        if (catalog == null) { return; }

        string? failure = null;
        try { catalog.Pick(1); }
        catch (Exception exception) { failure = exception.Message; }

        AssertThat(failure).IsNull();
    }

    // LayoutOverride is for tests and playtesting only: saved in the shell, the real game would always play that layout
    [TestCase]
    public void SavedShellHasNoLayoutOverride()
    {
        Platformer platformer = AutoFree(GD.Load<PackedScene>(ScenePath).Instantiate<Platformer>())!;

        AssertThat(platformer.LayoutOverride)
            .OverrideFailureMessage($"platformer.tscn is saved with LayoutOverride = '{platformer.LayoutOverride?.ResourcePath}'; clear it")
            .IsNull();
    }

    // A plain IsEmpty() only reports the list's size; this lists every "<layout>: <reason>" in the failure
    private static void AssertNoFailures(List<string> failures)
    {
        AssertThat(failures)
            .OverrideFailureMessage($"{failures.Count} layout failure(s):\n{string.Join("\n", failures)}")
            .IsEmpty();
    }

    // The catalog's layouts plus the authored Stage's scene, each once, as the shell is saved
    private static List<PackedScene> PlayableLayouts()
    {
        Platformer platformer = GD.Load<PackedScene>(ScenePath).Instantiate<Platformer>();
        var paths = new List<string> { platformer.GetNode("Stage").SceneFilePath };
        var catalog = platformer.Get("_layoutCatalog").As<PlatformerLayoutCatalog>();
        platformer.Free();
        if (catalog != null)
        {
            paths.AddRange(catalog.Entries.Where(entry => entry?.Layout != null).Select(entry => entry.Layout!.ResourcePath));
        }
        return paths.Distinct().Select(path => GD.Load<PackedScene>(path)).ToList();
    }

    // The real shell forced to "layout" (overriding whatever the scene has saved)
    private static Platformer InstantiateShell(PackedScene layout)
    {
        Platformer platformer = GD.Load<PackedScene>(ScenePath).Instantiate<Platformer>();
        platformer.LayoutOverride = layout;
        return platformer;
    }

    // Sets each playable layout up, loads it in a live tree and hands its Stage to "check"
    // A layout that fails to set up is skipped here: EveryLayoutSetsUp reports it
    private static async Task ForEachLoadedLayout(Func<string, Node, ISceneRunner, Task> check)
    {
        foreach (PackedScene layout in PlayableLayouts())
        {
            Platformer platformer = InstantiateShell(layout);
            try { platformer.Setup(1); }
            catch (Exception)
            {
                platformer.Free();
                continue;
            }
            using ISceneRunner runner = ISceneRunner.Load(platformer, true, true);
            await check(layout.ResourcePath, platformer.GetNode("Stage"), runner);
        }
    }

    // The open cells reachable from the spawn within the camera limits, the first open cell found wholly outside
    // them (if any), or why the fill couldn't run
    private readonly record struct OpenRegion(HashSet<Vector2I> Cells, Vector2I? EscapeCell, string? Problem);

    private static OpenRegion FillFromSpawn(Node stage)
    {
        var cells = new HashSet<Vector2I>();
        TileMapLayer ground = stage.GetNode<TileMapLayer>("Ground");
        if (GroundProblem(ground) is string problem) { return new OpenRegion(cells, null, problem); }

        Node2D player = stage.GetNode<Node2D>("Player");
        Camera2D camera = player.GetNode<Camera2D>("MainCamera");
        // Cells overlapping the limits at all count as inside; the limits are in the Stage's (global) space
        Vector2I min = CellAt(ground, new Vector2(camera.LimitLeft, camera.LimitTop));
        Vector2I max = CellAt(ground, new Vector2(camera.LimitRight - 0.5f, camera.LimitBottom - 0.5f));

        Vector2I spawn = CellAt(ground, player.GlobalPosition);
        if (IsSolid(ground, spawn)) { return new OpenRegion(cells, null, $"the Player's spawn cell {spawn} is solid"); }

        Vector2I[] directions = { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down };
        var frontier = new Queue<Vector2I>();
        frontier.Enqueue(spawn);
        cells.Add(spawn);
        while (frontier.Count > 0)
        {
            Vector2I cell = frontier.Dequeue();
            foreach (Vector2I direction in directions)
            {
                Vector2I next = cell + direction;
                if (cells.Contains(next) || IsSolid(ground, next)) { continue; }
                bool inside = next.X >= min.X && next.X <= max.X && next.Y >= min.Y && next.Y <= max.Y;
                if (!inside) { return new OpenRegion(cells, next, null); }
                cells.Add(next);
                frontier.Enqueue(next);
            }
        }
        return new OpenRegion(cells, null, null);
    }

    // Why the Ground can't be read per cell, or null
    private static string? GroundProblem(TileMapLayer ground)
    {
        if (ground.TileSet == null) { return "Ground has no TileSet"; }
        if (ground.TileSet.GetPhysicsLayersCount() == 0) { return "Ground's TileSet has no physics layer"; }
        return null;
    }

    private static Vector2I CellAt(TileMapLayer ground, Vector2 globalPosition) => ground.LocalToMap(ground.ToLocal(globalPosition));

    // Blocks movement from every side: a collision polygon that isn't one-way
    private static bool IsSolid(TileMapLayer ground, Vector2I cell)
    {
        TileData? data = ground.GetCellTileData(cell);
        if (data == null) { return false; }
        for (int polygon = 0; polygon < data.GetCollisionPolygonsCount(0); polygon++)
        {
            if (!data.IsCollisionPolygonOneWay(0, polygon)) { return true; }
        }
        return false;
    }

    // Holds the player from above: any collision polygon, one-way included
    private static bool IsStandable(TileMapLayer ground, Vector2I cell)
    {
        TileData? data = ground.GetCellTileData(cell);
        return data != null && data.GetCollisionPolygonsCount(0) > 0;
    }
}
