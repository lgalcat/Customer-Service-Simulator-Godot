using Godot;
using GdUnit4;
using static GdUnit4.Assertions;
using System;

// Suite for Platformer.Setup(): choosing the layout (LayoutOverride, else a catalog roll, else the authored Stage),
// swapping it in, and the guards on what it finds. Split from PlatformerBehaviourTesting as a cohesive sub-area
// Everything is hand-built and never enters a tree, as Setup() runs before tree entry
// Layouts are packed in memory and given a made-up res:// path: UseLayout recognises "the authored Stage already is
// this layout" by comparing the Stage's SceneFilePath with the layout's ResourcePath, so two pathless scenes would
// always look like the same layout
[TestSuite]
[RequireGodotRuntime]
public class PlatformerSetupTesting
{
    private const string LayoutAPath = "res://test/fixtures/platformer_layout_a.tscn";
    private const string LayoutBPath = "res://test/fixtures/platformer_layout_b.tscn";
    private const string NotALayoutPath = "res://test/fixtures/not_a_platformer_layout.tscn";

    [TestCase]
    public void LayoutOverrideWinsOverTheCatalog()
    {
        Platformer shell = BuildShell(BuildLayout());
        shell.Set("_layoutCatalog", Catalog((PackLayout(LayoutBPath), 1, 1)));
        shell.LayoutOverride = PackLayout(LayoutAPath);

        shell.Setup(1);

        AssertThat(Stage(shell).SceneFilePath).IsEqual(LayoutAPath);
    }

    // The bands don't overlap, so only the right difficulty leads to B
    [TestCase]
    public void CatalogRollUsesTheSetupDifficulty()
    {
        Platformer shell = BuildShell(BuildLayout());
        shell.Set("_layoutCatalog", Catalog((PackLayout(LayoutAPath), 1, 1), (PackLayout(LayoutBPath), 5, 5)));

        shell.Setup(5);

        AssertThat(Stage(shell).SceneFilePath).IsEqual(LayoutBPath);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AuthoredStageIsKeptWithoutAnOverrideOrCatalogPick(bool emptyCatalog)
    {
        PlatformerLayout authored = BuildLayout();
        Platformer shell = BuildShell(authored);
        if (emptyCatalog) { shell.Set("_layoutCatalog", new PlatformerLayoutCatalog()); }

        shell.Setup(1);

        AssertThat(Stage(shell)).IsSame(authored);
    }

    [TestCase]
    public void AuthoredStageThatIsTheChosenLayoutIsKept()
    {
        PackedScene layoutA = PackLayout(LayoutAPath);
        Node authored = layoutA.Instantiate();
        Platformer shell = BuildShell(authored);
        shell.LayoutOverride = layoutA;

        shell.Setup(1);

        AssertThat(Stage(shell)).IsSame(authored);
    }

    [TestCase]
    public void ChosenLayoutReplacesTheAuthoredStage()
    {
        Node authored = PackLayout(LayoutAPath).Instantiate();
        Platformer shell = BuildShell(authored);
        shell.LayoutOverride = PackLayout(LayoutBPath);

        shell.Setup(1);

        AssertThat(Stage(shell).SceneFilePath).IsEqual(LayoutBPath);
        AssertThat(GodotObject.IsInstanceValid(authored)).IsFalse();
    }

    [TestCase]
    public void ChosenLayoutIsAddedWhenNoStageIsAuthored()
    {
        Platformer shell = BuildShell(null);
        shell.LayoutOverride = PackLayout(LayoutAPath);

        shell.Setup(1);

        AssertThat(Stage(shell).SceneFilePath).IsEqual(LayoutAPath);
    }

    // The Goal is looked up after the swap, so the one wired is the chosen layout's, not the freed Stage's
    [TestCase]
    public void SetupWiresTheChosenLayoutsGoal()
    {
        Platformer shell = BuildShell(PackLayout(LayoutAPath).Instantiate());
        shell.LayoutOverride = PackLayout(LayoutBPath);
        bool victoryCalled = false;
        shell.OnVictory = () => { victoryCalled = true; };

        shell.Setup(1);
        shell.GetNode<Goal>("Stage/Goal").Reached?.Invoke();

        AssertThat(victoryCalled).IsTrue();
    }

    // The rejected instance is freed inside Setup() (an orphan warning in the .trx would mean it isn't)
    [TestCase]
    public void LayoutWithoutALayoutRootThrows()
    {
        PlatformerLayout authored = BuildLayout();
        Platformer shell = BuildShell(authored);
        var notALayout = new Node2D { Name = "Stage" };
        var packed = new PackedScene();
        packed.Pack(notALayout);
        notALayout.Free();
        packed.TakeOverPath(NotALayoutPath);
        shell.LayoutOverride = packed;

        AssertThrown(() => shell.Setup(1))
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage($"Platformer: layout '{NotALayoutPath}' has no PlatformerLayout root");
        AssertThat(Stage(shell)).IsSame(authored);
    }

    // Stage is fetched with GetNodeOrNull<T>, which gives null for a wrong-typed node too, so both shapes reach the guard
    [TestCase(false)]
    [TestCase(true)]
    public void MissingStageThrows(bool wrongType)
    {
        Platformer shell = BuildShell(wrongType ? new Node2D { Name = "Stage" } : null);

        AssertThrown(() => shell.Setup(1))
            .IsInstanceOf<NullReferenceException>()
            .HasMessage("Platformer: missing required child 'Stage' (a PlatformerLayout)");
    }

    // Validate()'s own cases are PlatformerLayoutTesting's; this proves Setup() runs it
    [TestCase]
    public void MisAuthoredLayoutFailsSetup()
    {
        PlatformerLayout authored = BuildLayout();
        Camera2D camera = authored.GetNode<Camera2D>("Player/MainCamera");
        camera.LimitLeft = 10;
        camera.LimitRight = 10;
        Platformer shell = BuildShell(authored);

        AssertThrown(() => shell.Setup(1))
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage("PlatformerLayout 'Stage': camera LimitLeft 10 is not below LimitRight 10");
    }

    // An absent Goal is Validate()'s to report; a present one of the wrong type passes Validate() (it only needs a
    // Node2D) and GetNode<Goal>() throws its own cast exception
    [TestCase]
    public void WrongTypedGoalThrows()
    {
        PlatformerLayout layout = BuildLayout(omitGoal: true);
        layout.AddChild(new Node2D { Name = "Goal" });
        Platformer shell = BuildShell(layout);

        AssertThrown(() => shell.Setup(1)).IsInstanceOf<InvalidCastException>();
    }

    // Shell with "stage" (if any) as its authored Stage
    private Platformer BuildShell(Node? stage)
    {
        Platformer shell = AutoFree(new Platformer())!;
        if (stage != null)
        {
            stage.Name = "Stage";
            shell.AddChild(stage);
        }
        return shell;
    }

    // Only the nodes Setup() and Validate() look up; the camera's default limits enclose both points at the origin
    // Owner is set so Pack() keeps the children
    private static PlatformerLayout BuildLayout(bool omitGoal = false)
    {
        var stage = new PlatformerLayout { Name = "Stage" };
        var player = new Node2D { Name = "Player" };
        AddOwned(stage, stage, player);
        AddOwned(stage, player, new Camera2D { Name = "MainCamera" });
        if (!omitGoal) { AddOwned(stage, stage, new Goal { Name = "Goal" }); }
        return stage;
    }

    private static void AddOwned(Node owner, Node parent, Node child)
    {
        parent.AddChild(child);
        child.Owner = owner;
    }

    // Pack() copies the tree, so the source is freed at once
    private static PackedScene PackLayout(string path)
    {
        PlatformerLayout source = BuildLayout();
        var packed = new PackedScene();
        packed.Pack(source);
        source.Free();
        packed.TakeOverPath(path);
        return packed;
    }

    private static PlatformerLayoutCatalog Catalog(params (PackedScene layout, int min, int max)[] entries)
    {
        var catalog = new PlatformerLayoutCatalog();
        foreach (var (layout, min, max) in entries)
        {
            catalog.Entries.Add(new PlatformerLayoutEntry { Layout = layout, MinDifficulty = min, MaxDifficulty = max });
        }
        return catalog;
    }

    private static Node Stage(Platformer shell) => shell.GetNode("Stage");
}
