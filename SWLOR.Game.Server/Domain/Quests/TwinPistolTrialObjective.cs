using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>The runtime trial awards proof only after the requested combat actions succeed.</summary>
    public sealed class TwinPistolTrialObjective : IQuestObjective
    {
        public KeyItemType Proof { get; }
        public string Description { get; }

        public TwinPistolTrialObjective(KeyItemType proof, string description)
        {
            Proof = proof;
            Description = description;
        }
    }
}
