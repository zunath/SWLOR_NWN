using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Administration;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Tests.Support;
using static SWLOR.Game.Server.Tests.Support.DMPossessionEngine;

namespace SWLOR.Game.Server.Tests.Domain.Administration;

/// <summary>
/// Unit tests of the DM presence's control part against the engine model of DM possession (<see cref="DMPossessionEngine"/>):
/// who a DM acts through, and the window targets the presence records and the window service reads.
/// </summary>
[TestFixture]
public class DMPresenceControlServiceTests
{
    private const uint DM = 1;
    private const uint Creature = 2;
    private const uint Player = 3;
    private const uint OtherDM = 5;
    private const uint OtherCreature = 6;

    private DMPossessionEngine _world = null!;
    private DMPresenceControlService _control = null!;

    [SetUp]
    public void SetUp()
    {
        _world = new DMPossessionEngine();
        _control = new DMPresenceControlService();
    }

    [TearDown]
    public void TearDown()
    {
        _world.Dispose();
    }

    [Test]
    public void The_part_takes_no_service_and_answers_the_window_presence_the_window_service_reads()
    {
        typeof(DMPresenceControlService).GetConstructors().Should().ContainSingle().Which.GetParameters().Should().BeEmpty();
        _control.Should().BeAssignableTo<IDMWindowPresence>();
    }

    [Test]
    public void GetWindowTargets_ListsOnlyTheAvatarBeforeAWindowIsOpenedElsewhere()
    {
        _world.AddPlayer(DM, isDM: true);

        _control.GetWindowTargets(DM, GuiWindowType.DMToolbar).Should().Equal(DM);
    }

    [Test]
    public void SetWindowTarget_AddsTheObjectAfterTheAvatar_PerDMAndPerWindow()
    {
        _world.AddPlayer(DM, isDM: true);
        _world.AddPlayer(OtherDM, isDM: true);

        _control.SetWindowTarget(DM, GuiWindowType.DMToolbar, Creature);
        _control.SetWindowTarget(OtherDM, GuiWindowType.PlayerList, OtherCreature);

        _control.GetWindowTargets(DM, GuiWindowType.DMToolbar).Should().Equal(DM, Creature);
        _control.GetWindowTargets(DM, GuiWindowType.PlayerList).Should().Equal(DM);
        _control.GetWindowTargets(OtherDM, GuiWindowType.PlayerList).Should().Equal(OtherDM, OtherCreature);
        _control.GetWindowTargets(OtherDM, GuiWindowType.DMToolbar).Should().Equal(OtherDM);
    }

    [Test]
    public void SetWindowTarget_KeepsTheLastObjectAndNeverListsTheAvatarTwice()
    {
        _world.AddPlayer(DM, isDM: true);

        _control.SetWindowTarget(DM, GuiWindowType.DMToolbar, Creature);
        _control.SetWindowTarget(DM, GuiWindowType.DMToolbar, OtherCreature);
        _control.GetWindowTargets(DM, GuiWindowType.DMToolbar).Should().Equal(DM, OtherCreature);

        _control.SetWindowTarget(DM, GuiWindowType.DMToolbar, DM);
        _control.GetWindowTargets(DM, GuiWindowType.DMToolbar).Should().Equal(DM);
    }

    [Test]
    public void GetShownOn_ForADMListsTheAvatarTheRecordedTargetAndTheActor()
    {
        _world.AddPlayer(DM, isDM: true);
        _control.SetWindowTarget(DM, GuiWindowType.DMToolbar, Creature);

        _control.GetShownOn(DM, GuiWindowType.DMToolbar).Should().Equal(DM, Creature);
    }

    [Test]
    public void GetShownOn_ForAPlayerListsOnlyThePlayer()
    {
        _world.AddPlayer(Player);
        _control.SetWindowTarget(Player, GuiWindowType.PlayerList, Creature);

        _control.GetShownOn(Player, GuiWindowType.PlayerList).Should().Equal(Player);
    }

    [TestCase(DMPossess)]
    [TestCase(DMPossessFullPower)]
    public void A_possessing_DM_acts_through_the_creature_and_is_controlled_by_a_DM(int possessionType)
    {
        _world.AddPlayer(DM, isDM: true);
        _world.Possess(DM, Creature, possessionType);

        _control.GetDM(Creature).Should().Be(DM);
        _control.GetControlledCreature(DM).Should().Be(Creature);
        _control.IsControlledByDM(DM).Should().BeTrue();
        _control.IsControlledByDM(Creature).Should().BeTrue();
    }

    [Test]
    public void A_player_acts_through_their_own_character()
    {
        _world.AddPlayer(Player);

        _control.GetDM(Player).Should().Be(Player);
        _control.GetControlledCreature(Player).Should().Be(Player);
        _control.IsControlledByDM(Player).Should().BeFalse();
    }

    [Test]
    public void The_window_targets_are_carried_across_a_hot_reload_from_their_former_owner()
    {
        var field = typeof(DMPresenceControlService).GetField("_windowTargets", BindingFlags.Instance | BindingFlags.NonPublic)!;

        field.GetCustomAttribute<ReloadStateAttribute>()!.Kind.Should().Be(ReloadStateKind.Carried);
        field.GetCustomAttribute<ReloadCarriedFromAttribute>()!.FormerOwner.Should().Be("SWLOR.Game.Server.Domain.Administration.DMPresenceService");
        typeof(DMPresenceService).GetField("_windowTargets", BindingFlags.Instance | BindingFlags.NonPublic).Should().BeNull();
    }
}
