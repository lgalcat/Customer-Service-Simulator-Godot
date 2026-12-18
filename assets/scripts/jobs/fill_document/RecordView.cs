using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// The record the player copies from, shown on <c>ComputerScreen</c>'s monitor: a part the Fill
/// Document job places there for as long as it runs. A thin <see cref="Node2D"/> root over a
/// read-only <see cref="Control"/> tree; one caption/value row per field, built by <see cref="Show"/>.
/// The order of the rows is the caller's: the view lists entries as given.
/// </summary>
public partial class RecordView : Node2D
{
    // Width of the caption column, so values line up
    [Export] private float _captionWidth = 90f;

    private Container? _rows;

    private Container Rows => _rows ??= GetNodeOrNull<Container>("Display/Rows")
        ?? throw new NullReferenceException("RecordView: missing required child 'Display/Rows'");

    /// <summary>
    /// Replaces whatever is shown with <paramref name="entries"/>, one row each, top to bottom in the
    /// order given.
    /// </summary>
    public void Show(IEnumerable<DocumentRecord.Entry> entries)
    {
        foreach (Node row in Rows.GetChildren()) { row.Free(); }

        foreach (DocumentRecord.Entry entry in entries)
        {
            var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddChild(new Label { Text = entry.Spec.Label, CustomMinimumSize = new Vector2(_captionWidth, 0) });
            row.AddChild(new Label { Text = entry.Value });
            Rows.AddChild(row);
        }
    }
}
