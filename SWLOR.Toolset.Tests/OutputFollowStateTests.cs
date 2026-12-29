using FluentAssertions;
using NUnit.Framework;
using SWLOR.Toolset.Shell.Views;

namespace SWLOR.Toolset.Tests
{
    [TestFixture]
    public class OutputFollowStateTests
    {
        [Test]
        public void FollowsFromTheStartAndWhenTheViewIsAtTheBottom()
        {
            var state = new OutputFollowState();
            state.IsFollowing.Should().BeTrue();

            state.OnScrollChanged(offset: 900, extent: 1000, viewport: 100, extentDelta: 0, offsetDelta: 20);
            state.IsFollowing.Should().BeTrue();
        }

        [Test]
        public void ScrollingUpStopsFollowingAndReturningToTheBottomResumesIt()
        {
            var state = new OutputFollowState();

            state.OnScrollChanged(offset: 400, extent: 1000, viewport: 100, extentDelta: 0, offsetDelta: -500);
            state.IsFollowing.Should().BeFalse();

            state.OnScrollChanged(offset: 900, extent: 1000, viewport: 100, extentDelta: 0, offsetDelta: 500);
            state.IsFollowing.Should().BeTrue();
        }

        [Test]
        public void GrowthOfTheListIsNotTheUserScrolling()
        {
            var state = new OutputFollowState();

            // A line is appended: extent grows while the offset has not caught up yet.
            state.OnScrollChanged(offset: 900, extent: 1020, viewport: 100, extentDelta: 20, offsetDelta: 0);
            state.IsFollowing.Should().BeTrue();

            state.OnScrollChanged(offset: 400, extent: 1000, viewport: 100, extentDelta: 0, offsetDelta: -500);
            state.OnScrollChanged(offset: 400, extent: 1020, viewport: 100, extentDelta: 20, offsetDelta: 0);
            state.IsFollowing.Should().BeFalse("a reader scrolled up stays put while lines arrive");
        }

        [Test]
        public void ScrollingUpWhileLinesArriveStopsFollowing()
        {
            var state = new OutputFollowState();

            // The wheel moves up in the same layout pass that measures a new line.
            state.OnScrollChanged(offset: 860, extent: 1020, viewport: 100, extentDelta: 20, offsetDelta: -40);
            state.IsFollowing.Should().BeFalse();
        }

        [Test]
        public void CatchingUpWithNewLinesKeepsFollowing()
        {
            var state = new OutputFollowState();

            // Following scrolls toward the newest line while a later one is still being measured.
            state.OnScrollChanged(offset: 920, extent: 1040, viewport: 100, extentDelta: 20, offsetDelta: 20);
            state.IsFollowing.Should().BeTrue("moving down toward the end is not the reader scrolling up");

            state.OnScrollChanged(offset: 400, extent: 1040, viewport: 100, extentDelta: 0, offsetDelta: -520);
            state.OnScrollChanged(offset: 940, extent: 1040, viewport: 100, extentDelta: 20, offsetDelta: 540);
            state.IsFollowing.Should().BeTrue("reaching the end resumes following, even as lines arrive");
        }

        [Test]
        public void ResizingThePanelIsNotTheUserScrolling()
        {
            var state = new OutputFollowState();

            // The panel gets shorter: the viewport shrinks, the offset and extent stay.
            state.OnScrollChanged(offset: 900, extent: 1000, viewport: 80, extentDelta: 0, offsetDelta: 0);
            state.IsFollowing.Should().BeTrue("a resize keeps following");

            state.OnScrollChanged(offset: 400, extent: 1000, viewport: 80, extentDelta: 0, offsetDelta: -500);
            state.OnScrollChanged(offset: 400, extent: 1000, viewport: 600, extentDelta: 0, offsetDelta: 0);
            state.IsFollowing.Should().BeFalse("a reader scrolled up stays put through a resize");
        }
    }
}
