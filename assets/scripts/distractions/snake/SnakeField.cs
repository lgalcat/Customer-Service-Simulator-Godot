using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// The whole rule set of the Snake minigame, with no node: the grid, the body, the fruits, turns and steps
/// <para>The body is one ordered list of cells, head first; the tail is just its last cell. The body waits (doesn't
/// move) until the first accepted direction, both at the start and after every <see cref="Respawn"/>, then moves one
/// cell per <see cref="Step"/>. Eating a fruit grows the body on the following step, through the tail: the tail stays
/// put once, so a new segment appears where it would have left. Moving out of the board or into the body is fatal,
/// except into the tail's cell when the body isn't growing on that step (the tail leaves it on the same step). A
/// fatal move leaves the body where it was. Eating the last fruit clears the field. Once dead or cleared, every
/// move is a no-op until <see cref="Respawn"/> (which does nothing on a cleared field)</para>
/// </summary>
public class SnakeField
{
    /// <summary>
    /// What a <see cref="Step"/> did
    /// </summary>
    public enum StepResult
    {
        /// <summary>Nothing happened: the body is waiting, dead, or the field is cleared</summary>
        Ignored,
        /// <summary>The body moved one cell</summary>
        Moved,
        /// <summary>The body moved onto a fruit and ate it (it grows on the next step); fruits remain</summary>
        Ate,
        /// <summary>The move was fatal; the body stays where it was</summary>
        Died,
        /// <summary>The body ate the last fruit</summary>
        Cleared
    }

    /// <summary>
    /// What a cell shows
    /// </summary>
    public enum CellContent { Empty, Fruit, Body, Head }

    // Turns that can wait for their step; a key beyond this is dropped
    private const int MaxQueuedTurns = 2;
    // Search steps the bent-path respawn fallback may spend before giving up
    private const int BentPathBudget = 20000;

    private static readonly Vector2I[] Cardinals = { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right };

    // Head first; _occupied mirrors it for lookups
    private readonly LinkedList<Vector2I> _body = new();
    private readonly HashSet<Vector2I> _occupied = new();
    private readonly HashSet<Vector2I> _fruits = new();
    private readonly List<Vector2I> _queuedTurns = new();

    /// <summary>
    /// Columns on the board
    /// </summary>
    public int Width { get; }

    /// <summary>
    /// Rows on the board
    /// </summary>
    public int Height { get; }

    /// <summary>
    /// The direction the body faces: of its last move, or from the second cell to the head while it waits. A
    /// queued turn only changes it when its step comes
    /// </summary>
    public Vector2I Direction { get; private set; }

    /// <summary>
    /// Steps on which the tail will stay put (one per fruit eaten and not grown yet)
    /// </summary>
    public int PendingGrowth { get; private set; }

    /// <summary>
    /// True until the first accepted direction, at the start and after every <see cref="Respawn"/>; steps are
    /// ignored meanwhile
    /// </summary>
    public bool IsWaiting { get; private set; } = true;

    /// <summary>
    /// True after a fatal move, until <see cref="Respawn"/>
    /// </summary>
    public bool IsDead { get; private set; }

    /// <summary>
    /// True once the last fruit has been eaten
    /// </summary>
    public bool IsCleared { get; private set; }

    /// <summary>
    /// The body's cells, head first
    /// </summary>
    public IReadOnlyCollection<Vector2I> Body => _body;

    /// <summary>
    /// The fruits still on the board
    /// </summary>
    public IReadOnlyCollection<Vector2I> Fruits => _fruits;

    /// <summary>
    /// Turns accepted and waiting for their step, oldest first (at most two)
    /// </summary>
    public IReadOnlyList<Vector2I> QueuedTurns => _queuedTurns;

    /// <summary>
    /// The body's first cell
    /// </summary>
    public Vector2I Head => _body.First!.Value;

    /// <summary>
    /// The body's last cell
    /// </summary>
    public Vector2I Tail => _body.Last!.Value;

    /// <summary>
    /// Cells the body occupies (not counting growth still pending)
    /// </summary>
    public int Length => _body.Count;

    /// <summary>
    /// Fruits still on the board
    /// </summary>
    public int FruitsLeft => _fruits.Count;

    /// <summary>
    /// Builds a field with a known body and fruits (for tests and authored boards); it starts waiting
    /// </summary>
    /// <param name="bodyHeadFirst">At least two cells, head first, each next to the one before it.</param>
    /// <param name="fruitCells">At least one fruit, none on the body.</param>
    /// <exception cref="ArgumentException">The board, body or fruits are malformed.</exception>
    public SnakeField(int width, int height, IEnumerable<Vector2I> bodyHeadFirst, IEnumerable<Vector2I> fruitCells)
    {
        if (width < 2) { throw new ArgumentOutOfRangeException(nameof(width), $"SnakeField: width {width} must be at least 2"); }
        if (height < 2) { throw new ArgumentOutOfRangeException(nameof(height), $"SnakeField: height {height} must be at least 2"); }
        Width = width;
        Height = height;

        var body = new List<Vector2I>(bodyHeadFirst);
        if (body.Count < 2) { throw new ArgumentException($"SnakeField: the body has {body.Count} cells, at least 2 needed", nameof(bodyHeadFirst)); }
        for (int i = 0; i < body.Count; i++)
        {
            if (!IsInside(body[i])) { throw new ArgumentOutOfRangeException(nameof(bodyHeadFirst), $"SnakeField: body cell {body[i]} is outside the {width}x{height} board"); }
            if (i > 0 && !IsCardinal(body[i - 1] - body[i])) { throw new ArgumentException($"SnakeField: body cells {body[i - 1]} and {body[i]} aren't next to each other", nameof(bodyHeadFirst)); }
        }
        PlaceBody(body);
        if (_occupied.Count != body.Count) { throw new ArgumentException("SnakeField: the body crosses itself", nameof(bodyHeadFirst)); }

        foreach (Vector2I fruit in fruitCells)
        {
            if (!IsInside(fruit)) { throw new ArgumentOutOfRangeException(nameof(fruitCells), $"SnakeField: fruit {fruit} is outside the {width}x{height} board"); }
            if (_occupied.Contains(fruit)) { throw new ArgumentException($"SnakeField: fruit {fruit} is on the body", nameof(fruitCells)); }
            if (!_fruits.Add(fruit)) { throw new ArgumentException($"SnakeField: fruit {fruit} is listed twice", nameof(fruitCells)); }
        }
        if (_fruits.Count == 0) { throw new ArgumentException("SnakeField: at least one fruit is needed", nameof(fruitCells)); }
    }

    /// <summary>
    /// Builds a field with a straight body of <paramref name="startLength"/> cells at a random spot and facing, and
    /// <paramref name="fruits"/> fruits scattered at random, none on the body nor on the
    /// <paramref name="freeRun"/> cells straight ahead of the head
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The values can't make a board.</exception>
    public static SnakeField CreateRandom(int width, int height, int startLength, int fruits, int freeRun = 0)
    {
        if (width < 2) { throw new ArgumentOutOfRangeException(nameof(width), $"SnakeField: width {width} must be at least 2"); }
        if (height < 2) { throw new ArgumentOutOfRangeException(nameof(height), $"SnakeField: height {height} must be at least 2"); }
        int longest = Math.Max(width, height);
        if (startLength < 2 || startLength > longest) { throw new ArgumentOutOfRangeException(nameof(startLength), $"SnakeField: start length {startLength} must be between 2 and {longest} on a {width}x{height} board"); }
        if (freeRun < 0) { throw new ArgumentOutOfRangeException(nameof(freeRun), $"SnakeField: free run {freeRun} can't be negative"); }
        int room = width * height - startLength - freeRun;
        if (fruits < 1 || fruits > room) { throw new ArgumentOutOfRangeException(nameof(fruits), $"SnakeField: {fruits} fruits must be between 1 and {room} on a {width}x{height} board with a {startLength}-cell body and a free run of {freeRun}"); }

        // The board is empty, so a straight placement always exists for a length that fits the longest side
        List<Vector2I> body = PickStraightBody(width, height, startLength, new HashSet<Vector2I>())!;

        var reserved = new HashSet<Vector2I>(body);
        Vector2I facing = body[0] - body[1];
        for (int i = 1; i <= freeRun; i++) { reserved.Add(body[0] + facing * i); }

        var candidates = new List<Vector2I>();
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var cell = new Vector2I(x, y);
                if (!reserved.Contains(cell)) { candidates.Add(cell); }
            }
        }
        // Only the first "fruits" slots need shuffling: each one takes a uniform pick from the cells not yet chosen
        for (int i = 0; i < fruits; i++)
        {
            int j = GD.RandRange(i, candidates.Count - 1);
            (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
        }
        return new SnakeField(width, height, body, candidates.GetRange(0, fruits));
    }

    /// <summary>
    /// Whether <paramref name="cell"/> is on the board
    /// </summary>
    public bool IsInside(Vector2I cell)
    {
        return cell.X >= 0 && cell.X < Width && cell.Y >= 0 && cell.Y < Height;
    }

    /// <summary>
    /// What <paramref name="cell"/> shows (empty outside the board)
    /// </summary>
    public CellContent GetContent(Vector2I cell)
    {
        if (cell == Head) { return CellContent.Head; }
        if (_occupied.Contains(cell)) { return CellContent.Body; }
        return _fruits.Contains(cell) ? CellContent.Fruit : CellContent.Empty;
    }

    /// <summary>
    /// Asks the body to head in <paramref name="direction"/>. While waiting, any direction but the reverse of
    /// <see cref="Direction"/> starts the body moving that way at once. While moving, the turn is queued for a
    /// coming step if it is 90° from the last queued direction (or from <see cref="Direction"/> when none is queued)
    /// and fewer than two turns are queued; anything else is dropped. Ignored once dead or cleared
    /// </summary>
    /// <returns>Whether the direction was accepted.</returns>
    /// <exception cref="ArgumentException"><paramref name="direction"/> isn't one of the four unit directions.</exception>
    public bool QueueTurn(Vector2I direction)
    {
        if (!IsCardinal(direction)) { throw new ArgumentException($"SnakeField: {direction} isn't a unit cardinal direction", nameof(direction)); }
        if (IsDead || IsCleared) { return false; }

        if (IsWaiting)
        {
            if (direction == -Direction) { return false; }
            // Setup movement "kickoff" state
            Direction = direction;
            IsWaiting = false;
            return true;
        }

        // Reference last queued input or default to current facing
        Vector2I reference = _queuedTurns.Count > 0 ? _queuedTurns[^1] : Direction;
        if (_queuedTurns.Count >= MaxQueuedTurns || direction == reference || direction == -reference) { return false; }
        _queuedTurns.Add(direction);
        return true;
    }

    /// <summary>
    /// Moves the body one cell, taking the oldest queued turn first
    /// </summary>
    public StepResult Step()
    {
        if (IsWaiting || IsDead || IsCleared) { return StepResult.Ignored; }

        // Check and update input buffer
        if (_queuedTurns.Count > 0)
        {
            Direction = _queuedTurns[0];
            _queuedTurns.RemoveAt(0);
        }

        Vector2I target = Head + Direction;
        bool growing = PendingGrowth > 0;
        // The tail's cell is free unless the tail stays put this step
        bool hitsBody = _occupied.Contains(target) && (growing || target != Tail);
        if (!IsInside(target) || hitsBody)
        {
            IsDead = true;
            _queuedTurns.Clear();
            return StepResult.Died;
        }

        if (growing) { PendingGrowth--; }
        else
        {
            // "Leave" last tile behind
            _occupied.Remove(Tail);
            _body.RemoveLast();
        }
        // "Move into" next tile ahead
        _body.AddFirst(target);
        _occupied.Add(target);

        if (!_fruits.Remove(target)) { return StepResult.Moved; }
        PendingGrowth++;
        if (_fruits.Count > 0) { return StepResult.Ate; }
        // Win condition verified by exhausting any other possible outcome
        IsCleared = true;
        _queuedTurns.Clear();
        return StepResult.Cleared;
    }

    /// <summary>
    /// Puts the body back on the board at a random spot, waiting, at its full length (pending growth included), on
    /// no fruit; the fruits stay where they are. A straight placement is preferred; when fruits block every one, a
    /// bent path is searched for. Does nothing on a cleared field
    /// </summary>
    /// <exception cref="InvalidOperationException">No placement could be found.</exception>
    public void Respawn()
    {
        if (IsCleared) { return; }

        // Defensive arithmetic in case snake died AFTER eating but BEFORE growing
        int length = _body.Count + PendingGrowth;
        List<Vector2I>? body = PickStraightBody(Width, Height, length, _fruits) ?? FindBentBody(length);
        if (body == null) { throw new InvalidOperationException($"SnakeField: no room to respawn a {length}-cell body on the {Width}x{Height} board with {_fruits.Count} fruits"); }

        PlaceBody(body);
        // Tidy any buffered events from failed attempt
        PendingGrowth = 0;
        _queuedTurns.Clear();
        IsDead = false;
        IsWaiting = true;
    }

    // Whether a Vector2I is one of the four unit cardinal directions.
    private static bool IsCardinal(Vector2I direction)
    {
        return Math.Abs(direction.X) + Math.Abs(direction.Y) == 1;
    }

    // Replaces the body with these cells (head first) and faces it from its second cell to its head
    // Blindly trusts the list it recieves is coherent, argument verification must be done upstream
    private void PlaceBody(List<Vector2I> headFirst)
    {
        _body.Clear();
        _occupied.Clear();
        foreach (Vector2I cell in headFirst)
        {
            _body.AddLast(cell);
            _occupied.Add(cell);
        }
        Direction = headFirst[0] - headFirst[1];
    }

    // Rolls one straight placement (any row or column, facing either way) touching no blocked cell; head first.
    // Null when none exists
    private static List<Vector2I>? PickStraightBody(int width, int height, int length, IReadOnlySet<Vector2I> blocked)
    {
        var placements = new List<(Vector2I Head, Vector2I Facing)>();
        // Find all straight line gaps that fit a "length" sized snake
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var head = new Vector2I(x, y);
                foreach (Vector2I facing in Cardinals)
                {
                    if (StraightFits(width, height, head, facing, length, blocked)) { placements.Add((head, facing)); }
                }
            }
        }
        if (placements.Count == 0) { return null; } /* No placements found */

        // Build output List from a random pick of all found placements
        (Vector2I chosenHead, Vector2I chosenFacing) = placements[GD.RandRange(0, placements.Count - 1)];
        var body = new List<Vector2I>(length);
        for (int i = 0; i < length; i++) { body.Add(chosenHead - chosenFacing * i); }
        return body;
    }

    // Whether a straight body with this head and facing (so trailing behind the head) stays inside and off blocked cells
    private static bool StraightFits(int width, int height, Vector2I head, Vector2I facing, int length, IReadOnlySet<Vector2I> blocked)
    {
        for (int i = 0; i < length; i++)
        {
            Vector2I cell = head - facing * i;
            if (cell.X < 0 || cell.X >= width || cell.Y < 0 || cell.Y >= height || blocked.Contains(cell)) { return false; }
        }
        return true;
    }

    // Searches a self-avoiding path of free cells (no fruit) from random starts, in random order, within a step
    // budget; the path's last cell becomes the head and must have a free neighbour to move into. Head first; null
    // when the budget runs out
    private List<Vector2I>? FindBentBody(int length)
    {
        var starts = new List<Vector2I>();
        // Compile all free cells
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                var cell = new Vector2I(x, y);
                if (!_fruits.Contains(cell)) { starts.Add(cell); }
            }
        }
        // Randomize list of starting cells to avoid favouring top-left starts
        Shuffle(starts);

        int budget = BentPathBudget;
        // Try random placement on all starting cells, return first viable match
        foreach (Vector2I start in starts)
        {
            var path = new List<Vector2I> { start };
            var inPath = new HashSet<Vector2I> { start };
            // Operations budget shared with helper method
            if (ExtendPath(path, inPath, length, ref budget))
            {
                path.Reverse();
                return path;
            }
            // Hard cap to avoid death-spiraling on larger maps
            if (budget <= 0) { break; }
        }
        return null;
    }

    // Depth-first extension of a tail-first path to "length" cells, backtracking on dead ends
    private bool ExtendPath(List<Vector2I> path, HashSet<Vector2I> inPath, int length, ref int budget)
    {
        Vector2I end = path[^1];
        // Check if target length has been reached
        if (path.Count == length)
        {
            // The head needs somewhere to go once a direction is chosen (a fruit counts as somewhere)
            foreach (Vector2I direction in Cardinals)
            {
                Vector2I next = end + direction;
                if (IsInside(next) && !inPath.Contains(next)) { return true; }
            }
            return false;
        }
        // Hard cap to avoid death-spiraling on larger maps (cap shared with caller)
        if (--budget <= 0) { return false; }

        var directions = new List<Vector2I>(Cardinals);
        Shuffle(directions);
        foreach (Vector2I direction in directions)
        {
            Vector2I next = end + direction;
            if (!IsInside(next) || _fruits.Contains(next) || inPath.Contains(next)) { continue; }
            path.Add(next);
            inPath.Add(next);
            // Recursive call following a DFS heuristic on a valid next cell
            if (ExtendPath(path, inPath, length, ref budget)) { return true; }
            path.RemoveAt(path.Count - 1);
            inPath.Remove(next);
            if (budget <= 0) { return false; }
        }
        return false;
    }

    // Fisher Yates suffle of a given List's elements
    private static void Shuffle<T>(List<T> items)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = GD.RandRange(0, i);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }
}
