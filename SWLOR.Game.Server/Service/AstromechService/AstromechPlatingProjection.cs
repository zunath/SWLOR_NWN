using NWN.Native.API;
using RacialType = SWLOR.NWN.API.NWScript.Enum.RacialType;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Service.AstromechService
{
    /// <summary>
    /// Sends game clients the torso a worn Chassis Plating draws (<see cref="AstromechBody.GetWornTorso"/>).
    /// The item keeps its own torso number, so its inventory icon, saves and copies are unchanged.
    /// </summary>
    public static class AstromechPlatingProjection
    {
        public static ushort GetItemProjection(CNWSItem item)
        {
            var source = item.m_nArmorModelPart[(int)AppearanceArmor.Torso];
            if (source != AstromechBody.PlatingTorso)
                return source;

            var owner = NWNXLib.g_pAppManager.m_pServerExoApp.GetCreatureByGameObjectID(item.m_oidPossessor);
            if (owner == null ||
                owner.m_cAppearance.m_oidChestItem != item.m_idSelf ||
                owner.m_pStats.m_nRace != (ushort)RacialType.Astromech)
                return source;

            return (ushort)AstromechBody.GetWornTorso(source);
        }
    }
}
