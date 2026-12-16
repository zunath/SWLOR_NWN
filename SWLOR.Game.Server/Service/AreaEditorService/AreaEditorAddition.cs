namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// How far adding part of a stored listing, such as a link, got.
    /// </summary>
    public enum AreaEditorAddition
    {
        /// <summary>The listing holds the new part and the record of it being added is cleared.</summary>
        Added,

        /// <summary>
        /// The listing holds the new part, but the record still lists it as being added. It stays,
        /// and the caller keeps clearing the record; should the server stop first, the part is taken
        /// back when it next starts.
        /// </summary>
        Unconfirmed,

        /// <summary>That the part is being added could not be recorded, so nothing was written.</summary>
        NotRecorded,

        /// <summary>
        /// The write of the listing was not confirmed. The part counts as not added, and because it is
        /// recorded it is taken back as soon as the database answers, after a restart too.
        /// </summary>
        NotAdded
    }
}
