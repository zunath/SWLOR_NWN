using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Quests;

namespace SWLOR.Game.Server.Feature.QuestDefinition
{
    /// <summary>The capstone proofs of <see cref="CapstoneProofDefinitions"/>, handed to the Quests service that registers them.</summary>
    public sealed class CapstoneProofCatalog : ICapstoneProofCatalog
    {
        public IReadOnlyList<CapstoneProofDefinition> All => CapstoneProofDefinitions.All;
    }
}
