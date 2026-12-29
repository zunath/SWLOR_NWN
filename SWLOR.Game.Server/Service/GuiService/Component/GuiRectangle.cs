using SWLOR.Game.Server.Core.Beamdog;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Service.GuiService.Component
{
    public class GuiRectangle
    {
        /// <summary>
        /// The X coordinate
        /// </summary>
        public float X { get; set; }

        /// <summary>
        /// The Y coordinate
        /// </summary>
        public float Y { get; set; }

        /// <summary>
        /// The width value.
        /// </summary>
        public float Width { get; set; }

        /// <summary>
        /// The height value.
        /// </summary>
        public float Height { get; set; }

        public GuiRectangle(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        /// <summary>
        /// Returns a separate rectangle with the same position and size.
        /// </summary>
        public GuiRectangle Copy()
        {
            return new GuiRectangle(X, Y, Width, Height);
        }

        /// <summary>
        /// Whether another rectangle has the same position and size.
        /// </summary>
        public bool HasSameBounds(GuiRectangle other)
        {
            return X == other.X && Y == other.Y && Width == other.Width && Height == other.Height;
        }

        /// <summary>
        /// Converts the rectangle to a Json object readable by NWN.
        /// </summary>
        /// <returns>Json representing the rectangle</returns>
        public Json ToJson()
        {
            return Nui.Rect(X, Y, Width, Height);
        }
    }
}
