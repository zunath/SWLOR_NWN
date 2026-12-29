namespace SWLOR.Game.Server.Service.GuiService
{
    /// <summary>
    /// One direction of <see cref="GuiScreenFit"/>: the place and size a window was given to fit the screen, and what the
    /// player had chosen before that.
    /// </summary>
    public sealed class GuiScreenFitAxis
    {
        private const float Tolerance = 0.5f;

        private float? _chosenPosition;
        private float? _chosenSize;
        private float _fittedPosition;
        private float _fittedSize;

        /// <summary>
        /// Returns the place and size to show, starting at the screen's edge if the window is larger than the screen.
        /// </summary>
        public (float Position, float Size) Fit(float position, float size, float largestSize)
        {
            Observe(position, size);
            var chosen = Chosen(position, size);
            Forget();
            if (chosen.Size <= largestSize)
                return chosen;

            _chosenPosition = chosen.Position;
            _chosenSize = chosen.Size;
            _fittedPosition = 0f;
            _fittedSize = largestSize;
            return (_fittedPosition, _fittedSize);
        }

        /// <summary>
        /// Drops the earlier choice once the player changed the fitted window, so it cannot come back later.
        /// </summary>
        public void Observe(float position, float size)
        {
            if (_chosenSize == null)
                return;

            if (!IsSame(size, _fittedSize))
                Forget();
            else if (!IsSame(position, _fittedPosition))
                _chosenPosition = null;
        }

        /// <summary>
        /// Returns the player's own place and size, which are the current ones where the window was not fitted.
        /// </summary>
        public (float Position, float Size) Chosen(float position, float size)
        {
            return (_chosenPosition ?? position, _chosenSize ?? size);
        }

        /// <summary>
        /// Forgets the player's earlier choice.
        /// </summary>
        public void Forget()
        {
            _chosenPosition = null;
            _chosenSize = null;
        }

        private static bool IsSame(float left, float right)
        {
            return System.Math.Abs(left - right) < Tolerance;
        }
    }
}
