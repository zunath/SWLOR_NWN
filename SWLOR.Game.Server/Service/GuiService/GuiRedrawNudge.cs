using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Service.GuiService
{
    /// <summary>
    /// The short height change that makes the client draw a new layout, kept out of the window's real size.
    /// </summary>
    /// <remarks>
    /// The server sends the taller window and, a tick later, the real one. The client reports both, in any order and
    /// possibly after pushing the taller one, so the taller height is always read as the real one. A player who resizes
    /// the window to exactly that height loses one unit. That cannot add up, because it is only ever taken off once.
    /// </remarks>
    public sealed class GuiRedrawNudge
    {
        private const float Growth = 1f;
        private const float Tolerance = 0.01f;

        private float? _realHeight;

        /// <summary>
        /// Returns the taller rectangle to send. The window's own geometry is left alone.
        /// </summary>
        public GuiRectangle Apply(GuiRectangle geometry)
        {
            _realHeight = geometry.Height;
            return WithHeight(geometry, geometry.Height + Growth);
        }

        /// <summary>
        /// Returns a geometry the client reported with the nudge taken out.
        /// </summary>
        public GuiRectangle RemoveFrom(GuiRectangle reported)
        {
            return IsNudged(reported) ? WithHeight(reported, _realHeight.Value) : reported;
        }

        /// <summary>
        /// Notes a geometry the server gives the window. If it has the taller height, that height is real from now on.
        /// </summary>
        public void Observe(GuiRectangle geometry)
        {
            if (IsNudged(geometry))
                _realHeight = null;
        }

        private bool IsNudged(GuiRectangle geometry)
        {
            return _realHeight != null && System.Math.Abs(geometry.Height - _realHeight.Value - Growth) < Tolerance;
        }

        private static GuiRectangle WithHeight(GuiRectangle geometry, float height)
        {
            return new GuiRectangle(geometry.X, geometry.Y, geometry.Width, height);
        }
    }
}
