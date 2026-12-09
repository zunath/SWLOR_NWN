using System.IO;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.Testing;
using static SWLOR.NWN.API.NWScript.NWScript;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// <see cref="ITwinPistolEquipmentErrorsService.GetUnusableEquipmentError"/>, the refusal an attack or an ability earns from the
/// creature's current hands, moved out of <c>Feature.TwinPistolEquipmentValidation</c>.
/// </summary>
[TestFixture]
public class TwinPistolEquipmentErrorsTests
{
    private const uint Creature = 10;
    private const uint Main = 20;
    private const uint Invalid = 0x7F000000;

    private FacadeContainer _facades = null!;

    private ITwinPistolEquipmentErrorsService TwinPistolEquipmentErrors => _facades.Get<ITwinPistolEquipmentErrorsService>();
    private IDisposable _facadeScope = null!;
    private IDisposable _engineScope = null!;
    private FakeNWScript _engine = null!;
    private bool _dead;
    private bool _mainInHand;
    private bool _failedItemInSlot;

    [OneTimeSetUp]
    public void BuildFacades() => _facades = new FacadeContainer();

    [OneTimeTearDown]
    public void DisposeFacades() => _facades.Dispose();

    [SetUp]
    public void SetUp()
    {
        _facadeScope = _facades.Install();
        _engine = new FakeNWScript();
        _engineScope = NWScriptRuntime.Override(_engine);
        _dead = false;
        _mainInHand = false;
        _failedItemInSlot = true;
        _engine.SetReturnHandler("GetIsObjectValid", arguments => (uint)arguments[0]! != Invalid);
        _engine.SetReturnHandler("GetIsDead", _ => _dead);
        _engine.SetReturnHandler("GetItemInSlot", arguments =>
            (InventorySlot)arguments[0]! == InventorySlot.RightHand && (_mainInHand || _failedItemInSlot) ? Main : Invalid);
        _engine.SetReturnHandler("GetBaseItemType", _ => BaseItem.Pistol);
        _engine.SetReturnHandler("GetLocalInt", arguments =>
            _mainInHand && (string)arguments[1]! == "TWIN_PISTOL_PAIR" && (uint)arguments[0]! == Main ? 1 : 0);
    }

    [TearDown]
    public void TearDown()
    {
        _facades.Get<SWLOR.Game.Server.Domain.Combat.ITwinPistolEquipmentService>().ClearFailedReturn(Creature);
        _engineScope.Dispose();
        _facadeScope.Dispose();
    }

    [Test]
    public void Empty_hands_and_no_failed_return_have_no_error()
    {
        _failedItemInSlot = false;

        TwinPistolEquipmentErrors.GetUnusableEquipmentError(Creature).Should().BeEmpty();
    }

    [Test]
    public void A_pair_item_without_its_generated_off_hand_pistol_is_refused()
    {
        _failedItemInSlot = false;
        _mainInHand = true;

        TwinPistolEquipmentErrors.GetUnusableEquipmentError(Creature)
            .Should().Be("Twin Pistols require their generated off-hand pistol. Unequip and re-equip the pair.");
    }

    [Test]
    public void A_failed_return_of_a_dead_creature_is_forgotten_and_gives_no_error()
    {
        var equipment = _facades.Get<SWLOR.Game.Server.Domain.Combat.ITwinPistolEquipmentService>();
        equipment.SetFailedReturn(Creature, Main, InventorySlot.RightHand);
        _dead = true;

        TwinPistolEquipmentErrors.GetUnusableEquipmentError(Creature).Should().BeEmpty();

        equipment.TryGetFailedReturn(Creature, out _, out _).Should().BeFalse("the memory is cleared once it no longer applies");
    }

    [Test]
    public void A_failed_return_whose_item_left_the_slot_is_forgotten_and_gives_no_error()
    {
        var equipment = _facades.Get<SWLOR.Game.Server.Domain.Combat.ITwinPistolEquipmentService>();
        equipment.SetFailedReturn(Creature, 99, InventorySlot.RightHand);

        TwinPistolEquipmentErrors.GetUnusableEquipmentError(Creature).Should().BeEmpty();

        equipment.TryGetFailedReturn(Creature, out _, out _).Should().BeFalse();
    }

    [Test]
    public void The_validation_class_no_longer_declares_the_member_and_the_callers_name_the_new_class()
    {
        typeof(SWLOR.Game.Server.Feature.TwinPistolEquipmentValidation).GetMethod("GetUnusableEquipmentError").Should().BeNull();
        typeof(TwinPistolEquipmentErrorsService).GetMethod(nameof(ITwinPistolEquipmentErrorsService.GetUnusableEquipmentError)).Should().NotBeNull();
        var root = FindRepositoryRoot();
        foreach (var path in new[] { "Domain/Abilities/AbilityActivationService.cs", "Domain/Combat/CombatAttackActionService.cs" })
        {
            var source = File.ReadAllText(Path.Combine(root, "SWLOR.Game.Server", path));
            source.Should().Contain("_twinPistolEquipmentErrors.GetUnusableEquipmentError").And.NotContain("TwinPistolEquipmentValidation.");
        }
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
