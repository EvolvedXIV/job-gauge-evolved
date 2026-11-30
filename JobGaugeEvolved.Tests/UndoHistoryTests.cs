using JobGaugeEvolved.Windows;
using Xunit;

namespace JobGaugeEvolved.Tests;

public class UndoHistoryTests
{
    // States are strings here; the designer stores copies of the design.
    [Fact]
    public void UndoAndRedoWalkBackAndForth()
    {
        var history = new UndoHistory<string>(30);
        var current = "a";
        foreach (var next in new[] { "b", "c", "d" }) {
            history.Record(current);
            current = next;
        }

        current = history.Undo(current)!;   // d -> c
        Assert.Equal("c", current);
        current = history.Undo(current)!;   // c -> b
        Assert.Equal("b", current);
        Assert.Equal(2, history.RedoCount);

        current = history.Redo(current)!;   // b -> c
        Assert.Equal("c", current);
        current = history.Redo(current)!;   // c -> d
        Assert.Equal("d", current);
        Assert.Null(history.Redo(current));
        Assert.Equal(3, history.UndoCount);
    }

    [Fact]
    public void ANewChangeClearsWhatCouldBeRedone()
    {
        var history = new UndoHistory<string>(30);
        history.Record("a");
        var current = history.Undo("b")!;
        Assert.Equal(1, history.RedoCount);
        history.Record(current);
        Assert.Equal(0, history.RedoCount);
        Assert.Null(history.Redo("x"));
    }

    [Fact]
    public void OnlyTheLastThirtyChangesCanBeUndone()
    {
        var history = new UndoHistory<string>(30);
        for (var i = 0; i < 45; i++) {
            history.Record(i.ToString());
        }

        Assert.Equal(30, history.UndoCount);
        var current = "45";
        string? last = null;
        while (history.Undo(current) is { } previous) {
            last = previous;
            current = previous;
        }

        Assert.Equal("15", last);   // 0 to 14 were dropped, oldest first
    }

    [Fact]
    public void RedoingRespectsTheCapacityToo()
    {
        var history = new UndoHistory<string>(2);
        history.Record("a");
        history.Record("b");                       // undo: a, b
        Assert.Equal("b", history.Undo("c"));      // undo: a; redo: c
        Assert.Equal("c", history.Redo("b"));      // undo: a, b
        history.Record("c");                       // undo: b, c (a dropped)
        Assert.Equal(2, history.UndoCount);
        Assert.Equal("c", history.Undo("d"));
        Assert.Equal("b", history.Undo("c"));
        Assert.Null(history.Undo("b"));
    }

    [Fact]
    public void NothingToUndoGivesNull()
    {
        var history = new UndoHistory<string>(30);
        Assert.Null(history.Undo("a"));
        Assert.Equal(0, history.RedoCount);
        history.Record("a");
        history.Clear();
        Assert.Equal(0, history.UndoCount);
    }
}
