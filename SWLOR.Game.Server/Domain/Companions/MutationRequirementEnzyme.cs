using System.Collections.Generic;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Companions
{
    public class MutationRequirementEnzyme: IMutationRequirement
    {
        public Dictionary<EnzymeColorType, int> LyaseEnzymeColors { get; set; }
        public Dictionary<EnzymeColorType, int> IsomeraseEnzymeColors { get; set; }
        public Dictionary<EnzymeColorType, int> HydrolaseEnzymeColors { get; set; }

        public MutationRequirementEnzyme()
        {
            LyaseEnzymeColors = new Dictionary<EnzymeColorType, int>();
            IsomeraseEnzymeColors = new Dictionary<EnzymeColorType, int>();
            HydrolaseEnzymeColors = new Dictionary<EnzymeColorType, int>();
        }

        public IReadOnlyList<string> GetEnzymeDescriptions()
        {
            var parts = new List<string>();

            foreach (var (color, count) in LyaseEnzymeColors)
                parts.Add($"{count}x {color} Lyase");
            foreach (var (color, count) in IsomeraseEnzymeColors)
                parts.Add($"{count}x {color} Isomerase");
            foreach (var (color, count) in HydrolaseEnzymeColors)
                parts.Add($"{count}x {color} Hydrolase");

            return parts;
        }
    }
}
