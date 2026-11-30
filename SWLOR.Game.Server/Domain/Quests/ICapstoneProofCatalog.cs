using System.Collections.Generic;

namespace SWLOR.Game.Server.Domain.Quests
{
    /// <summary>
    /// The capstone proofs the quest definitions name. Quests owns the port so the proof service reads them without naming
    /// content; the quest content implements it.
    /// </summary>
    public interface ICapstoneProofCatalog
    {
        /// <summary>Every capstone proof, in registration order.</summary>
        IReadOnlyList<CapstoneProofDefinition> All { get; }
    }
}
