namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// Where someone inside a closing custom area is sent.
    /// </summary>
    public enum AreaEditorWayOut
    {
        /// <summary>The outside end of the area's first link.</summary>
        LinkExit,

        /// <summary>
        /// Where they would go when the area has no link: a player to their last regular location,
        /// or their respawn point when that is gone; a DM to the module's start.
        /// </summary>
        OwnLocation,

        /// <summary>The module's starting location, which takes anyone.</summary>
        ModuleStart
    }
}
