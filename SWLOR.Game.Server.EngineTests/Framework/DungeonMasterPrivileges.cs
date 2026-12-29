using System;
using NWN.Native.API;

namespace SWLOR.Game.Server.EngineTests.Framework
{
    /// <summary>
    /// Makes a headless player fixture a DM for as long as this is held.
    /// </summary>
    public sealed class DungeonMasterPrivileges : IDisposable
    {
        private readonly uint _playerId;
        private readonly int _previous;

        public DungeonMasterPrivileges(EngineTestContext ctx, uint avatar)
        {
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var player = server.GetClientObjectByObjectId(avatar);
            ctx.Assert(player != null, "DM fixture has a registered client");
            _playerId = player.m_nPlayerID;
            var info = server.GetNetLayer().GetPlayerInfo(_playerId);
            ctx.Assert(info != null, "DM fixture has a net layer slot");
            _previous = info.m_bGameMasterPrivileges;
            info.m_bGameMasterPrivileges = 1;
        }

        public void Dispose()
        {
            var info = NWNXLib.g_pAppManager.m_pServerExoApp.GetNetLayer().GetPlayerInfo(_playerId);
            if (info != null)
                info.m_bGameMasterPrivileges = _previous;
        }
    }
}
