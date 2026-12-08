using System;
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
        /// <summary>Shown when a delete changed nothing because its removal could not be recorded.</summary>
        public const string DeleteRefusedMessage = "The database could not remove the area. Try deleting it again.";

        /// <summary>Shown when a delete went ahead although the database has not confirmed it.</summary>
        public const string DeleteUnconfirmedNote = "Deleted. The database has not confirmed it yet.";

        /// <summary>Shown when a rename changed nothing because the database refused it.</summary>
        public const string RenameRefusedMessage = "The database could not store the new name. Try again.";

        /// <summary>Shown when a loaded area took its new name although the database has not confirmed it.</summary>
        public const string RenameUnconfirmedNote = "Renamed. The database has not confirmed it yet. Save to store it.";

        /// <summary>Shown when the database answered neither the rename of an area that is not loaded nor the check after it.</summary>
        public const string RenameUnknownMessage = "The database is not answering. Check the name in a moment.";

        /// <summary>Shown when an area's startup setting changed nothing because the database refused it.</summary>
        public const string StartupRefusedMessage = "The database could not store the setting. Try again.";

        /// <summary>Shown when the database answered neither the change of an area's startup setting nor the check after it.</summary>
        public const string StartupUnknownMessage = "The database is not answering. Check the setting in a moment.";

        /// <summary>
        /// Writes a value and says what became of it. A write that fails may have stored the value
        /// before it failed, so the stored value is read back; when that fails too, the outcome is unknown.
        /// </summary>
        /// <param name="write">Writes the value.</param>
        /// <param name="isStored">Reads the stored value and says whether it is the one written.</param>
        /// <param name="report">Takes a description of each failure.</param>
        public static AreaEditorWriteOutcome WriteAndCheck(Action write, Func<bool> isStored, Action<string> report)
        {
            try
            {
                write();
                return AreaEditorWriteOutcome.Stored;
            }
            catch (Exception ex)
            {
                report($"A write failed; reading back what is stored. {ex}");
            }

            try
            {
                return isStored() ? AreaEditorWriteOutcome.Stored : AreaEditorWriteOutcome.NotStored;
            }
            catch (Exception ex)
            {
                report($"What a failed write stored could not be read. {ex}");
                return AreaEditorWriteOutcome.Unknown;
            }
        }

        /// <summary>
        /// Writes the contents, then the listing, so a listing never points at contents that are missing.
        /// When a write fails for a new area, whatever was written is taken back.
        /// A failed save of an existing area takes nothing back: its records hold the last save that worked,
        /// or the new one.
        /// </summary>
        /// <remarks>
        /// A new area whose removal was refused is reported as unconfirmed, like a failed save of an
        /// existing area: it may be stored whole and listed.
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

                return withdraw() == AreaEditorWithdrawal.Kept
                    ? AreaEditorPublishResult.Unconfirmed
                    : AreaEditorPublishResult.NotStored;
            }
        }

        /// <summary>
        /// Removes both records of a saved area. The removal is recorded first, somewhere that outlives a
        /// server stop, and nothing is removed until it is. When the record is refused and the refusal is
        /// taken back, the area is whole and still listed. When neither the record nor taking it back gets
        /// an answer, the record may list the area, so the removal goes ahead: the caller treats the area
        /// as gone and repeats <see cref="Finish"/>, which records the removal before it removes anything.
        /// Whoever holds the record repeats the removal until it succeeds, so an area is never left half removed.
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
                    report($"The database did not confirm that the area's removal is not recorded, so the removal goes ahead. {takeBackEx}");
                    return AreaEditorWithdrawal.Unconfirmed;
                }
            }

            return Remove(removeListing, removeContents, clearRecord, report)
                ? AreaEditorWithdrawal.Removed
                : AreaEditorWithdrawal.Unfinished;
        }

        /// <summary>
        /// Removes part of a stored listing, such as a link. The removal is recorded first, so one the
        /// database does not confirm is finished later, also after a restart. It goes ahead even when
        /// it could not be recorded: the caller keeps repeating both writes until the database answers.
        /// </summary>
        /// <param name="record">Records that the removal has begun.</param>
        /// <param name="remove">Writes the listing without the removed part.</param>
        /// <param name="clearRecord">Takes the finished removal off the record.</param>
        /// <param name="report">Receives a description of anything that went wrong.</param>
        /// <returns>True when the database confirmed the removal.</returns>
        public static bool RemoveRecorded(Action record, Action remove, Action clearRecord, Action<string> report)
        {
            try
            {
                record();
            }
            catch (Exception ex)
            {
                report($"The removal could not be recorded first. {ex}");
            }

            try
            {
                remove();
            }
            catch (Exception ex)
            {
                report($"The removal was not confirmed. {ex}");
                return false;
            }

            clearRecord();
            return true;
        }

        /// <summary>
        /// Adds part of a stored listing, such as a link. That it is being added is recorded first, and
        /// nothing is written when it cannot be recorded, so an addition the database does not confirm
        /// is always on the record: it is taken back later, also after a restart.
        /// </summary>
        /// <param name="record">Records that the part is being added. Throws when it cannot be recorded.</param>
        /// <param name="add">Writes the listing with the new part.</param>
        /// <param name="clearRecord">Takes the finished addition off the record.</param>
        /// <param name="report">Receives a description of anything that went wrong.</param>
        /// <returns>How far the addition got.</returns>
        public static AreaEditorAddition AddRecorded(Action record, Action add, Action clearRecord, Action<string> report)
        {
            try
            {
                record();
            }
            catch (Exception ex)
            {
                report($"It could not be recorded first, so nothing was written. {ex}");
                return AreaEditorAddition.NotRecorded;
            }

            try
            {
                add();
            }
            catch (Exception ex)
            {
                report($"The write was not confirmed. It is recorded, so the server takes it back. {ex}");
                return AreaEditorAddition.NotAdded;
            }

            try
            {
                clearRecord();
                return AreaEditorAddition.Added;
            }
            catch (Exception ex)
            {
                report($"It is stored, but the record of it being added could not be cleared yet. {ex}");
                return AreaEditorAddition.Unconfirmed;
            }
        }

        /// <summary>
        /// What a DM is told after deleting an area. A removal that could not be recorded changed
        /// nothing and can be tried again. One the database did not confirm has gone ahead, so the
        /// DM is not asked to delete again: the server finishes it.
        /// </summary>
        /// <param name="withdrawal">How far the removal got.</param>
        /// <returns>An error message, a note, or an empty string when the area is simply gone.</returns>
        public static string DescribeDelete(AreaEditorWithdrawal withdrawal)
        {
            return withdrawal switch
            {
                AreaEditorWithdrawal.Kept => DeleteRefusedMessage,
                AreaEditorWithdrawal.Unconfirmed => DeleteUnconfirmedNote,
                _ => string.Empty
            };
        }

        /// <summary>
        /// What the record of removals says about an area. An area it lists is being removed, and while
        /// the record cannot be read that is not known of any stored area, so no stored area is loaded
        /// or changed until it has been read: the work would be lost when the removal is finished.
        /// </summary>
        /// <param name="isRecorded">Reads the record and says whether it lists the area. Throws when it cannot be read.</param>
        public static AreaEditorRemovalStatus ReadRemovalStatus(Func<bool> isRecorded)
        {
            try
            {
                return isRecorded() ? AreaEditorRemovalStatus.Recorded : AreaEditorRemovalStatus.NotRecorded;
            }
            catch (Exception)
            {
                return AreaEditorRemovalStatus.Unknown;
            }
        }

        /// <summary>
        /// Removes an area for good after reading the record of removals, because what the record lists
        /// decides what a failure may leave behind. While the record cannot be read nothing is written or
        /// removed. A removal the record already lists, begun before the server last stopped, is finished
        /// and never taken back; only a removal begun here can still be called off.
        /// </summary>
        /// <param name="isRecorded">Reads the record and says whether it lists the area. Throws when it cannot be read.</param>
        /// <param name="finishRecorded">Finishes a removal the record lists. True when nothing of the area is left.</param>
        /// <param name="withdraw">Removes an area the record does not list.</param>
        public static AreaEditorWithdrawal WithdrawUnlessRecorded(Func<bool> isRecorded, Func<bool> finishRecorded,
            Func<AreaEditorWithdrawal> withdraw, Action<string> report)
        {
            bool recorded;
            try
            {
                recorded = isRecorded();
            }
            catch (Exception ex)
            {
                report($"The record of removals could not be read, so nothing was removed. {ex}");
                return AreaEditorWithdrawal.Kept;
            }

            if (!recorded) return withdraw();

            return finishRecorded() ? AreaEditorWithdrawal.Removed : AreaEditorWithdrawal.Unfinished;
        }

        /// <summary>
        /// One more try at a removal that has begun: records it again, so nothing is ever removed without
        /// a record, then the listing, so no listing ever points at contents that are gone, then the
        /// contents, then the record itself. Safe to repeat after any failure.
        /// </summary>
        /// <param name="recordRemoval">Records that the area is being removed. Recording it twice must succeed.</param>
        /// <param name="removeListing">Removes the listing record. Removing a missing record must succeed.</param>
        /// <param name="removeContents">Removes the contents record. Removing a missing record must succeed.</param>
        /// <param name="clearRecord">Takes the finished removal off the record.</param>
        /// <param name="report">Receives a description of anything that went wrong.</param>
        /// <returns>True when both records are gone; false when the removal has to be repeated.</returns>
        public static bool Finish(Action recordRemoval, Action removeListing, Action removeContents, Action clearRecord,
            Action<string> report)
        {
            try
            {
                recordRemoval();
            }
            catch (Exception ex)
            {
                report($"The area's removal could not be recorded yet, so nothing was removed. The server tries again. {ex}");
                return false;
            }

            return Remove(removeListing, removeContents, clearRecord, report);
        }

        // Carries out a recorded removal.
        private static bool Remove(Action removeListing, Action removeContents, Action clearRecord, Action<string> report)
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
        /// Reads every Id of a paged search: page after page, from the offset each one starts at, until
        /// a page comes back short.
        /// </summary>
        public static List<string> ReadAllIds(Func<int, IReadOnlyCollection<string>> readPageAt, int pageSize)
        {
            var ids = new List<string>();
            while (true)
            {
                var page = readPageAt(ids.Count);
                ids.AddRange(page);
                if (page.Count == 0 || page.Count < pageSize) return ids;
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
