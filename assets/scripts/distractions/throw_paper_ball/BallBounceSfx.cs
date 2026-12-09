using Godot;
using System;

/// <summary>
/// The paper ball's bounce sound in "ThrowPaperBall": louder the harder the hit
/// <para>Attach to an <see cref="AudioStreamPlayer"/>. Plays on every <see cref="Ball.Bounced"/>, mapping its strength
/// onto <c>_minVolumeDb</c>..<c>_maxVolumeDb</c> (full volume from <c>_fullStrength</c> up). Give the player a
/// <c>max_polyphony</c> above 1 so quick successive bounces don't cut each other off</para>
/// </summary>
public partial class BallBounceSfx : AudioStreamPlayer
{
    // Ball whose bounces are heard
    [Export] private Ball _ball = null!;
    // Bounce strength (contact impulse) that plays at full volume; weaker ones scale down linearly in dB
    // [02/12/2026] Placeholder values, tune once real bounce clips are in
    [Export] private float _fullStrength = 300f;
    [Export] private float _minVolumeDb = -18f;
    [Export] private float _maxVolumeDb = 0f;

    // Called when the node enters the scene tree for the first time.
    public override void _Ready()
    {
        if (_ball == null) { throw new NullReferenceException("BallBounceSfx: _ball is not assigned (expected the paper Ball in the Inspector)"); }
        // No unsubscribe: both nodes belong to the same minigame and are freed together
        _ball.Bounced += OnBounced;
    }

    private void OnBounced(float strength)
    {
        float t = _fullStrength > 0f ? Mathf.Clamp(strength / _fullStrength, 0f, 1f) : 1f;
        VolumeDb = Mathf.Lerp(_minVolumeDb, _maxVolumeDb, t);
        Play();
    }
}
