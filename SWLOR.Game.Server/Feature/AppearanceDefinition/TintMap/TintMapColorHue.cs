namespace SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap
{
    /// <summary>
    /// Hue arithmetic for the custom colour picker. A colour's brightest channel sets its value
    /// and its darkest channel sets its saturation; the hue only moves the middle channel. The
    /// native NUI picker re-derives its hue from the 8-bit colour on every drag step, so the editor
    /// keeps the hue at full precision and takes only saturation and value from the client.
    /// </summary>
    public static class TintMapColorHue
    {
        /// <summary>
        /// Reads a colour's hue in degrees [0, 360). Greys have no hue and return false.
        /// </summary>
        public static bool TryGetHue(TintMapColor color, out double hue)
        {
            var max = Math.Max(color.Red, Math.Max(color.Green, color.Blue));
            var min = Math.Min(color.Red, Math.Min(color.Green, color.Blue));
            var chroma = max - min;
            if (chroma == 0)
            {
                hue = 0;
                return false;
            }

            double sector;
            if (max == color.Red)
                sector = (color.Green - color.Blue) / (double)chroma;
            else if (max == color.Green)
                sector = 2 + (color.Blue - color.Red) / (double)chroma;
            else
                sector = 4 + (color.Red - color.Green) / (double)chroma;

            hue = NormalizeHue(sector * 60);
            return true;
        }

        /// <summary>
        /// The difference between a colour's brightest and darkest channels. The lower it is,
        /// the less precisely its 8-bit channels can carry a hue.
        /// </summary>
        public static int GetChroma(TintMapColor color)
        {
            return Math.Max(color.Red, Math.Max(color.Green, color.Blue)) -
                   Math.Min(color.Red, Math.Min(color.Green, color.Blue));
        }

        /// <summary>
        /// Moves a colour onto the given hue without changing its saturation or value: the brightest
        /// and darkest channels keep their exact values. Greys are returned unchanged.
        /// </summary>
        public static TintMapColor WithHue(TintMapColor color, double hue)
        {
            var max = Math.Max(color.Red, Math.Max(color.Green, color.Blue));
            var min = Math.Min(color.Red, Math.Min(color.Green, color.Blue));
            return max == min ? color : Compose(max, min, hue);
        }

        /// <summary>
        /// Builds a colour from a hue in degrees and a saturation and value in [0, 1], the way the
        /// picker's square maps a position (saturation left to right, value top to bottom).
        /// </summary>
        public static TintMapColor FromHsv(double hue, double saturation, double value)
        {
            var max = Math.Clamp(value, 0, 1) * byte.MaxValue;
            var min = max * (1 - Math.Clamp(saturation, 0, 1));
            return Compose(max, min, hue);
        }

        private static TintMapColor Compose(double max, double min, double hue)
        {
            var position = NormalizeHue(hue) / 60;
            var sector = (int)Math.Floor(position);
            var fraction = position - sector;
            var rising = min + (max - min) * fraction;
            var falling = min + (max - min) * (1 - fraction);
            var (red, green, blue) = sector switch
            {
                0 => (max, rising, min),
                1 => (falling, max, min),
                2 => (min, max, rising),
                3 => (min, falling, max),
                4 => (rising, min, max),
                _ => (max, min, falling),
            };

            return new TintMapColor(ToByte(red), ToByte(green), ToByte(blue));
        }

        private static byte ToByte(double channel)
        {
            return (byte)Math.Clamp(Math.Round(channel, MidpointRounding.AwayFromZero), 0, byte.MaxValue);
        }

        private static double NormalizeHue(double hue)
        {
            var normalized = hue % 360;
            if (normalized < 0)
                normalized += 360;
            return normalized >= 360 ? 0 : normalized;
        }
    }
}
