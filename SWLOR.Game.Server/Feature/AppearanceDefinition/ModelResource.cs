using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.AppearanceDefinition
{
    public static class ModelResource
    {
        // The server loads its haks once at boot and never adds models afterwards, so each
        // answer holds for the whole run. The appearance editor asks for about 2,000 part
        // models on every tab switch; uncached, those lookups cost a third of a second.
        private static readonly ConcurrentDictionary<string, bool> ExistsCache =
            new(StringComparer.OrdinalIgnoreCase);

        public static bool Exists(string model) =>
            !string.IsNullOrEmpty(model) && ExistsCache.GetOrAdd(model, static name => Exists(name,
                (resource, type) => !string.IsNullOrEmpty(ResManGetAliasFor(resource, type)),
                resource => ResManGetFileContents(resource, (int)ResType.LOD)));

        public static bool Exists(string model, Func<string, ResType, bool> hasResource,
            Func<string, string> readLod)
        {
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (IsResRef(model) && visited.Count < 16 && visited.Add(model))
            {
                // The client resolves the first LOD model before looking for an MDL.
                if (!hasResource(model, ResType.LOD))
                    return hasResource(model, ResType.MDL);

                var contents = readLod(model);
                if (string.IsNullOrWhiteSpace(contents))
                    return false;
                model = contents.Split('\n')[0].Trim();
            }
            return false;
        }

        private static bool IsResRef(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 16)
                return false;
            foreach (var character in name)
                if (!(character >= 'a' && character <= 'z') &&
                    !(character >= 'A' && character <= 'Z') &&
                    !(character >= '0' && character <= '9') && character != '_' && character != '-')
                    return false;
            return true;
        }
    }
}
