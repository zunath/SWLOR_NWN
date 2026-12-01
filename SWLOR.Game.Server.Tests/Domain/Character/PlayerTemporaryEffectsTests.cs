using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// The login effects and the ghost restore of <see cref="PlayerTemporaryEffects"/>, and the Character port that lets it restore the
/// crafting styles without naming Crafting.
/// </summary>
[TestFixture]
public class PlayerTemporaryEffectsTests
{
    private const uint Player = 11;

    [Test]
    public void The_crafting_style_service_restores_through_the_Character_port()
    {
        typeof(ICraftStyleRestore).IsAssignableFrom(typeof(ICraftStyleEffectsService)).Should().BeTrue();
        typeof(ICraftStyleEffectsService).GetMethod(nameof(ICraftStyleRestore.Restore)).Should().BeNull(
            "the declaration lives on the port, so a call through the style service binds to it");
        typeof(ICraftStyleRestore).GetMethod(nameof(ICraftStyleRestore.Restore))!.GetParameters().Select(parameter => parameter.ParameterType)
            .Should().Equal(typeof(uint));
        typeof(ICraftStyleRestore).Namespace.Should().Be("SWLOR.Game.Server.Domain.Character");
    }

    [Test]
    public void The_login_effects_skip_a_dungeon_master_and_a_creature_that_is_not_a_player()
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetEnteringObject", _ => Player);
        engine.SetReturnHandler("GetIsPC", _ => true);
        engine.SetReturnHandler("GetIsDM", _ => true);
        using var engineScope = NWScriptRuntime.Override(engine);

        PlayerTemporaryEffects.ApplyTemporaryEffects();

        engine.CallsTo("ApplyEffectToObject").Should().BeEmpty("a DM gets no login ghost");
        engine.CallsTo("SetObjectVisualTransform").Should().BeEmpty();

        engine.SetReturnHandler("GetIsDM", _ => false);
        engine.SetReturnHandler("GetIsPC", _ => false);

        PlayerTemporaryEffects.ApplyTemporaryEffects();

        engine.CallsTo("ApplyEffectToObject").Should().BeEmpty("a creature that is not a player gets no login ghost");
    }

    [Test]
    public void A_revived_player_gets_the_ghost_and_the_styles_back_once_the_restore_runs()
    {
        var styles = ScriptedProxy.Create<ICraftStyleEffectsService>(out var styleCalls);
        styleCalls.On("Restore", _ => null);
        using var facades = new FacadeContainer(services => services.Replace(ServiceDescriptor.Singleton(styles)));
        using var facadeScope = facades.Install();
        var engine = new FakeNWScript();
        var locals = new LocalVariables(engine);
        engine.SetReturnHandler("GetIsObjectValid", _ => true);
        engine.SetReturnHandler("GetIsPC", _ => true);
        engine.SetReturnHandler("GetIsDead", _ => false);
        using var engineScope = NWScriptRuntime.Override(engine);

        PlayerTemporaryEffects.RestoreGhostAfterRevive(Player);
        locals.Has(Player, "GHOST_RESTORE_PENDING").Should().BeTrue("the revive marks the player until the restore runs");

        PlayerTemporaryEffects.RestoreGhostForReload(new[] { Player });

        engine.CallsTo("ApplyEffectToObject").Should().ContainSingle().Which.Arguments[2].Should().Be(Player);
        styleCalls.Calls.Where(call => call.Member == "Restore").Select(call => call.Arguments[0]).Should().Equal(new object[] { Player });
        locals.Has(Player, "GHOST_RESTORE_PENDING").Should().BeFalse();
    }

    [Test]
    public void A_revived_dungeon_master_gets_neither_the_ghost_nor_the_styles()
    {
        var styles = ScriptedProxy.Create<ICraftStyleEffectsService>(out var styleCalls);
        styleCalls.On("Restore", _ => null);
        using var facades = new FacadeContainer(services => services.Replace(ServiceDescriptor.Singleton(styles)));
        using var facadeScope = facades.Install();
        var engine = new FakeNWScript();
        var locals = new LocalVariables(engine);
        engine.SetReturnHandler("GetIsObjectValid", _ => true);
        engine.SetReturnHandler("GetIsPC", _ => true);
        engine.SetReturnHandler("GetIsDM", _ => true);
        engine.SetReturnHandler("GetIsDead", _ => false);
        using var engineScope = NWScriptRuntime.Override(engine);
        PlayerTemporaryEffects.RestoreGhostAfterRevive(Player);

        PlayerTemporaryEffects.RestoreGhostForReload(new[] { Player });

        engine.CallsTo("ApplyEffectToObject").Should().BeEmpty();
        styleCalls.Calls.Where(call => call.Member == "Restore").Should().BeEmpty();
        locals.Has(Player, "GHOST_RESTORE_PENDING").Should().BeFalse("the restore ran, and found nothing to give a DM");
    }
}
