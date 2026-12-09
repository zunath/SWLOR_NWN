using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWNX;

namespace SWLOR.Game.Server.Domain.Administration
{
    /// <summary>
    /// Who a DM acts through and where the DM windows are shown, read from the engine and the window targets the DM presence
    /// records. A part of the DM presence with no service.
    /// </summary>
    public class DMPresenceControlService : IDMPresenceControlService
    {
        [ReloadState(ReloadStateKind.Carried)]
        [ReloadCarriedFrom("SWLOR.Game.Server.Domain.Administration.DMPresenceService")]
        private readonly Dictionary<(string DMId, GuiWindowType Type), uint> _windowTargets = new();

        public uint GetDM(uint actor)
        {
            return GetIsDMPossessed(actor) ? GetMaster(actor) : actor;
        }

        public uint GetControlledCreature(uint actor)
        {
            // GetIsPC is true for whatever a player controls, and false for a possessing DM's avatar.
            if (GetIsPC(actor))
                return actor;

            // Possession only changes the object a player controls; GetFirstPC keeps returning the avatar.
            var controlled = PlayerPlugin.GetGameObject(actor);
            return GetIsDMPossessed(controlled) ? controlled : actor;
        }

        public bool IsControlledByDM(uint player)
        {
            if (GetIsDM(player) || GetIsDMPossessed(player))
                return true;

            var controlled = PlayerPlugin.GetGameObject(player);
            return GetIsDM(controlled) || GetIsDMPossessed(controlled);
        }

        public IEnumerable<uint> GetShownOn(uint actor, GuiWindowType type)
        {
            var dm = GetDM(actor);
            var targets = GetIsDM(dm)
                ? GetWindowTargets(dm, type).Append(actor)
                : new[] { actor };
            return targets.Distinct().Where(target => GetIsObjectValid(target));
        }

        // The DM avatar, and the object a window was last opened on through ToggleWindow.
        public IEnumerable<uint> GetWindowTargets(uint dm, GuiWindowType type)
        {
            yield return dm;
            if (_windowTargets.TryGetValue((GetObjectUUID(dm), type), out var previous) && previous != dm)
                yield return previous;
        }

        public void SetWindowTarget(uint dm, GuiWindowType type, uint controlled)
        {
            _windowTargets[(GetObjectUUID(dm), type)] = controlled;
        }
    }
}
