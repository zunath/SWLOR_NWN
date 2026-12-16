namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// How far the removal of a saved area's two records got.
    /// </summary>
    public enum AreaEditorWithdrawal
    {
        /// <summary>Both records are gone.</summary>
        Removed,

        /// <summary>
        /// The removal is recorded, but a record could not be removed yet. The area is gone to every DM,
        /// and the server keeps removing it until it is gone from the database too.
        /// </summary>
        Unfinished,

        /// <summary>
        /// The removal could not be recorded, so nothing was removed: the area is whole, still listed,
        /// and can be deleted again.
        /// </summary>
        Kept,

        /// <summary>
        /// The removal could not be recorded and the database did not confirm that it is not recorded,
        /// so the record may list the area. The removal goes ahead: the area is gone to every DM, and
        /// the server keeps recording and removing it until it is gone from the database too.
        /// </summary>
        Unconfirmed
    }
}
