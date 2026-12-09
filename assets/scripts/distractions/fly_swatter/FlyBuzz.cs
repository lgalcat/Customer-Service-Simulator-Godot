using Godot;
using System;

/// <summary>
/// The buzz of "FlySwatter": one non-positional loop for every fly, louder the more flies are alive
/// <para>Attach to the <see cref="AudioStreamPlayer"/> holding the loop. Looping comes from the stream's import
/// settings, not from this script. Plays while any fly is alive, glides between volumes as the count changes, and
/// fades out once none is left</para>
/// </summary>
public partial class FlyBuzz : AudioStreamPlayer
{
    // Volume a fade-out ends on before the player stops
    private const float SilentDb = -60f;
    // Tween target; TweenProperty takes a NodePath, the generated property name is a StringName
    private static readonly NodePath VolumeDbPath = new NodePath(AudioStreamPlayer.PropertyName.VolumeDb);

    // Spawner whose live fly count drives the buzz
    [Export] private FlySpawner _spawner = null!;
    // Volume with one fly alive, and with _fullCount or more alive (in between: linear in dB)
    [Export] private float _minVolumeDb = -18f;
    [Export] private float _maxVolumeDb = 0f;
    [Export] private int _fullCount = 8;
    // Seconds to glide to a new volume, and to fade out once the last fly dies
    [Export] private float _fadeSeconds = 0.25f;

    private Tween? _fade;

    // Called when the node enters the scene tree for the first time.
    public override void _Ready()
    {
        if (_spawner == null) { throw new NullReferenceException("FlyBuzz: _spawner is not assigned (expected the minigame's FlySpawner in the Inspector)"); }

        // FlySpawner may be ready first and have spawned its opening wave already, so sync before subscribing
        // No unsubscribe: both nodes belong to the same minigame and are freed together
        OnFlyCountChanged();
        _spawner.FlyCountChanged += OnFlyCountChanged;
    }

    // Starts, retunes or fades out the loop to match the live fly count
    private void OnFlyCountChanged()
    {
        int alive = _spawner.AliveCount;
        _fade?.Kill();

        if (alive <= 0)
        {
            if (!Playing) { return; }
            _fade = CreateTween();
            _fade.TweenProperty(this, VolumeDbPath, SilentDb, _fadeSeconds);
            _fade.TweenCallback(Callable.From(Stop));
            return;
        }

        float target = VolumeFor(alive);
        if (!Playing)
        {
            VolumeDb = target;
            Play();
            return;
        }
        _fade = CreateTween();
        _fade.TweenProperty(this, VolumeDbPath, target, _fadeSeconds);
    }

    // Volume for "alive" flies (at least one): _minVolumeDb at one, rising to _maxVolumeDb at _fullCount
    private float VolumeFor(int alive)
    {
        if (_fullCount <= 1) { return _maxVolumeDb; }
        float t = Mathf.Clamp((alive - 1) / (float)(_fullCount - 1), 0f, 1f);
        return Mathf.Lerp(_minVolumeDb, _maxVolumeDb, t);
    }
}
