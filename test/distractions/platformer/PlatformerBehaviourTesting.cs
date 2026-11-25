using Godot;
using GdUnit4;
using static GdUnit4.Assertions;

// TestSuite for Platformer-specific behaviour
// (see DistractionTesting/PlatformerDistractionTesting for the contract-level checks, PlatformerSetupTesting for the
// layout choice and PlatformerLayoutContentTesting for the level-content invariants of every layout)
[TestSuite]
[RequireGodotRuntime]
public class PlatformerBehaviourTesting : DistractionTesting
{
    private const string ScenePath = "res://assets/scenes/distractions/platformer/platformer.tscn";
    private const string GoalPath = "Stage/Goal";

    protected override Distraction CreateDistraction()
    {
        // Full scene instancing (as opposed to barebones object instancing)
        return InstantiateShell();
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

    // Tests the Goal.Reached -> Victory sequence bound in Setup, by triggering the goal's
    // reached event directly
    [TestCase]
    public void SetupWiresGoalReachedToVictory()
    {
        distraction.Setup(1);
        Goal goal = distraction.GetNode<Goal>(GoalPath);
        bool victoryCalled = false;
        distraction.OnVictory = () => { victoryCalled = true; };

        goal.Reached?.Invoke();

        AssertThat(victoryCalled).IsTrue();
    }

    // Tests that Victory()'s explicit "_goal.Reached -= Victory" unsubscribe actually takes
    // effect: a further Reached invocation after winning must not re-trigger Victory
    [TestCase]
    public void VictoryUnsubscribesFromGoalReached()
    {
        distraction.Setup(1);
        Goal goal = distraction.GetNode<Goal>(GoalPath);
        int victoryCount = 0;
        distraction.OnVictory = () => { victoryCount++; };

        goal.Reached?.Invoke();
        AssertThat(victoryCount).IsEqual(1);

        goal.Reached?.Invoke();

        AssertThat(victoryCount).IsEqual(1);
    }

    // The real shell, pinned to its authored Stage: without this, Setup() would roll a random catalog layout each run,
    // or play whatever LayoutOverride is saved in the scene
    private static Platformer InstantiateShell()
    {
        Platformer platformer = GD.Load<PackedScene>(ScenePath).Instantiate<Platformer>();
        platformer.LayoutOverride = null;
        platformer.Set("_layoutCatalog", new Variant());
        return platformer;
    }
}
