using Godot;
using System;

/// <summary>
/// The board pools <see cref="Solitaire"/> rolls from during its Setup, each pool rated with a difficulty band
/// <para>Shared as a <c>.tres</c>; the roll happens per spawn, nothing is decided in advance</para>
/// </summary>
[GlobalClass]
public partial class SolitaireBoardCatalog : Resource
{
    /// <summary>
    /// The board pools to pick from
    /// </summary>
    [Export] public Godot.Collections.Array<SolitaireBoardEntry> Entries { get; set; } = new();

    /// <summary>
    /// Rolls a board for <paramref name="difficulty"/>: a pool among those whose band contains it or, when none
    /// does, among those whose band lies nearest (see <see cref="DifficultyBands.PickNearest"/>), then a random
    /// board from that pool. Null for an empty catalog
    /// </summary>
    /// <exception cref="InvalidOperationException">An entry is mis-authored (empty slot, no boards, an empty board
    /// slot, or an inverted band).</exception>
    public SolitaireBoard? Pick(int difficulty)
    {
        string owner = $"SolitaireBoardCatalog '{ResourcePath}'";

        // Payload check first, over every entry so a broken pool can't hide behind the roll; empty slots are left
        // for PickNearest to report
        for (int i = 0; i < Entries.Count; i++)
        {
            SolitaireBoardEntry? entry = Entries[i];
            if (entry == null) { continue; }
            if (entry.Boards.Count == 0) { throw new InvalidOperationException($"{owner}: entry {i} has no Boards"); }
            for (int j = 0; j < entry.Boards.Count; j++)
            {
                if (entry.Boards[j] == null) { throw new InvalidOperationException($"{owner}: entry {i} has an empty board at {j}"); }
            }
        }

        SolitaireBoardEntry? picked = DifficultyBands.PickNearest(Entries, difficulty, owner);
        if (picked == null) { return null; }
        return picked.Boards[GD.RandRange(0, picked.Boards.Count - 1)];
    }
}
