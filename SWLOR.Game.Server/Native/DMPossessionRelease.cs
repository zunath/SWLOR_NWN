using System;
using System.Runtime.InteropServices;
using NWN.Native.API;
using NWNX.NET;
using NWNX.NET.Native;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.LogService;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// Reports every return of a DM to their avatar. NWNX only raises its possess events for the DM's own commands,
    /// but the engine also returns a DM to their avatar when the creature they possess dies.
    /// </summary>
    public static unsafe class DMPossessionRelease
    {
        private static FunctionHook* _hook;

        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public static void RegisterHook()
        {
            if (_hook != null)
                return;

            delegate* unmanaged<void*, uint, byte, void> handler = &OnPossessCreature;
            _hook = NWNXAPI.RequestFunctionHook(
                NativeLibrary.GetExport(NativeLibrary.GetMainProgramHandle(), "_ZN10CNWSPlayer15PossessCreatureEjh"),
                (IntPtr)handler, HookOrder.Late);
        }

        /// <summary>
        /// Returns true when control moved from a possessed creature back to the DM's avatar. Players who are not DMs
        /// can possess their familiar, and their clients must not get a DM's messages.
        /// </summary>
        /// <param name="isDM">Whether the player is a DM.</param>
        /// <param name="avatar">The DM avatar.</param>
        /// <param name="controlledBefore">The object the DM controlled before the call.</param>
        /// <param name="controlledAfter">The object the DM controls after the call.</param>
        public static bool IsRelease(bool isDM, uint avatar, uint controlledBefore, uint controlledAfter)
        {
            return isDM && controlledAfter == avatar && controlledBefore != avatar;
        }

        [UnmanagedCallersOnly]
        private static void OnPossessCreature(void* player, uint creature, byte associateType)
        {
            var original = (delegate* unmanaged<void*, uint, byte, void>)_hook->m_trampoline;
            var controlledBefore = CNWSPlayer.FromPointer(player).m_oidNWSObject;
            original(player, creature, associateType);

            try
            {
                var native = CNWSPlayer.FromPointer(player);
                var avatar = native.m_oidPCObject;
                if (IsRelease(native.GetIsDM() != 0, avatar, controlledBefore, native.m_oidNWSObject))
                    DMToolbarWindow.RefreshAvatarFadeOnRelease(avatar);
            }
            catch (Exception ex)
            {
                // Never let a managed failure escape into the engine.
                Log.WriteError(ex, "Could not follow a DM's return to their avatar");
            }
        }
    }
}
