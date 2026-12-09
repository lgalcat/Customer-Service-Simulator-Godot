using Godot;
using System;

/// <summary>
/// The charge tone of "ThrowPaperBall": a loop that plays while a throw charges, its pitch following the strength
/// <para>Attach to an <see cref="AudioStreamPlayer"/> holding a looping stream (looping comes from the stream's import
/// settings). Starts on <see cref="ThrowPaperBall.ChargeStarted"/>, stops on <see cref="ThrowPaperBall.Thrown"/>, and
/// in between maps <see cref="ThrowPaperBall.ChargeProgress"/> onto <c>_minPitch</c>..<c>_maxPitch</c> every frame</para>
/// </summary>
public partial class ThrowChargeTone : AudioStreamPlayer
{
    // Minigame whose charge drives the tone
    [Export] private ThrowPaperBall _minigame = null!;
    // Pitch scale at the weakest and strongest throw (must stay above 0)
    [Export] private float _minPitch = 0.8f;
    [Export] private float _maxPitch = 1.6f;

    // Called when the node enters the scene tree for the first time.
    public override void _Ready()
    {
        if (_minigame == null) { throw new NullReferenceException("ThrowChargeTone: _minigame is not assigned (expected the ThrowPaperBall root in the Inspector)"); }

        // No unsubscribe: both nodes belong to the same minigame and are freed together
        _minigame.ChargeStarted += OnChargeStarted;
        _minigame.Thrown += OnThrown;
        // Pitch only needs updating while charging
        SetProcess(false);
    }

    // Called every frame while charging. 'delta' is the elapsed time since the previous frame.
    public override void _Process(double delta)
    {
        UpdatePitch();
    }

    private void OnChargeStarted()
    {
        UpdatePitch();
        Play();
        SetProcess(true);
    }

    private void OnThrown()
    {
        Stop();
        SetProcess(false);
    }

    private void UpdatePitch()
    {
        PitchScale = Mathf.Lerp(_minPitch, _maxPitch, _minigame.ChargeProgress);
    }
}
