using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Crafting
{
    public class RecipePerkRequirement: IRecipeRequirement
    {
        public PerkType PerkType { get; }
        public int RequiredLevel { get; }
        public string PerkName { get; }

        public RecipePerkRequirement(PerkType perkType, int requiredLevel, string perkName)
        {
            PerkType = perkType;
            RequiredLevel = requiredLevel;
            PerkName = perkName;
        }
    }
}
