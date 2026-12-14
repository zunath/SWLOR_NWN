using System.Collections.Generic;

namespace SWLOR.Game.Server.Entity
{
    /// <summary>
    /// Small server-wide facts about the last module boot. Each area's baked spawn points live in their own
    /// <see cref="AreaWalkmesh"/> record, so startup never has to read or write every area's points at once.
    /// </summary>
    public class ModuleCache: EntityBase
    {
        public const string RecordId = "SWLOR_CACHE";

        public ModuleCache()
        {
            Id = RecordId;
            WalkmeshAreaResrefs = new List<string>();
        }

        public int LastModuleMTime { get; set; }
        public int WalkmeshBakeVersion { get; set; }

        /// <summary>
        /// The areas the last bake stored an <see cref="AreaWalkmesh"/> record for.
        /// </summary>
        public List<string> WalkmeshAreaResrefs { get; set; }
    }
}
