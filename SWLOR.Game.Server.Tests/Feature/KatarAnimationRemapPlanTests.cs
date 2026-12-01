using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Feature;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

public class KatarAnimationRemapPlanTests
{
    private static readonly string[] NoActiveSwing = Array.Empty<string>();

    // The keys belong to a playback instance; none of them is ever started here, so the runtime does nothing.
    private static readonly IReadOnlyList<string> SwingKeys = new QueuedAttackAnimationPlayback(new UnusedRuntime()).SwingKeys;

    private static Dictionary<string, string> FullRemap() =>
        KatarAnimationRemapPlan.Pairs.ToDictionary(pair => pair.Source, pair => pair.Replacement);

    [Test]
    public void SwitchingFromKatarToDoublehandBlade_RemovesOnlyRemainingKatarMappings()
    {
        const int mode = 1;
        var current = FullRemap();
        void Replace(string source, string replacement)
        {
            if (replacement == "") current.Remove(source);
            else current[source] = replacement;
        }

        Grip.ApplyTransition(mode, 0, false, Replace);
        foreach (var (source, replacement) in KatarAnimationRemapPlan.GetChanges(false, false, current, NoActiveSwing))
            Replace(source, replacement);

        current["1hreadyr"].Should().Be("2hreadyr");
        current.Where(pair => KatarAnimationRemapPlan.Pairs.Contains((pair.Key, pair.Value))).Should().BeEmpty();
    }

    [Test]
    public void SwitchingFromDoublehandToKatarWhileQueued_PreservesSwingUntilRelease()
    {
        var current = new Dictionary<string, string>();
        void Replace(string source, string replacement)
        {
            if (replacement == "") current.Remove(source);
            else current[source] = replacement;
        }

        Grip.ApplyTransition(1, 0, false, Replace);
        foreach (var key in SwingKeys) current[key] = "sw_doub_stri";
        Grip.ApplyTransition(0, 1, false, (source, replacement) =>
        {
            if (!SwingKeys.Contains(source)) Replace(source, replacement);
        });
        foreach (var (source, replacement) in KatarAnimationRemapPlan.GetChanges(true, false, current, SwingKeys))
            Replace(source, replacement);

        current["1hreadyr"].Should().Be("nwreadyr");
        foreach (var key in SwingKeys) current[key].Should().Be("sw_doub_stri");

        foreach (var key in SwingKeys) current.Remove(key);
        foreach (var (source, replacement) in KatarAnimationRemapPlan.GetChanges(true, false, current, NoActiveSwing))
            Replace(source, replacement);
        current.Should().BeEquivalentTo(FullRemap());
    }

    [Test]
    public void SavedRemapWithoutKatar_IsRemoved()
    {
        // A character saved while it held a katar loads with every mapping and no session state.
        KatarAnimationRemapPlan.GetChanges(false, false, FullRemap(), NoActiveSwing)
            .Should().BeEquivalentTo(KatarAnimationRemapPlan.Pairs.Select(pair => (pair.Source, string.Empty)));
    }

    [Test]
    public void PartialSavedRemapWithoutKatar_RemovesWhatRemains()
    {
        var current = new Dictionary<string, string> { ["1hreadyr"] = "nwreadyr", ["1hparryl"] = "dodges" };

        KatarAnimationRemapPlan.GetChanges(false, false, current, NoActiveSwing)
            .Should().BeEquivalentTo(new[] { ("1hreadyr", string.Empty), ("1hparryl", string.Empty) });
    }

    [Test]
    public void OtherOwnersMappingsWithoutKatar_AreKept()
    {
        var current = new Dictionary<string, string>
        {
            ["1hslashl"] = "sw_doub_stri",
            ["custom1lp"] = "sw_snaprush",
            ["2hreadyr"] = "nwreadyr"
        };

        KatarAnimationRemapPlan.GetChanges(false, false, current, NoActiveSwing).Should().BeEmpty();
    }

    [Test]
    public void NoMappingsWithoutKatar_ChangesNothing()
    {
        KatarAnimationRemapPlan.GetChanges(false, false, new Dictionary<string, string>(), NoActiveSwing).Should().BeEmpty();
    }

    [Test]
    public void KatarWithoutMappings_AppliesEveryPair()
    {
        KatarAnimationRemapPlan.GetChanges(true, false, new Dictionary<string, string>(), NoActiveSwing)
            .Should().BeEquivalentTo(KatarAnimationRemapPlan.Pairs);
    }

    [Test]
    public void KatarWithSavedRemap_ChangesNothing()
    {
        KatarAnimationRemapPlan.GetChanges(true, false, FullRemap(), NoActiveSwing).Should().BeEmpty();
    }

    [Test]
    public void KatarAfterQueuedSwingReleased_RefillsOnlyTheClearedKeys()
    {
        var current = FullRemap();
        current.Remove("1hslashl");
        current.Remove("1hstab");

        KatarAnimationRemapPlan.GetChanges(true, false, current, NoActiveSwing)
            .Should().BeEquivalentTo(new[] { ("1hslashl", "nwslashl"), ("1hstab", "nwstab") });
    }

    [Test]
    public void KatarWithQueuedSwing_KeepsTheAbilityClip()
    {
        var current = FullRemap();
        current["1hslashl"] = "sw_doub_stri";

        KatarAnimationRemapPlan.GetChanges(true, false, current, SwingKeys).Should().BeEmpty();
    }

    [Test]
    public void KatarWithSavedQueuedClipAndNoPlayback_ReplacesTheClip()
    {
        // A character saved mid queued swing loads with the ability clip but no playback to release it.
        var current = FullRemap();
        current["1hslashl"] = "sw_doub_stri";
        current["1hstab"] = "sw_doub_stri";

        KatarAnimationRemapPlan.GetChanges(true, false, current, NoActiveSwing)
            .Should().BeEquivalentTo(new[] { ("1hslashl", "nwslashl"), ("1hstab", "nwstab") });
    }

    [Test]
    public void KatarWithQueuedSwing_StillFixesTheReadyPose()
    {
        var current = new Dictionary<string, string> { ["1hslashl"] = "sw_doub_stri" };

        var changes = KatarAnimationRemapPlan.GetChanges(true, false, current, SwingKeys);

        changes.Should().NotContain(change => change.Source == "1hslashl");
        changes.Should().Contain(("1hreadyr", "nwreadyr"));
    }

    [Test]
    public void PowerGloves_DropBothArmsSwordCarryLayers()
    {
        // The left companion glove triggers the left-arm carry, so both arms' layers are dropped.
        KatarAnimationRemapPlan.GetChanges(true, true, new Dictionary<string, string>(), NoActiveSwing)
            .Should().BeEquivalentTo(KatarAnimationRemapPlan.Pairs.Concat(new[]
            {
                ("walk_swordr", NamedAnimationPlayback.NoHoldName),
                ("run_swordr", NamedAnimationPlayback.NoHoldName),
                ("walk_swordl", NamedAnimationPlayback.NoHoldName),
                ("run_swordl", NamedAnimationPlayback.NoHoldName),
            }));
    }

    [Test]
    public void PowerGlovesWithQueuedSwing_StillDropTheCarryLayers()
    {
        var current = FullRemap();
        current["1hslashl"] = "sw_doub_stri";

        KatarAnimationRemapPlan.GetChanges(true, true, current, SwingKeys)
            .Should().BeEquivalentTo(KatarAnimationRemapPlan.PowerGloveCarryPairs);
    }

    [Test]
    public void KatarAfterPowerGloves_RestoresOnlyTheCarryLayers()
    {
        var current = FullRemap();
        foreach (var (source, replacement) in KatarAnimationRemapPlan.PowerGloveCarryPairs)
            current[source] = replacement;

        KatarAnimationRemapPlan.GetChanges(true, false, current, NoActiveSwing)
            .Should().BeEquivalentTo(new[]
            {
                ("walk_swordr", string.Empty), ("run_swordr", string.Empty),
                ("walk_swordl", string.Empty), ("run_swordl", string.Empty),
            });
    }

    [Test]
    public void SavedPowerGloveMappingsWithoutGloves_AreAllRemoved()
    {
        var current = FullRemap();
        foreach (var (source, replacement) in KatarAnimationRemapPlan.PowerGloveCarryPairs)
            current[source] = replacement;

        var changes = KatarAnimationRemapPlan.GetChanges(false, false, current, NoActiveSwing);

        changes.Should().HaveCount(current.Count).And.OnlyContain(change => change.Replacement == string.Empty);
    }

    internal sealed class UnusedRuntime : INamedAnimationRuntime
    {
        public bool IsValid(uint creature) => false;
        public string GetToken(uint creature) => string.Empty;
        public void SetToken(uint creature, string token) { }
        public void Replace(uint creature, string source, string replacement) { }
        public ActionType CurrentAction(uint creature) => ActionType.Invalid;
        public void ClearActions(uint creature) { }
        public void Schedule(float seconds, Action callback) { }
    }
}
