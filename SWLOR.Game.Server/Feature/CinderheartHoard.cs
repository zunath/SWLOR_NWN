using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWNX;
using NWNXLib = NWN.Native.API.NWNXLib;

namespace SWLOR.Game.Server.Feature
{
    public static class CinderheartHoard
    {
        public const string Marker = "eu_nx_hoard_wp";
        private const int GoldHoard = 478;
        private const float NoticeRange = 35f;

        [NWNEventHandler(ScriptName.OnCreatureDeathAfter)]
        public static void RevealHoard()
        {
            var wyrm = OBJECT_SELF;
            if (!CinderheartWardstones.IsEncounterWyrm(wyrm))
                return;

            var marker = GetNearestObjectByTag(Marker, wyrm);
            if (!GetIsObjectValid(marker) || GetArea(marker) != GetArea(wyrm))
                return;

            // Reuse the exact container populated by Loot.ProcessCorpse, including its cleanup timer.
            for (var n = 1; ; n++)
            {
                var pile = GetNearestObjectByTag("corpse", wyrm, n);
                if (!GetIsObjectValid(pile))
                    return;
                if (GetLocalObject(pile, Loot.CorpseBodyVariable) != wyrm)
                    continue;
                if (ObjectPlugin.GetAppearance(pile) == GoldHoard || !GetIsObjectValid(GetFirstItemInInventory(pile)))
                    return;

                var placeable = NWNXLib.g_pAppManager.m_pServerExoApp.GetPlaceableByGameObjectID(pile);
                if (placeable == null)
                    return;

                ObjectPlugin.SetPosition(pile, GetPosition(marker));
                ObjectPlugin.SetAppearance(pile, GoldHoard);
                // NWN otherwise routes clicks back to the Wyrm's original death position.
                placeable.CalculateActionPoints();
                SetName(pile, "Cinderheart Wyrm's Hoard");
                DelayCommand(0.5f, () => Announce(wyrm, pile));
                return;
            }
        }

        private static void Announce(uint wyrm, uint pile)
        {
            if (!GetIsObjectValid(wyrm) || !GetIsObjectValid(pile))
                return;

            NearbySound.PlayAtLocation(GetLocation(wyrm), "gui_prompt", NoticeRange);
            Messaging.SendMessageNearbyToPlayers(wyrm,
                "The Wyrm's hoard glints on the north ledge. Follow the west path around the molten rocks.", NoticeRange);
        }
    }
}
