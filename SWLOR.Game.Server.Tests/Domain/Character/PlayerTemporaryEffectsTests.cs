using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// The login effects and the ghost restore of <see cref="PlayerTemporaryEffectsService"/>, and the Character port that lets it restore the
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
        var effects = new PlayerTemporaryEffectsService(null!, null!, null!, null!);

        effects.ApplyTemporaryEffects();

        engine.CallsTo("ApplyEffectToObject").Should().BeEmpty("a DM gets no login ghost");
        engine.CallsTo("SetObjectVisualTransform").Should().BeEmpty();

        engine.SetReturnHandler("GetIsDM", _ => false);
        engine.SetReturnHandler("GetIsPC", _ => false);

        effects.ApplyTemporaryEffects();

        engine.CallsTo("ApplyEffectToObject").Should().BeEmpty("a creature that is not a player gets no login ghost");
    }

    [Test]
    public void The_login_effects_give_a_player_the_ghost_the_saved_scales_and_the_movement_rate()
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetEnteringObject", _ => Player);
        engine.SetReturnHandler("GetIsPC", _ => true);
        engine.SetReturnHandler("GetObjectUUID", args => "uuid-" + args[0]);
        using var engineScope = NWScriptRuntime.Override(engine);
        var db = new InMemoryDBService().With(new Player { Id = "uuid-11", AppearanceScale = 0.92f, HeadAppearanceScale = 1.05f });
        var stat = ScriptedProxy.Create<ICreatureStatService>(out var statCalls);
        statCalls.On("ApplyCreatureMovementRate", _ => null);
        var head = ScriptedProxy.Create<IHeadScaleAppearance>(out var headCalls);
        headCalls.On("SetHeadScale", _ => null);
        var effects = new PlayerTemporaryEffectsService(null!, stat, db, head);

        effects.ApplyTemporaryEffects();

        engine.CallsTo("ApplyEffectToObject").Should().ContainSingle().Which.Arguments[2].Should().Be(Player);
        var scale = engine.CallsTo("SetObjectVisualTransform").Should().ContainSingle().Subject;
        scale.Arguments[0].Should().Be(Player);
        scale.Arguments[1].Should().Be(ObjectVisualTransform.Scale);
        scale.Arguments[2].Should().Be(0.92f);
        headCalls.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(new object?[] { Player, 1.05f });
        statCalls.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(new object?[] { Player });
    }

    [Test]
    public void The_login_effects_treat_a_head_scale_that_was_never_saved_as_normal_size()
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetEnteringObject", _ => Player);
        engine.SetReturnHandler("GetIsPC", _ => true);
        engine.SetReturnHandler("GetObjectUUID", args => "uuid-" + args[0]);
        using var engineScope = NWScriptRuntime.Override(engine);
        var db = new InMemoryDBService().With(new Player { Id = "uuid-11", AppearanceScale = 1f, HeadAppearanceScale = 0f });
        var stat = ScriptedProxy.Create<ICreatureStatService>(out var statCalls);
        statCalls.On("ApplyCreatureMovementRate", _ => null);
        var head = ScriptedProxy.Create<IHeadScaleAppearance>(out var headCalls);
        headCalls.On("SetHeadScale", _ => null);

        new PlayerTemporaryEffectsService(null!, stat, db, head).ApplyTemporaryEffects();

        headCalls.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(new object?[] { Player, 1.0f });
    }

    [Test]
    public void Leaving_space_mode_gives_a_living_player_the_ghost_back_and_a_dead_one_and_a_dungeon_master_nothing()
    {
        var engine = new FakeNWScript();
        var dead = false;
        var dm = false;
        engine.SetReturnHandler("OBJECT_SELF", _ => Player);
        engine.SetReturnHandler("GetIsObjectValid", _ => true);
        engine.SetReturnHandler("GetIsPC", _ => true);
        engine.SetReturnHandler("GetIsDM", _ => dm);
        engine.SetReturnHandler("GetIsDead", _ => dead);
        using var engineScope = NWScriptRuntime.Override(engine);
        var effects = new PlayerTemporaryEffectsService(null!, null!, null!, null!);

        effects.RestoreGhostOnSpaceExit();
        engine.CallsTo("ApplyEffectToObject").Should().ContainSingle().Which.Arguments[2].Should().Be(Player);

        dead = true;
        effects.RestoreGhostOnSpaceExit();
        engine.CallsTo("ApplyEffectToObject").Should().HaveCount(1, "a pilot killed with their ship gets the ghost at their revive");

        dead = false;
        dm = true;
        effects.RestoreGhostOnSpaceExit();
        engine.CallsTo("ApplyEffectToObject").Should().HaveCount(1);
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
        var effects = facades.Get<IPlayerTemporaryEffectsService>();

        effects.RestoreGhostAfterRevive(Player);
        locals.Has(Player, "GHOST_RESTORE_PENDING").Should().BeTrue("the revive marks the player until the restore runs");

        effects.RestoreGhostForReload(new[] { Player });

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
        var effects = facades.Get<IPlayerTemporaryEffectsService>();
        effects.RestoreGhostAfterRevive(Player);

        effects.RestoreGhostForReload(new[] { Player });

        engine.CallsTo("ApplyEffectToObject").Should().BeEmpty();
        styleCalls.Calls.Where(call => call.Member == "Restore").Should().BeEmpty();
        locals.Has(Player, "GHOST_RESTORE_PENDING").Should().BeFalse("the restore ran, and found nothing to give a DM");
    }

    [Test]
    public void The_container_hands_out_one_service_that_restores_through_the_crafting_style_service()
    {
        using var facades = new FacadeContainer();

        facades.Get<IPlayerTemporaryEffectsService>().Should().BeOfType<PlayerTemporaryEffectsService>()
            .And.BeSameAs(facades.Get<IPlayerTemporaryEffectsService>());
        typeof(PlayerTemporaryEffectsService).GetConstructors().Single().GetParameters().Select(parameter => parameter.ParameterType)
            .Should().Equal(typeof(ICraftStyleRestore), typeof(ICreatureStatService), typeof(IDBService), typeof(IHeadScaleAppearance));
    }
}
