using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>
/// What <see cref="BeastResistanceCalculatorService"/> asks the damage catalog and the resistance service it was given, over scripted
/// answers; <c>BeastResistanceCalculatorTests</c> runs the same members over the real catalog.
/// </summary>
[TestFixture]
public class BeastResistanceCalculatorServiceTests
{
    private ScriptedProxy _catalogScript = null!;
    private ScriptedProxy _resistanceScript = null!;
    private BeastResistanceCalculatorService _service = null!;

    [SetUp]
    public void SetUp()
    {
        var catalog = ScriptedProxy.Create<ICombatDamageCatalogService>(out _catalogScript);
        _catalogScript.On("GetDefenseDamageTypes", _ => new List<CombatDamageType> { CombatDamageType.Physical, CombatDamageType.Force });
        var resistance = ScriptedProxy.Create<IResistanceService>(out _resistanceScript);
        _resistanceScript.On("GetAllResistanceTypes", _ => new List<ResistanceType> { ResistanceType.Fire, ResistanceType.Mind });
        _resistanceScript.On("IsValidResistanceType", args => (ResistanceType)args[0]! is ResistanceType.Fire or ResistanceType.Mind);
        _resistanceScript.On("CreateDefaultResistanceValues", _ => new Dictionary<ResistanceType, int>
        {
            [ResistanceType.Fire] = 0,
            [ResistanceType.Mind] = 0
        });
        _service = new BeastResistanceCalculatorService(catalog, resistance);
    }

    [Test]
    public void Random_defense_purities_cover_the_types_the_catalog_names_and_stay_in_range()
    {
        var purities = _service.CreateRandomDefensePurities(20, 30);

        purities.Keys.Should().BeEquivalentTo(new[] { CombatDamageType.Physical, CombatDamageType.Force });
        purities.Values.Should().OnlyContain(value => value >= 20 && value < 30);
    }

    [Test]
    public void Random_resistance_purities_cover_the_types_the_resistance_service_names_and_stay_in_range()
    {
        var purities = _service.CreateRandomResistancePurities(40, 50);

        purities.Keys.Should().BeEquivalentTo(new[] { ResistanceType.Fire, ResistanceType.Mind });
        purities.Values.Should().OnlyContain(value => value >= 40 && value < 50);
    }

    [Test]
    public void Chosen_resistance_purities_start_from_the_resistance_services_defaults()
    {
        var purities = _service.CreateResistancePurities(new Dictionary<ResistanceType, int> { [ResistanceType.Mind] = 55 });

        purities.Should().Equal(new Dictionary<ResistanceType, int>
        {
            [ResistanceType.Fire] = 0,
            [ResistanceType.Mind] = 55
        });
        _resistanceScript.Calls.Select(call => call.Member).Should().Contain("CreateDefaultResistanceValues");
    }

    [Test]
    public void A_resistance_stat_maps_to_its_type_only_when_the_resistance_service_calls_the_type_valid()
    {
        _service.TryGetResistanceType(IncubationStatType.FireResistancePurity, out var fire).Should().BeTrue();
        fire.Should().Be(ResistanceType.Fire);

        _service.TryGetResistanceType(IncubationStatType.IceResistancePurity, out var ice).Should().BeFalse("the scripted resistance service names only Fire and Mind");
        _service.TryGetResistanceType(IncubationStatType.AttackPurity, out _).Should().BeFalse();
    }

    [Test]
    public void A_resistance_type_maps_to_its_stat_only_when_the_resistance_service_calls_it_valid()
    {
        _service.TryGetResistancePurityIncubationStatType(ResistanceType.Mind, out var mind).Should().BeTrue();
        mind.Should().Be(IncubationStatType.MindResistancePurity);

        _service.TryGetResistancePurityIncubationStatType(ResistanceType.Ice, out var ice).Should().BeFalse();
        ice.Should().Be(IncubationStatType.Invalid);
    }

    [Test]
    public void The_purity_stats_list_follows_the_types_the_services_name()
    {
        _service.GetDefensePurityIncubationStatTypes().Should().Equal(
            IncubationStatType.PhysicalDefensePurity,
            IncubationStatType.ForceDefensePurity);
        _service.GetResistancePurityIncubationStatTypes().Should().Equal(
            IncubationStatType.FireResistancePurity,
            IncubationStatType.MindResistancePurity);
    }

    [Test]
    public void The_members_that_need_no_service_are_static_and_agree_with_the_instance_ones()
    {
        BeastResistanceCalculatorService.TryGetDefenseType(IncubationStatType.PhysicalDefensePurity, out var damageType).Should().BeTrue();
        damageType.Should().Be(CombatDamageType.Physical);
        BeastResistanceCalculatorService.TryGetDefensePurityIncubationStatType(CombatDamageType.Force, out var stat).Should().BeTrue();
        stat.Should().Be(IncubationStatType.ForceDefensePurity);
    }
}
