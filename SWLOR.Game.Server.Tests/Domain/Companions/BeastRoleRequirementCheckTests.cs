using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>
/// The beast role requirement of a perk (P5-12h): the check that was a member of <see cref="PerkRequirementBeastRole"/> is the
/// beast catalog's, registered with the perk instance from a boot handler because the perk instance cannot take the beast service
/// (which takes the perk instance). The catalog is the one of <see cref="BeastTestBase"/>: Aradile is a Bruiser, Bearbug a Force beast.
/// </summary>
[TestFixture]
[NonParallelizable]
public class BeastRoleRequirementCheckTests : BeastTestBase
{
    private IPerkRequirementCheck Check => _service.Beasts;

    [Test]
    public void The_check_answers_the_beast_role_category()
    {
        Check.Category.Should().Be(PerkRequirementCategory.BeastRole);
    }

    [Test]
    public void A_player_without_a_tamed_beast_is_told_so()
    {
        var requirement = new PerkRequirementBeastRole(BeastRoleType.Bruiser);

        Check.CheckRequirements(requirement, null!, null!).Should().Be("You do not have a beast tamed.");
        Check.CheckRequirements(requirement, new Player(), new Beast { Type = BeastType.Aradile }).Should().Be("You do not have a beast tamed.");
        Check.CheckRequirements(requirement, new Player { ActiveBeastId = BeastId }, null!).Should().Be("You do not have a beast tamed.");
    }

    [Test]
    public void The_role_of_the_active_beast_must_be_the_required_one()
    {
        var player = new Player { ActiveBeastId = BeastId };
        var aradile = new Beast { Id = BeastId, Type = BeastType.Aradile };
        var roleName = _service.Beasts.GetBeastRoleDetail(BeastRoleType.Force).Name;

        Check.CheckRequirements(new PerkRequirementBeastRole(BeastRoleType.Bruiser), player, aradile).Should().BeEmpty();
        Check.CheckRequirements(new PerkRequirementBeastRole(BeastRoleType.Force), player, aradile)
            .Should().Be($"Your beast must be of the following role type: {roleName}");
    }

    [Test]
    public void The_text_names_the_role()
    {
        Check.GetRequirementText(new PerkRequirementBeastRole(BeastRoleType.Evasion))
            .Should().Be($"Beast Role: {_service.Beasts.GetBeastRoleDetail(BeastRoleType.Evasion).Name}");
    }

    [Test]
    public void The_check_answers_only_a_beast_role_requirement()
    {
        var check = () => Check.CheckRequirements(new PerkRequirementQuest("quest"), new Player(), new Beast());
        var text = () => Check.GetRequirementText(new PerkRequirementBeastLevel(3));

        check.Should().Throw<ArgumentOutOfRangeException>();
        text.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void The_registration_is_a_rerun_handler_of_the_module_cache()
    {
        var method = typeof(BeastMasteryService).GetMethod(nameof(BeastMasteryService.RegisterPerkRequirementCheck))!;

        method.GetCustomAttributes(typeof(BootPhaseAttribute), false).Cast<BootPhaseAttribute>()
            .Should().ContainSingle().Which.Reload.Should().Be(BootReload.Rerun);
        method.GetCustomAttributes(typeof(NWNEventHandler), false).Cast<NWNEventHandler>()
            .Should().ContainSingle().Which.Script.Should().Be(ScriptName.OnModuleCacheBefore);
    }
}
