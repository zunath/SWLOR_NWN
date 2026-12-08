using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Enumeration;

namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// What the guild rewards need from the Economy domain (guild names, guild points and the skill XP of a guild task). Quests sits below
    /// Economy, so the guild service registers itself with <see cref="IQuestRewardService"/> from a boot handler instead of being taken
    /// through its constructor (supply rule 3, Readmes/MaintainabilityRefactorStaticHelpers.md, D7).
    /// </summary>
    public interface IQuestRewardGiver
    {
        /// <summary>The guild's detail; its name is on the guild point reward's menu line.</summary>
        GuildAttribute GetGuild(GuildType guild);

        /// <summary>Works out the guild points a player earns for a base amount, with their rank, perk and social bonuses.</summary>
        int CalculateGPReward(uint player, GuildType guild, int baseAmount);

        /// <summary>Gives guild points to a player, ranking them up when they have enough.</summary>
        void GiveGuildPoints(uint player, GuildType guild, int amount);

        /// <summary>The skill a guild's hand-ins give XP in; <see cref="SkillType.Invalid"/> when they give none.</summary>
        SkillType GetGuildTaskXpSkill(GuildType guild);

        /// <summary>The XP a player would get now for handing in the task's items; 0 when the guild or the task gives none.</summary>
        int CalculateGuildTaskXp(uint player, GuildType guild, string resref, int quantity, bool playerProduced);
    }
}
