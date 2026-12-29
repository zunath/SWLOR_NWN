using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Service.GuiService
{
    /// <summary>
    /// The short height change that makes the client draw a new layout, kept out of the window's real size.
    /// </summary>
    /// <remarks>
    /// The server sends the taller window and, a tick later, the real one. The client answers later, with the real one
    /// first and the taller one last, so the taller one would look like a resize by the player.
    /// </remarks>
    public sealed class GuiRedrawNudge
    {
        private const float Growth = 1f;
        private const float Tolerance = 0.01f;

        private GuiRectangle _real;
        private GuiRectangle _taller;
        private bool _isTallerReported;

        /// <summary>
        /// Returns the taller rectangle to send. The window's own geometry is left alone.
        /// </summary>
        public GuiRectangle Apply(GuiRectangle geometry)
        {
            _real = geometry.Copy();
            _taller = geometry.Copy();
            _taller.Height += Growth;
            _isTallerReported = false;
            return _taller.Copy();
        }

        /// <summary>
        /// Takes the nudge out of a geometry the client reported. Call it once for every report.
        /// </summary>
        /// <returns>
        /// The window's real geometry, or null if the report only repeats the nudge. Such a report can be older than the
        /// last thing the player did, so it says nothing about the window.
        /// </returns>
        public GuiRectangle RemoveFrom(GuiRectangle reported)
        {
            if (_taller == null)
                return reported;

            if (IsSame(reported, _taller))
            {
                _isTallerReported = true;
                return null;
            }

            // The client moved the taller window, for example to push it back onto the screen.
            if (!_isTallerReported && HasTallerSize(reported))
            {
                _isTallerReported = true;
                var result = reported.Copy();
                result.Height -= Growth;
                return result;
            }

            // The nudge is over once the client reported it and then something new. From here on the taller size is real.
            if (_isTallerReported && !IsSame(reported, _real))
                Reset();

            return reported;
        }

        /// <summary>
        /// Forgets the last nudge, for example when the window is opened again.
        /// </summary>
        public void Reset()
        {
            _real = null;
            _taller = null;
            _isTallerReported = false;
        }

        private bool HasTallerSize(GuiRectangle reported)
        {
            return IsSame(reported.Width, _taller.Width) && IsSame(reported.Height, _taller.Height);
        }

        private static bool IsSame(GuiRectangle left, GuiRectangle right)
        {
            return IsSame(left.X, right.X) && IsSame(left.Y, right.Y) &&
                   IsSame(left.Width, right.Width) && IsSame(left.Height, right.Height);
        }

        private static bool IsSame(float left, float right) => System.Math.Abs(left - right) < Tolerance;
    }
}
