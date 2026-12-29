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
        private const float ScaleTolerance = 0.01f;

        // While the client has not reported its UI scale, anything above this is a bad report rather than a scale.
        private const float HighestUnknownScale = 4f;

        private readonly GuiScreenFitAxis _horizontal = new();
        private readonly GuiScreenFitAxis _vertical = new();
        private (int Width, int Height, int ScalePercent) _screen;
        private float? _measuredScale;

        /// <summary>The widest window that fits, in units of the UI scale.</summary>
        public float LargestWidth => LargestSize(_screen.Width);

        /// <summary>The tallest window that fits, in units of the UI scale.</summary>
        public float LargestHeight => LargestSize(_screen.Height);

        /// <summary>Whether the client has reported the size of its screen.</summary>
        public bool IsScreenKnown => _screen.Width > 0 && _screen.Height > 0;

        /// <summary>
        /// Sets the screen windows must fit, as the client reports it. A changed screen has to be measured again.
        /// </summary>
        /// <param name="width">The width of the game window in pixels, or 0 or less while unknown.</param>
        /// <param name="height">The height of the game window in pixels, or 0 or less while unknown.</param>
        /// <param name="scalePercent">The UI scale the player set, in percent, or 0 or less while unknown.</param>
        public void SetScreen(int width, int height, int scalePercent)
        {
            var screen = (width, height, scalePercent);
            if (_screen == screen)
                return;

            _screen = screen;
            _measuredScale = null;
        }

        /// <summary>
        /// Whether the client pushed a window past the top or left edge, which it only does to one larger than the screen.
        /// </summary>
        public static bool IsPushedOffScreen(GuiRectangle reported) => reported.X <= -1f || reported.Y <= -1f;

        /// <summary>
        /// Learns the real UI scale from a window the client pushed off the screen. It ends exactly at the opposite edge.
        /// </summary>
        /// <returns>True if the window has to be fitted.</returns>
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
            var highestScale = _screen.ScalePercent > 0
                ? System.Math.Max(1f, _screen.ScalePercent / 100f)
                : HighestUnknownScale;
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
            var (x, width) = _horizontal.Fit(window.X, window.Width, LargestWidth);
            var (y, height) = _vertical.Fit(window.Y, window.Height, LargestHeight);
            return SameOrNew(window, x, y, width, height);
        }

        /// <summary>
        /// Returns the geometry to show for a window the client pushed off the screen. The push is not the player's doing,
        /// so the window keeps the place it had.
        /// </summary>
        public GuiRectangle Refit(GuiRectangle before, GuiRectangle pushed)
        {
            return Fit(new GuiRectangle(
                pushed.X < 0f ? System.Math.Max(0f, before.X) : pushed.X,
                pushed.Y < 0f ? System.Math.Max(0f, before.Y) : pushed.Y,
                pushed.Width,
                pushed.Height));
        }

        /// <summary>
        /// Notes the geometry a window now has. Whatever differs from the fitted window is the player's new choice.
        /// </summary>
        public void Observe(GuiRectangle current)
        {
            _horizontal.Observe(current.X, current.Width);
            _vertical.Observe(current.Y, current.Height);
        }

        /// <summary>
        /// Forgets the size and place the player chose, for example when they reset their windows.
        /// </summary>
        public void Forget()
        {
            _horizontal.Forget();
            _vertical.Forget();
        }

        /// <summary>
        /// Returns the geometry to save: the player's own choice where the window was only fitted, so opening it on a small
        /// screen does not lose its size and place on a large one.
        /// </summary>
        public GuiRectangle Chosen(GuiRectangle current)
        {
            var (x, width) = _horizontal.Chosen(current.X, current.Width);
            var (y, height) = _vertical.Chosen(current.Y, current.Height);
            return SameOrNew(current, x, y, width, height);
        }

        private static GuiRectangle SameOrNew(GuiRectangle window, float x, float y, float width, float height)
        {
            var result = new GuiRectangle(x, y, width, height);
            return window.HasSameBounds(result) ? window : result;
        }
    }
}
