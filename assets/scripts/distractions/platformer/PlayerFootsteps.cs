using Godot;
using System;

/// <summary>
/// Footsteps for the Platformer's player: plays on chosen frames of the walking animation
/// <para>Attach to an <see cref="AudioStreamPlayer"/>. The sprite's <c>frame_changed</c> fires for every animation, so
/// this plays only while the walking animation shows one of <c>_footfallFrames</c>. Silent until at least one frame
/// is listed</para>
/// </summary>
public partial class PlayerFootsteps : AudioStreamPlayer
{
    // Sprite whose walking frames drive the steps
    [Export] private AnimatedSprite2D _sprite = null!;
    [Export] private StringName _walkAnimation = "walking";
    // Walking frames where a foot touches the ground; empty means silent
    // Prefer frames other than 0: switching animations resets to frame 0, which only emits frame_changed when the
    // previous animation wasn't already on frame 0
    [Export] private int[] _footfallFrames = Array.Empty<int>();

    // Called when the node enters the scene tree for the first time.
    public override void _Ready()
    {
        if (_sprite == null) { throw new NullReferenceException("PlayerFootsteps: _sprite is not assigned (expected the player's AnimatedSprite2D in the Inspector)"); }
        _sprite.FrameChanged += OnFrameChanged;
    }

    // Plays a step when the walking animation reaches a footfall frame
    private void OnFrameChanged()
    {
        if (_sprite.Animation != _walkAnimation) { return; }
        if (Array.IndexOf(_footfallFrames, _sprite.Frame) >= 0) { Play(); }
    }
}
