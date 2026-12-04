using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Crafting;

namespace SWLOR.Game.Server.Domain.Crafting
{
    /// <inheritdoc cref="IProspectingService" />
    public class ProspectingService : IProspectingService
    {
        public ProspectingService(
            IActivityService activity,
            IDBService db,
            IGuiService gui,
            ILootService loot,
            INamedAnimationService namedAnimation,
            ISkillService skill,
            ICraftService craft)
        {
            World = new NwnProspectingWorld(activity, db, gui, loot, namedAnimation, skill, craft);
        }

        /// <inheritdoc />
        public NwnProspectingWorld World { get; }
    }
}
