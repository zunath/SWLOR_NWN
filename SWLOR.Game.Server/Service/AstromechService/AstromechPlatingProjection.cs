using System.Collections.Generic;
using System.Linq;
using NWN.Native.API;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.NWN.API.NWScript.Enum.Item;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;
using RacialType = SWLOR.NWN.API.NWScript.Enum.RacialType;

namespace SWLOR.Game.Server.Service.AstromechService
{
    /// <summary>
    /// Sends game clients the torso a worn Chassis Plating draws (<see cref="AstromechBody.GetWornTorso"/>).
    /// The item keeps its own torso number, so its icon, saves and copies are unchanged.
    /// </summary>
    public static class AstromechPlatingProjection
    {
        // The torso each astromech's worn plating was last drawn with, to resend it when the barrel changes.
        private static readonly Dictionary<uint, (uint Item, ushort Render)> Sent = new();
        private static int _pruneAt = 1024;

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

            return (ushort)AstromechBody.GetWornTorso(source, owner.m_cAppearance.m_pPartVariation[(int)AppearanceArmor.Torso]);
        }

        /// <summary>
        /// Resends the worn plating when the barrel under it changed, so clients draw the new barrel.
        /// Runs whenever the body is redrawn.
        /// </summary>
        public static void Apply(uint creature)
        {
            var plating = GetItemInSlot(InventorySlot.Chest, creature);
            var nativeItem = GetIsObjectValid(plating)
                ? NWNXLib.g_pAppManager.m_pServerExoApp.GetItemByGameObjectID(plating)
                : null;
            if (nativeItem == null || !Astromech.IsAstromech(creature))
            {
                Sent.Remove(creature);
                return;
            }

            var render = GetItemProjection(nativeItem);
            var known = Sent.TryGetValue(creature, out var previous);
            // Publish before refreshing: the refresh redraws the body and calls back here.
            Sent[creature] = (plating, render);
            Prune();
            if (known && previous.Item == plating && previous.Render != render)
                EquippedItemAppearance.Refresh(creature, plating, resetShaderOverrides: false);
        }

        private static void Prune()
        {
            if (Sent.Count < _pruneAt)
                return;

            foreach (var key in Sent.Keys.Where(key => !GetIsObjectValid(key)).ToArray())
                Sent.Remove(key);
            // Grow past the live population so a full cache is not rescanned on every call.
            _pruneAt = System.Math.Max(1024, Sent.Count * 2);
        }
    }
}
