using Godot;
using System;

/// <summary>
/// The Snake board on screen: draws a <see cref="SnakeField"/> as one tile per cell
/// <para>Drawing only; the minigame's root reads the keys and drives the field. A dead body shows its head as a
/// crash tile</para>
/// </summary>
public partial class SnakeBoard : TileMapLayer
{
    // Atlas row layout of snake_tiles_wip.png: empty, body, head, crashed head, fruit
    private static readonly Vector2I EmptyTile = new(0, 0);
    private static readonly Vector2I BodyTile = new(1, 0);
    private static readonly Vector2I HeadTile = new(2, 0);
    private static readonly Vector2I CrashTile = new(3, 0);
    private static readonly Vector2I FruitTile = new(4, 0);

    // Atlas source in the TileSet holding the tiles above
    [Export] private int _atlasSourceId = 0;

    private SnakeField? _field;

    /// <summary>
    /// The field this board shows, once <see cref="Bind"/> has run
    /// </summary>
    public SnakeField? Field => _field;

    /// <summary>
    /// Pixel size of the bound board (cells times the TileSet's tile size); zero before <see cref="Bind"/>
    /// </summary>
    public Vector2I BoardPixelSize => _field == null || TileSet == null
        ? Vector2I.Zero
        : new Vector2I(_field.Width * TileSet.TileSize.X, _field.Height * TileSet.TileSize.Y);

    /// <summary>
    /// Shows <paramref name="field"/>, replacing any previous one; safe before tree entry
    /// </summary>
    /// <exception cref="InvalidOperationException">The board has no TileSet.</exception>
    public void Bind(SnakeField field)
    {
        if (TileSet == null) { throw new InvalidOperationException("SnakeBoard: no TileSet assigned"); }
        _field = field;
        Clear();
        Refresh();
    }

    /// <summary>
    /// Redraws every cell from the field's current state (a few hundred tiles, at step frequency)
    /// </summary>
    public void Refresh()
    {
        if (_field == null) { return; }
        for (int y = 0; y < _field.Height; y++)
        {
            for (int x = 0; x < _field.Width; x++)
            {
                var cell = new Vector2I(x, y);
                SetCell(cell, _atlasSourceId, TileFor(_field, cell));
            }
        }
    }

    private static Vector2I TileFor(SnakeField field, Vector2I cell)
    {
        return field.GetContent(cell) switch
        {
            SnakeField.CellContent.Head => field.IsDead ? CrashTile : HeadTile,
            SnakeField.CellContent.Body => BodyTile,
            SnakeField.CellContent.Fruit => FruitTile,
            _ => EmptyTile
        };
    }
}
