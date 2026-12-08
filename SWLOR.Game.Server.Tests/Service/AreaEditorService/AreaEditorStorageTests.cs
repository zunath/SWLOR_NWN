using System;
using System.Collections.Generic;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService
{
    [TestFixture]
    public class AreaEditorStorageTests
    {
        // A stand-in for the database: the two records of an area and the record of pending removals.
        // Each write or removal can be made to fail, either before anything changes or after the change
        // is already in place.
        private sealed class FakeStore
        {
            public bool HasContents;
            public bool HasListing;
            public bool IsListed;
            public bool IsRecorded;
            public bool ContentsWriteFails;
            public bool ListingWriteFailsBeforeStoring;
            public bool ListingWriteFailsAfterStoring;
            public bool RecordFails;
            public bool RecordFailsAfterStoring;
            public bool TakeBackFails;
            public bool ListingRemovalFails;
            public bool ListingRemovalFailsHalfDone;
            public bool ContentsRemovalFails;
            public bool ClearRecordFails;
            public readonly List<string> Steps = new();
            public readonly List<string> Problems = new();

            public AreaEditorPublishResult Publish(bool isNew)
            {
                return AreaEditorStorage.Publish(isNew, WriteContents, WriteListing, Withdraw, Problems.Add);
            }

            public AreaEditorWithdrawal Withdraw()
            {
                return AreaEditorStorage.Withdraw(RecordRemoval, TakeBackRecord, RemoveListing, RemoveContents,
                    ClearRecord, Problems.Add);
            }

            public bool Finish()
            {
                return AreaEditorStorage.Finish(RecordRemoval, RemoveListing, RemoveContents, ClearRecord, Problems.Add);
            }

            private void WriteContents()
            {
                Steps.Add("write contents");
                if (ContentsWriteFails) throw new InvalidOperationException("contents write failed");
                HasContents = true;
            }

            private void WriteListing()
            {
                Steps.Add("write listing");
                if (ListingWriteFailsBeforeStoring) throw new InvalidOperationException("listing write failed");
                HasListing = true;
                if (ListingWriteFailsAfterStoring) throw new InvalidOperationException("listing index write failed");
                IsListed = true;
            }

            private void RecordRemoval()
            {
                Steps.Add("record removal");
                if (RecordFails) throw new InvalidOperationException("record write failed");
                IsRecorded = true;
                if (RecordFailsAfterStoring) throw new InvalidOperationException("record write was not confirmed");
            }

            private void TakeBackRecord()
            {
                Steps.Add("take back record");
                if (TakeBackFails) throw new InvalidOperationException("record write failed again");
                IsRecorded = false;
            }

            // The listing leaves the list of areas first and is removed second, as in the database.
            // Removing a record that is already gone succeeds.
            private void RemoveListing()
            {
                Steps.Add("remove listing");
                if (ListingRemovalFails) throw new InvalidOperationException("listing removal failed");
                IsListed = false;
                if (ListingRemovalFailsHalfDone) throw new InvalidOperationException("listing record removal failed");
                HasListing = false;
            }

            private void RemoveContents()
            {
                Steps.Add("remove contents");
                if (ContentsRemovalFails) throw new InvalidOperationException("contents removal failed");
                HasContents = false;
            }

            private void ClearRecord()
            {
                Steps.Add("clear record");
                if (ClearRecordFails) throw new InvalidOperationException("record write failed");
                IsRecorded = false;
            }
        }

        private static FakeStore StoredArea()
        {
            return new FakeStore { HasContents = true, HasListing = true, IsListed = true };
        }

        [Test]
        public void Publish_WritesContentsBeforeTheListing()
        {
            var store = new FakeStore();

            Assert.That(store.Publish(true), Is.EqualTo(AreaEditorPublishResult.Stored));

            Assert.That(store.Steps, Is.EqualTo(new[] { "write contents", "write listing" }));
            Assert.That(store.HasContents && store.HasListing, Is.True);
            Assert.That(store.Problems, Is.Empty);
        }

        [Test]
        public void Publish_NewArea_ListingWriteFailsHalfDone_LeavesNoRecord()
        {
            // The listing record is stored, then its index write fails: the write reports failure.
            var store = new FakeStore { ListingWriteFailsAfterStoring = true };

            Assert.That(store.Publish(true), Is.EqualTo(AreaEditorPublishResult.NotStored));

            Assert.That(store.HasListing, Is.False, "a listing without contents must not be left behind");
            Assert.That(store.HasContents, Is.False, "contents nothing lists must not be left behind");
            Assert.That(store.Steps, Is.EqualTo(new[]
            {
                "write contents", "write listing", "record removal", "remove listing", "remove contents", "clear record"
            }));
            Assert.That(store.Problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void Publish_NewArea_ListingWriteFailsOutright_LeavesNoRecord()
        {
            var store = new FakeStore { ListingWriteFailsBeforeStoring = true };

            Assert.That(store.Publish(true), Is.EqualTo(AreaEditorPublishResult.NotStored));

            Assert.That(store.HasListing || store.HasContents, Is.False);
        }

        [Test]
        public void Publish_NewArea_ContentsWriteFails_NeverWritesTheListing()
        {
            var store = new FakeStore { ContentsWriteFails = true };

            Assert.That(store.Publish(true), Is.EqualTo(AreaEditorPublishResult.NotStored));

            Assert.That(store.Steps, Does.Not.Contain("write listing"));
            Assert.That(store.HasListing || store.HasContents, Is.False);
        }

        [Test]
        public void Publish_NewArea_RemovalRefused_KeepsWhatWasStored()
        {
            // The listing was stored, reported failure, and its removal was refused and taken back.
            var store = new FakeStore { ListingWriteFailsAfterStoring = true, RecordFails = true };

            Assert.That(store.Publish(true), Is.EqualTo(AreaEditorPublishResult.Unconfirmed),
                "an area that may be listed must not be reported as not saved");

            Assert.That(store.HasListing && store.HasContents, Is.True, "nothing is removed before the removal is recorded");
            Assert.That(store.Steps, Does.Not.Contain("remove listing"));
            Assert.That(store.Steps, Does.Not.Contain("remove contents"));
        }

        [Test]
        public void Publish_NewArea_RemovalUnconfirmed_IsNotStoredAndIsRemovedLater()
        {
            // Nobody knows whether the record lists the new area, so its removal goes ahead.
            var store = new FakeStore { ListingWriteFailsAfterStoring = true, RecordFailsAfterStoring = true, TakeBackFails = true };

            Assert.That(store.Publish(true), Is.EqualTo(AreaEditorPublishResult.NotStored),
                "an area that is being removed must not be reported as possibly saved");
            Assert.That(store.HasListing && store.HasContents, Is.True, "nothing is removed before the removal is recorded");

            store.RecordFailsAfterStoring = false;
            Assert.That(store.Finish(), Is.True);
            Assert.That(store.HasListing || store.HasContents || store.IsRecorded, Is.False);
        }

        [Test]
        public void Publish_NewArea_RemovalNotFinished_IsStillNotStored()
        {
            // The removal is recorded, so the server finishes it: to a DM nothing was saved.
            var store = new FakeStore { ListingWriteFailsBeforeStoring = true, ContentsRemovalFails = true };

            Assert.That(store.Publish(true), Is.EqualTo(AreaEditorPublishResult.NotStored));

            Assert.That(store.HasListing, Is.False);
            Assert.That(store.IsRecorded, Is.True, "contents that are left stay on the record of removals");
        }

        [Test]
        public void Publish_ExistingArea_AFailedSaveRemovesNothing()
        {
            var store = StoredArea();
            store.ListingWriteFailsAfterStoring = true;

            Assert.That(store.Publish(false), Is.EqualTo(AreaEditorPublishResult.Unconfirmed),
                "the records may hold the new save, so the save is not reported as lost");

            Assert.That(store.HasContents && store.HasListing, Is.True, "a failed save must not delete the saved area");
            Assert.That(store.Steps, Is.EqualTo(new[] { "write contents", "write listing" }));
            Assert.That(store.Problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void Withdraw_RecordsTheRemovalThenRemovesTheListingBeforeTheContents()
        {
            var store = StoredArea();

            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.Removed));

            Assert.That(store.Steps, Is.EqualTo(new[] { "record removal", "remove listing", "remove contents", "clear record" }));
            Assert.That(store.HasListing || store.HasContents || store.IsRecorded, Is.False);
            Assert.That(store.Problems, Is.Empty);
        }

        [Test]
        public void Withdraw_RemovalCannotBeRecorded_KeepsTheAreaWhole()
        {
            var store = StoredArea();
            store.RecordFails = true;

            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.Kept));

            Assert.That(store.HasListing && store.HasContents && store.IsListed, Is.True,
                "an area that was kept must stay whole and where a DM can find it");
            Assert.That(store.Steps, Is.EqualTo(new[] { "record removal", "take back record" }));
            Assert.That(store.IsRecorded, Is.False);
            Assert.That(store.Problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void Withdraw_RecordStoredButNotConfirmed_IsTakenBack()
        {
            var store = StoredArea();
            store.RecordFailsAfterStoring = true;

            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.Kept));

            Assert.That(store.IsRecorded, Is.False, "an area reported as kept must not be removed at the next start");
            Assert.That(store.HasListing && store.HasContents, Is.True);
        }

        [Test]
        public void Withdraw_RecordCannotBeTakenBack_IsUnconfirmedAndRemovesNothingYet()
        {
            var store = StoredArea();
            store.RecordFailsAfterStoring = true;
            store.TakeBackFails = true;

            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.Unconfirmed),
                "an area that may be removed at the next start must not be reported as kept");

            Assert.That(store.HasListing && store.HasContents && store.IsListed, Is.True);
            Assert.That(store.Steps, Does.Not.Contain("remove listing"));
            Assert.That(store.Problems, Has.Count.EqualTo(2));
        }

        [TestCase(0, 3, 1)]
        [TestCase(2, 3, 1)]
        [TestCase(3, 3, 2)]
        [TestCase(7, 3, 3)]
        [TestCase(9, 3, 4)]
        public void ReadAllIds_ReadsEveryPageUntilOneComesBackShort(int stored, int pageSize, int expectedReads)
        {
            var all = new List<string>();
            for (var i = 0; i < stored; i++) all.Add($"contents-{i}");
            var offsets = new List<int>();

            var ids = AreaEditorStorage.ReadAllIds(offset =>
            {
                offsets.Add(offset);
                return all.GetRange(offset, Math.Min(pageSize, all.Count - offset));
            }, pageSize);

            Assert.That(ids, Is.EqualTo(all), "records past the first page are read too");
            Assert.That(offsets, Has.Count.EqualTo(expectedReads));
        }

        [Test]
        public void ReadRemovalStatus_RecordUnreadableThenRead_IsUnknownUntilTheRecordAnswers()
        {
            // The record lists the area, but the first read fails, as at a startup the database misses.
            var readable = false;
            Func<bool> isRecorded = () => readable ? true : throw new InvalidOperationException("the record could not be read");

            Assert.That(AreaEditorStorage.ReadRemovalStatus(isRecorded), Is.EqualTo(AreaEditorRemovalStatus.Unknown),
                "an area that may be on the record is neither loaded nor changed");

            readable = true;
            Assert.That(AreaEditorStorage.ReadRemovalStatus(isRecorded), Is.EqualTo(AreaEditorRemovalStatus.Recorded),
                "once the record answers, the area it lists is known to be on its way out");
        }

        [Test]
        public void ReadRemovalStatus_RecordDoesNotListTheArea_IsNotRecorded()
        {
            Assert.That(AreaEditorStorage.ReadRemovalStatus(() => false), Is.EqualTo(AreaEditorRemovalStatus.NotRecorded));
        }

        [Test]
        public void WithdrawUnlessRecorded_RecordCannotBeRead_KeepsTheAreaAndTouchesNothing()
        {
            var problems = new List<string>();
            var steps = new List<string>();

            var result = AreaEditorStorage.WithdrawUnlessRecorded(
                () => throw new InvalidOperationException("the record could not be read"),
                () => { steps.Add("finish"); return true; },
                () => { steps.Add("withdraw"); return AreaEditorWithdrawal.Removed; },
                problems.Add);

            Assert.That(result, Is.EqualTo(AreaEditorWithdrawal.Kept));
            Assert.That(steps, Is.Empty, "nothing is written or removed while the record cannot be read");
            Assert.That(problems, Has.Count.EqualTo(1));
        }

        [TestCase(true, AreaEditorWithdrawal.Removed)]
        [TestCase(false, AreaEditorWithdrawal.Unfinished)]
        public void WithdrawUnlessRecorded_RemovalAlreadyRecorded_FinishesItAndNeverCallsItOff(bool finished,
            AreaEditorWithdrawal expected)
        {
            var steps = new List<string>();

            var result = AreaEditorStorage.WithdrawUnlessRecorded(
                () => true,
                () => { steps.Add("finish"); return finished; },
                () => { steps.Add("withdraw"); return AreaEditorWithdrawal.Kept; },
                _ => { });

            Assert.That(result, Is.EqualTo(expected), "a removal an earlier run recorded is never reported as kept");
            Assert.That(steps, Is.EqualTo(new[] { "finish" }));
        }

        [TestCase(AreaEditorWithdrawal.Removed)]
        [TestCase(AreaEditorWithdrawal.Kept)]
        [TestCase(AreaEditorWithdrawal.Unconfirmed)]
        public void WithdrawUnlessRecorded_NotRecorded_WithdrawsAsUsual(AreaEditorWithdrawal outcome)
        {
            var steps = new List<string>();

            var result = AreaEditorStorage.WithdrawUnlessRecorded(
                () => false,
                () => { steps.Add("finish"); return true; },
                () => { steps.Add("withdraw"); return outcome; },
                _ => { });

            Assert.That(result, Is.EqualTo(outcome));
            Assert.That(steps, Is.EqualTo(new[] { "withdraw" }));
        }

        [Test]
        public void Finish_AfterAnUnconfirmedRemoval_RecordsItThenRemovesTheArea()
        {
            // The record was never written: neither the first write nor taking it back got through.
            var store = StoredArea();
            store.RecordFails = true;
            store.TakeBackFails = true;
            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.Unconfirmed));
            Assert.That(store.IsRecorded, Is.False);

            store.Steps.Clear();
            Assert.That(store.Finish(), Is.False, "nothing is removed while the removal cannot be recorded");
            Assert.That(store.Steps, Is.EqualTo(new[] { "record removal" }));
            Assert.That(store.HasListing && store.HasContents, Is.True);

            store.RecordFails = false;
            store.Steps.Clear();
            Assert.That(store.Finish(), Is.True);
            Assert.That(store.Steps, Is.EqualTo(new[] { "record removal", "remove listing", "remove contents", "clear record" }));
            Assert.That(store.HasListing || store.HasContents || store.IsRecorded, Is.False);
        }

        [Test]
        public void Withdraw_ListingCannotBeRemoved_KeepsItsContentsAndStaysRecorded()
        {
            var store = StoredArea();
            store.ListingRemovalFails = true;

            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.Unfinished));

            Assert.That(store.HasContents, Is.True, "contents go only once the listing is gone");
            Assert.That(store.Steps, Does.Not.Contain("remove contents"));
            Assert.That(store.IsRecorded, Is.True, "an unfinished removal stays on the record");
            Assert.That(store.Problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void Withdraw_ListingRemovalFailsHalfDone_IsFinishedLater()
        {
            // The listing left the list of areas, then its record could not be removed: nothing finds
            // the area through the list any more, but the record of removals still names it.
            var store = StoredArea();
            store.ListingRemovalFailsHalfDone = true;

            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.Unfinished));
            Assert.That(store.HasListing && store.HasContents && store.IsRecorded, Is.True);

            store.ListingRemovalFailsHalfDone = false;
            Assert.That(store.Finish(), Is.True);

            Assert.That(store.HasListing || store.HasContents || store.IsRecorded, Is.False);
        }

        [Test]
        public void Withdraw_ContentsCannotBeRemoved_IsFinishedLater()
        {
            var store = StoredArea();
            store.ContentsRemovalFails = true;

            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.Unfinished));
            Assert.That(store.HasListing, Is.False);
            Assert.That(store.HasContents && store.IsRecorded, Is.True);

            Assert.That(store.Finish(), Is.False, "a removal that fails again is still not finished");
            Assert.That(store.IsRecorded, Is.True);

            store.ContentsRemovalFails = false;
            Assert.That(store.Finish(), Is.True);
            Assert.That(store.HasContents || store.IsRecorded, Is.False);
        }

        [Test]
        public void Withdraw_RecordCannotBeCleared_IsStillRemoved()
        {
            var store = StoredArea();
            store.ClearRecordFails = true;

            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.Removed));

            Assert.That(store.HasListing || store.HasContents, Is.False);
            Assert.That(store.Problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void AddRecorded_EverythingWorks_RecordsAddsThenClears()
        {
            var steps = new List<string>();

            var addition = AreaEditorStorage.AddRecorded(
                () => steps.Add("record"), () => steps.Add("add"), () => steps.Add("clear"), steps.Add);

            Assert.That(addition, Is.EqualTo(AreaEditorAddition.Added));
            Assert.That(steps, Is.EqualTo(new[] { "record", "add", "clear" }));
        }

        [Test]
        public void AddRecorded_CannotBeRecorded_WritesNothing()
        {
            var added = false;
            var cleared = false;
            var problems = new List<string>();

            var addition = AreaEditorStorage.AddRecorded(
                () => throw new InvalidOperationException("no answer"), () => added = true, () => cleared = true, problems.Add);

            Assert.That(addition, Is.EqualTo(AreaEditorAddition.NotRecorded));
            Assert.That(added, Is.False, "nothing is written that a restart could not take back");
            Assert.That(cleared, Is.False);
            Assert.That(problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void AddRecorded_WriteNotConfirmed_StaysOnTheRecord()
        {
            var cleared = false;
            var problems = new List<string>();

            var addition = AreaEditorStorage.AddRecorded(
                () => { }, () => throw new InvalidOperationException("no answer"), () => cleared = true, problems.Add);

            Assert.That(addition, Is.EqualTo(AreaEditorAddition.NotAdded));
            Assert.That(cleared, Is.False, "the record keeps it, so it is taken back later, after a restart too");
            Assert.That(problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void AddRecorded_RecordCannotBeCleared_IsStoredButUnconfirmed()
        {
            var added = false;
            var problems = new List<string>();

            var addition = AreaEditorStorage.AddRecorded(
                () => { }, () => added = true, () => throw new InvalidOperationException("no answer"), problems.Add);

            Assert.That(addition, Is.EqualTo(AreaEditorAddition.Unconfirmed));
            Assert.That(added, Is.True);
            Assert.That(problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void DescribeDelete_RemovalNotConfirmed_SaysItIsDeletedAndNeverAsksToDeleteAgain()
        {
            var message = AreaEditorStorage.DescribeDelete(AreaEditorWithdrawal.Unconfirmed);

            Assert.That(message, Is.EqualTo("Deleted. The database has not confirmed it yet."));
            Assert.That(message, Does.Not.Contain("again"), "the removal has gone ahead and the server finishes it");
        }

        [Test]
        public void DescribeDelete_NothingChanged_AsksToTryAgain()
        {
            Assert.That(AreaEditorStorage.DescribeDelete(AreaEditorWithdrawal.Kept),
                Is.EqualTo("The database could not remove the area. Try deleting it again."));
        }

        [TestCase(AreaEditorWithdrawal.Removed)]
        [TestCase(AreaEditorWithdrawal.Unfinished)]
        public void DescribeDelete_AreaIsGone_SaysNothing(AreaEditorWithdrawal withdrawal)
        {
            Assert.That(AreaEditorStorage.DescribeDelete(withdrawal), Is.Empty);
        }

        [Test]
        public void RemoveRecorded_EverythingWorks_RecordsRemovesThenClears()
        {
            var steps = new List<string>();

            var confirmed = AreaEditorStorage.RemoveRecorded(
                () => steps.Add("record"), () => steps.Add("remove"), () => steps.Add("clear"), steps.Add);

            Assert.That(confirmed, Is.True);
            Assert.That(steps, Is.EqualTo(new[] { "record", "remove", "clear" }));
        }

        [Test]
        public void RemoveRecorded_RemovalNotConfirmed_StaysOnTheRecord()
        {
            var cleared = false;
            var problems = new List<string>();

            var confirmed = AreaEditorStorage.RemoveRecorded(
                () => { }, () => throw new InvalidOperationException("no answer"), () => cleared = true, problems.Add);

            Assert.That(confirmed, Is.False);
            Assert.That(cleared, Is.False, "the record keeps the removal, so it is finished later");
            Assert.That(problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void RemoveRecorded_RecordFails_RemovalStillGoesAhead()
        {
            var removed = false;
            var cleared = false;
            var problems = new List<string>();

            var confirmed = AreaEditorStorage.RemoveRecorded(
                () => throw new InvalidOperationException("no answer"), () => removed = true, () => cleared = true, problems.Add);

            Assert.That(confirmed, Is.True);
            Assert.That(removed && cleared, Is.True, "a record write that got through after all is cleared again");
            Assert.That(problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void FindUnlisted_ReturnsOnlyContentsWhoseListingIsGone()
        {
            var listed = new HashSet<string> { "a", "c" };
            var contents = new[]
            {
                AreaEditorSavedAreaData.IdFor("a"),
                AreaEditorSavedAreaData.IdFor("b"),
                AreaEditorSavedAreaData.IdFor("c"),
                "not-a-contents-id"
            };

            var unlisted = AreaEditorStorage.FindUnlisted(contents, AreaEditorSavedAreaData.AreaIdOf, listed.Contains);

            Assert.That(unlisted, Is.EqualTo(new[] { AreaEditorSavedAreaData.IdFor("b") }),
                "a record that is not a contents record is never removed");
        }

        [Test]
        public void AreaIdOf_ReversesIdFor()
        {
            Assert.That(AreaEditorSavedAreaData.AreaIdOf(AreaEditorSavedAreaData.IdFor("1234")), Is.EqualTo("1234"));
            Assert.That(AreaEditorSavedAreaData.AreaIdOf("1234"), Is.Empty);
            Assert.That(AreaEditorSavedAreaData.AreaIdOf(null), Is.Empty);
        }

        /// <summary>Checks a write that succeeds is stored without reading anything back.</summary>
        [Test]
        public void WriteAndCheck_WriteSucceeds_IsStored()
        {
            var reads = 0;
            var outcome = AreaEditorStorage.WriteAndCheck(() => { }, () => { reads++; return false; }, _ => { });

            Assert.That(outcome, Is.EqualTo(AreaEditorWriteOutcome.Stored));
            Assert.That(reads, Is.Zero);
        }

        /// <summary>Checks a write that fails after storing the value counts as stored.</summary>
        [Test]
        public void WriteAndCheck_WriteFailsAfterStoring_IsStored()
        {
            var problems = new List<string>();
            var outcome = AreaEditorStorage.WriteAndCheck(
                () => throw new InvalidOperationException("index"), () => true, problems.Add);

            Assert.That(outcome, Is.EqualTo(AreaEditorWriteOutcome.Stored));
            Assert.That(problems, Has.Count.EqualTo(1));
        }

        /// <summary>Checks a write that fails before storing the value is not stored.</summary>
        [Test]
        public void WriteAndCheck_WriteFailsBeforeStoring_IsNotStored()
        {
            var outcome = AreaEditorStorage.WriteAndCheck(
                () => throw new InvalidOperationException("down"), () => false, _ => { });

            Assert.That(outcome, Is.EqualTo(AreaEditorWriteOutcome.NotStored));
        }

        /// <summary>Checks a failed write whose result cannot be read back is unknown, and both failures are reported.</summary>
        [Test]
        public void WriteAndCheck_WriteAndReadBackFail_IsUnknown()
        {
            var problems = new List<string>();
            var outcome = AreaEditorStorage.WriteAndCheck(
                () => throw new InvalidOperationException("down"),
                () => throw new InvalidOperationException("still down"),
                problems.Add);

            Assert.That(outcome, Is.EqualTo(AreaEditorWriteOutcome.Unknown));
            Assert.That(problems, Has.Count.EqualTo(2));
        }
    }
}
