using System.Collections.Immutable;
using System;
using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Domain.Items
{
    /// <summary>
    /// The icon a key item shows in the Key Items window: the logic that used to be static in <c>KeyItemIcon</c>, moved here unchanged. The
    /// constants and the icon tables stay static on this class. Static callers reach the container's instance of
    /// <see cref="IKeyItemIconService"/> through <c>GameServices.KeyItemIcon</c>. The field note and song reads come through the ports
    /// <see cref="IKeyItemFieldNoteLookup"/> and <see cref="IKeyItemSongLookup"/>, which the services above Items answer.
    /// </summary>
    public class KeyItemIconService : IKeyItemIconService
    {
        public const string Default = "iki_default";

        public const string PublishedFieldGuide = "iki_fn_guide";
        public const string LicensedResearchDatapad = "iki_fn_datapad";
        public const string HandwrittenDiscoveryJournal = "iki_fn_journal";
        public const string HolographicObservationLog = "iki_fn_holo";
        public const string SealedBossDossier = "iki_fn_dossier";
        public const string EncryptedRestrictedReport = "iki_fn_restrict";

        public const string OrbitMap = "iki_map_orbit";
        public const string WildernessMap = "iki_map_wild";
        public const string SettlementMap = "iki_map_settle";
        public const string FacilityMap = "iki_map_facility";
        public const string CavernMap = "iki_map_cavern";
        public const string RuinsMap = "iki_map_ruins";

        public const string CantinaMusic = "iki_mus_cant";
        public const string BattleMusic = "iki_mus_batl";
        public const string ThemeMusic = "iki_mus_theme";
        public const string LocationMusic = "iki_mus_place";
        public const string AmbientMusic = "iki_mus_ambi";

        private static readonly ImmutableList<string> FieldNoteIconResrefsItems = ImmutableList.Create<string>(
            PublishedFieldGuide,
            LicensedResearchDatapad,
            HandwrittenDiscoveryJournal,
            HolographicObservationLog,
            SealedBossDossier,
            EncryptedRestrictedReport
        );

        public static IReadOnlyCollection<string> FieldNoteIconResrefs => FieldNoteIconResrefsItems;

        private static readonly ImmutableList<string> MapIconResrefsItems = ImmutableList.Create<string>(
            OrbitMap,
            WildernessMap,
            SettlementMap,
            FacilityMap,
            CavernMap,
            RuinsMap
        );

        public static IReadOnlyCollection<string> MapIconResrefs => MapIconResrefsItems;

        private static readonly ImmutableList<string> MusicIconResrefsItems = ImmutableList.Create<string>(
            CantinaMusic,
            BattleMusic,
            ThemeMusic,
            LocationMusic,
            AmbientMusic
        );

        public static IReadOnlyCollection<string> MusicIconResrefs => MusicIconResrefsItems;

        private readonly IKeyItemFieldNoteLookup _fieldNotes;
        private readonly IKeyItemSongLookup _songs;

        public KeyItemIconService(IKeyItemFieldNoteLookup fieldNotes, IKeyItemSongLookup songs)
        {
            _fieldNotes = fieldNotes;
            _songs = songs;
        }

        public string GetIconResref(KeyItemType keyItem)
        {
            var detail = keyItem.GetAttribute<KeyItemType, KeyItemAttribute>();
            if (!detail.IsActive)
                return string.Empty;

            if (detail.Category == KeyItemCategoryType.Maps)
                return GetMapIconResref(keyItem);

            if (detail.Category == KeyItemCategoryType.Music)
                return GetMusicIconResref(keyItem);

            if (detail.Category != KeyItemCategoryType.FieldNotes)
                return $"iki_{(int)keyItem:D4}";

            if (!_fieldNotes.TryGetFieldNoteAcquisition(keyItem, out var acquisition))
                throw new InvalidOperationException($"Field note key item '{keyItem}' is not registered.");

            var alternate = (int)keyItem % 2 == 0;
            return acquisition switch
            {
                KeyItemFieldNoteAcquisition.Store => alternate
                    ? PublishedFieldGuide
                    : LicensedResearchDatapad,
                KeyItemFieldNoteAcquisition.RareSpawnDrop => alternate
                    ? HandwrittenDiscoveryJournal
                    : HolographicObservationLog,
                KeyItemFieldNoteAcquisition.BossDrop => alternate
                    ? SealedBossDossier
                    : EncryptedRestrictedReport,
                _ => throw new InvalidOperationException(
                    $"Field note key item '{keyItem}' has invalid acquisition type '{acquisition}'."),
            };
        }

        private string GetMusicIconResref(KeyItemType keyItem)
        {
            if (!_songs.TryGetSongCategory(keyItem, out var category))
                throw new InvalidOperationException($"Music key item '{keyItem}' is not in the song catalog.");

            return category switch
            {
                KeyItemSongCategory.Cantina => CantinaMusic,
                KeyItemSongCategory.Battle => BattleMusic,
                KeyItemSongCategory.Theme => ThemeMusic,
                KeyItemSongCategory.Location => LocationMusic,
                KeyItemSongCategory.Ambient => AmbientMusic,
                _ => throw new InvalidOperationException(
                    $"Music key item '{keyItem}' has invalid category '{category}'."),
            };
        }

        private static string GetMapIconResref(KeyItemType keyItem)
        {
            var name = keyItem.ToString();

            if (ContainsAny(name, "Orbit"))
                return OrbitMap;

            if (ContainsAny(name, "Ruin", "Crypt", "Temple"))
                return RuinsMap;

            if (ContainsAny(name, "Cave", "Cavern", "Grotto", "Sewer", "Tunnel"))
                return CavernMap;

            if (ContainsAny(name,
                    "Facility", "Base", "Maintenance", "Office", "Lab", "Warehouse", "Foundry",
                    "Hotel", "Casino", "Catwalk", "FightClub", "Cantina", "Medshed",
                    "Station", "Hub", "TiltedVisor", "CzerkaArms"))
                return FacilityMap;

            if (ContainsAny(name,
                    "Outpost", "Colony", "Anchorhead", "MosEsper", "Village", "Tribal",
                    "CorporateDistrict", "LandingPads", "Promenade", "ShippingDistrict", "Slums"))
                return SettlementMap;

            return WildernessMap;
        }

        private static bool ContainsAny(string value, params string[] terms)
        {
            return terms.Any(term => value.Contains(term, StringComparison.OrdinalIgnoreCase));
        }
    }
}
