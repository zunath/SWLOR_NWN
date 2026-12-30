using System.Collections.Generic;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// A custom area that is loaded right now: the live area object, a mirror of its tile grid,
    /// the undo history and who is editing it.
    /// </summary>
    public sealed class AreaEditorSession
    {
        /// <summary>The Id of the saved area this was loaded from.</summary>
        public string Id { get; }

        /// <summary>The live area object.</summary>
        public uint Area { get; }

        public string Name { get; set; }
        public AreaEditorTileset Tileset { get; }

        /// <summary>The area's tiles as the editor believes them to be. Kept in step with every edit.</summary>
        public AreaEditorGrid Grid { get; }

        public AreaEditorHistory History { get; } = new AreaEditorHistory();

        /// <summary>True when the live area has tile or settings changes that are not stored yet.</summary>
        public bool IsDirty { get; set; }

        /// <summary>The CD key of the DM editing this area, or null when nobody is.</summary>
        public string EditorCDKey { get; set; }

        public string EditorName { get; set; } = string.Empty;
        public DateTime LastEditUtc { get; set; } = DateTime.MinValue;

        /// <summary>Counts applied tile changes, so open map windows know when to redraw.</summary>
        public int Revision { get; set; }

        /// <summary>The waypoints and triggers created for this area's links, inside and outside it.</summary>
        public List<uint> LinkObjects { get; } = new List<uint>();

        public AreaEditorSession(string id, uint area, string name, AreaEditorTileset tileset, AreaEditorGrid grid)
        {
            Id = id;
            Area = area;
            Name = name;
            Tileset = tileset;
            Grid = grid;
        }
    }
}
