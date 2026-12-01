using Godot;
using System;

/// <summary>
/// A Snake level preset: the board, the body's starting length, the fruits to eat and the speed, picked during
/// <see cref="Snake.Setup"/>. Every value is played as is (one preset is one exact round)
/// <para><see cref="Validate"/> also guarantees that a respawn always finds room: see its rules</para>
/// </summary>
[GlobalClass]
public partial class SnakeLevel : Resource
{
    // Smallest board side and starting length a round is played with
    private const int MinSide = 5;
    private const int MinStartLength = 3;

    /// <summary>
    /// Columns on the board
    /// </summary>
    [ExportGroup("Board")]
    [Export] public int Width { get; set; } = 16;

    /// <summary>
    /// Rows on the board
    /// </summary>
    [Export] public int Height { get; set; } = 12;

    /// <summary>
    /// Cells the body starts with
    /// </summary>
    [ExportGroup("Round")]
    [Export] public int StartLength { get; set; } = 4;

    /// <summary>
    /// Fruits on the board from the start; eating them all wins
    /// </summary>
    [Export] public int Fruits { get; set; } = 5;

    /// <summary>
    /// Cells the body moves per second, constant through the round
    /// </summary>
    [Export] public float StepsPerSecond { get; set; } = 7f;

    /// <summary>
    /// The longest the body can be when it dies: the starting length plus every fruit but the last (eating the last
    /// one wins)
    /// </summary>
    public int LongestBody => StartLength + Fruits - 1;

    /// <summary>
    /// Checks the preset is playable: a board of at least 5x5, a body of at least 3, at least one fruit and a positive
    /// speed. It also guarantees room for a straight respawn at <see cref="LongestBody"/>: with fewer fruits than
    /// rows, some row has none (more rows than fruits), so a body no longer than a row always fits in it; the same
    /// holds for columns. One of the two must hold
    /// </summary>
    /// <exception cref="InvalidOperationException">The preset is mis-authored.</exception>
    public void Validate()
    {
        string level = string.IsNullOrEmpty(ResourcePath) ? ResourceName : ResourcePath;
        if (Width < MinSide) { throw new InvalidOperationException($"SnakeLevel '{level}': Width {Width} must be at least {MinSide}"); }
        if (Height < MinSide) { throw new InvalidOperationException($"SnakeLevel '{level}': Height {Height} must be at least {MinSide}"); }
        if (StartLength < MinStartLength) { throw new InvalidOperationException($"SnakeLevel '{level}': StartLength {StartLength} must be at least {MinStartLength}"); }
        if (Fruits < 1) { throw new InvalidOperationException($"SnakeLevel '{level}': Fruits {Fruits} must be at least 1"); }
        if (!(StepsPerSecond > 0)) { throw new InvalidOperationException($"SnakeLevel '{level}': StepsPerSecond {StepsPerSecond} must be above 0"); }

        bool fitsARow = LongestBody <= Width && Fruits < Height;
        bool fitsAColumn = LongestBody <= Height && Fruits < Width;
        if (!fitsARow && !fitsAColumn)
        {
            throw new InvalidOperationException($"SnakeLevel '{level}': a respawn may find no room on the {Width}x{Height} board: "
                + $"the body can reach {LongestBody} cells, which must fit in a row with fewer fruits ({Fruits}) than rows, "
                + "or in a column with fewer fruits than columns");
        }
    }
}
