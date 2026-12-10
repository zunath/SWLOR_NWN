using SWLOR.Game.Server.Core;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript.Enum;
using static SWLOR.Game.Server.Composition.GameServices;
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Feature;

/// <summary>The second gun exists only while its owned Twin Pistols item is equipped.</summary>
public static class TwinPistolPairLifecycle
{
    [BootPhase(BootReload.Rerun)]
    [NWNEventHandler(ScriptName.OnModuleCacheAfter)]
    public static void RegisterUnequipGuard() => EquipmentUnequip.RegisterGuard("TwinPistol", TryHandleUnequip);

    public static bool TryHandleUnequip(uint actor, uint item)
    {
        if (!TwinPistolEquipment.IsChanging(actor) && !TwinPistolEquipment.IsDestroyingCompanion(item) &&
            (TwinPistolEquipment.IsPairItem(item) || TwinPistolEquipment.IsGeneratedCompanion(item)))
        {
            // Nested safe removal dispatches the existing stat/perk hooks exactly once.
            // The outer request must never drop the real item or run those hooks a second time.
            TwinPistolEquipment.RemovePair(actor, item);
            return true;
        }
        return false;
    }

    [NWNEventHandler(ScriptName.OnItemEquipValidateAfter)]
    public static void AfterEquip() => TwinPistolEquipment.EnsurePair(OBJECT_SELF);

    [NWNEventHandler(ScriptName.OnItemUnequipAfter)]
    public static void AfterUnequip()
    {
        var item = StringToObject(EventsPlugin.GetEventData("ITEM"));
        if (TwinPistolEquipment.IsDestroyingCompanion(item)) return;
        if (TwinPistolEquipment.IsPairItem(item) || TwinPistolEquipment.IsGeneratedCompanion(item))
            TwinPistolEquipment.RemovePair(OBJECT_SELF, item);
    }

    [NWNEventHandler(ScriptName.OnObjectScaled)]
    public static void AfterScale() => TwinPistolEquipment.ShareScale(OBJECT_SELF);

    [PlayerSession(PlayerReload.LoginOnly,
        "Recreates the spare pistol at login; the spare stays equipped and the pairs are carried.")]
    [NWNEventHandler(ScriptName.OnModuleEnter)]
    public static void OnEnter() => TwinPistolEquipment.RestorePair(GetEnteringObject());

    [PlayerSession(PlayerReload.LogoutOnly,
        "Destroys the spare pistol at logout; it stays equipped and the pairs are carried.")]
    [NWNEventHandler(ScriptName.OnModuleExit)]
    public static void OnExit() => TwinPistolEquipment.ReleaseCompanions(GetExitingObject());

    [NWNEventHandler(ScriptName.OnObjectDestroyed)]
    public static void OnDestroyed() => TwinPistolEquipment.ReleaseDestroyedOwner(OBJECT_SELF);

    [NWNEventHandler(ScriptName.OnModuleUnacquire)]
    public static void OnLostItem()
    {
        var item = GetModuleItemLost();
        if (TwinPistolEquipment.IsDestroyingCompanion(item)) return;
        var actor = TwinPistolEquipment.IsGeneratedCompanion(item)
            ? GetLocalObject(item, TwinPistolEquipmentService.OwnerVariable) : GetModuleItemLostBy();
        if (!TwinPistolEquipment.IsChanging(actor) &&
            (TwinPistolEquipment.IsPairItem(item) || TwinPistolEquipment.IsGeneratedCompanion(item)))
        {
            TwinPistolEquipment.RemovePair(actor, item);
            TwinPistolEquipment.DestroySpare(item);
        }
    }

    [NWNEventHandler(ScriptName.OnItemAcquireBefore)]
    public static void BeforeAcquire()
    {
        var item = StringToObject(EventsPlugin.GetEventData("ITEM"));
        if (!TwinPistolEquipment.IsGeneratedCompanion(item)) return;
        var owner = GetLocalObject(item, TwinPistolEquipmentService.OwnerVariable);
        if (!GetIsObjectValid(owner) || TwinPistolEquipment.IsChanging(owner)) return;
        EventsPlugin.SkipEvent();
        if (TwinPistolEquipment.RemovePair(owner, item)) TwinPistolEquipment.DestroySpare(item);
    }
}
