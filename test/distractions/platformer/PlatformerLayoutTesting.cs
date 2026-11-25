using Godot;
using GdUnit4;
using static GdUnit4.Assertions;
using System;

// Component suite for PlatformerLayout.Validate(): the required children and the camera limits enclosing the spawn
// and the Goal
// Values are whole numbers on purpose: the messages interpolate a Vector2, whose decimal separator follows the culture
[TestSuite]
[RequireGodotRuntime]
public class PlatformerLayoutTesting
{
    private const string BaseLayoutPath = "res://assets/scenes/distractions/platformer/layouts/platformer_layout_base.tscn";
    // Limits every case starts from; spawn and Goal sit inside them unless a case moves one
    private const int Left = -100;
    private const int Top = -200;
    private const int Right = 300;
    private const int Bottom = 50;

    [TestCase]
    public void ValidLayoutPasses()
    {
        PlatformerLayout layout = BuildLayout();

        // Any exception fails the case
        layout.Validate();
    }

    // Removing Player removes its MainCamera too, so the Player row also proves Player is checked first
    [TestCase("Player")]
    [TestCase("Player/MainCamera")]
    [TestCase("Goal")]
    public void MissingChildThrows(string child)
    {
        PlatformerLayout layout = BuildLayout();
        Node removed = layout.GetNode(child);
        removed.GetParent().RemoveChild(removed);
        removed.Free();

        AssertThrown(() => layout.Validate())
            .IsInstanceOf<NullReferenceException>()
            .HasMessage($"PlatformerLayout 'Stage': missing required child '{child}'");
    }

    // One row per axis at its boundary (equal limits) and past it
    [TestCase(10, 10, Top, Bottom, "camera LimitLeft 10 is not below LimitRight 10")]
    [TestCase(20, 10, Top, Bottom, "camera LimitLeft 20 is not below LimitRight 10")]
    [TestCase(Left, Right, 10, 10, "camera LimitTop 10 is not above LimitBottom 10")]
    [TestCase(Left, Right, 20, 10, "camera LimitTop 20 is not above LimitBottom 10")]
    public void InvertedLimitsThrow(int left, int right, int top, int bottom, string reason)
    {
        PlatformerLayout layout = BuildLayout();
        SetLimits(layout, left, top, right, bottom);

        AssertThrown(() => layout.Validate())
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage($"PlatformerLayout 'Stage': {reason}");
    }

    // One row per side, one pixel past it
    [TestCase(Left - 1, 0)]
    [TestCase(Right + 1, 0)]
    [TestCase(0, Top - 1)]
    [TestCase(0, Bottom + 1)]
    public void SpawnOutsideLimitsThrows(int x, int y)
    {
        PlatformerLayout layout = BuildLayout();
        layout.GetNode<Node2D>("Player").Position = new Vector2(x, y);

        AssertThrown(() => layout.Validate())
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage($"PlatformerLayout 'Stage': the Player's spawn {new Vector2(x, y)} is outside the camera limits");
    }

    [TestCase(Left - 1, 0)]
    [TestCase(Right + 1, 0)]
    [TestCase(0, Top - 1)]
    [TestCase(0, Bottom + 1)]
    public void GoalOutsideLimitsThrows(int x, int y)
    {
        PlatformerLayout layout = BuildLayout();
        layout.GetNode<Node2D>("Goal").Position = new Vector2(x, y);

        AssertThrown(() => layout.Validate())
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage($"PlatformerLayout 'Stage': the Goal {new Vector2(x, y)} is outside the camera limits");
    }

    // The limits are inclusive: spawn and Goal on opposite corners both pass
    [TestCase]
    public void PointsOnTheLimitEdgesAreInside()
    {
        PlatformerLayout layout = BuildLayout();
        layout.GetNode<Node2D>("Player").Position = new Vector2(Left, Top);
        layout.GetNode<Node2D>("Goal").Position = new Vector2(Right, Bottom);

        // Any exception fails the case
        layout.Validate();
    }

    // An instanced layout is named by its scene file (every layout's root is called "Stage", so the name alone
    // wouldn't say which one is broken)
    [TestCase]
    public void InstancedLayoutIsNamedByItsSceneFile()
    {
        PlatformerLayout layout = AutoFree(GD.Load<PackedScene>(BaseLayoutPath).Instantiate<PlatformerLayout>())!;
        SetLimits(layout, 10, Top, 10, Bottom);

        AssertThrown(() => layout.Validate())
            .IsInstanceOf<InvalidOperationException>()
            .HasMessage($"PlatformerLayout '{BaseLayoutPath}': camera LimitLeft 10 is not below LimitRight 10");
    }

    // Only the nodes Validate() looks up, with the spawn and the Goal inside the default limits
    private PlatformerLayout BuildLayout()
    {
        PlatformerLayout layout = AutoFree(new PlatformerLayout { Name = "Stage" })!;
        var player = new Node2D { Name = "Player", Position = new Vector2(0, -20) };
        layout.AddChild(player);
        player.AddChild(new Camera2D { Name = "MainCamera" });
        layout.AddChild(new Node2D { Name = "Goal", Position = new Vector2(100, -150) });
        SetLimits(layout, Left, Top, Right, Bottom);
        return layout;
    }

    private static void SetLimits(PlatformerLayout layout, int left, int top, int right, int bottom)
    {
        Camera2D camera = layout.GetNode<Camera2D>("Player/MainCamera");
        camera.LimitLeft = left;
        camera.LimitTop = top;
        camera.LimitRight = right;
        camera.LimitBottom = bottom;
    }
}
