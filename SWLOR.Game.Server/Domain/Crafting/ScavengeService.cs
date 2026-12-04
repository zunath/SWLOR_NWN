using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Crafting;

namespace SWLOR.Game.Server.Domain.Crafting
{
    /// <inheritdoc cref="IScavengeService" />
    public class ScavengeService : IScavengeService
    {
        public ScavengeService(
            ICacheService cache,
            IDBService db,
            IGuiService gui,
            ILootService loot,
            ISkillXPService skillXP,
            ICraftService craft)
        {
            World = new NwnScavengeWorld(cache, db, gui, loot, skillXP, craft);
        }

        /// <inheritdoc />
        public NwnScavengeWorld World { get; }
    }
}
