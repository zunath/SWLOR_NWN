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
    /// either way. It never draws below 100%, whatever the setting. A screen's real scale is therefore only known once a
    /// window has been pushed (<see cref="Measure"/>).
    /// </remarks>
    public sealed class GuiScreenFit
    {
        private const float ScaleTolerance = 0.01f;

        // The scales the client can draw at. A setting outside them is brought back between them.
        private const float LowestScale = 1f;
        private const float HighestScale = 4f;

        private readonly GuiScreenFitAxis _horizontal = new();
        private readonly GuiScreenFitAxis _vertical = new();
        private (int Width, int Height, int ScalePercent) _screen;
        private float? _measuredScale;

        /// <summary>The widest window that fits, in units of the UI scale.</summary>
        public float LargestWidth => LargestSize(_screen.Width);

        /// <summary>The tallest window that fits, in units of the UI scale.</summary>
        public float LargestHeight => LargestSize(_screen.Height);

        /// <summary>Whether the client has reported how tall its screen is, which is all <see cref="Measure"/> needs.</summary>
        public bool IsHeightKnown => _screen.Height > 0;

        /// <summary>
        /// Sets the screen windows must fit, as the client reports it. A changed screen has to be measured again.
        /// </summary>
        /// <param name="width">The width of the game window in pixels, or 0 or less while unknown.</param>
        /// <param name="height">The height of the game window in pixels, or 0 or less while unknown.</param>
        /// <param name="scalePercent">The UI scale the player set, in percent, or 0 or less while it picks one itself or has not reported it.</param>
        public void SetScreen(int width, int height, int scalePercent)
        {
            var screen = (width, height, scalePercent);
            if (_screen == screen)
                return;

            _screen = screen;
            _measuredScale = null;
        }

        /// <summary>
        /// Whether the client pushed a window up past the top edge. It keeps a window that fits on the screen, so only one
        /// taller than the screen gets there. One that is too wide keeps its close button, which is at its right end.
        /// </summary>
        public static bool IsPushedOffTop(GuiRectangle reported) => reported.Y <= -1f;

        /// <summary>
        /// Learns the real UI scale from a window the client pushed off the top. It ends exactly at the bottom edge.
        /// </summary>
        /// <returns>True if the window has to be fitted.</returns>
        public bool Measure(GuiRectangle reported)
        {
            if (!IsPushedOffTop(reported) || reported.Height < 1f || _screen.Height <= 0)
                return false;

            var scale = (_screen.Height - reported.Y) / reported.Height;
            var highestScale = _screen.ScalePercent > 0
                ? System.Math.Clamp(_screen.ScalePercent / 100f, LowestScale, HighestScale)
                : HighestScale;
            if (scale < LowestScale - ScaleTolerance || scale > highestScale + ScaleTolerance)
                return false;

            _measuredScale = scale;
            return true;
        }

        private float LargestSize(int screenPixels)
        {
            if (screenPixels <= 0)
                return float.MaxValue;

            // Until it is measured, assume the lowest scale, so that a window which fits is never made smaller.
            var scale = _measuredScale ?? LowestScale;
            return (float)System.Math.Floor(screenPixels / scale + ScaleTolerance);
        }

        /// <summary>
        /// Returns the geometry to show. A window that already fits is returned as it is, wherever it sits. Only a place above
        /// the top edge is dropped, which is an old push that was saved.
        /// </summary>
        /// <param name="window">The window. Its position is in screen pixels and its size in units of the UI scale.</param>
        public GuiRectangle Fit(GuiRectangle window)
        {
            var (x, width) = _horizontal.Fit(window.X, window.Width, LargestWidth);
            var (y, height) = _vertical.Fit(System.Math.Max(0f, window.Y), window.Height, LargestHeight);
            return SameOrNew(window, x, y, width, height);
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
