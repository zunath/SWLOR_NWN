using System;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.Game.Server.Service.PerformanceService;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature;

/// <summary>Suppresses the native carrying overlays for two-handed melee weapons.</summary>
public static class MeleeWeaponCarry
{
    private const string Active = "_MELEE_LOWERED_CARRY";
    private static readonly string[] Sources = { "plpause1", "walk_swordr", "run_swordr" };

    public static bool AppliesTo(uint creature) => GetIsObjectValid(creature) &&
        UsesLoweredCarry(GetItemInSlot(InventorySlot.RightHand, creature), (int)GetCreatureSize(creature));

    private static bool UsesLoweredCarry(uint item, int creatureSize)
    {
        if (!GetIsObjectValid(item)) return false;
        var grip = AbilityAnimationEquipment.ReadGripAndWeaponData(item, creatureSize, out var weaponType, out var itemClass);
        return UsesLoweredCarry(grip, GetResRef(item), weaponType, itemClass,
            GetLocalString(item, PerformanceInstrumentCatalog.FamilyVariable));
    }

    public static bool UsesLoweredCarry(AnimationWeaponGrip grip, string resref, int? weaponType,
        string itemClass, string instrumentFamily) =>
        (grip is AnimationWeaponGrip.TwoHanded or AnimationWeaponGrip.Polearm) &&
        weaponType is >= 1 and <= 4 &&
        // These decorative props use polearm wield and melee damage types in baseitems.2da.
        !string.Equals(itemClass, "WMgFs", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(itemClass, "WFlwr", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(itemClass, "WClfr", StringComparison.OrdinalIgnoreCase) &&
        // The violin bow is not a playable instrument itself but needs its native carry layer.
        !string.Equals(resref, "violin_bow", StringComparison.OrdinalIgnoreCase) &&
        !PerformanceInstrumentCatalog.TryGetFamily(resref, instrumentFamily, out _);

    public static string RestoreMapping(uint creature, string source, string replacement) =>
        ResolveRestoredMapping(source, replacement, () => AppliesTo(creature));

    public static string ResolveRestoredMapping(string source, string replacement, Func<bool> usesLoweredCarry) =>
        source == "plpause1" && string.IsNullOrEmpty(replacement) && usesLoweredCarry()
            ? NamedAnimationPlayback.NoHoldName : replacement;

    public static bool PreservesCarryMapping(bool loweredCarry, string source) =>
        loweredCarry && source is "walk_swordr" or "run_swordr";

    [NWNEventHandler(ScriptName.OnSWLORItemEquipValidBefore)]
    public static void OnEquipBefore()
    {
        // Invalidate the outgoing pose before installing the incoming hold mappings.
        // One handler owns both operations, so native handler order cannot reverse them.
        NamedAnimation.OnEquipmentChanging();
        if ((InventorySlot)Convert.ToInt32(EventsPlugin.GetEventData("SLOT")) != InventorySlot.RightHand) return;
        var item = StringToObject(EventsPlugin.GetEventData("ITEM"));
        Apply(OBJECT_SELF, UsesLoweredCarry(item, (int)GetCreatureSize(OBJECT_SELF)));
    }

    /// <summary>
    /// Applies lowered carry to NPCs that spawn with a two-handed melee weapon
    /// already equipped, without requiring a later equipment change.
    /// </summary>
    [NWNEventHandler(ScriptName.OnCreatureSpawnAfter)]
    public static void OnCreatureSpawn() => Synchronize(OBJECT_SELF);

    [NWNEventHandler(ScriptName.OnModuleEquip)]
    public static void OnEquip() => Synchronize(GetPCItemLastEquippedBy());

    [NWNEventHandler(ScriptName.OnModuleUnequip)]
    public static void OnUnequip() => SynchronizeAfterUnequip(GetPCItemLastUnequippedBy());

    [NWNEventHandler(ScriptName.OnItemUnequipAfter)]
    public static void OnNativeUnequipAfter() => SynchronizeAfterUnequip(OBJECT_SELF);

    private static void SynchronizeAfterUnequip(uint creature)
    {
        if (!GetIsObjectValid(creature)) return;
        Synchronize(creature);
        // Native inventory drag can report the old slot during the event. Re-read
        // current equipment after the transition instead of retaining the old flag.
        AssignCommand(GetModule(), () => DelayCommand(0.1f, () => Synchronize(creature)));
    }

    public static void Synchronize(uint creature)
    {
        if (GetIsObjectValid(creature)) Apply(creature, AppliesTo(creature));
    }

    private static void Apply(uint creature, bool enabled)
    {
        ApplyMappings(enabled, GetLocalBool(creature, Active),
            (source, replacement) => ReplaceObjectAnimation(creature, source, replacement),
            active => SetLocalBool(creature, Active, active));
    }

    public static void ApplyMappings(bool enabled, bool wasEnabled, Action<string, string> replace, Action<bool> setActive)
    {
        if (!enabled && !wasEnabled) return;
        foreach (var source in Sources)
            replace(source, enabled ? NamedAnimationPlayback.NoHoldName : "");
        setActive(enabled);
    }
}
