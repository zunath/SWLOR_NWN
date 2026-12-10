namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    /// <summary>
    /// Where the native NUI colour picker draws its parts inside the Appearance Editor's custom
    /// colour element, in the element's mouse coordinates. Measured in the client on both pickers:
    /// the picker draws 2 px inside its rectangle whatever its margin, the saturation/value square
    /// fills the width less two bar-wide strips, the hue bar fills the first strip (red at the top,
    /// hue rising downward). The bar is as tall as the picker's rectangle but starts at the inset, so it
    /// ends 2 px below the rectangle: rows y=2 to y=Height+2 (live captures: 100 rows on the Appearance
    /// picker, 96 on the Equipment picker, the last row's mouse y = Height+1). The second strip stays empty.
    /// </summary>
    public readonly record struct AppearanceTintPickerLayout(float Width, float Height)
    {
        public const float Inset = 2f;
        public const float BarWidth = 17f;

        /// <summary>The picker on the Appearance tab.</summary>
        public static AppearanceTintPickerLayout Body => new(196f, 100f);

        /// <summary>The shorter picker on the Equipment tabs.</summary>
        public static AppearanceTintPickerLayout Equipment => new(196f, 96f);

        private float HueBarLeft => Width - 2 * BarWidth + Inset;

        public bool IsOnSquare(float x) => x >= Inset && x < HueBarLeft;

        public bool IsOnHueBar(float x) => x >= HueBarLeft && x < HueBarLeft + BarWidth;

        /// <summary>
        /// The hue in degrees the hue bar shows at a vertical position, clamped to the bar.
        /// </summary>
        public double GetHueBarHue(float y) => Math.Clamp((y - Inset) / Height, 0f, 1f) * 360.0;
    }
}
