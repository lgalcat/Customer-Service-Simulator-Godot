using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Suit of a French-deck playing card. Declaration order matches the card atlas' row order.
/// </summary>
public enum Suit { Hearts, Diamonds, Clubs, Spades }

/// <summary>
/// A single physical playing card: its identity, rendering, and drag/drop interaction.
/// </summary>
public partial class Card : Area2D
{
    // moving: gliding into place after a fast move - already committed to its new pile, but not yet interactive
    private enum CardState { err, idle, dragging, moving }

    /// <summary>
    /// Suit of this card.
    /// </summary>
    public Suit CardSuit { get; private set; }

    /// <summary>
    /// Rank of this card, 1 (Ace) through 13 (King).
    /// </summary>
    public int Rank { get; private set; }

    /// <summary>
    /// Whether this card is currently showing its face (vs. its back).
    /// </summary>
    public bool IsFaceUp { get; private set; }

    /// <summary>
    /// The pile this card logically belongs to. Distinct from its scene-tree parent while mid-drag
    /// (it's temporarily reparented under the drag layer), only ever changed by <see cref="Pile.AddCards"/>/<see cref="Pile.RemoveCards"/>.
    /// </summary>
    public Pile? CurrentPile;

    /// <summary>
    /// Whether the given suit is red (Hearts/Diamonds) as opposed to black (Clubs/Spades).
    /// </summary>
    public static bool IsRed(Suit suit) => suit is Suit.Hearts or Suit.Diamonds;

    /// <summary>
    /// Invoked when the player picks this card (and the run above it) up to drag it.
    /// </summary>
    public Action? PickedUp;

    /// <summary>
    /// Invoked when a move by this card lands on a new pile: an accepted drop or a committed fast move.
    /// </summary>
    public Action? Placed;

    // Column/row into the card atlas' back design - fixed regardless of this card's actual suit/rank
    private static readonly Vector2I _faceDownFrame = new Vector2I(13, 1);

    // Draw order lift for the sprite while it glides, so it passes over neighbouring piles' cards
    private const int FlightZIndex = 10;

    // Duration of a fast move's glide from the card's old spot into its foundation
    [Export] private float _fastMoveSeconds = 0.15f;

    private CardState _state = CardState.err;
    private Node2D _dragLayer = null!;
    private Sprite2D _sprite = null!;

    // Where CardSprite rests relative to this card; a fast move's glide always ends here
    private Vector2 _spriteRestPosition;
    private Tween? _flightTween;

    // Captured at pickup: how far the cursor was from this card, and how far each run member was from this card
    private Vector2 _grabOffset;
    private List<Card> _dragRun = new();
    private List<Vector2> _followerOffsets = new();

    public override void _Ready()
    {
        InputEvent += OnInputEvent;
    }

    // [08/09/2026] TODO (deferred to a scheduled Solitaire pass): two drag bugs, neither
    // game-breaking, made easy to hit once Solitaire started being hosted in a clipped SubViewport.
    //  1. No playspace clamp - a dragged card follows the cursor unbounded, so it can be pulled
    //     outside the visible window (then clipped away by the host SubViewport). Every other
    //     Distraction with free movement clamps (Swatter/Fly `_movementBounds`). Fix: clamp
    //     GlobalPosition below while dragging, inset by ~half the card size; GetViewportRect() now
    //     returns exactly the play area so no extra plumbing is needed (an [Export] Rect2 via
    //     Configure(), mirroring Fly.Configure, is the alternative if per-card bounds are wanted).
    //  2. Release() only fires from OnInputEvent (the Area2D.InputEvent signal), which needs the
    //     mouse-up to physics-pick this card. If the cursor is outside the host SubViewportContainer
    //     at release, the container never forwards the event and the card stays stuck in `dragging`
    //     (a later on-screen left click resets it - confirmed in-game). Fixing #1 largely prevents
    //     this; independently, self-release here when !Input.IsMouseButtonPressed(MouseButton.Left)
    //     (the Input singleton is viewport-independent).
    public override void _Process(double delta)
    {
        if (_state != CardState.dragging) { return; }

        GlobalPosition = GetGlobalMousePosition() - _grabOffset;
        for (int i = 1; i < _dragRun.Count; i++)
        {
            _dragRun[i].GlobalPosition = GlobalPosition + _followerOffsets[i];
        }
    }

    /// <summary>
    /// Sets up this card's identity, rendering and drag dependencies. Must be called before <c>AddChild()</c>.
    /// </summary>
    public void Configure(Suit suit, int rank, bool faceUp, Node2D dragLayer)
    {
        CardSuit = suit;
        Rank = rank;
        IsFaceUp = faceUp;
        _dragLayer = dragLayer;

        _sprite = GetNode<Sprite2D>("CardSprite");
        if (_sprite == null) { throw new NullReferenceException("Card: missing required child 'CardSprite'"); }
        _spriteRestPosition = _sprite.Position;
        UpdateSpriteFrame();

        // Only pointer-picking is used on this Area2D, not physics overlap detection
        Monitoring = false;
        Monitorable = false;

        _state = CardState.idle;
    }

    /// <summary>
    /// Updates whether this card is showing its face, and its rendered sprite frame accordingly.
    /// </summary>
    public void SetFaceUp(bool faceUp)
    {
        IsFaceUp = faceUp;
        UpdateSpriteFrame();
    }

    // [21/08/2026] Simple sprite change, must be replaced with animation logic if desired in future passes
    private void UpdateSpriteFrame()
    {
        _sprite.FrameCoords = IsFaceUp ? new Vector2I(Rank - 1, (int)CardSuit) : _faceDownFrame;
    }

    // Logic to detect pickup (left button) and fast move (right press) attempts via built-in events
    private void OnInputEvent(Node viewport, InputEvent @event, long shapeIdx)
    {
        if (@event is not InputEventMouseButton mouseButton) { return; }

        if (mouseButton.ButtonIndex == MouseButton.Left)
        {
            if (mouseButton.Pressed) { TryPickUp(); }
            else { Release(); }
        }
        else if (mouseButton.ButtonIndex == MouseButton.Right && mouseButton.Pressed)
        {
            TryFastMove();
        }
    }

    // Sends this card straight to the foundation that accepts it - a shortcut for exactly the single-card drag
    // the player could make instead, so it only ever applies to a free card (face-up, on top of its pile:
    // a tableau top or the waste top) and never adds a move the rules don't already allow
    private void TryFastMove()
    {
        if (_state != CardState.idle || !IsFaceUp || CurrentPile == null) { return; }

        IReadOnlyList<Card> run = CurrentPile.GetMovableRun(this);
        if (run.Count != 1) { return; }

        FoundationPile? target = FindAcceptingFoundation(run);
        if (target == null) { return; }

        // Committed at once, only the visuals lag: chained fast moves down a suit are accepted while the
        // previous card is still gliding, since the foundation's TopCard is already up to date
        Vector2 spriteStart = _sprite.GlobalPosition;
        Pile source = CurrentPile;
        source.RemoveCards(run);
        target.AddCards(run);

        PlayFlightFrom(spriteStart);
        Placed?.Invoke();
    }

    // Foundations are fixed by suit, so at most one can ever accept a given card
    private FoundationPile? FindAcceptingFoundation(IReadOnlyList<Card> run)
    {
        foreach (Node node in GetTree().GetNodesInGroup("piles"))
        {
            if (node is FoundationPile foundation && foundation != CurrentPile && foundation.CanAccept(run)) { return foundation; }
        }
        return null;
    }

    // Glides only the sprite from its old global spot back to rest: this Area2D (and its hitbox) already sits in
    // its new slot, so picking stays truthful and a later Pile.RepositionAll() can't fight the animation
    private void PlayFlightFrom(Vector2 spriteGlobalStart)
    {
        _flightTween?.Kill();
        _state = CardState.moving;
        _sprite.GlobalPosition = spriteGlobalStart;
        _sprite.ZIndex = FlightZIndex;

        _flightTween = CreateTween();
        _flightTween.TweenProperty(_sprite, "position", _spriteRestPosition, _fastMoveSeconds)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _flightTween.TweenCallback(Callable.From(Land));
    }

    // End of a fast move's glide: back to normal draw order and interactivity
    private void Land()
    {
        _sprite.Position = _spriteRestPosition;
        _sprite.ZIndex = 0;
        _flightTween = null;
        _state = CardState.idle;
    }

    // Check all conditions to validate an attempt to move this card
    private void TryPickUp()
    {
        if (_state != CardState.idle || !IsFaceUp || CurrentPile == null) { return; }

        IReadOnlyList<Card> run = CurrentPile.GetMovableRun(this);
        if (run.Count == 0) { return; }

        _dragRun = new List<Card>(run);
        _followerOffsets = new List<Vector2>();
        foreach (Card member in _dragRun)
        {
            _followerOffsets.Add(member == this ? Vector2.Zero : member.GlobalPosition - GlobalPosition);
        }
        _grabOffset = GetGlobalMousePosition() - GlobalPosition;

        // Reparent in run order so relative draw order (and thus click picking) is preserved
        foreach (Card member in _dragRun)
        {
            member.Reparent(_dragLayer, true);
        }

        _state = CardState.dragging;
        PickedUp?.Invoke();
    }

    // Handle where the card(s) should move after being dropped by the player.
    // Always fires on the lead card, never a follower: the cursor's position relative to the stack of cards
    // is fixed for the whole drag - so the relative geometry never changes between press and release. 
    // Since the original press necessarily landed on the lead no follower's shape will
    // register a mouse input event during the duration of the drag.
    private void Release()
    {
        if (_state != CardState.dragging) { return; }

        Pile source = CurrentPile!;
        Pile? target = ResolveDropTarget();

        bool accepted = target != null && target.CanAccept(_dragRun);
        if (accepted)
        {
            source.RemoveCards(_dragRun);
            // Non-null: "accepted" requires a target
            target!.AddCards(_dragRun);
        }
        else
        {
            foreach (Card member in _dragRun)
            {
                member.Reparent(source, false);
            }
            source.RepositionAll();
        }

        _dragRun.Clear();
        _followerOffsets.Clear();
        _state = CardState.idle;
        if (accepted) { Placed?.Invoke(); }
    }

    // Locator method to find possible destination piles during "Release()"
    private Pile? ResolveDropTarget()
    {
        Vector2 dropPoint = GlobalPosition;
        List<Pile> candidates = new List<Pile>();
        foreach (Node node in GetTree().GetNodesInGroup("piles"))
        {
            if (node is not Pile pile || pile == CurrentPile) { continue; }
            if (pile.GetDropZoneGlobalRect().HasPoint(dropPoint)) { candidates.Add(pile); }
        }

        if (candidates.Count == 0) { return null; }
        if (candidates.Count == 1) { return candidates[0]; }

        // Multiple overlapping drop zones - favour whichever pile's origin is nearest this (the lead card's) position
        Pile nearest = candidates[0];
        float nearestDistance = (nearest.GlobalPosition - dropPoint).LengthSquared();
        for (int i = 1; i < candidates.Count; i++)
        {
            float distance = (candidates[i].GlobalPosition - dropPoint).LengthSquared();
            if (distance < nearestDistance)
            {
                nearest = candidates[i];
                nearestDistance = distance;
            }
        }
        return nearest;
    }
}