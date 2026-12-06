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

            state.OnScrollChanged(offset: 900, extent: 1000, viewport: 100, extentChanged: false, offsetChanged: true);
            state.IsFollowing.Should().BeTrue();
        }

        [Test]
        public void ScrollingUpStopsFollowingAndReturningToTheBottomResumesIt()
        {
            var state = new OutputFollowState();

            state.OnScrollChanged(offset: 400, extent: 1000, viewport: 100, extentChanged: false, offsetChanged: true);
            state.IsFollowing.Should().BeFalse();

            state.OnScrollChanged(offset: 900, extent: 1000, viewport: 100, extentChanged: false, offsetChanged: true);
            state.IsFollowing.Should().BeTrue();
        }

        [Test]
        public void GrowthOfTheListIsNotTheUserScrolling()
        {
            var state = new OutputFollowState();

            // A line is appended: extent grows while the offset has not caught up yet.
            state.OnScrollChanged(offset: 900, extent: 1020, viewport: 100, extentChanged: true, offsetChanged: false);
            state.IsFollowing.Should().BeTrue();

            state.OnScrollChanged(offset: 400, extent: 1000, viewport: 100, extentChanged: false, offsetChanged: true);
            state.OnScrollChanged(offset: 400, extent: 1020, viewport: 100, extentChanged: true, offsetChanged: false);
            state.IsFollowing.Should().BeFalse("a reader scrolled up stays put while lines arrive");
        }

        [Test]
        public void ResizingThePanelIsNotTheUserScrolling()
        {
            var state = new OutputFollowState();

            // The panel gets shorter: the viewport shrinks, the offset and extent stay.
            state.OnScrollChanged(offset: 900, extent: 1000, viewport: 80, extentChanged: false, offsetChanged: false);
            state.IsFollowing.Should().BeTrue("a resize keeps following");

            state.OnScrollChanged(offset: 400, extent: 1000, viewport: 80, extentChanged: false, offsetChanged: true);
            state.OnScrollChanged(offset: 400, extent: 1000, viewport: 600, extentChanged: false, offsetChanged: false);
            state.IsFollowing.Should().BeFalse("a reader scrolled up stays put through a resize");
        }
    }
}
