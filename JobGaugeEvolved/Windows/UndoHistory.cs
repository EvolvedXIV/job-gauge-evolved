using System.Collections.Generic;

namespace JobGaugeEvolved.Windows;

/// <summary>
/// Undo and redo over snapshots: <see cref="Record"/> the state from before each change; <see cref="Undo"/> and
/// <see cref="Redo"/> swap the current state for the one before or after. Keeps at most <see cref="Capacity"/> undo
/// steps (the oldest go first). Only uses the BCL, so it is unit-tested.
/// </summary>
internal sealed class UndoHistory<T>(int capacity) where T : class
{
    private readonly LinkedList<T> undo = new();
    private readonly Stack<T> redo = new();

    public int Capacity { get; } = capacity;
    public int UndoCount => undo.Count;
    public int RedoCount => redo.Count;

    /// <summary>A change was made: <paramref name="before"/> is the state before it. Clears what could be redone.</summary>
    public void Record(T before)
    {
        Push(before);
        redo.Clear();
    }

    /// <summary>The state before the last change, or null; <paramref name="current"/> becomes redoable.</summary>
    public T? Undo(T current)
    {
        if (undo.Last is not { } last) {
            return null;
        }

        undo.RemoveLast();
        redo.Push(current);
        return last.Value;
    }

    /// <summary>The state the last undo left, or null; <paramref name="current"/> becomes undoable again.</summary>
    public T? Redo(T current)
    {
        if (!redo.TryPop(out var next)) {
            return null;
        }

        Push(current);
        return next;
    }

    public void Clear()
    {
        undo.Clear();
        redo.Clear();
    }

    private void Push(T state)
    {
        undo.AddLast(state);
        while (undo.Count > Capacity) {
            undo.RemoveFirst();
        }
    }
}
