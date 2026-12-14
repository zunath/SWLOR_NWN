using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.GuiDefinition.ViewModel;

namespace SWLOR.Game.Server.Tests.Feature;

[TestFixture]
public class DiceRollTextTests
{
    [Test]
    public void Format_MultipleDice_ListsEachDieAndTotal()
    {
        DiceRollText.Format(6, new[] { 4, 2, 6 }).Should().Be("3d6: 4 + 2 + 6 = 12");
    }

    [Test]
    public void Format_SingleDie_ShowsOnlyTheValue()
    {
        DiceRollText.Format(20, new[] { 17 }).Should().Be("1d20: 17");
    }

    [Test]
    public void Format_MultipleDiceWithModifier_GroupsDiceBeforeModifier()
    {
        DiceRollText.Format(6, new[] { 4, 2, 6 }, 5).Should().Be("3d6+5: (4 + 2 + 6) + 5 = 17");
    }

    [Test]
    public void Format_SingleDieWithModifier_AddsModifierToValue()
    {
        DiceRollText.Format(20, new[] { 11 }, 3).Should().Be("1d20+3: 11 + 3 = 14");
    }

    [Test]
    public void Format_ZeroModifier_StillShowsTheSkillTerm()
    {
        DiceRollText.Format(4, new[] { 1, 3 }, 0).Should().Be("2d4+0: (1 + 3) + 0 = 4");
    }
}
