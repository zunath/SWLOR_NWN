using System.Collections.Generic;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Entity
{
    /// <summary>
    /// A custom area built in game with the Area Editor. This record is the listing;
    /// the area itself is stored in <see cref="AreaEditorSavedAreaData"/> under an Id derived from this one,
    /// so listing saved areas never reads the large payloads.
    /// </summary>
    public class AreaEditorSavedArea : EntityBase
    {
        [Indexed]
        public string Name { get; set; }

        public string Tileset { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }

        public string CreatedByName { get; set; }
        public string CreatedByCDKey { get; set; }
        public string LastSavedByName { get; set; }
        public DateTime DateSaved { get; set; }

        // Loaded again when the server starts. Areas without it are loaded by a DM when needed.
        public bool LoadAtBoot { get; set; }

        // Light, fog, sky, weather, music and rules as last saved; null until the first save.
        public AreaEditorAreaSettings Settings { get; set; }

        // Two-way walk-through connections to regular areas, rebuilt each time the area loads.
        public List<AreaEditorLink> Links { get; set; }

        public AreaEditorSavedArea()
        {
            Name = string.Empty;
            Tileset = string.Empty;
            CreatedByName = string.Empty;
            CreatedByCDKey = string.Empty;
            LastSavedByName = string.Empty;
            DateSaved = DateTime.UtcNow;
            Links = new List<AreaEditorLink>();
        }
    }
}
