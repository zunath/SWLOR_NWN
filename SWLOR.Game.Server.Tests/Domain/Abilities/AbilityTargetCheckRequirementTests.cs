using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The requirement step of the target checks (P5-12h): the checker of the requirements is registered by its own boot handler, because it
/// cannot come in through the constructor (the combat services it needs reach the activation, which reaches these checks). An ability
/// with a requirement is refused with an error until a checker is registered, and then each requirement is read through it, in order.
/// </summary>
[TestFixture]
public class AbilityTargetCheckRequirementTests
{
    private AbilityTargetCheckService _service = null!;
    private AbilityDetail _ability = null!;

    [SetUp]
    public void SetUp()
    {
        var melee = ScriptedProxy.Create<IMeleeTechniqueService>(out var meleeScript);
        meleeScript.On("ValidateActivation", args => string.Empty);
        var recast = ScriptedProxy.Create<IRecastService>(out var recastScript);
        recastScript.On("IsOnRecastDelay", args => (false, string.Empty));
        _service = new AbilityTargetCheckService(null!, melee, recast, null!);
        _ability = new AbilityDetail { Name = "Probe", Requirements = new List<IAbilityActivationRequirement>() };
    }

    private string Validate() => _service.ValidateTarget(1, 2, _ability, 1, default(Location)!);

    [Test]
    public void An_ability_with_a_requirement_needs_a_registered_checker()
    {
        _ability.Requirements.Add(new ScriptedAbilityRequirement());

        var validate = () => Validate();

        validate.Should().Throw<InvalidOperationException>().WithMessage("*requirement check*");
    }

    [Test]
    public void An_ability_without_requirements_never_reads_the_checker()
    {
        Validate().Should().BeEmpty();
    }

    [Test]
    public void The_first_failing_requirement_is_the_denial_and_the_ones_after_it_are_not_read()
    {
        var read = new List<string>();
        _ability.Requirements.Add(new ScriptedAbilityRequirement { Checked = (_, _) => read.Add("first") });
        _ability.Requirements.Add(new ScriptedAbilityRequirement { Error = "Not enough FP.", Checked = (_, _) => read.Add("second") });
        _ability.Requirements.Add(new ScriptedAbilityRequirement { Error = "Not read.", Checked = (_, _) => read.Add("third") });
        _service.RegisterRequirementCheck(new ScriptedAbilityRequirementCheck());

        Validate().Should().Be("Not enough FP.");

        read.Should().Equal("first", "second");
    }

    [Test]
    public void The_same_checker_registered_twice_is_one_registration()
    {
        var read = new List<string>();
        var check = new ScriptedAbilityRequirementCheck();
        _ability.Requirements.Add(new ScriptedAbilityRequirement { Checked = (_, _) => read.Add("only") });
        _service.RegisterRequirementCheck(check);
        _service.RegisterRequirementCheck(check);

        Validate().Should().BeEmpty();

        read.Should().Equal("only");
    }
}
