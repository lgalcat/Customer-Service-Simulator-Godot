using Godot;

/// <summary>
/// One level preset a <see cref="SnakeLevelCatalog"/> can pick, with the band of difficulties it's rated for
/// (inherited from <see cref="DifficultyBandEntry"/>)
/// </summary>
[GlobalClass]
public partial class SnakeLevelEntry : DifficultyBandEntry
{
    /// <summary>
    /// The level preset
    /// </summary>
    [Export] public SnakeLevel? Level { get; set; }
}
