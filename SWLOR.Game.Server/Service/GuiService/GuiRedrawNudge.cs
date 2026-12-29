using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Service.GuiService
{
    /// <summary>
    /// The one-pixel height change that makes the client draw a new layout, kept out of the window's real size.
    /// </summary>
    public sealed class GuiRedrawNudge
    {
        private const float Growth = 1f;
        private const float Tolerance = 0.01f;

        private float? _nudgedHeight;

        /// <summary>
        /// Returns the taller rectangle to send. The window's own geometry is left alone.
        /// </summary>
        public GuiRectangle Apply(GuiRectangle geometry)
        {
            var nudged = geometry.Copy();
            nudged.Height += Growth;
            _nudgedHeight = nudged.Height;
            return nudged;
        }

        /// <summary>
        /// Takes the extra pixel back out of a geometry the client reported while it was showing the nudge.
        /// </summary>
        public void RemoveFrom(GuiRectangle reported)
        {
            if (_nudgedHeight != null && System.Math.Abs(reported.Height - _nudgedHeight.Value) < Tolerance)
                reported.Height -= Growth;
        }

        /// <summary>
        /// Forgets the last nudge, for example when the window is opened again.
        /// </summary>
        public void Reset()
        {
            _nudgedHeight = null;
        }
    }
}
