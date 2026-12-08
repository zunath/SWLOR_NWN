namespace SWLOR.Game.Server.Service.GuiService.Component
{
    /// <summary>
    /// A bind value already written as JSON text. A large array (thousands of colours or rectangles)
    /// is written in one pass and parsed once, instead of being built entry by entry through the script API.
    /// </summary>
    public sealed class GuiJsonText
    {
        public GuiJsonText(string text)
        {
            Text = string.IsNullOrEmpty(text) ? "null" : text;
        }

        /// <summary>The JSON, as text.</summary>
        public string Text { get; }
    }
}
