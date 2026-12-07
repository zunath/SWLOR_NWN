namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// What is left after taking a saved area's two records out of the database.
    /// </summary>
    public enum AreaEditorWithdrawal
    {
        /// <summary>Both records are gone.</summary>
        Removed,

        /// <summary>
        /// The listing could not be removed, so neither record was: the area is whole, still listed,
        /// and can be deleted again.
        /// </summary>
        ListingKept,

        /// <summary>
        /// The listing is gone but its contents could not be removed. Nothing lists them, so no DM can
        /// remove them: the server has to.
        /// </summary>
        ContentsLeft
    }
}
