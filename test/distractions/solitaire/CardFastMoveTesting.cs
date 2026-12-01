using Godot;
using GdUnit4;
using static GdUnit4.Assertions;
using System.Collections.Generic;

// Component suite for Card's fast move (right press sends a free card to its foundation), split from
// CardTesting as its own sub-area with its own fixture (foundations, waste, stepped tweens).
// - No input-sensitivity banner: clicks are emitted straight into Card's InputEvent and the glide is advanced
//   with OfficeTestKit.StepTweens, so no frame runs and the global Input singleton is never touched.
// - OfficeTestKit.StepTweens is reused across systems on purpose (as the Jobs kits do), pending the planned
//   test-helper cleanup pass.
// - Several of Card's own guards are shadowed by the piles in today's minigame (a face-down card is rejected by
//   TableauPile.GetMovableRun, a multi-card run by FoundationPile.CanAccept, a foundation's own top by its rank
//   check). They're kept in Card on purpose, as defensive code, so the cases below pin the game rule rather
//   than any single guard.
// - The duration, curve and mid-flight positions of the glide are look/tuning, deliberately not pinned.
[TestSuite]
[RequireGodotRuntime]
public class CardFastMoveTesting
{
    // Built per test by BuildBoard(), then loaded into a live tree (FindAcceptingFoundation needs GetTree())
    private Node2D _root = null!;
    private Node2D _dragLayer = null!;
    private TableauPile _tableau = null!;
    private TableauPile _otherTableau = null!;
    private WastePile _waste = null!;
    private FoundationPile _decoy = null!;
    private FoundationPile _hearts = null!;

    [BeforeTest]
    public void Setup()
    {
    }

    [AfterTest]
    public void Teardown()
    {
        // Cleanup is handled by the ISceneRunner each test loads (autoFree)
    }

    // A minimal board: two tableaus, a waste, and two foundations far from the tableau (so a glide can't pass
    // by coincidence). The Spades decoy comes first in tree order, so landing on Hearts is never just "the first
    // foundation found"
    private void BuildBoard()
    {
        _root = new Node2D();
        _dragLayer = new Node2D { Name = "DragLayer" };
        _tableau = new TableauPile { Position = new Vector2(0, 0) };
        _otherTableau = new TableauPile { Position = new Vector2(60, 0) };
        _waste = new WastePile { Position = new Vector2(-100, -100) };
        _decoy = new FoundationPile { Suit = Suit.Spades, Position = new Vector2(100, -100) };
        _hearts = new FoundationPile { Suit = Suit.Hearts, Position = new Vector2(160, -100) };
        _root.AddChild(_dragLayer);
        _root.AddChild(_tableau);
        _root.AddChild(_otherTableau);
        _root.AddChild(_waste);
        _root.AddChild(_decoy);
        _root.AddChild(_hearts);
    }

    // Builds a minimal Card (CardSprite with the real 14x4 atlas grid) and puts it on top of the pile, bypassing
    // CanAccept. Staged under the drag layer first: Pile.AddCards' Reparent() needs an existing parent
    private Card Place(Pile pile, Suit suit, int rank, bool faceUp)
    {
        var card = new Card();
        card.AddChild(new Sprite2D { Name = "CardSprite", Hframes = 14, Vframes = 4 });
        card.Configure(suit, rank, faceUp, _dragLayer);
        _dragLayer.AddChild(card);
        pile.AddCards(new List<Card> { card });
        return card;
    }

    // Stacks Ace..height of the foundation's own suit onto it
    private void Fill(FoundationPile foundation, int height)
    {
        for (int rank = 1; rank <= height; rank++) { Place(foundation, foundation.Suit, rank, true); }
    }

    // Fires Card's private OnInputEvent handler directly, without real physics picking
    private static void EmitClick(Card card, MouseButton button, bool pressed)
    {
        card.EmitSignal(Area2D.SignalName.InputEvent, (Node)null!, new InputEventMouseButton { ButtonIndex = button, Pressed = pressed }, 0L);
    }

    private static Sprite2D SpriteOf(Card card) => card.GetNode<Sprite2D>("CardSprite");

    // Steps the glide past its configured duration (read from the export, not hard-coded)
    private static void FinishGlide(Card card)
    {
        OfficeTestKit.StepTweens(card, card.Get("_fastMoveSeconds").AsSingle() + 0.05);
    }

    // Rule: a free tableau card goes to its own suit's foundation, and the card beneath is revealed (as after a drag)
    [TestCase]
    public void FastMoveSendsTableauTopToItsSuitsFoundation()
    {
        BuildBoard();
        Fill(_hearts, 4);
        Fill(_decoy, 4);
        Card covered = Place(_tableau, Suit.Clubs, 9, false);
        Card card = Place(_tableau, Suit.Hearts, 5, true);
        using ISceneRunner runner = ISceneRunner.Load(_root, true, true);

        EmitClick(card, MouseButton.Right, true);

        AssertThat(card.CurrentPile).IsSame(_hearts);
        AssertThat(_hearts.TopCard).IsSame(card);
        AssertThat(_decoy.Cards.Count).IsEqual(4);
        AssertThat(_tableau.Cards.Count).IsEqual(1);
        AssertThat(covered.IsFaceUp).IsTrue();
    }

    // Rule (decided 2026-12-01): the waste top is a fast-move source too
    [TestCase]
    public void FastMoveSendsWasteTopToItsSuitsFoundation()
    {
        BuildBoard();
        Fill(_hearts, 4);
        Card beneath = Place(_waste, Suit.Clubs, 3, true);
        Card card = Place(_waste, Suit.Hearts, 5, true);
        using ISceneRunner runner = ISceneRunner.Load(_root, true, true);

        EmitClick(card, MouseButton.Right, true);

        AssertThat(card.CurrentPile).IsSame(_hearts);
        AssertThat(_waste.TopCard).IsSame(beneath);
    }

    // Rule: a face-down card never moves. A face-down tableau top never happens in play (the tableau reveals
    // it), but it's the only way to isolate this rule from "covered cards never move"
    [TestCase]
    public void FastMoveIsRejectedForFaceDownCard()
    {
        BuildBoard();
        Fill(_hearts, 4);
        Card card = Place(_tableau, Suit.Hearts, 5, false);
        using ISceneRunner runner = ISceneRunner.Load(_root, true, true);

        EmitClick(card, MouseButton.Right, true);

        AssertThat(card.CurrentPile).IsSame(_tableau);
        AssertThat(_hearts.Cards.Count).IsEqual(4);
    }

    // Rule: no picking from inside a run - the foundation would take this card if it were alone
    [TestCase]
    public void FastMoveIsRejectedForCardInsideARun()
    {
        BuildBoard();
        Fill(_hearts, 4);
        Card card = Place(_tableau, Suit.Hearts, 5, true);
        Place(_tableau, Suit.Spades, 4, true);
        using ISceneRunner runner = ISceneRunner.Load(_root, true, true);

        EmitClick(card, MouseButton.Right, true);

        AssertThat(card.CurrentPile).IsSame(_tableau);
        AssertThat(_hearts.Cards.Count).IsEqual(4);
    }

    // Rule: a fast move is only the single-card drag the foundation would accept - here its rank is one too high
    [TestCase]
    public void FastMoveIsRejectedWhenNoFoundationAcceptsIt()
    {
        BuildBoard();
        Fill(_hearts, 3);
        Card card = Place(_tableau, Suit.Hearts, 5, true);
        using ISceneRunner runner = ISceneRunner.Load(_root, true, true);

        EmitClick(card, MouseButton.Right, true);

        AssertThat(card.CurrentPile).IsSame(_tableau);
        AssertThat(_hearts.Cards.Count).IsEqual(3);
        AssertThat(_decoy.Cards.Count).IsEqual(0);
    }

    // Rule: fast move only ever targets a foundation, never another pile that would accept the card
    [TestCase]
    public void FastMoveNeverTargetsATableau()
    {
        BuildBoard();
        Fill(_hearts, 2);
        Place(_otherTableau, Suit.Spades, 6, true);
        Card card = Place(_tableau, Suit.Hearts, 5, true);
        using ISceneRunner runner = ISceneRunner.Load(_root, true, true);
        AssertThat(_otherTableau.CanAccept(new List<Card> { card })).IsTrue();

        EmitClick(card, MouseButton.Right, true);

        AssertThat(card.CurrentPile).IsSame(_tableau);
        AssertThat(_otherTableau.Cards.Count).IsEqual(1);
    }

    // Rule: only a right press triggers a fast move, not a release
    [TestCase]
    public void FastMoveIgnoresARightRelease()
    {
        BuildBoard();
        Fill(_hearts, 4);
        Card card = Place(_tableau, Suit.Hearts, 5, true);
        using ISceneRunner runner = ISceneRunner.Load(_root, true, true);

        EmitClick(card, MouseButton.Right, false);

        AssertThat(card.CurrentPile).IsSame(_tableau);
    }

    // Rule: a right press on the card being dragged does nothing
    [TestCase]
    public void FastMoveIsIgnoredWhileDragging()
    {
        BuildBoard();
        Fill(_hearts, 4);
        Card card = Place(_tableau, Suit.Hearts, 5, true);
        using ISceneRunner runner = ISceneRunner.Load(_root, true, true);
        EmitClick(card, MouseButton.Left, true);
        AssertThat(card.GetParent()).IsSame(_dragLayer);

        EmitClick(card, MouseButton.Right, true);

        AssertThat(card.CurrentPile).IsSame(_tableau);
        AssertThat(_hearts.Cards.Count).IsEqual(4);
    }

    // Rule: the card glides rather than teleports, and only its sprite does - the card (and its hitbox) is in the
    // foundation slot at once, the sprite starts from the old spot drawn above the rest, and lands back at rest
    // with its draw order restored
    [TestCase]
    public void FastMoveGlidesOnlyTheSpriteFromTheOldSpot()
    {
        BuildBoard();
        Fill(_hearts, 4);
        Card card = Place(_tableau, Suit.Hearts, 5, true);
        using ISceneRunner runner = ISceneRunner.Load(_root, true, true);
        Sprite2D sprite = SpriteOf(card);
        Vector2 spriteStart = sprite.GlobalPosition;
        Vector2 spriteRest = sprite.Position;
        AssertThat(spriteStart.DistanceTo(_hearts.GlobalPosition)).IsGreater(50f);

        EmitClick(card, MouseButton.Right, true);

        AssertThat(card.GlobalPosition.DistanceTo(_hearts.GlobalPosition)).IsLess(0.01f);
        AssertThat(sprite.GlobalPosition.DistanceTo(spriteStart)).IsLess(0.01f);
        AssertThat(sprite.ZIndex).IsGreater(0);

        FinishGlide(card);

        AssertThat(sprite.Position.DistanceTo(spriteRest)).IsLess(0.01f);
        AssertThat(sprite.ZIndex).IsEqual(0);
    }

    // Rule: a gliding card can't be picked up until it lands, and can be once it has
    [TestCase]
    public void GlidingCardCannotBePickedUpUntilItLands()
    {
        BuildBoard();
        Fill(_hearts, 4);
        Card card = Place(_tableau, Suit.Hearts, 5, true);
        using ISceneRunner runner = ISceneRunner.Load(_root, true, true);
        EmitClick(card, MouseButton.Right, true);

        EmitClick(card, MouseButton.Left, true);
        AssertThat(card.GetParent()).IsSame(_hearts);

        FinishGlide(card);
        EmitClick(card, MouseButton.Left, true);
        AssertThat(card.GetParent()).IsSame(_dragLayer);
    }

    // Rule: the move counts the moment it's made, so the next card of the suit can follow while the previous
    // one is still gliding (spamming right-click down a sequence)
    [TestCase]
    public void ChainedFastMoveIsAcceptedWhileThePreviousCardGlides()
    {
        BuildBoard();
        Fill(_hearts, 4);
        Card first = Place(_tableau, Suit.Hearts, 5, true);
        Card second = Place(_waste, Suit.Hearts, 6, true);
        using ISceneRunner runner = ISceneRunner.Load(_root, true, true);
        Sprite2D firstSprite = SpriteOf(first);
        Vector2 firstRest = firstSprite.Position;

        EmitClick(first, MouseButton.Right, true);
        EmitClick(second, MouseButton.Right, true);

        AssertThat(firstSprite.Position.DistanceTo(firstRest)).IsGreater(1f);
        AssertThat(second.CurrentPile).IsSame(_hearts);
        AssertThat(_hearts.TopCard).IsSame(second);
    }
}
