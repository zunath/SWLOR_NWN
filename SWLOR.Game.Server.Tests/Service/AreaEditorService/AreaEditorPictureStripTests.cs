using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService
{
    [TestFixture]
    public class AreaEditorPictureStripTests
    {
        [TestCase(0, 0)]
        [TestCase(7, 0)]
        [TestCase(8, 8)]
        [TestCase(11, 8)]
        public void PageStart_IsTheFirstChoiceOfThePageHoldingTheChoice(int choice, int expected)
        {
            AreaEditorPictureStrip.PageStart(choice, 8, 12).Should().Be(expected);
        }

        [Test]
        public void PageStart_KeepsToTheChoicesThereAre()
        {
            AreaEditorPictureStrip.PageStart(40, 8, 12).Should().Be(8);
            AreaEditorPictureStrip.PageStart(-3, 8, 12).Should().Be(0);
            AreaEditorPictureStrip.PageStart(5, 8, 0).Should().Be(0);
        }

        [Test]
        public void Step_MovesAPageAndStopsAtEitherEnd()
        {
            AreaEditorPictureStrip.Step(0, 1, 8, 12).Should().Be(8);
            AreaEditorPictureStrip.Step(8, 1, 8, 12).Should().Be(8);
            AreaEditorPictureStrip.Step(8, -1, 8, 12).Should().Be(0);
            AreaEditorPictureStrip.Step(0, -1, 8, 12).Should().Be(0);
        }

        [Test]
        public void Step_WithAFullLastPage_DoesNotOpenAnEmptyOne()
        {
            AreaEditorPictureStrip.Step(8, 1, 8, 16).Should().Be(8);
            AreaEditorPictureStrip.CanStep(8, 1, 8, 16).Should().BeFalse();
        }

        [Test]
        public void CanStep_SaysWhetherAPageLiesThatWay()
        {
            AreaEditorPictureStrip.CanStep(0, 1, 8, 12).Should().BeTrue();
            AreaEditorPictureStrip.CanStep(0, -1, 8, 12).Should().BeFalse();
            AreaEditorPictureStrip.CanStep(8, -1, 8, 12).Should().BeTrue();
            AreaEditorPictureStrip.CanStep(0, 1, 8, 8).Should().BeFalse();
        }
    }
}
