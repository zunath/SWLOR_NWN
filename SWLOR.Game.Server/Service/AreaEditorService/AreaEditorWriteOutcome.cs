namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// What became of a value written to the database.
    /// </summary>
    public enum AreaEditorWriteOutcome
    {
        /// <summary>The value is stored.</summary>
        Stored,

        /// <summary>The write failed and the value before it is still stored.</summary>
        NotStored,

        /// <summary>The write failed and what is stored could not be read.</summary>
        Unknown
    }
}
