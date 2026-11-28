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

    private static bool UsesLoweredCarry(uint item, int creatureSize) =>
        GetIsObjectValid(item) && UsesLoweredCarry(
            AbilityAnimationEquipment.ReadGrip(item, creatureSize), GetResRef(item));

    public static bool UsesLoweredCarry(AnimationWeaponGrip grip, string resref) =>
        (grip is AnimationWeaponGrip.TwoHanded or AnimationWeaponGrip.Polearm) &&
        // The violin bow is a right-hand polearm, but is not itself a playable instrument.
        // Keep its native carrying layer so the bow aligns with either violin in the left hand.
        !string.Equals(resref, "violin_bow", StringComparison.OrdinalIgnoreCase) &&
        !PerformanceInstrumentCatalog.TryGetFamily(resref, out _);

    public static string RestoreMapping(uint creature, string source, string replacement) =>
        source == "plpause1" && string.IsNullOrEmpty(replacement) && AppliesTo(creature)
            ? NamedAnimationPlayback.NoHoldName : replacement;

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
