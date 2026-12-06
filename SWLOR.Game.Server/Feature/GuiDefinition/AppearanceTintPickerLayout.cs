namespace SWLOR.Game.Server.Feature.GuiDefinition
{
    /// <summary>
    /// Where the native NUI colour picker draws its parts inside the Appearance Editor's custom
    /// colour element, in the element's mouse coordinates (which include its margin). Measured in
    /// the client: the saturation/value square fills the width less two bar-wide strips, the hue
    /// bar fills the first strip (red at the top, hue rising downward over the full height), and
    /// the second strip stays empty.
    /// </summary>
    public readonly record struct AppearanceTintPickerLayout(float Margin, float Width, float Height)
    {
        public const float BarWidth = 17f;

        /// <summary>The picker on the Appearance tab.</summary>
        public static AppearanceTintPickerLayout Body => new(2f, 196f, 100f);

        /// <summary>The shorter picker on the Equipment tabs.</summary>
        public static AppearanceTintPickerLayout Equipment => new(0f, 196f, 96f);

        private float HueBarLeft => Margin + Width - 2 * BarWidth;

        public bool IsOnSquare(float x) => x >= Margin && x < HueBarLeft;

        public bool IsOnHueBar(float x) => x >= HueBarLeft && x < HueBarLeft + BarWidth;

        /// <summary>
        /// The hue in degrees the hue bar shows at a vertical position, clamped to the bar.
        /// </summary>
        public double GetHueBarHue(float y) => Math.Clamp((y - Margin) / Height, 0f, 1f) * 360.0;
    }
}
