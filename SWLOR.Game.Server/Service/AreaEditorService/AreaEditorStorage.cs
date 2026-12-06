namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// The order in which the two records of a saved area (its listing and its contents) are written
    /// and, when a write fails, taken back. The database has no transactions and each record write is
    /// itself more than one command, so any write may fail half done: a write that reports failure may
    /// still have stored its record.
    /// </summary>
    public static class AreaEditorStorage
    {
        /// <summary>
        /// Writes the contents, then the listing, so a listing never points at contents that are missing.
        /// When a write fails for a new area, whatever was written is taken back (<see cref="Withdraw"/>).
        /// A failed save of an existing area takes nothing back: its records hold the last save that worked,
        /// or the new one.
        /// </summary>
        /// <param name="isNew">Whether the area has never been stored.</param>
        /// <param name="writeContents">Writes the contents record.</param>
        /// <param name="writeListing">Writes the listing record.</param>
        /// <param name="removeListing">Removes the listing record, whether or not it exists.</param>
        /// <param name="removeContents">Removes the contents record, whether or not it exists.</param>
        /// <param name="report">Receives a description of anything that went wrong.</param>
        /// <returns>Whether both records were written.</returns>
        public static bool Publish(bool isNew, Action writeContents, Action writeListing, Action removeListing,
            Action removeContents, Action<string> report)
        {
            try
            {
                writeContents();
                writeListing();
                return true;
            }
            catch (Exception ex)
            {
                report($"The area could not be stored. {ex}");
                if (isNew) Withdraw(removeListing, removeContents, report);
                return false;
            }
        }

        /// <summary>
        /// Removes both records of a saved area, the listing first. The contents are removed only once the
        /// listing is gone: if the listing cannot be removed, the contents stay, so the area that is left
        /// behind is whole and can still be loaded or deleted.
        /// </summary>
        /// <returns>Whether both records were removed.</returns>
        public static bool Withdraw(Action removeListing, Action removeContents, Action<string> report)
        {
            try
            {
                removeListing();
            }
            catch (Exception ex)
            {
                report($"The area's listing could not be removed, so its contents were kept. {ex}");
                return false;
            }

            try
            {
                removeContents();
                return true;
            }
            catch (Exception ex)
            {
                report($"The area's contents could not be removed. Nothing lists them any more. {ex}");
                return false;
            }
        }
    }
}
