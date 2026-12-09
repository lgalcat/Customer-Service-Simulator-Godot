using Godot;
using System;

/// <summary>
/// Handler script purpose built for the paper ball in "ThrowPaperBall"
/// <para>Handles all logic local to the physics object and its state machine</para>
/// </summary>
public partial class Ball : RigidBody2D
{
    // State machine
    private enum BallState{ err, idle, thrown, overdue }
    private BallState _state = BallState.err;
    // Public accessor to check state machine
    /// <summary>
    /// external objects should refrain from modifying the object if this returns false
    /// </summary>
    public bool IsIdle { get => _state == BallState.idle; }

    // Coordinates the ball holds during the idle state
    private Vector2 _spawn = new Vector2();

    // Internal timer that controls how long the ball is left free moving before it resets
    private Timer _timer = null!;
    [Export]
    private float _lifeTime = 3;

    public Action? BallReset;

    /// <summary>
    /// Emitted when a thrown ball strikes something hard enough to be heard, with the contact impulse's magnitude.
    /// Resting and rolling contacts don't repeat it.
    /// </summary>
    [Signal] public delegate void BouncedEventHandler(float strength);

    /// <summary>
    /// Emitted when the ball is put back on its spawn after its life timer runs out (alongside <see cref="BallReset"/>).
    /// </summary>
    [Signal] public delegate void BallWasResetEventHandler();

    // Bounce detection: weakest contact impulse that counts, and the shortest gap between two bounces (seconds)
    // [02/12/2026] Placeholder values, tune once real bounce clips are in
    [Export] private float _bounceMinImpulse = 20f;
    [Export] private float _bounceCooldown = 0.08f;
    private int _lastContactCount;
    private float _sinceBounce = float.PositiveInfinity;

    // Called when the node enters the scene tree for the first time.
    public override void _Ready()
    {
        // Contact data in _IntegrateForces (bounce detection) needs both
        ContactMonitor = true;
        MaxContactsReported = Math.Max(MaxContactsReported, 4);

        // Create and configure the internal life timer
        _timer = new Timer
        {
            OneShot = true,
            WaitTime = _lifeTime
        };
        AddChild(_timer);
        _timer.Timeout += Reset;

        // Sets the initial state of physics and state machine
        _state = BallState.idle;
        Freeze = true;
        _spawn = Position;

        // Lets other components (e.g. TrashCan) identify the ball without a direct class reference
        // (mirrors Platformer's Player/Goal "player" group)
        AddToGroup("ball");
    }

    // Godot's native physics processing method
    //Limit direct tampering of physics properties to this method
    public override void _IntegrateForces(PhysicsDirectBodyState2D state)
    {
        DetectBounce(state);

        // Handles physics reset when necessary
        if (_state != BallState.overdue) { return; }
        
        // Erase all possible momentum kept from previous attempt
        state.AngularVelocity = 0;
        state.LinearVelocity = Vector2.Zero;
        // Find the final spawn point in absolute coordinates
        Vector2 globalSpawn = GetParent<Node2D>().ToGlobal(_spawn);
        // Return the body to its default position
        state.Transform = new Transform2D(0, globalSpawn);
        // Update state machine
        _state = BallState.idle;

        BallReset?.Invoke();
        EmitSignalBallWasReset();
    }

    // Emits Bounced when a new contact begins hard enough while thrown. A contact that persists (resting, rolling,
    // being pushed by a moving bin) never raises the count again, so it can't repeat; the cooldown absorbs the
    // contact count flickering while the ball rolls
    private void DetectBounce(PhysicsDirectBodyState2D state)
    {
        int contacts = state.GetContactCount();
        bool newContact = contacts > _lastContactCount;
        _lastContactCount = contacts;
        _sinceBounce += state.Step;
        if (!newContact || _state != BallState.thrown || _sinceBounce < _bounceCooldown) { return; }

        float strength = 0f;
        for (int i = 0; i < contacts; i++)
        {
            strength = Mathf.Max(strength, state.GetContactImpulse(i).Length());
        }
        if (strength < _bounceMinImpulse) { return; }

        _sinceBounce = 0f;
        EmitSignalBounced(strength);
    }

    /// <summary>
    /// Gives the ball an initial impulse and lets it move freely
    /// </summary>
    public void Throw(Vector2 impulse)
    {
        // Safeguard for correct state
        if (_state != BallState.idle) { return; }

        Freeze = false;
        ApplyImpulse(impulse);
        _timer.Start();

        // Update state machine
        _state = BallState.thrown;
    }

    // Resets the ball to its original position and freezes its movement
    private void Reset()
    {
        // Just-in-case timer reset
        _timer.Stop();
        _timer.Paused = false;

        Freeze = true;
        // Request physics reset via state machine update
        _state = BallState.overdue;
    }

    // Pauses the reset timer (meant for use by PaperBin)
    /// <summary>
    /// Pauses the internal reset timer <b>USE SPARINGLY</b>
    /// </summary>
    public void PauseTime()
    {
        if (_state != BallState.thrown) { return; }
        _timer.Paused = true;
    }

    // Resumes the reset timer (meant for use by PaperBin)
    /// <summary>
    /// Resumes internal reset timer <b>USE SPARINGLY</b>
    /// </summary>
    public void ResumeTime()
    {
        if (_state == BallState.err) { return; }
        if (!_timer.Paused) { return; }
        _timer.Paused = false;
    }

}
