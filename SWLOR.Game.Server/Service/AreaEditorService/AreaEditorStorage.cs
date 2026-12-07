using System.Collections.Generic;
using System.Linq;

namespace SWLOR.Game.Server.Service.AreaEditorService
{
    /// <summary>
    /// The order in which the two records of a saved area (its listing and its contents) are written
    /// and removed. The database has no transactions and each record write is itself more than one
    /// command, so any write may fail half done: a write that reports failure may still have stored
    /// its record, and a removal that reports failure may have taken its record out of the list of
    /// areas without removing it.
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
        /// A new area whose removal cannot be recorded is reported as unconfirmed, like a failed save of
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

                var withdrawal = withdraw();
                return withdrawal == AreaEditorWithdrawal.Removed || withdrawal == AreaEditorWithdrawal.Unfinished
                    ? AreaEditorPublishResult.NotStored
                    : AreaEditorPublishResult.Unconfirmed;
            }
        }

        /// <summary>
        /// Removes both records of a saved area. The removal is recorded first, somewhere that outlives a
        /// server stop, and nothing is removed until it is: an area whose removal could not be recorded is
        /// whole and still listed. Once it is recorded the removal is carried out (<see cref="Finish"/>),
        /// and whoever holds the record repeats it until it succeeds, so an area is never left half removed.
        /// </summary>
        /// <param name="recordRemoval">Records that the area is being removed.</param>
        /// <param name="takeBackRecord">Records that the area is not being removed after all.</param>
        /// <param name="removeListing">Removes the listing record. Removing a missing record must succeed.</param>
        /// <param name="removeContents">Removes the contents record. Removing a missing record must succeed.</param>
        /// <param name="clearRecord">Takes the finished removal off the record.</param>
        /// <param name="report">Receives a description of anything that went wrong.</param>
        /// <returns>How far the removal got.</returns>
        public static AreaEditorWithdrawal Withdraw(Action recordRemoval, Action takeBackRecord, Action removeListing,
            Action removeContents, Action clearRecord, Action<string> report)
        {
            try
            {
                recordRemoval();
            }
            catch (Exception ex)
            {
                report($"The area's removal could not be recorded, so nothing was removed. {ex}");
                try
                {
                    // The failed write may have been stored all the same.
                    takeBackRecord();
                    return AreaEditorWithdrawal.Kept;
                }
                catch (Exception takeBackEx)
                {
                    report($"The database did not confirm that the area's removal is not recorded. {takeBackEx}");
                    return AreaEditorWithdrawal.Unconfirmed;
                }
            }

            return Finish(removeListing, removeContents, clearRecord, report)
                ? AreaEditorWithdrawal.Removed
                : AreaEditorWithdrawal.Unfinished;
        }

        /// <summary>
        /// Carries out a recorded removal: the listing first, so no listing ever points at contents that
        /// are gone, then the contents, then the record itself. Safe to repeat after any failure.
        /// </summary>
        /// <param name="removeListing">Removes the listing record. Removing a missing record must succeed.</param>
        /// <param name="removeContents">Removes the contents record. Removing a missing record must succeed.</param>
        /// <param name="clearRecord">Takes the finished removal off the record.</param>
        /// <param name="report">Receives a description of anything that went wrong.</param>
        /// <returns>True when both records are gone; false when the removal has to be repeated.</returns>
        public static bool Finish(Action removeListing, Action removeContents, Action clearRecord, Action<string> report)
        {
            try
            {
                removeListing();
                removeContents();
            }
            catch (Exception ex)
            {
                report($"The area could not be removed yet. Its removal is recorded, so the server tries again. {ex}");
                return false;
            }

            try
            {
                clearRecord();
            }
            catch (Exception ex)
            {
                // Both records are gone; repeating the removal of an area that is gone changes nothing.
                report($"The area is removed, but its removal is still recorded. {ex}");
            }

            return true;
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
