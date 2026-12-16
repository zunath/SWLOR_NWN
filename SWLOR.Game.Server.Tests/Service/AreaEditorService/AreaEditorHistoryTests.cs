using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorHistoryTests
{
    private static AreaEditorTileChange Change(int col, int from, int to)
    {
        return new AreaEditorTileChange(col, 0, new AreaEditorTile(from, 0, 0), new AreaEditorTile(to, 0, 0));
    }

    /// <summary>Checks an empty history has nothing to undo or redo.</summary>
    [Test]
    public void Empty_HasNothingToUndoOrRedo()
    {
        var history = new AreaEditorHistory();

        history.CanUndo.Should().BeFalse();
        history.CanRedo.Should().BeFalse();
        history.Undo().Should().BeEmpty();
        history.Redo().Should().BeEmpty();
    }

    /// <summary>Checks empty edits are not recorded.</summary>
    [Test]
    public void Push_IgnoresEmptyChanges()
    {
        var history = new AreaEditorHistory();

        history.Push(new List<AreaEditorTileChange>());
        history.Push(null);

        history.CanUndo.Should().BeFalse();
    }

    /// <summary>Checks undo returns the latest edit reversed in reverse order and redo returns it as it was.</summary>
    [Test]
    public void UndoThenRedo_ReturnsReversedThenOriginalChanges()
    {
        var history = new AreaEditorHistory();
        var first = new[] { Change(0, 1, 2) };
        var second = new[] { Change(1, 1, 2), Change(2, 1, 3) };
        history.Push(first);
        history.Push(second);

        var undone = history.Undo();
        undone.Should().Equal(Change(2, 3, 1), Change(1, 2, 1));
        history.CanRedo.Should().BeTrue();

        var undoneAgain = history.Undo();
        undoneAgain.Should().Equal(Change(0, 2, 1));
        history.CanUndo.Should().BeFalse();

        history.Redo().Should().Equal(first);
        history.Redo().Should().Equal(second);
        history.CanRedo.Should().BeFalse();
        history.CanUndo.Should().BeTrue();
    }

    /// <summary>Checks a new edit discards the redo stack.</summary>
    [Test]
    public void Push_ClearsRedo()
    {
        var history = new AreaEditorHistory();
        history.Push(new[] { Change(0, 1, 2) });
        history.Undo();
        history.CanRedo.Should().BeTrue();

        history.Push(new[] { Change(1, 1, 2) });

        history.CanRedo.Should().BeFalse();
        history.Redo().Should().BeEmpty();
    }

    /// <summary>Checks only the newest fifty edits are kept.</summary>
    [Test]
    public void Push_DropsTheOldestBeyondCapacity()
    {
        var history = new AreaEditorHistory();
        for (var i = 0; i < AreaEditorHistory.Capacity + 5; i++)
            history.Push(new[] { Change(i, 0, 1) });

        var undone = 0;
        AreaEditorTileChange last = default;
        while (history.CanUndo)
        {
            last = history.Undo().Single();
            undone++;
        }

        undone.Should().Be(AreaEditorHistory.Capacity);
        last.Col.Should().Be(5);
    }

    /// <summary>Checks Clear forgets both stacks.</summary>
    [Test]
    public void Clear_ForgetsEverything()
    {
        var history = new AreaEditorHistory();
        history.Push(new[] { Change(0, 1, 2) });
        history.Push(new[] { Change(1, 1, 2) });
        history.Undo();

        history.Clear();

        history.CanUndo.Should().BeFalse();
        history.CanRedo.Should().BeFalse();
    }
}
