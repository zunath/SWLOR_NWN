namespace SWLOR.Game.Server.Domain.Character
{
    public class PerkRequirementQuest : IPerkRequirement
    {
        public string QuestId { get; }

        public PerkRequirementQuest(string questId)
        {
            QuestId = questId;
        }

        public PerkRequirementCategory Category => PerkRequirementCategory.Quest;
    }
}
