using System;
using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>The outcome of one edit: refused with a message, or accepted with the cells that changed.</summary>
    public sealed class AreaEditorEditResult
    {
        private AreaEditorEditResult(bool accepted, string message, IReadOnlyList<AreaEditorTileChange> changes)
        {
            Accepted = accepted;
            Message = message ?? string.Empty;
            Changes = changes ?? Array.Empty<AreaEditorTileChange>();
        }

        /// <summary>True when the edit was valid. An accepted edit may still carry zero changes.</summary>
        public bool Accepted { get; }

        /// <summary>Player-facing text, empty when there is nothing to say.</summary>
        public string Message { get; }

        /// <summary>The cells whose tile actually differs. Never null.</summary>
        public IReadOnlyList<AreaEditorTileChange> Changes { get; }

        /// <summary>A refused edit with a player-facing reason.</summary>
        public static AreaEditorEditResult Refused(string message)
        {
            return new AreaEditorEditResult(false, message, Array.Empty<AreaEditorTileChange>());
        }

        /// <summary>An accepted edit with its changes (possibly none).</summary>
        public static AreaEditorEditResult Applied(IReadOnlyList<AreaEditorTileChange> changes)
        {
            return new AreaEditorEditResult(true, string.Empty, changes);
        }
    }
}
