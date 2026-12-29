using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using NWN.Native.API;
using NWNX.NET;
using NWNX.NET.Native;

namespace SWLOR.Game.Server.EngineTests.Framework
{
    /// <summary>
    /// Records the messages the engine sends to one player that show or fade a DM's avatar on their screen.
    /// </summary>
    public sealed unsafe class DMFadeMessageRecorder : IDisposable
    {
        private static FunctionHook* _hook;
        private static DMFadeMessageRecorder _active;

        private readonly uint _playerId;
        private readonly List<(bool IsLoggedIn, bool IsManifested)> _sent = new();

        public DMFadeMessageRecorder(uint avatar)
        {
            if (_hook == null)
            {
                delegate* unmanaged<void*, void*, int, int, int> handler = &OnSend;
                _hook = NWNXAPI.RequestFunctionHook(
                    NativeLibrary.GetExport(NativeLibrary.GetMainProgramHandle(),
                        "_ZN11CNWSMessage41SendServerToPlayerDungeonMasterLoginStateEP10CNWSPlayerii"),
                    (IntPtr)handler, HookOrder.Early);
            }

            _playerId = NWNXLib.g_pAppManager.m_pServerExoApp.GetClientObjectByObjectId(avatar).m_nPlayerID;
            _active = this;
        }

        /// <summary>
        /// Returns the messages sent since the last call, oldest first. IsLoggedIn keeps the client in DM mode, and
        /// IsManifested shows the avatar or fades it.
        /// </summary>
        public (bool IsLoggedIn, bool IsManifested)[] Take()
        {
            var sent = _sent.ToArray();
            _sent.Clear();
            return sent;
        }

        public void Dispose()
        {
            if (_active == this)
                _active = null;
        }

        [UnmanagedCallersOnly]
        private static int OnSend(void* message, void* player, int isLoggedIn, int isManifested)
        {
            try
            {
                if (_active != null && CNWSPlayer.FromPointer(player).m_nPlayerID == _active._playerId)
                    _active._sent.Add((isLoggedIn != 0, isManifested != 0));
            }
            catch
            {
                // Never let a managed failure escape into the engine.
            }

            return ((delegate* unmanaged<void*, void*, int, int, int>)_hook->m_trampoline)(message, player, isLoggedIn, isManifested);
        }
    }
}
