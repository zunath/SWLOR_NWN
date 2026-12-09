using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.World
{
    /// <summary>
    /// The area cache: the logic and state that used to be a static class, moved here unchanged. The event handlers
    /// run on the container's instance; static callers reach it through <c>GameServices.Area</c>.
    /// </summary>
    public class AreaService : IAreaService
    {
        private readonly IDBService _db;

        // Built from the areas of the world at boot. Carried, not rebuilt, on a hot reload: the world by then may hold area
        // instances made since boot (CreateArea), which a server that never reloads keeps out of this cache.
        [field: ReloadState(ReloadStateKind.Carried)]
        private Dictionary<string, uint> AreasByResref { get; } = new();
        [field: ReloadState(ReloadStateKind.Carried)]
        private Dictionary<uint, List<uint>> PlayersByArea { get; } = new();

        // The area resrefs of the property instance templates. The property catalog records them as the module cache builds
        // it (mod_cache_bef, on boot and on a reload), before RemoveInstancesFromCache reads them (mod_load).
        [ReloadState(ReloadStateKind.Runtime)]
        private readonly List<string> _instanceTemplateResrefs = new();

        public AreaService(IDBService db)
        {
            _db = db;
        }

        public uint CreateInstance(string sourceResref, string newTag = "", string newName = "")
        {
            var area = CreateArea(sourceResref, newTag, newName);
            if (GetIsObjectValid(area))
                RegisterEvents(area);

            return area;
        }

        public void RegisterEvents(uint area)
        {
            SetEventScript(area, EventScript.Area_OnEnter, ScriptName.OnAreaEnter);
            SetEventScript(area, EventScript.Area_OnExit, ScriptName.OnAreaExit);
            SetEventScript(area, EventScript.Area_OnHeartbeat, string.Empty); // Disabled for performance reasons
            SetEventScript(area, EventScript.Area_OnUserDefined, ScriptName.OnAreaUserDefined);
        }

        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheBefore)]
        public void CacheData()
        {
            CacheAreasByResref();

            Console.WriteLine($"Loaded {AreasByResref.Count} areas by resref.");
        }

        /// <summary>
        /// Caches all areas by their resref.
        /// </summary>
        private void CacheAreasByResref()
        {
            for (var area = GetFirstArea(); GetIsObjectValid(area); area = GetNextArea())
            {
                var resref = GetResRef(area);
                AreasByResref[resref] = area;
            }
        }

        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void RemoveInstancesFromCache()
        {
            // Scheduled flights clone this template without a property layout definition.
            // Keep flight coordinates out of persistent player locations.
            AreasByResref.Remove(ShuttleFlightService.ShuttleInteriorResref);

            foreach (var areaResref in _instanceTemplateResrefs)
            {
                if (AreasByResref.ContainsKey(areaResref))
                    AreasByResref.Remove(areaResref);
            }
        }

        public void RecordInstanceTemplateResrefs(IEnumerable<string> resrefs)
        {
            _instanceTemplateResrefs.Clear();
            _instanceTemplateResrefs.AddRange(resrefs);
        }

        public uint GetAreaByResref(string resref)
        {
            if (!AreasByResref.ContainsKey(resref))
                return OBJECT_INVALID;

            return AreasByResref[resref];
        }

        public Dictionary<string, uint> GetAreas()
        {
            return AreasByResref;
        }

        public List<uint> GetPlayersInArea(uint area)
        {
            if (!PlayersByArea.ContainsKey(area))
                return new List<uint>();

            return PlayersByArea[area].ToList();
        }

        [NWNEventHandler(ScriptName.OnAreaEnter)]
        public void EnterArea()
        {
            var player = GetEnteringObject();
            if (!GetIsPC(player))
                return;

            var area = OBJECT_SELF;
            if (!PlayersByArea.ContainsKey(area))
                PlayersByArea[area] = new List<uint>();

            if(!PlayersByArea[area].Contains(player))
                PlayersByArea[area].Add(player);

            // Handle DM created Area Notes
            var query = new DBQuery<AreaNote>()
                .AddFieldSearch(nameof(AreaNote.AreaResref), GetResRef(area), false)
                .OrderBy(nameof(AreaNote.AreaResref));
            var notes = _db.Search(query)
                .ToList();

            if (notes.Count > 0)
            {
                var prefix = GetName(area) + ": ";
                var message = string.Empty;
                foreach (var note in notes)
                {
                    message += note.PublicText;
                }

                if (!string.IsNullOrWhiteSpace(message.Trim()))
                {
                    SendMessageToPC(player, ColorToken.Purple(prefix + message));
                }
            }
        }

        [NWNEventHandler(ScriptName.OnAreaExit)]
        public void ExitArea()
        {
            var player = GetExitingObject();
            if (!GetIsPC(player))
                return;

            var area = OBJECT_SELF;
            RemoveFromCache(player, area);
        }

        /// <summary>
        /// When a player or DM disconnects, remove them from the cache.
        /// </summary>
        [NWNEventHandler(ScriptName.OnClientDisconnectBefore)]
        public void DisconnectBefore()
        {
            var player = OBJECT_SELF;
            if (!GetIsPC(player))
                return;

            var area = GetArea(player);
            RemoveFromCache(player, area);
        }

        private void RemoveFromCache(uint player, uint area)
        {
            if (!PlayersByArea.ContainsKey(area))
                PlayersByArea[area] = new List<uint>();

            if (PlayersByArea[area].Contains(player))
                PlayersByArea[area].Remove(player);
        }
    }
}
