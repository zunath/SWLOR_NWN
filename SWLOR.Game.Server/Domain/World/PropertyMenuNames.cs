namespace SWLOR.Game.Server.Domain.World
{
    /// <summary>
    /// The names of the conversation menus the property logic starts. Each equals the type name of the dialog that
    /// defines the menu, so the logic starts it without naming the content type.
    /// </summary>
    public static class PropertyMenuNames
    {
        /// <summary>The menu that starts placing a city hall (<c>PlaceCityHallDialog</c>).</summary>
        public const string PlaceCityHall = "PlaceCityHallDialog";
    }
}
