using ClipMate.Core.Models;

namespace ClipMate.Core.Services.Abstractions;

/// <summary>
/// Remembers the last change to the text of clips for Edit > Undo, which is one level deep. Edits and the text tools can be
/// undone; creating, moving and deleting clips can't.
/// </summary>
public interface IUndoService
{
    /// <summary>
    /// The change Undo would undo, or null if there is none.
    /// </summary>
    UndoableTextChange? LastChange { get; }

    /// <summary>
    /// Raised when <see cref="LastChange" /> changes.
    /// </summary>
    event EventHandler? LastChangeChanged;

    /// <summary>
    /// Remembers a change, in place of the one before.
    /// </summary>
    void Record(UndoableTextChange change);

    /// <summary>
    /// Forgets a change that was undone, unless a newer one has replaced it.
    /// </summary>
    void Forget(UndoableTextChange change);
}
