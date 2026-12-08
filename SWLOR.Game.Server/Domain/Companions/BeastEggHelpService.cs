using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Domain.Companions
{
    /// <summary>
    /// The help text of the DM command <c>/spawnegg help</c>. The handler and the cached lines used to be static on the DM spawn
    /// chat commands and moved here unchanged; the event handler runs on the container's instance. A hot reload reruns the handler.
    /// </summary>
    public class BeastEggHelpService : IBeastEggHelpService
    {
        private const int SpawnEggTypesPerHelpMessage = 20;

        private readonly IBeastMasteryService _beastMastery;
        private string[] _spawnBeastEggHelpMessages = Array.Empty<string>();

        public BeastEggHelpService(IBeastMasteryService beastMastery)
        {
            _beastMastery = beastMastery;
        }

        public IReadOnlyList<string> SpawnBeastEggHelpMessages => _spawnBeastEggHelpMessages;

        [BootPhase(BootReload.Rerun)]
        [NWNEventHandler(ScriptName.OnModuleCacheAfter)]
        public void CacheSpawnBeastEggHelp()
        {
            var beastTypes = _beastMastery.GetAllBeastTypes()
                .OrderBy(type => type.ToString())
                .ToArray();
            var messages = new List<string>
            {
                "Usage: /spawnegg <beast type>",
                "Available beast types:"
            };

            for (var index = 0; index < beastTypes.Length; index += SpawnEggTypesPerHelpMessage)
            {
                messages.Add(string.Join(", ", beastTypes.Skip(index).Take(SpawnEggTypesPerHelpMessage)));
            }

            _spawnBeastEggHelpMessages = messages.ToArray();
        }
    }
}
