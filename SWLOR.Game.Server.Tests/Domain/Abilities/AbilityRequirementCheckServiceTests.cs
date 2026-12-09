using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The checks of the ability activation requirements (P5-12h): the bodies that were the members of the three rule types, now on
/// <see cref="AbilityRequirementCheckService"/>, over scripted neighbours and a recording engine. Every concrete rule type must
/// have a case in each member, found by reflection over the interface's implementations.
/// </summary>
[TestFixture]
public class AbilityRequirementCheckServiceTests
{
    private const uint Player = 11;
    private const uint FirstItem = 21;
    private const uint SecondItem = 22;

    private FakeNWScript _engine = null!;
    private IDisposable _engineScope = null!;
    private AbilityRequirementCheckService _service = null!;
    private ScriptedProxy _stat = null!;
    private ScriptedProxy _resources = null!;
    private ScriptedProxy _item = null!;
    private ScriptedProxy _targetCheck = null!;
    private ScriptedProxy _steps = null!;
    private int _currentFP;
    private int _currentStamina;
    private readonly Dictionary<uint, int> _stackSizes = new();

    [SetUp]
    public void SetUp()
    {
        _engine = new FakeNWScript();
        _engine.SetReturn("GetIsDM", false);
        _engine.SetReturn("GetIsPC", true);
        _engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! is FirstItem or SecondItem);
        _engine.SetReturnHandler("GetItemStackSize", args => _stackSizes[(uint)args[0]!]);
        _engine.SetReturnHandler("GetTag", args => "supplies");
        _engine.SetReturn("GetHasInventory", false);
        _engineScope = NWScriptRuntime.Override(_engine);

        _currentFP = 20;
        _currentStamina = 20;
        _stackSizes.Clear();

        var stat = ScriptedProxy.Create<IStatService>(out _stat);
        _stat.On("GetAdjustedRequiredFP", args => args[1])
            .On("GetCurrentFP", args => _currentFP)
            .On("GetCurrentStamina", args => _currentStamina)
            .On("ReduceFP", args => null)
            .On("ReduceStamina", args => null)
            .On("GetStatAdjustment", args => 0);
        var queries = ScriptedProxy.Create<ICombatQueriesService>(out var queryScript);
        queryScript.On("GetAbilitySkillType", args => SkillType.Invalid);
        var resources = ScriptedProxy.Create<ICombatResourcesService>(out _resources);
        _resources.On("ApplyAbilityFPCostStaminaRestore", args => null)
            .On("ApplyAbilityStaminaCostFPRestore", args => null);
        var cache = ScriptedProxy.Create<ICacheService>(out var cacheScript);
        cacheScript.On("GetItemNameByResref", args => "Medical Supplies");
        var item = ScriptedProxy.Create<IItemInventoryService>(out _item);
        _item.On("ReduceItemStack", args => true);

        _service = new AbilityRequirementCheckService(
            queries,
            resources,
            stat,
            cache,
            item,
            ScriptedProxy.Create<ICombatAbilityBonusService>(out _),
            ScriptedProxy.Create<IMeleeTechniqueService>(out _),
            ScriptedProxy.Create<IPairedRangedTraitsService>(out _),
            ScriptedProxy.Create<IAbilityTargetCheckService>(out _targetCheck),
            ScriptedProxy.Create<IAbilityActivationStepsService>(out _steps));
    }

    [TearDown]
    public void TearDown() => _engineScope.Dispose();

    [Test]
    public void The_boot_handler_gives_the_target_checks_and_the_activation_steps_this_checker()
    {
        _targetCheck.On("RegisterRequirementCheck", args => null);
        _steps.On("RegisterRequirementCheck", args => null);

        _service.RegisterRequirementCheck();

        _targetCheck.Calls.Should().ContainSingle().Which.Arguments[0].Should().BeSameAs(_service);
        _steps.Calls.Should().ContainSingle().Which.Arguments[0].Should().BeSameAs(_service);
    }

    [Test]
    public void The_registration_is_a_rerun_handler_of_the_module_cache()
    {
        var method = typeof(AbilityRequirementCheckService).GetMethod(nameof(AbilityRequirementCheckService.RegisterRequirementCheck))!;

        method.GetCustomAttributes(typeof(BootPhaseAttribute), false).Cast<BootPhaseAttribute>()
            .Should().ContainSingle().Which.Reload.Should().Be(BootReload.Rerun);
        method.GetCustomAttributes(typeof(NWNEventHandler), false).Cast<NWNEventHandler>()
            .Should().ContainSingle().Which.Script.Should().Be(ScriptName.OnModuleCacheBefore);
    }

    [Test]
    public void An_fp_requirement_is_met_when_the_player_has_the_fp_and_says_how_much_is_missing_otherwise()
    {
        var requirement = new AbilityRequirementFP(15);

        _service.CheckRequirements(requirement, Player).Should().BeEmpty();

        _currentFP = 14;
        _service.CheckRequirements(requirement, Player).Should().Be("Not enough FP. (Required: 15)");
    }

    [Test]
    public void A_dm_always_meets_an_fp_or_stamina_requirement_and_pays_nothing()
    {
        _engine.SetReturn("GetIsDM", true);
        _currentFP = 0;
        _currentStamina = 0;

        _service.CheckRequirements(new AbilityRequirementFP(15), Player).Should().BeEmpty();
        _service.CheckRequirements(new AbilityRequirementStamina(15), Player).Should().BeEmpty();
        _service.AfterActivationAction(new AbilityRequirementFP(15), Player);
        _service.AfterActivationAction(new AbilityRequirementStamina(15), Player);

        _stat.Calls.Should().NotContain(call => call.Member == "ReduceFP" || call.Member == "ReduceStamina");
    }

    [Test]
    public void Paying_an_fp_requirement_takes_the_fp_and_restores_stamina_through_the_resources()
    {
        _service.AfterActivationAction(new AbilityRequirementFP(15), Player);

        _stat.Calls.Should().ContainSingle(call => call.Member == "ReduceFP" && (uint)call.Arguments[0]! == Player && (int)call.Arguments[1]! == 15);
        _resources.Calls.Should().ContainSingle(call => call.Member == "ApplyAbilityFPCostStaminaRestore" && (int)call.Arguments[2]! == 15);
    }

    [Test]
    public void An_fp_requirement_of_nothing_pays_nothing()
    {
        _service.AfterActivationAction(new AbilityRequirementFP(0), Player);

        _stat.Calls.Should().NotContain(call => call.Member == "ReduceFP");
        _resources.Calls.Should().BeEmpty();
    }

    [Test]
    public void A_stamina_requirement_is_met_when_the_player_has_the_stamina_and_says_how_much_is_missing_otherwise()
    {
        var requirement = new AbilityRequirementStamina(10);

        _service.CheckRequirements(requirement, Player).Should().BeEmpty();

        _currentStamina = 9;
        _service.CheckRequirements(requirement, Player).Should().Be("Not enough stamina. (Required: 10)");
    }

    [Test]
    public void Paying_a_stamina_requirement_takes_the_stamina_and_always_tells_the_resources()
    {
        _service.AfterActivationAction(new AbilityRequirementStamina(10), Player);

        _stat.Calls.Should().ContainSingle(call => call.Member == "ReduceStamina" && (int)call.Arguments[1]! == 10);
        _resources.Calls.Should().ContainSingle(call => call.Member == "ApplyAbilityStaminaCostFPRestore" && (int)call.Arguments[2]! == 10);

        _service.AfterActivationAction(new AbilityRequirementStamina(0), Player);

        _stat.Calls.Count(call => call.Member == "ReduceStamina").Should().Be(1, "a cost of nothing takes nothing");
        _resources.Calls.Count(call => call.Member == "ApplyAbilityStaminaCostFPRestore").Should().Be(2);
        _resources.Calls[^1].Arguments[2].Should().Be(0);
    }

    [Test]
    public void An_item_requirement_counts_the_stacks_across_the_inventory()
    {
        GiveStacks(first: 1, second: 1);

        _service.CheckRequirements(new AbilityRequirementItem("supplies", 2), Player).Should().BeEmpty("two single supplies pay the cost of 2");
        _service.CheckRequirements(new AbilityRequirementItem("supplies", 3), Player).Should().Be("Requires 3 Medical Supplies.");
        _service.CheckRequirements(new AbilityRequirementItem("supplies"), Player).Should().BeEmpty();
    }

    [Test]
    public void An_item_requirement_of_one_item_names_it_without_a_count()
    {
        _service.CheckRequirements(new AbilityRequirementItem("supplies"), Player).Should().Be("Requires Medical Supplies.");
    }

    [Test]
    public void An_item_requirement_is_met_for_a_dm_or_a_creature_that_is_not_a_player()
    {
        _engine.SetReturn("GetIsDM", true);
        _service.CheckRequirements(new AbilityRequirementItem("supplies", 4), Player).Should().BeEmpty();

        _engine.SetReturn("GetIsDM", false);
        _engine.SetReturn("GetIsPC", false);
        _service.CheckRequirements(new AbilityRequirementItem("supplies", 4), Player).Should().BeEmpty();
        _service.AfterActivationAction(new AbilityRequirementItem("supplies", 4), Player);

        _item.Calls.Should().BeEmpty();
    }

    [Test]
    public void Paying_an_item_requirement_drains_the_stacks_until_the_cost_is_paid()
    {
        GiveStacks(first: 1, second: 5);

        _service.AfterActivationAction(new AbilityRequirementItem("supplies", 3), Player);

        _item.Calls.Select(call => ((uint)call.Arguments[0]!, (int)call.Arguments[1]!))
            .Should().Equal((FirstItem, 1), (SecondItem, 2));
    }

    [Test]
    public void A_stack_that_cannot_be_reduced_does_not_count_towards_the_cost()
    {
        GiveStacks(first: 2, second: 2);
        _item.On("ReduceItemStack", args => (uint)args[0]! == SecondItem);

        _service.AfterActivationAction(new AbilityRequirementItem("supplies", 2), Player);

        _item.Calls.Select(call => (uint)call.Arguments[0]!).Should().Equal(FirstItem, SecondItem);
    }

    [Test]
    public void An_unknown_rule_type_has_no_case_in_either_member()
    {
        var check = () => _service.CheckRequirements(new ScriptedAbilityRequirement(), Player);
        var pay = () => _service.AfterActivationAction(new ScriptedAbilityRequirement(), Player);

        check.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*ScriptedAbilityRequirement*");
        pay.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void Every_concrete_rule_type_has_a_case_in_both_members()
    {
        var ruleTypes = typeof(IAbilityActivationRequirement).Assembly.GetTypes()
            .Where(type => typeof(IAbilityActivationRequirement).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false })
            .ToList();
        ruleTypes.Should().Contain(new[] { typeof(AbilityRequirementFP), typeof(AbilityRequirementItem), typeof(AbilityRequirementStamina) });

        // A DM meets every rule without reading a service, so each case answers without the neighbours.
        _engine.SetReturn("GetIsDM", true);
        foreach (var type in ruleTypes)
        {
            var rule = (IAbilityActivationRequirement)RuntimeHelpers.GetUninitializedObject(type);

            _service.CheckRequirements(rule, Player).Should().BeEmpty($"{type.Name} has a check case");
            var pay = () => _service.AfterActivationAction(rule, Player);
            pay.Should().NotThrow($"{type.Name} has a pay case");
        }
    }

    [Test]
    public void The_rule_types_hold_only_their_values()
    {
        foreach (var type in new[] { typeof(AbilityRequirementFP), typeof(AbilityRequirementItem), typeof(AbilityRequirementStamina) })
        {
            type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(method => !method.IsSpecialName)
                .Should().BeEmpty($"{type.Name} keeps its values and the checks are the checker's");
            type.GetMethod(nameof(IAbilityRequirementCheckService.CheckRequirements)).Should().BeNull();
        }

        new AbilityRequirementFP(7).RequiredFP.Should().Be(7);
        new AbilityRequirementStamina(9).RequiredSTM.Should().Be(9);
        var item = new AbilityRequirementItem("supplies", 0, StatType.Invalid);
        (item.ItemResref, item.Quantity, item.PreserveChanceStatType).Should().Be(("supplies", 1, StatType.Invalid));
    }

    private void GiveStacks(int first, int second)
    {
        _stackSizes[FirstItem] = first;
        _stackSizes[SecondItem] = second;
        var order = new Queue<uint>(new[] { FirstItem, SecondItem });
        _engine.SetReturnHandler("GetFirstItemInInventory", args =>
        {
            order = new Queue<uint>(new[] { FirstItem, SecondItem });
            return order.Dequeue();
        });
        _engine.SetReturnHandler("GetNextItemInInventory", args => order.Count > 0 ? order.Dequeue() : (uint)0x7F000000);
    }
}
