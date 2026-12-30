namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// What the database holds after an attempt to store a saved area (<see cref="AreaEditorStorage.Publish"/>).
    /// </summary>
    public enum AreaEditorPublishResult
    {
        /// <summary>Both records were written.</summary>
        Stored,

        /// <summary>A new area could not be stored and was taken back: nothing lists it.</summary>
        NotStored,

        /// <summary>
        /// A write failed and nothing could be taken back. An existing area holds the last save that worked
        /// or the new one; a new area may be stored whole and listed.
        /// </summary>
        Unconfirmed
    }
}
