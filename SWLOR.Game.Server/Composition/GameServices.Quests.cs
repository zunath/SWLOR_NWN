using SWLOR.Game.Server.Domain.Quests;

namespace SWLOR.Game.Server.Composition
{
    public static partial class GameServices
    {
        /// <summary>The capstone proofs (the facade <c>Service.CapstoneProof</c> until it was removed).</summary>
        public static ICapstoneProofService CapstoneProof => FacadeAccessor.Resolve<ICapstoneProofService>();

        /// <summary>The factions and player standing (the facade <c>Service.Faction</c> until it was removed).</summary>
        public static IFactionService Faction => FacadeAccessor.Resolve<IFactionService>();

        /// <summary>The quest registry (the facade <c>Service.Quest</c> until it was removed).</summary>
        public static IQuestService Quest => FacadeAccessor.Resolve<IQuestService>();

        /// <summary>The player-authored quest contracts (the facade <c>Service.QuestContractBoard</c> until it was removed).</summary>
        public static IQuestContractBoardService QuestContractBoard => FacadeAccessor.Resolve<IQuestContractBoardService>();

        /// <summary>The quest encounters (the facade <c>SWLOR.Game.Server.Domain.Quests.QuestEncounter</c> until it was removed).</summary>
        public static IQuestEncounterService QuestEncounter => FacadeAccessor.Resolve<IQuestEncounterService>();

        /// <summary>What a quest does for a player: accept, advance, abandon, complete (a part of the quest service, which <c>QuestDetail</c> handed over in P5-12i2).</summary>
        public static IQuestLifecycleService QuestLifecycle => FacadeAccessor.Resolve<IQuestLifecycleService>();

        /// <summary>What the quest objectives do (a part of the quest service, which the objective types handed over in P5-12i1).</summary>
        public static IQuestObjectiveService QuestObjective => FacadeAccessor.Resolve<IQuestObjectiveService>();

        /// <summary>Whether a player meets a quest prerequisite (a part of the quest service, which the prerequisite types handed over in P5-12i1).</summary>
        public static IQuestPrerequisiteService QuestPrerequisite => FacadeAccessor.Resolve<IQuestPrerequisiteService>();

        /// <summary>What the quest rewards do (a part of the quest service, which the reward types handed over in P5-12i1).</summary>
        public static IQuestRewardService QuestReward => FacadeAccessor.Resolve<IQuestRewardService>();
    }
}
