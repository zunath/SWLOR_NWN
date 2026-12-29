using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Service.GuiService
{
    /// <summary>
    /// Shrinks a window that is larger than the player's screen, and remembers the size the player chose.
    /// </summary>
    /// <remarks>
    /// The client pushes a window that hangs over an edge back onto the screen, but a window larger than the screen
    /// can only be pushed against one edge. When that is the bottom edge, the title bar and its close button end up
    /// above the top of the screen, where the player can neither move nor close the window.
    /// The client draws at the UI scale the player set only when its screen is large enough, and reports the setting
    /// either way. A screen's real scale is therefore only known once a window has been pushed (<see cref="Measure"/>).
    /// </remarks>
    public sealed class GuiScreenFit
    {
        private const float Tolerance = 0.5f;
        private const float ScaleTolerance = 0.01f;

        private GuiRectangle _chosen;
        private GuiRectangle _fitted;
        private (int Width, int Height, int ScalePercent) _screen;
        private float? _measuredScale;

        /// <summary>The widest window that fits, in units of the UI scale.</summary>
        public float LargestWidth => LargestSize(_screen.Width);

        /// <summary>The tallest window that fits, in units of the UI scale.</summary>
        public float LargestHeight => LargestSize(_screen.Height);

        /// <summary>
        /// Sets the screen windows must fit, as the client reports it. A changed screen has to be measured again.
        /// </summary>
        /// <param name="width">The width of the game window in pixels, or 0 while unknown.</param>
        /// <param name="height">The height of the game window in pixels, or 0 while unknown.</param>
        /// <param name="scalePercent">The UI scale the player set, in percent, or 0 while unknown.</param>
        public void SetScreen(int width, int height, int scalePercent)
        {
            var screen = (width, height, scalePercent);
            if (_screen == screen)
                return;

            _screen = screen;
            _measuredScale = null;
        }

        /// <summary>
        /// Learns the real UI scale from a window the client pushed past the top or left edge, which it only does to a
        /// window larger than the screen. Such a window ends exactly at the opposite edge.
        /// </summary>
        /// <returns>True if the reported window hangs off the screen and has to be fitted.</returns>
        public bool Measure(GuiRectangle reported)
        {
            return Measure(reported.Y, reported.Height, _screen.Height) ||
                   Measure(reported.X, reported.Width, _screen.Width);
        }

        private bool Measure(float position, float size, int screenPixels)
        {
            if (position > -1f || size < 1f || screenPixels <= 0)
                return false;

            var scale = (screenPixels - position) / size;
            var highestScale = System.Math.Max(1f, _screen.ScalePercent / 100f);
            if (scale < 1f - ScaleTolerance || scale > highestScale + ScaleTolerance)
                return false;

            _measuredScale = scale;
            return true;
        }

        private float LargestSize(int screenPixels)
        {
            if (screenPixels <= 0)
                return float.MaxValue;

            // Until it is measured, assume the lowest scale, so that a window which fits is never made smaller.
            var setScale = _screen.ScalePercent > 0 ? _screen.ScalePercent / 100f : 1f;
            var scale = _measuredScale ?? System.Math.Min(1f, setScale);
            return (float)System.Math.Floor(screenPixels / scale + ScaleTolerance);
        }

        /// <summary>
        /// Returns the geometry to show. A window that already fits is returned as it is, wherever it sits.
        /// </summary>
        /// <param name="window">The window. Its position is in screen pixels and its size in units of the UI scale.</param>
        public GuiRectangle Fit(GuiRectangle window)
        {
            var chosen = Chosen(window);
            _chosen = null;
            _fitted = null;

            var isTooWide = chosen.Width > LargestWidth;
            var isTooTall = chosen.Height > LargestHeight;
            if (!isTooWide && !isTooTall)
                return chosen;

            _chosen = chosen.Copy();
            _fitted = new GuiRectangle(
                isTooWide ? 0f : chosen.X,
                isTooTall ? 0f : chosen.Y,
                isTooWide ? LargestWidth : chosen.Width,
                isTooTall ? LargestHeight : chosen.Height);
            return _fitted.Copy();
        }

        /// <summary>
        /// Returns the geometry to show for a window the client pushed off the screen. The push is not the player's doing,
        /// so the window keeps the place it had.
        /// </summary>
        public GuiRectangle Refit(GuiRectangle before, GuiRectangle pushed)
        {
            return Fit(new GuiRectangle(
                pushed.X < 0f ? before.X : pushed.X,
                pushed.Y < 0f ? before.Y : pushed.Y,
                pushed.Width,
                pushed.Height));
        }

        /// <summary>
        /// Returns the geometry to save: what the player changed since the window was fitted, and their earlier choice for
        /// the rest, so opening a window on a small screen does not lose its place on a large one.
        /// </summary>
        public GuiRectangle Chosen(GuiRectangle current)
        {
            if (_fitted == null)
                return current;

            var (x, width) = Chosen(current.X, current.Width, _fitted.X, _fitted.Width, _chosen.X, _chosen.Width);
            var (y, height) = Chosen(current.Y, current.Height, _fitted.Y, _fitted.Height, _chosen.Y, _chosen.Height);
            return new GuiRectangle(x, y, width, height);
        }

        private static (float Position, float Size) Chosen(
            float position, float size, float fittedPosition, float fittedSize, float chosenPosition, float chosenSize)
        {
            if (!IsSame(size, fittedSize))
                return (position, size);

            return (IsSame(position, fittedPosition) ? chosenPosition : position, chosenSize);
        }

        private static bool IsSame(float left, float right)
        {
            return System.Math.Abs(left - right) < Tolerance;
        }
    }
}
