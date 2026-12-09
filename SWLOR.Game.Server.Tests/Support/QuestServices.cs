using SWLOR.Game.Server.Domain.Administration;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Domain.Quests;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Domain.Space;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// Builds the quest instances the way the container does (the quest registry takes the quest encounters, and the
/// encounters take the database and DM presence), for the tests of services that depend on the registry.
/// </summary>
public static class QuestServices
{
    /// <summary>A quest encounter instance with the real DM presence.</summary>
    public static QuestEncounterService CreateEncounters(IDBService db) => new(db, new DMPresenceService(FacadeForwarder.For<IDMObjectSearchService>(), FacadeForwarder.For<IGuiService>(), FacadeForwarder.For<ISpaceModeQuery>(), new DMPresenceControlService()), FacadeForwarder.For<IEnmityService>(), FacadeForwarder.For<IEnmityChangeService>(), FacadeForwarder.LazyFor<IQuestService>());

    /// <summary>
    /// The objective checker the container builds, over the given database and the registry and encounters it registers itself with (what
    /// its boot handler does). The other services are the installed container's, and the capstone proof is the given one when a test scripts it.
    /// </summary>
    public static QuestObjectiveService RegisterRules(IDBService db, IQuestService quests, IQuestEncounterService encounters, ICapstoneProofService? capstoneProof = null)
    {
        var rules = new QuestObjectiveService(db, FacadeForwarder.For<ICacheService>(), FacadeForwarder.For<IItemService>(), quests, encounters, FacadeForwarder.For<INPCGroupService>(), capstoneProof ?? FacadeForwarder.For<ICapstoneProofService>(), FacadeForwarder.For<IKeyItemService>());
        rules.RegisterQuestRules();
        return rules;
    }

    /// <summary>
    /// The quest lifecycle the container builds, over the given database, registry, encounters and objective checker, registered with the
    /// registry and the encounters (what its boot handler does). The prerequisite and reward checkers are the given ones when a test scripts
    /// them; the other services are the installed container's.
    /// </summary>
    public static QuestLifecycleService RegisterLifecycle(IDBService db, IQuestService quests, IQuestEncounterService encounters, IQuestObjectiveService objectives, IQuestPrerequisiteService? prerequisites = null, IQuestRewardService? rewards = null)
    {
        var lifecycle = new QuestLifecycleService(db, FacadeForwarder.For<IGuiService>(), FacadeForwarder.For<IKeyItemService>(), quests, encounters, FacadeForwarder.For<IConversationMenuService>(), objectives, prerequisites ?? FacadeForwarder.For<IQuestPrerequisiteService>(), rewards ?? FacadeForwarder.For<IQuestRewardService>());
        lifecycle.RegisterQuestLifecycle();
        return lifecycle;
    }

    /// <summary>A quest registry with its own quest encounters, objective checker and lifecycle, all over the given database.</summary>
    public static QuestService Create(IDBService db)
    {
        var encounters = CreateEncounters(db);
        var quests = new QuestService(db, encounters, FacadeForwarder.For<IActivityService>(), FacadeForwarder.For<ICacheService>(), FacadeForwarder.For<IConversationService>(), FacadeForwarder.For<IEnmityService>(), FacadeForwarder.For<IItemService>(), FacadeForwarder.For<IPerkService>());
        var rules = RegisterRules(db, quests, encounters);
        RegisterLifecycle(db, quests, encounters, rules);
        return quests;
    }
}
