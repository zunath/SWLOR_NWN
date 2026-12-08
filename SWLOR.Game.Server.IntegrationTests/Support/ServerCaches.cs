using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Quests;
using static SWLOR.Game.Server.Composition.GameServices;

namespace SWLOR.Game.Server.IntegrationTests.Support;

/// <summary>
/// The caches the server fills at the module-cache boot step. A converted service holds its cache on its instance, and
/// each test builds its own container, so a test whose game code reads them calls this from its <c>[SetUp]</c>.
/// </summary>
public static class ServerCaches
{
    /// <summary>Registers the skill definitions, as <c>Skill.CacheData</c> does at boot.</summary>
    public static void EnsureSkills() => Skill.CacheData();

    /// <summary>
    /// Registers the perk definitions, as <c>Perk.CacheData</c> does at boot (it needs the skill definitions too), and the
    /// skill, beast role and quest requirement checks that the same boot step registers with the rebuilt perk table.
    /// </summary>
    public static void EnsurePerks()
    {
        EnsureSkills();
        Perk.CacheData();
        foreach (var check in new object[] { Skill, BeastMastery, Quest }.Cast<IPerkRequirementCheck>())
            Perk.RegisterRequirementCheck(check);
    }

    /// <summary>
    /// Gives the quest registry and the quest encounters the objective checker and the quest lifecycle, by running the module-cache
    /// boot handlers <c>QuestObjectiveService.RegisterQuestRules</c> and <c>QuestLifecycleService.RegisterQuestLifecycle</c> on the
    /// container's instances. The handlers are not on the service interfaces, so the instances are read as their classes.
    /// </summary>
    public static void EnsureQuests()
    {
        ((QuestObjectiveService)QuestObjective).RegisterQuestRules();
        ((QuestLifecycleService)QuestLifecycle).RegisterQuestLifecycle();
    }
}
