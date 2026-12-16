namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// What the record of removals says about a saved area.
    /// </summary>
    public enum AreaEditorRemovalStatus
    {
        /// <summary>The record does not list the area: it is not being removed.</summary>
        NotRecorded,

        /// <summary>The record lists the area: it is being removed and is gone to every DM.</summary>
        Recorded,

        /// <summary>
        /// The record could not be read, so the area may be one whose removal began before the server
        /// last stopped. Until the record is read the area is neither loaded nor changed.
        /// </summary>
        Unknown
    }
}
