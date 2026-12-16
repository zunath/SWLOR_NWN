using System.Runtime.InteropServices;
using NWN.Native.API;
using NWNX.NET;
using NWNX.NET.Native;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.LogService;
using BaseItem = SWLOR.NWN.API.NWScript.Enum.Item.BaseItem;
using InventorySlot = SWLOR.NWN.API.NWScript.Enum.InventorySlot;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// The engine spends ammunition by native base item ID, not by the 2DA: bows (8, 11) spend arrows, crossbows
    /// (6, 7) bolts and the sling (61) bullets, and any other ranged weapon in hand is spent itself, one per shot,
    /// as a dart is. The astromech blaster mount is base item 546, so the engine spent the mount on its first
    /// auto-attack (a stack of one) and it was gone. The mount draws no ammunition, so the engine's ammunition step
    /// is skipped while it is the weapon in hand; every other weapon runs the engine's own step.
    /// </summary>
    public static unsafe class BlasterMountAmmunition
    {
        private const string ResolveAmmunitionSymbol = "_ZN12CNWSCreature17ResolveAmmunitionEj";

        private static FunctionHook* _hook;

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void RegisterHook()
        {
            if (_hook != null)
                return;

            delegate* unmanaged<void*, uint, void> hook = &OnResolveAmmunition;
            _hook = NWNXAPI.RequestFunctionHook(
                NativeLibrary.GetExport(NativeLibrary.GetMainProgramHandle(), ResolveAmmunitionSymbol),
                (IntPtr)hook, HookOrder.Late);
        }

        /// <summary>
        /// Whether a weapon of this base item is never spent by firing it. The engine would spend one of these
        /// itself on every shot, because its base item is not one the engine feeds ammunition to.
        /// </summary>
        public static bool IsNeverSpent(BaseItem baseItem)
        {
            return baseItem == BaseItem.BlasterMount;
        }

        [UnmanagedCallersOnly]
        private static void OnResolveAmmunition(void* creature, uint timeIndex)
        {
            try
            {
                var weapon = CNWSCreature.FromPointer(creature)?.m_pInventory
                    ?.GetItemInSlot(1u << (int)InventorySlot.RightHand);
                if (weapon != null && IsNeverSpent((BaseItem)weapon.m_nBaseItem))
                    return;
            }
            catch (Exception ex)
            {
                Log.Write(LogGroup.Error, $"{nameof(BlasterMountAmmunition)}: {ex}");
            }

            ((delegate* unmanaged<void*, uint, void>)_hook->m_trampoline)(creature, timeIndex);
        }
    }
}
