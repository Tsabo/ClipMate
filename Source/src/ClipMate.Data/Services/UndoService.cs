using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;

namespace ClipMate.Data.Services;

/// <inheritdoc />
public class UndoService : IUndoService
{
    /// <inheritdoc />
    public UndoableTextChange? LastChange { get; private set; }

    /// <inheritdoc />
    public event EventHandler? LastChangeChanged;

    /// <inheritdoc />
    public void Record(UndoableTextChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        LastChange = change;
        LastChangeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Forget(UndoableTextChange change)
    {
        if (!ReferenceEquals(LastChange, change))
            return;

        LastChange = null;
        LastChangeChanged?.Invoke(this, EventArgs.Empty);
    }
}
