using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Service.GuiService
{
    /// <summary>
    /// The short height change that makes the client draw a new layout, kept out of the window's real size.
    /// </summary>
    /// <remarks>
    /// The server sends the taller window and, a tick later, the real one. The client reports both, in any order. The
    /// taller window reported exactly as it was sent is no news (<see cref="IsOwnReport"/>). Reported in another place,
    /// because the client pushed it or the player moved it, only its height is the nudge's (<see cref="RemoveFrom"/>).
    /// A player who resizes a window by exactly the nudge is not told apart from it, which costs one unit at most once.
    /// </remarks>
    public sealed class GuiRedrawNudge
    {
        private const float Growth = 1f;
        private const float Tolerance = 0.01f;

        // The window as it was before the nudge.
        private GuiRectangle _nudged;

        /// <summary>
        /// Returns the taller rectangle to send. The window's own geometry is left alone.
        /// </summary>
        public GuiRectangle Apply(GuiRectangle geometry)
        {
            _nudged = geometry.Copy();
            return WithHeight(geometry, geometry.Height + Growth);
        }

        /// <summary>
        /// Whether the client only reports the taller rectangle the server sent. However late it arrives, it says nothing
        /// about what the player did.
        /// </summary>
        public bool IsOwnReport(GuiRectangle reported)
        {
            return HasNudgedHeight(reported) &&
                   IsSame(reported.X, _nudged.X) &&
                   IsSame(reported.Y, _nudged.Y) &&
                   IsSame(reported.Width, _nudged.Width);
        }

        /// <summary>
        /// Returns a geometry the client reported with the nudge taken out.
        /// </summary>
        public GuiRectangle RemoveFrom(GuiRectangle reported)
        {
            return HasNudgedHeight(reported) ? WithHeight(reported, _nudged.Height) : reported;
        }

        /// <summary>
        /// Notes a geometry the server gives the window. If it has the taller height, that height is real from now on.
        /// </summary>
        public void Observe(GuiRectangle geometry)
        {
            if (HasNudgedHeight(geometry))
                _nudged = null;
        }

        private bool HasNudgedHeight(GuiRectangle geometry)
        {
            return _nudged != null && IsSame(geometry.Height, _nudged.Height + Growth);
        }

        private static bool IsSame(float left, float right)
        {
            return System.Math.Abs(left - right) < Tolerance;
        }

        private static GuiRectangle WithHeight(GuiRectangle geometry, float height)
        {
            return new GuiRectangle(geometry.X, geometry.Y, geometry.Width, height);
        }
    }
}
