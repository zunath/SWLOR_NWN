using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// A condition a player must meet before accepting a quest. The types keep only their values; whether a player meets one is
    /// <see cref="IQuestPrerequisiteService"/>, which has a case for each concrete type.
    /// </summary>
    public interface IQuestPrerequisite
    {
    }

    public class RequiredQuestPrerequisite : IQuestPrerequisite
    {
        public string QuestId { get; }

        public RequiredQuestPrerequisite(string questId)
        {
            QuestId = questId;
        }
    }

    public class RequiredKeyItemPrerequisite : IQuestPrerequisite
    {
        public KeyItemType KeyItemType { get; }

        public RequiredKeyItemPrerequisite(KeyItemType keyItemType)
        {
            KeyItemType = keyItemType;
        }
    }

    public class RequiredSkillRankPrerequisite : IQuestPrerequisite
    {
        public SkillType SkillType { get; }
        public int RequiredRank { get; }

        public RequiredSkillRankPrerequisite(SkillType skillType, int requiredRank)
        {
            SkillType = skillType;
            RequiredRank = requiredRank;
        }
    }

    public class RequiredFactionStandingPrerequisite : IQuestPrerequisite
    {
        public FactionType FactionType { get; }
        public int RequiredAmount { get; }

        public RequiredFactionStandingPrerequisite(FactionType faction, int requiredAmount)
        {
            FactionType = faction;
            RequiredAmount = requiredAmount;
        }
    }
}
