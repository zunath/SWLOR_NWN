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
        // A stand-in for the database: two records, each of which can be made to fail a write or a removal,
        // either before anything is stored or after the record itself is already in place.
        private sealed class FakeStore
        {
            public bool HasContents;
            public bool HasListing;
            public bool ContentsWriteFails;
            public bool ListingWriteFailsBeforeStoring;
            public bool ListingWriteFailsAfterStoring;
            public bool ListingRemovalFails;
            public bool ListingRemovalFailsHalfDone;
            public bool IsListed;
            public bool ContentsRemovalFails;
            public readonly List<string> Steps = new();
            public readonly List<string> Problems = new();

            public AreaEditorPublishResult Publish(bool isNew)
            {
                return AreaEditorStorage.Publish(isNew, WriteContents, WriteListing, Withdraw, Problems.Add);
            }

            public AreaEditorWithdrawal Withdraw()
            {
                return AreaEditorStorage.Withdraw(RemoveListing, RemoveContents, RestoreListing, Problems.Add);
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

            // The listing leaves the list of areas first and is removed second, as in the database.
            private void RemoveListing()
            {
                Steps.Add("remove listing");
                if (ListingRemovalFails) throw new InvalidOperationException("listing removal failed");
                IsListed = false;
                if (ListingRemovalFailsHalfDone) throw new InvalidOperationException("listing record removal failed");
                HasListing = false;
            }

            private void RestoreListing()
            {
                Steps.Add("restore listing");
                if (!HasContents) return;
                HasListing = true;
                IsListed = true;
            }

            private void RemoveContents()
            {
                Steps.Add("remove contents");
                if (ContentsRemovalFails) throw new InvalidOperationException("contents removal failed");
                HasContents = false;
            }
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
            Assert.That(store.Steps, Is.EqualTo(new[] { "write contents", "write listing", "remove listing", "remove contents" }));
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
        public void Publish_NewArea_ListingCannotBeTakenBack_KeepsItsContents()
        {
            // The worst case: the listing was stored, reported failure, and cannot be removed either.
            var store = new FakeStore { ListingWriteFailsAfterStoring = true, ListingRemovalFails = true };

            Assert.That(store.Publish(true), Is.EqualTo(AreaEditorPublishResult.Unconfirmed),
                "an area that may be listed must not be reported as not saved");

            Assert.That(store.HasListing, Is.True);
            Assert.That(store.IsListed, Is.True, "the area that is left must show in the list of areas");
            Assert.That(store.HasContents, Is.True, "the listing that is left must still have its contents");
            Assert.That(store.Steps, Does.Not.Contain("remove contents"));
            Assert.That(store.Problems, Has.Count.EqualTo(2));
        }

        [Test]
        public void Publish_ExistingArea_AFailedSaveRemovesNothing()
        {
            var store = new FakeStore { HasContents = true, HasListing = true, ListingWriteFailsAfterStoring = true };

            Assert.That(store.Publish(false), Is.EqualTo(AreaEditorPublishResult.Unconfirmed),
                "the records may hold the new save, so the save is not reported as lost");

            Assert.That(store.HasContents && store.HasListing, Is.True, "a failed save must not delete the saved area");
            Assert.That(store.Steps, Is.EqualTo(new[] { "write contents", "write listing" }));
            Assert.That(store.Problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void Withdraw_RemovesTheListingBeforeTheContents()
        {
            var store = new FakeStore { HasContents = true, HasListing = true };

            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.Removed));

            Assert.That(store.Steps, Is.EqualTo(new[] { "remove listing", "remove contents" }));
            Assert.That(store.HasListing || store.HasContents, Is.False);
        }

        [Test]
        public void Withdraw_ContentsCannotBeRemoved_SaysTheyAreLeft()
        {
            var store = new FakeStore { HasContents = true, HasListing = true, ContentsRemovalFails = true };

            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.ContentsLeft));

            Assert.That(store.HasListing, Is.False);
            Assert.That(store.HasContents, Is.True);
            Assert.That(store.Problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void Withdraw_ListingCannotBeRemoved_KeepsTheAreaWhole()
        {
            var store = new FakeStore { HasContents = true, HasListing = true, ListingRemovalFails = true };

            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.ListingKept));

            Assert.That(store.HasListing && store.HasContents, Is.True);
            Assert.That(store.Steps, Is.EqualTo(new[] { "remove listing", "restore listing" }));
            Assert.That(store.Problems, Has.Count.EqualTo(1));
        }

        [Test]
        public void Withdraw_ListingRemovalFailsHalfDone_PutsTheAreaBackInTheList()
        {
            // The listing left the list of areas, then its record could not be removed.
            var store = new FakeStore { HasContents = true, HasListing = true, IsListed = true, ListingRemovalFailsHalfDone = true };

            Assert.That(store.Withdraw(), Is.EqualTo(AreaEditorWithdrawal.ListingKept));

            Assert.That(store.HasListing && store.HasContents, Is.True);
            Assert.That(store.IsListed, Is.True, "an area that was kept must stay where a DM can find it");
        }

        [Test]
        public void Publish_NewArea_ContentsNeverStored_DoesNotWriteAListing()
        {
            // Nothing was stored and the listing cannot be removed either: no listing may appear.
            var store = new FakeStore { ContentsWriteFails = true, ListingRemovalFails = true };

            Assert.That(store.Publish(true), Is.EqualTo(AreaEditorPublishResult.Unconfirmed));

            Assert.That(store.HasListing || store.IsListed, Is.False, "a listing is only ever written for contents that exist");
        }

        [Test]
        public void Publish_NewArea_ContentsCannotBeTakenBack_IsStillNotStored()
        {
            // Nothing lists the contents that are left, so to a DM nothing was saved.
            var store = new FakeStore { ListingWriteFailsBeforeStoring = true, ContentsRemovalFails = true };

            Assert.That(store.Publish(true), Is.EqualTo(AreaEditorPublishResult.NotStored));

            Assert.That(store.HasListing, Is.False);
            Assert.That(store.HasContents, Is.True);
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
    }
}
