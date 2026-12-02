using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.CombatService;

namespace SWLOR.Game.Server.Tests.Service;

public class RangedRepeatedTargetStackTests
{
    private const uint FirstTarget = 0x100;
    private const uint SecondTarget = 0x200;
    private const int DurationSeconds = 30;
    private static readonly DateTime Start = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

    // Sustained Fire I-III: +1/+2/+3 DMG per stack, capped at +5/+10/+15 (five stacks), 30 seconds.
    [TestCase(1, 5)]
    [TestCase(2, 10)]
    [TestCase(3, 15)]
    public void SustainedFireText_ShowsOnEachBuildingHit_ThenStaysSilentAtCap_AndRestartsOnNewTarget(int bonusPerHit, int maxBonus)
    {
        var maxStacks = (int)Math.Ceiling(maxBonus / (float)bonusPerHit);
        var stack = new RangedRepeatedTargetStack(FirstTarget, Start);
        var now = Start;

        HitTexts(stack, FirstTarget, 5, maxStacks, bonusPerHit, maxBonus, ref now).Should().Equal(
            $"Sustained Fire 1/5 (+{bonusPerHit} DMG)",
            $"Sustained Fire 2/5 (+{bonusPerHit * 2} DMG)",
            $"Sustained Fire 3/5 (+{bonusPerHit * 3} DMG)",
            $"Sustained Fire 4/5 (+{bonusPerHit * 4} DMG)",
            $"Sustained Fire 5/5 (+{maxBonus} DMG)");

        HitTexts(stack, FirstTarget, 4, maxStacks, bonusPerHit, maxBonus, ref now).Should().AllBe(null,
            "hits at the cap keep the bonus but show no text");
        stack.Stacks.Should().Be(5);

        HitTexts(stack, SecondTarget, 2, maxStacks, bonusPerHit, maxBonus, ref now).Should().Equal(
            $"Sustained Fire 1/5 (+{bonusPerHit} DMG)",
            $"Sustained Fire 2/5 (+{bonusPerHit * 2} DMG)");

        HitTexts(stack, FirstTarget, 1, maxStacks, bonusPerHit, maxBonus, ref now).Should().Equal(
            $"Sustained Fire 1/5 (+{bonusPerHit} DMG)");
    }

    [Test]
    public void CappedStack_RefreshesItsTimerOnSilentHits()
    {
        var stack = new RangedRepeatedTargetStack(FirstTarget, Start);
        for (var hit = 0; hit < 5; hit++)
            stack.RegisterHit(FirstTarget, 5, Start, DurationSeconds);

        // Each silent hit inside the window keeps the stack at the cap and moves the timer forward.
        stack.RegisterHit(FirstTarget, 5, Start.AddSeconds(25), DurationSeconds).Should().BeFalse();
        stack.RegisterHit(FirstTarget, 5, Start.AddSeconds(50), DurationSeconds).Should().BeFalse();
        stack.Stacks.Should().Be(5);
        stack.LastHit.Should().Be(Start.AddSeconds(50));
    }

    [Test]
    public void ExpiredStack_RestartsAtOne_AndShowsText()
    {
        var stack = new RangedRepeatedTargetStack(FirstTarget, Start);
        for (var hit = 0; hit < 5; hit++)
            stack.RegisterHit(FirstTarget, 5, Start, DurationSeconds);

        stack.RegisterHit(FirstTarget, 5, Start.AddSeconds(DurationSeconds), DurationSeconds).Should().BeFalse(
            "a hit exactly at the duration is still inside the window");
        stack.RegisterHit(FirstTarget, 5, Start.AddSeconds(DurationSeconds * 2 + 1), DurationSeconds).Should().BeTrue(
            "a hit after the stack lapsed starts a new stack");
        stack.Stacks.Should().Be(1);
    }

    [Test]
    public void CappedStack_SwitchingTargets_RestartsAtOne_AndShowsText()
    {
        var stack = new RangedRepeatedTargetStack(FirstTarget, Start);
        for (var hit = 0; hit < 5; hit++)
            stack.RegisterHit(FirstTarget, 5, Start, DurationSeconds);

        stack.RegisterHit(SecondTarget, 5, Start.AddSeconds(1), DurationSeconds).Should().BeTrue(
            "the restarted stack of one is announced even though the old stack was higher");
        stack.Stacks.Should().Be(1);
        stack.Target.Should().Be(SecondTarget);
    }

    [Test]
    public void SingleStackCap_RestartOnNewTarget_ShowsTextAgain()
    {
        var stack = new RangedRepeatedTargetStack(FirstTarget, Start);

        stack.RegisterHit(FirstTarget, 1, Start, DurationSeconds).Should().BeTrue();
        stack.RegisterHit(SecondTarget, 1, Start, DurationSeconds).Should().BeTrue();
        stack.RegisterHit(SecondTarget, 1, Start, DurationSeconds).Should().BeFalse();
    }

    [Test]
    public void SingleStackCap_ShowsTextOnlyOnTheFirstHit()
    {
        var stack = new RangedRepeatedTargetStack(FirstTarget, Start);

        stack.RegisterHit(FirstTarget, 1, Start, DurationSeconds).Should().BeTrue();
        stack.RegisterHit(FirstTarget, 1, Start, DurationSeconds).Should().BeFalse();
        stack.Stacks.Should().Be(1);
    }

    [Test]
    public void Combat_FloatsSustainedFireTextOnlyForPlayersWhenTheStackRises()
    {
        var root = FindRepositoryRoot();
        var combat = File.ReadAllText(Path.Combine(root, "SWLOR.Game.Server", "Service", "Combat.cs")).Replace("\r\n", "\n");
        var start = combat.IndexOf("private static int ApplyRangedRepeatedTargetDamageModifier(", StringComparison.Ordinal);
        var end = combat.IndexOf("private static void ClearRangedRepeatedTargetDamageTracker(", start, StringComparison.Ordinal);
        var body = combat.Substring(start, end - start);

        body.Should().Contain("var stackRaised = state.RegisterHit(defender, maxStacks, now, durationSeconds);");
        body.Should().Contain("if (stackRaised && GetIsPC(attacker))");
        body.Should().Contain("RangedRepeatedTargetStack.GetStackText(state.Stacks, maxStacks, stackBonus)");
        body.Should().NotContain("Sustained Fire {", "the text comes only from the stack helper");
    }

    private static List<string> HitTexts(
        RangedRepeatedTargetStack stack,
        uint target,
        int hits,
        int maxStacks,
        int bonusPerHit,
        int maxBonus,
        ref DateTime now)
    {
        var texts = new List<string>();
        for (var hit = 0; hit < hits; hit++)
        {
            now = now.AddSeconds(2);
            var raised = stack.RegisterHit(target, maxStacks, now, DurationSeconds);
            var bonus = Math.Min(maxBonus, stack.Stacks * bonusPerHit);
            texts.Add(raised
                ? RangedRepeatedTargetStack.GetStackText(stack.Stacks, maxStacks, bonus)
                : null);
        }

        return texts;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server", "Service", "Combat.cs")))
            directory = directory.Parent;

        directory.Should().NotBeNull("the repository root contains SWLOR.Game.Server");
        return directory!.FullName;
    }
}
