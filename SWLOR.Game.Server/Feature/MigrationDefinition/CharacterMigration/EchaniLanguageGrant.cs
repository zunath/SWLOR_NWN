using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.MigrationService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.MigrationDefinition.CharacterMigration;

/// <summary>
/// Masters the Echani language for characters created as Echani before it existed, as character creation now does.
/// </summary>
internal static class EchaniLanguageGrant
{
    internal static void MigrateCharacter(SavedCharacter character)
    {
        if (!character.AppliesRecordEffects || character.ReadInteger("Race") != (int)RacialType.Echani)
            return;

        Master(character.Record);
    }

    /// <summary>
    /// Matches <see cref="Language.Master"/>, reading the rank cap from the skill definition because the skill cache
    /// is not loaded when characters upgrade.
    /// </summary>
    internal static void Master(Player player)
    {
        var maxRank = SkillType.Echani.GetAttribute<SkillType, SkillAttribute>().MaxRank;
        if (!player.Skills.TryGetValue(SkillType.Echani, out var skill))
        {
            skill = new PlayerSkill();
            player.Skills[SkillType.Echani] = skill;
        }

        skill.Rank = maxRank;
        skill.XP = Skill.GetRequiredXP(maxRank) - 1;
    }
}
