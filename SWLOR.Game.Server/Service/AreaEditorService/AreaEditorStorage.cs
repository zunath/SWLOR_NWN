using System.Collections.Generic;
using System.Linq;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// The order in which the two records of a saved area (its listing and its contents) are written
    /// and, when a write fails, taken back. The database has no transactions and each record write is
    /// itself more than one command, so any write may fail half done: a write that reports failure may
    /// still have stored its record, and a removal that reports failure may have taken its record out
    /// of the list of areas without removing it.
    /// </summary>
    public static class AreaEditorStorage
    {
        /// <summary>
        /// Writes the contents, then the listing, so a listing never points at contents that are missing.
        /// When a write fails for a new area, whatever was written is taken back.
        /// A failed save of an existing area takes nothing back: its records hold the last save that worked,
        /// or the new one.
        /// </summary>
        /// <remarks>
        /// A new area whose listing cannot be taken back is reported as unconfirmed, like a failed save of
        /// an existing area: it may be stored whole and listed.
        /// </remarks>
        /// <param name="isNew">Whether the area has never been stored.</param>
        /// <param name="writeContents">Writes the contents record.</param>
        /// <param name="writeListing">Writes the listing record.</param>
        /// <param name="withdraw">Takes both records back (<see cref="Withdraw"/>).</param>
        /// <param name="report">Receives a description of anything that went wrong.</param>
        /// <returns>What the database holds afterwards.</returns>
        public static AreaEditorPublishResult Publish(bool isNew, Action writeContents, Action writeListing,
            Func<AreaEditorWithdrawal> withdraw, Action<string> report)
        {
            try
            {
                writeContents();
                writeListing();
                return AreaEditorPublishResult.Stored;
            }
            catch (Exception ex)
            {
                report($"The area could not be stored. {ex}");
                if (!isNew) return AreaEditorPublishResult.Unconfirmed;

                return withdraw() == AreaEditorWithdrawal.ListingKept
                    ? AreaEditorPublishResult.Unconfirmed
                    : AreaEditorPublishResult.NotStored;
            }
        }

        /// <summary>
        /// Removes both records of a saved area, the listing first. The contents are removed only once the
        /// listing is gone: if the listing cannot be removed, the contents stay and the listing is written
        /// again, so the area that is left behind is whole, listed, and can still be loaded or deleted.
        /// </summary>
        /// <param name="removeListing">Removes the listing record.</param>
        /// <param name="removeContents">Removes the contents record.</param>
        /// <param name="restoreListing">Writes the listing record again when the area still has its contents.</param>
        /// <param name="report">Receives a description of anything that went wrong.</param>
        /// <returns>What is left of the area.</returns>
        public static AreaEditorWithdrawal Withdraw(Action removeListing, Action removeContents, Action restoreListing,
            Action<string> report)
        {
            try
            {
                removeListing();
            }
            catch (Exception ex)
            {
                report($"The area's listing could not be removed, so its contents were kept. {ex}");
                try
                {
                    restoreListing();
                }
                catch (Exception restoreEx)
                {
                    report($"The area's listing could not be written again, so the list of areas may not show it. {restoreEx}");
                }

                return AreaEditorWithdrawal.ListingKept;
            }

            try
            {
                removeContents();
                return AreaEditorWithdrawal.Removed;
            }
            catch (Exception ex)
            {
                report($"The area's contents could not be removed. Nothing lists them any more, so the server will remove them. {ex}");
                return AreaEditorWithdrawal.ContentsLeft;
            }
        }

        /// <summary>
        /// The contents records no listing points at: what a removal leaves behind when the database fails
        /// after the listing is gone.
        /// </summary>
        /// <param name="contentsIds">The Id of every stored contents record.</param>
        /// <param name="areaIdOf">The Id of the listing a contents record belongs to, or an empty string.</param>
        /// <param name="isListed">Whether a listing with this Id exists.</param>
        public static List<string> FindUnlisted(IEnumerable<string> contentsIds, Func<string, string> areaIdOf,
            Func<string, bool> isListed)
        {
            return contentsIds
                .Where(contentsId =>
                {
                    var areaId = areaIdOf(contentsId);
                    return !string.IsNullOrEmpty(areaId) && !isListed(areaId);
                })
                .ToList();
        }
    }
}
