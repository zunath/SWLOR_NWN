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

            state.OnScrollChanged(offset: 900, extent: 1000, viewport: 100, extentChanged: false);
            state.IsFollowing.Should().BeTrue();
        }

        [Test]
        public void ScrollingUpStopsFollowingAndReturningToTheBottomResumesIt()
        {
            var state = new OutputFollowState();

            state.OnScrollChanged(offset: 400, extent: 1000, viewport: 100, extentChanged: false);
            state.IsFollowing.Should().BeFalse();

            state.OnScrollChanged(offset: 900, extent: 1000, viewport: 100, extentChanged: false);
            state.IsFollowing.Should().BeTrue();
        }

        [Test]
        public void GrowthOfTheListIsNotTheUserScrolling()
        {
            var state = new OutputFollowState();

            // A line is appended: extent grows while the offset has not caught up yet.
            state.OnScrollChanged(offset: 900, extent: 1020, viewport: 100, extentChanged: true);
            state.IsFollowing.Should().BeTrue();

            state.OnScrollChanged(offset: 400, extent: 1000, viewport: 100, extentChanged: false);
            state.OnScrollChanged(offset: 400, extent: 1020, viewport: 100, extentChanged: true);
            state.IsFollowing.Should().BeFalse("a reader scrolled up stays put while lines arrive");
        }
    }
}
