using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>
/// What <see cref="DroidInstructionsService"/> reads from the perk service it was given, over two scripted perks, and how it hands itself to
/// the companion lookup at boot. <c>DroidInstructionsTests</c> runs the same rules over the real perk catalog.
/// </summary>
[TestFixture]
public class DroidInstructionsServiceTests
{
    private ScriptedProxy _perkScript = null!;
    private RecordingRegistry _registry = null!;
    private DroidInstructionsService _service = null!;

    [SetUp]
    public void SetUp()
    {
        var perk = ScriptedProxy.Create<IPerkService>(out _perkScript);
        var medKit = new PerkDetail
        {
            IsActive = true,
            PerkLevels = new Dictionary<int, PerkLevel>
            {
                [1] = new() { DroidAISlots = 1 },
                [2] = new() { DroidAISlots = 2 },
                [3] = new() { DroidAISlots = 0 }
            }
        };
        var retired = new PerkDetail
        {
            IsActive = false,
            PerkLevels = new Dictionary<int, PerkLevel> { [1] = new() { DroidAISlots = 1 } }
        };
        _perkScript.On("TryGetPerkDetails", args =>
        {
            var detail = (PerkType)args[0]! switch
            {
                PerkType.MedKit => medKit,
                PerkType.Provoke => retired,
                _ => null
            };
            args[1] = detail;
            return detail != null;
        });
        _perkScript.On("GetPerkLevelTier", args => (int)args[1]!);
        _registry = new RecordingRegistry();
        _service = new DroidInstructionsService(perk, _registry);
    }

    [Test]
    public void A_rank_with_slots_on_an_active_perk_and_a_tier_is_usable()
    {
        _service.TryGetLevel(new DroidPerk(PerkType.MedKit, 2), out var level).Should().BeTrue();
        level.DroidAISlots.Should().Be(2);
    }

    [TestCase(PerkType.MedKit, 3, "a rank with no slots")]
    [TestCase(PerkType.MedKit, 0, "no rank")]
    [TestCase(PerkType.Provoke, 1, "a perk that is not active")]
    [TestCase(PerkType.DualWield, 1, "a perk the perk service does not know")]
    public void An_instruction_the_perk_service_does_not_allow_is_not_usable(PerkType perk, int rank, string because)
    {
        _service.TryGetLevel(new DroidPerk(perk, rank), out _).Should().BeFalse(because);
    }

    [Test]
    public void A_null_instruction_is_not_usable_and_asks_the_perk_service_nothing()
    {
        _service.TryGetLevel(null!, out _).Should().BeFalse();
        _service.TryNormalize(null!, out _).Should().BeFalse();

        _perkScript.Calls.Should().BeEmpty();
    }

    [Test]
    public void A_rank_that_is_not_usable_normalizes_to_the_highest_usable_rank_below_it()
    {
        _service.TryNormalize(new DroidPerk(PerkType.MedKit, 3), out var normalized).Should().BeTrue();
        normalized.Should().BeEquivalentTo(new DroidPerk(PerkType.MedKit, 2));
    }

    [Test]
    public void Slots_are_the_sum_of_the_usable_ranks_only()
    {
        _service.GetSlots([new DroidPerk(PerkType.MedKit, 1), new DroidPerk(PerkType.MedKit, 2), new DroidPerk(PerkType.Provoke, 1)])
            .Should().Be(3);
    }

    [Test]
    public void The_active_list_keeps_the_highest_rank_that_fits_the_slots_and_the_tier()
    {
        var instructions = new[] { new DroidPerk(PerkType.MedKit, 1), new DroidPerk(PerkType.MedKit, 2) };

        _service.SelectActive(instructions, 2, 2).Should().ContainSingle().Which.Should().BeEquivalentTo(instructions[1]);
        _service.SelectActive(instructions, 2, 1).Should().BeEmpty("the highest rank takes 2 slots and the lower rank is not kept beside it");
        _service.SelectActive(instructions, 1, 5).Should().ContainSingle().Which.Should().BeEquivalentTo(instructions[0], "the rank 2 instruction sits above tier 1");
    }

    [Test]
    public void Normalizing_a_droid_learns_what_is_active_and_reports_whether_anything_changed()
    {
        var droid = new ConstructedDroid { ActivePerks = [new DroidPerk(PerkType.MedKit, 3)] };

        _service.Normalize(droid, 5, 5).Should().BeTrue();
        droid.LearnedPerks.Should().ContainSingle().Which.Should().BeEquivalentTo(new DroidPerk(PerkType.MedKit, 2));
        droid.ActivePerks.Should().ContainSingle().Which.Should().BeEquivalentTo(new DroidPerk(PerkType.MedKit, 2));
        _service.Normalize(droid, 5, 5).Should().BeFalse();
    }

    [Test]
    public void The_boot_handler_hands_the_registry_this_service()
    {
        _registry.Registered.Should().BeEmpty("a constructor registers nothing");

        _service.RegisterInstructions();

        _registry.Registered.Should().ContainSingle().Which.Should().BeSameAs(_service);
    }

    private sealed class RecordingRegistry : IDroidInstructionsRegistry
    {
        public List<IDroidInstructionsService> Registered { get; } = new();

        public void RegisterInstructions(IDroidInstructionsService instructions) => Registered.Add(instructions);
    }
}
