using System.Collections.Generic;
using System.Linq;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using NWNXLib = NWN.Native.API.NWNXLib;

namespace SWLOR.Game.Server.Feature
{
    /// <summary>
    /// Briefcases use the torch base item, whose holding layer raises the left arm in front of the body.
    /// While one is held, that layer plays a clip that lets the arm hang instead, so the case stays at the side.
    /// </summary>
    public static class BriefcaseCarry
    {
        /// <summary>The torch model (it_torch_012) of the briefcase. No other torch model is a case.</summary>
        public const int BriefcaseModel = 12;

        /// <summary>
        /// The layers a held briefcase replaces, with clips in a_ba_casts (SWLOR_Haks/tools/EnsureSideCarryOverlay.py).
        /// The torch layer becomes a hanging left arm and, like the original, moves only that arm. The one-handed
        /// weapon layers play while moving and, on female bodies, swing the left arm over the torch layer; their
        /// replacements carry the weapon the same way and leave the left arm alone.
        /// </summary>
        public static IReadOnlyList<(string Source, string Replacement)> Pairs { get; } = new[]
        {
            (NamedAnimationPlayback.TorchHoldSource, "sw_case_side"),
            ("walk_swordr", "sw_case_walk"),
            ("run_swordr", "sw_case_run"),
        };

        // The client keeps a hold that is already playing, so the mappings go out in the same update as the new item.
        // A creature that spawns with its equipment on changes none.
        [NWNEventHandler(ScriptName.OnItemEquipValidateAfter)]
        [NWNEventHandler(ScriptName.OnItemUnequipAfter)]
        [NWNEventHandler(ScriptName.OnCreatureSpawnAfter)]
        public static void OnEquipmentChanged() => Synchronize(OBJECT_SELF);

        /// <summary>
        /// Brings the mappings in line with the held item. They are the only state: the engine saves them with the
        /// character, and <see cref="SavedAnimationMappings"/> runs this again at login.
        /// </summary>
        public static void Synchronize(uint creature)
        {
            if (!GetIsObjectValid(creature))
                return;

            var item = GetItemInSlot(InventorySlot.LeftHand, creature);
            var holdsBriefcase = GetIsObjectValid(item) &&
                IsBriefcase(GetBaseItemType(item), GetItemAppearance(item, ItemAppearanceType.SimpleModel, 0));
            var native = NWNXLib.g_pAppManager.m_pServerExoApp.GetGameObject(creature).AsNWSObject();
            foreach (var (source, replacement) in GetChanges(holdsBriefcase, WeaponAttackAnimation.ReadAnimationReplacements(native)))
                ReplaceObjectAnimation(creature, source, replacement);
        }

        public static bool IsBriefcase(BaseItem baseItem, int model) => baseItem == BaseItem.Torch && model == BriefcaseModel;

        /// <summary>
        /// The mappings to write, where an empty replacement restores the native animation. Only this class's own
        /// mappings are removed, so a singer's lifted microphone hold and the Power Glove carry stay.
        /// </summary>
        public static IReadOnlyList<(string Source, string Replacement)> GetChanges(
            bool holdsBriefcase, IReadOnlyDictionary<string, string> current)
        {
            var applied = Pairs.ToLookup(pair => current.TryGetValue(pair.Source, out var replacement) && replacement == pair.Replacement);
            return holdsBriefcase
                ? applied[false].ToList()
                : applied[true].Select(pair => (pair.Source, string.Empty)).ToList();
        }
    }
}
