using System;
using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>A bounded undo/redo stack of tile change sets.</summary>
    public sealed class AreaEditorHistory
    {
        /// <summary>Most edits kept for undo.</summary>
        public const int Capacity = 50;

        private readonly List<IReadOnlyList<AreaEditorTileChange>> _undo = new List<IReadOnlyList<AreaEditorTileChange>>();
        private readonly List<IReadOnlyList<AreaEditorTileChange>> _redo = new List<IReadOnlyList<AreaEditorTileChange>>();

        /// <summary>True when an edit can be undone.</summary>
        public bool CanUndo => _undo.Count > 0;

        /// <summary>True when an undone edit can be redone.</summary>
        public bool CanRedo => _redo.Count > 0;

        /// <summary>Records an applied edit. Empty edits are ignored; redo is cleared; the oldest edit is dropped beyond capacity.</summary>
        public void Push(IReadOnlyList<AreaEditorTileChange> changes)
        {
            if (changes == null || changes.Count == 0)
                return;

            _redo.Clear();
            _undo.Add(changes);
            while (_undo.Count > Capacity)
                _undo.RemoveAt(0);
        }

        /// <summary>The changes to apply to undo the latest edit (reversed, in reverse order). Empty when nothing to undo.</summary>
        public IReadOnlyList<AreaEditorTileChange> Undo()
        {
            if (_undo.Count == 0)
                return Array.Empty<AreaEditorTileChange>();

            var entry = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            _redo.Add(entry);

            var result = new List<AreaEditorTileChange>(entry.Count);
            for (var i = entry.Count - 1; i >= 0; i--)
                result.Add(entry[i].Reverse());
            return result;
        }

        /// <summary>The changes to apply to redo the latest undone edit. Empty when nothing to redo.</summary>
        public IReadOnlyList<AreaEditorTileChange> Redo()
        {
            if (_redo.Count == 0)
                return Array.Empty<AreaEditorTileChange>();

            var entry = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            _undo.Add(entry);
            return new List<AreaEditorTileChange>(entry);
        }

        /// <summary>Forgets all history.</summary>
        public void Clear()
        {
            _undo.Clear();
            _redo.Clear();
        }
    }
}
