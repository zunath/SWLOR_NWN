#nullable enable
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// The game data the saved-character migrations read: nothing is answered before it is loaded, and what is supplied is
/// answered back. (The data a server loads from the 2DAs needs the engine and is covered by the in-engine tests.)
/// The record effects go to the port the content answers.
/// </summary>
[TestFixture]
public class SavedCharacterDataServiceTests
{
    [Test]
    public void A_new_service_is_not_loaded_and_knows_the_default_container_grid()
    {
        var store = Support.SavedCharacterTestData.Create();

        store.IsLoaded.Should().BeFalse();
        store.ContainerWidth.Should().Be(7);
        store.ContainerHeight.Should().Be(5);
    }

    [Test]
    public void Reading_before_the_data_is_loaded_throws()
    {
        var store = Support.SavedCharacterTestData.Create();

        var reads = new Action[]
        {
            () => store.GetInventorySize(BaseItem.Ring),
            () => store.GetPropertyDefinition(ItemPropertyType.Accuracy),
        };

        foreach (var read in reads)
            read.Should().Throw<InvalidOperationException>().WithMessage("Saved character data is not loaded.");
    }

    [Test]
    public void Supplied_data_is_answered_and_unknown_entries_name_what_is_missing()
    {
        var store = Support.SavedCharacterTestData.Create();
        store.Load(
            new Dictionary<int, (int Width, int Height)> { [(int)BaseItem.Ring] = (1, 1) },
            new Dictionary<int, (int CostTable, int Param1Table)> { [(int)ItemPropertyType.Accuracy] = (3, 255) });

        store.IsLoaded.Should().BeTrue();
        store.GetInventorySize(BaseItem.Ring).Should().Be((1, 1));
        store.GetPropertyDefinition(ItemPropertyType.Accuracy).Should().Be((3, 255));
        var missing = new Action[]
        {
            () => store.GetInventorySize(BaseItem.Longsword),
            () => store.GetPropertyDefinition(ItemPropertyType.DMG),
        };
        foreach (var read in missing)
            read.Should().Throw<InvalidOperationException>();
    }

    [Test]
    public void The_record_effects_are_the_ports_answer_with_the_arguments_unchanged()
    {
        var effects = new RecordingEffects();
        var service = new SavedCharacterDataService(effects, new RecordingWarmup());

        service.ApplyEquipmentStats(null!, null!, ItemPropertyType.HPBonus, 4, 12, true);
        service.ApplyEquipmentStats(null!, null!, ItemPropertyType.Defense, 2, 7, false);

        effects.Calls.Should().Equal(
            (ItemPropertyType.HPBonus, 4, 12, true),
            (ItemPropertyType.Defense, 2, 7, false));
    }

    [Test]
    public void Supplying_data_does_not_run_the_cache_warm_up_which_belongs_to_the_main_thread_load()
    {
        var warmup = new RecordingWarmup();
        var service = new SavedCharacterDataService(new RecordingEffects(), warmup);

        service.Load(new Dictionary<int, (int Width, int Height)>(), new Dictionary<int, (int CostTable, int Param1Table)>());

        warmup.Fills.Should().Be(0);
    }

    private sealed class RecordingEffects : ISavedEquipmentStatEffects
    {
        public List<(ItemPropertyType Type, int Subtype, int Amount, bool IsAdding)> Calls { get; } = new();

        public void Apply(SavedCharacter character, SavedItem item, ItemPropertyType type, int subtype, int amount, bool isAdding) =>
            Calls.Add((type, subtype, amount, isAdding));
    }

    private sealed class RecordingWarmup : ISavedCharacterCacheWarmup
    {
        public int Fills { get; private set; }

        public void FillCaches() => Fills++;
    }
}
