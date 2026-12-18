using Godot;

/// <summary>
/// One pool of boards a <see cref="SolitaireBoardCatalog"/> can pick, with the band of difficulties the whole pool is
/// rated for (inherited from <see cref="DifficultyBandEntry"/>)
/// <para>A pool rather than a single board per entry, by decision: pre-generated pools hold dozens of boards each</para>
/// </summary>
[GlobalClass]
public partial class SolitaireBoardEntry : DifficultyBandEntry
{
    /// <summary>
    /// The boards in this pool; one is rolled at random once the pool is picked
    /// </summary>
    [Export] public Godot.Collections.Array<SolitaireBoard> Boards { get; set; } = new();
}
