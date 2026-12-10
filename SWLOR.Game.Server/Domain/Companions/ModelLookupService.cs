using System;
using System.Collections.Concurrent;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// <c>ModelResource.Exists</c> and <c>ArmorPartAppearance.DefaultPhenotype</c> kept their answers in static
    /// dictionaries on master; the answers are this instance's state. The appearance editor asks for about 2,000 part
    /// models on every tab switch; uncached, those lookups cost a third of a second.
    /// </summary>
    public class ModelLookupService : IModelLookupService
    {
        private readonly ConcurrentDictionary<string, bool> _modelExists = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<int, int> _defaultPhenotypes = new();

        public bool ModelExists(string model) =>
            !string.IsNullOrEmpty(model) && _modelExists.GetOrAdd(model, static name => ModelResource.Exists(name,
                (resource, type) => !string.IsNullOrEmpty(ResManGetAliasFor(resource, type)),
                resource => ResManGetFileContents(resource, (int)ResType.LOD)));

        public int GetDefaultPhenotype(int phenotype) =>
            _defaultPhenotypes.GetOrAdd(phenotype, static row =>
                int.TryParse(Get2DAString("phenotype", "DefaultPhenoType", row), out var value) ? value : 0);
    }
}
