using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// Beast defense and resistance purities: rolling them, reading them and turning them into bonuses. Static callers reach
    /// the container's instance of this interface through <c>GameServices.BeastResistanceCalculator</c>. The members that
    /// need no service stay static on <see cref="BeastResistanceCalculatorService"/>.
    /// </summary>
    public interface IBeastResistanceCalculatorService
    {
        /// <summary>Rolls a purity for every defense damage type.</summary>
        Dictionary<CombatDamageType, int> CreateRandomDefensePurities(int minimumInclusive = 0, int maximumExclusive = 10);

        /// <summary>Rolls a purity for every resistance type.</summary>
        Dictionary<ResistanceType, int> CreateRandomResistancePurities(int minimumInclusive = 0, int maximumExclusive = 10);

        /// <summary>A purity for every resistance type, taken from the given values and 0 where one is missing.</summary>
        Dictionary<ResistanceType, int> CreateResistancePurities(IReadOnlyDictionary<ResistanceType, int> resistancePurities);

        /// <summary>The resistance type an incubation stat names, when it is a resistance purity of a valid resistance type.</summary>
        bool TryGetResistanceType(IncubationStatType incubationStatType, out ResistanceType resistanceType);

        /// <summary>The incubation stat that holds the purity of a valid resistance type.</summary>
        bool TryGetResistancePurityIncubationStatType(ResistanceType resistanceType, out IncubationStatType incubationStatType);

        /// <summary>The incubation stats of the defense purities.</summary>
        IEnumerable<IncubationStatType> GetDefensePurityIncubationStatTypes();

        /// <summary>The incubation stats of the resistance purities.</summary>
        IEnumerable<IncubationStatType> GetResistancePurityIncubationStatTypes();
    }
}
