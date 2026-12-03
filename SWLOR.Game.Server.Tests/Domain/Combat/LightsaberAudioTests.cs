using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>When <see cref="LightsaberAudioService"/> gives a saber its hum back, and what its equip and unequip handlers do.</summary>
[TestFixture]
public class LightsaberAudioTests
{
    private const uint Player = 11;
    private const uint Item = 12;

    private FakeNWScript _engine = null!;
    private FakePlayerPlugin _playerPlugin = null!;
    private IDisposable _engineScope = null!;
    private IDisposable _pluginScope = null!;
    private bool _concealed;

    [SetUp]
    public void SetUp()
    {
        _concealed = false;
        _engine = new FakeNWScript();
        _playerPlugin = new FakePlayerPlugin();
        _engineScope = NWScriptRuntime.Override(_engine);
        _pluginScope = PlayerPluginRuntime.Override(_playerPlugin);
        _engine.SetReturn("GetPCItemLastEquippedBy", Player);
        _engine.SetReturn("GetPCItemLastEquipped", Item);
        _engine.SetReturn("GetPCItemLastUnequippedBy", Player);
        _engine.SetReturn("GetPCItemLastUnequipped", Item);
        _engine.SetReturnHandler("GetIsPC", _ => true);
    }

    [TearDown]
    public void TearDown()
    {
        _pluginScope.Dispose();
        _engineScope.Dispose();
    }

    [Test]
    public void RestoreAfterHidden_does_nothing_for_a_creature_that_is_gone()
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetIsObjectValid", _ => false);
        using var engineScope = NWScriptRuntime.Override(engine);

        LightsaberAudioService.RestoreAfterHidden(Player);

        engine.CallsTo("ApplyEffectToObject").Should().BeEmpty();
    }

    [Test]
    public void RestoreAfterHidden_waits_while_the_player_is_still_in_stealth()
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetIsObjectValid", _ => true);
        engine.SetReturnHandler("GetActionMode", args => (ActionMode)args[1]! == ActionMode.Stealth);
        using var engineScope = NWScriptRuntime.Override(engine);

        LightsaberAudioService.RestoreAfterHidden(Player);

        engine.CallsTo("ApplyEffectToObject").Should().BeEmpty("the hum is the give-away stealth hides");
        engine.CallsTo("GetItemInSlot").Should().BeEmpty("the held sabers are not even counted");
    }

    [Test]
    public void Equipping_something_that_is_not_a_saber_makes_no_sound_and_no_hum()
    {
        _engine.SetReturnHandler("GetBaseItemType", _ => BaseItem.Longsword);

        NewService().EquipLightsaber();

        _engine.CallsTo("ApplyEffectToObject").Should().BeEmpty();
        _engine.CallsTo("AssignCommand").Should().BeEmpty();
        _playerPlugin.CallsTo("PlaySound").Should().BeEmpty();
    }

    [Test]
    public void Equipping_a_saber_in_the_open_gives_it_the_hum_and_everyone_hears_it_ignite()
    {
        _engine.SetReturnHandler("GetBaseItemType", _ => BaseItem.Lightsaber);
        _engine.SetReturnHandler("GetActionMode", _ => false);

        NewService().EquipLightsaber();

        _engine.CallsTo("ApplyEffectToObject").Should().ContainSingle("a held saber hums");
        _engine.CallsTo("AssignCommand").Should().ContainSingle().Which.Arguments[0].Should().Be(Player);
        _playerPlugin.CallsTo("PlaySound").Should().BeEmpty("the sound is not kept for the player alone");
    }

    [Test]
    public void Equipping_a_saber_while_hidden_gives_no_hum_and_only_the_player_hears_it_ignite()
    {
        _concealed = true;
        _engine.SetReturnHandler("GetBaseItemType", _ => BaseItem.Saberstaff);
        _engine.SetReturnHandler("GetActionMode", args => (ActionMode)args[1]! == ActionMode.Stealth);

        NewService().EquipLightsaber();

        _engine.CallsTo("ApplyEffectToObject").Should().BeEmpty("the hum would tell everyone where a hidden player is");
        _engine.CallsTo("AssignCommand").Should().BeEmpty();
        _playerPlugin.CallsTo("PlaySound").Should().ContainSingle().Which.Arguments.Should().Equal(Player, "saberon", Player);
    }

    [Test]
    public void Unequipping_something_that_is_not_a_saber_does_nothing()
    {
        _engine.SetReturnHandler("GetBaseItemType", _ => BaseItem.Longsword);

        NewService().UnequipLightsaber();

        _engine.CallsTo("AssignCommand").Should().BeEmpty();
        _playerPlugin.CallsTo("PlaySound").Should().BeEmpty();
    }

    private LightsaberAudioService NewService()
    {
        var stealth = ScriptedProxy.Create<IStealthService>(out var proxy);
        proxy.On("IsConcealed", _ => _concealed);
        return new LightsaberAudioService(stealth);
    }
}
