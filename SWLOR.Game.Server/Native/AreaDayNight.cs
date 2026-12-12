using NWN.Native.API;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// Shows day or night to the clients inside an area. A client learns which of the two an area is in
    /// when it loads the area, and again at dawn and dusk in an area that follows the clock. A script that
    /// changes an area's day and night setting reaches nobody already inside: they keep the light they
    /// loaded until they leave and come back. This sends them the message the engine sends at dawn and dusk.
    /// </summary>
    public static class AreaDayNight
    {
        /// <summary>
        /// Changes the light every client inside an area sees to day or to night.
        /// </summary>
        /// <param name="area">The area.</param>
        /// <param name="isDay">True for day, false for night.</param>
        /// <param name="fadeSeconds">How long the light takes to change.</param>
        public static void Show(uint area, bool isDay, float fadeSeconds)
        {
            var server = NWNXLib.g_pAppManager.m_pServerExoApp;
            var message = server.GetNWSMessage();
            foreach (var player in server.GetPlayerList())
            {
                // The object a player controls: their character, or the creature a DM possesses.
                if (GetArea(player.m_oidNWSObject) != area)
                    continue;

                message.SendServerToPlayerArea_ChangeDayNight(player, isDay ? 1 : 0, fadeSeconds);
            }
        }
    }
}
