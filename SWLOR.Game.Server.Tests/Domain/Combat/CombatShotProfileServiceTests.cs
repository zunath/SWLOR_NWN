using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>
/// The shot profile part of <c>Combat</c>: the values a weapon action captures when it starts, read from the combat queries, the
/// combat rating and the weapon damage services.
/// </summary>
[TestFixture]
public class CombatShotProfileServiceTests
{
    private const uint Actor = 7;
    private const uint Weapon = 501;

    private FakeNWScript _engine = null!;
    private IDisposable _scope = null!;
    private readonly List<string> _calls = new();
    private bool _powerAttack;

    [SetUp]
    public void SetUp()
    {
        _calls.Clear();
        _powerAttack = false;
        _engine = new FakeNWScript();
        _engine.SetReturnHandler("GetBaseItemType", args => (uint)args[0]! == Weapon ? BaseItem.Pistol : BaseItem.Invalid);
        _engine.SetReturnHandler("GetActionMode", args => _powerAttack && (ActionMode)args[1]! == ActionMode.PowerAttack);
        _scope = NWScriptRuntime.Override(_engine);
    }

    [TearDown]
    public void TearDown() => _scope.Dispose();

    private CombatShotProfileService Service()
    {
        var queries = ScriptedProxy.Create<ICombatQueriesService>(out var queryCalls);
        queryCalls.On(nameof(ICombatQueriesService.GetWeaponDamageAbilityType), args =>
        {
            _calls.Add($"DamageAbility {args[0]} {args[1]}");
            return AbilityType.Might;
        });
        var rating = ScriptedProxy.Create<ICombatRatingService>(out var ratingCalls);
        ratingCalls.On(nameof(ICombatRatingService.GetAccuracy), args =>
        {
            _calls.Add($"Accuracy {args[0]} {args[1]}");
            return 37;
        });
        var damage = ScriptedProxy.Create<IWeaponDamageService>(out var damageCalls);
        damageCalls.On(nameof(IWeaponDamageService.GetEffectiveDMG), args =>
        {
            _calls.Add($"Damage {args[0]} {args[1]}");
            return 12;
        });
        return new CombatShotProfileService(queries, rating, damage);
    }

    [Test]
    public void A_shot_takes_its_damage_ability_accuracy_and_damage_from_the_services()
    {
        var profile = Service().Capture(Actor, Weapon, SkillType.Pistol);

        profile.Weapon.Should().Be(Weapon);
        profile.Skill.Should().Be(SkillType.Pistol);
        profile.DamageAbility.Should().Be(AbilityType.Might);
        profile.Damage.Should().Be(12);
        profile.Accuracy.Should().Be(37);
        profile.NativeAccuracy.Should().Be(37, "no power attack mode is on");
        _calls.Should().Equal($"DamageAbility {Actor} {BaseItem.Pistol}", $"Accuracy {Actor} {Weapon}", $"Damage {Actor} {Weapon}");
    }

    [Test]
    public void An_override_ability_skips_the_weapon_lookup_and_power_attack_raises_the_native_accuracy()
    {
        _powerAttack = true;

        var profile = Service().Capture(Actor, Weapon, SkillType.TwinPistol, AbilityType.Perception);

        profile.DamageAbility.Should().Be(AbilityType.Perception);
        profile.Accuracy.Should().Be(37);
        profile.NativeAccuracy.Should().Be(42, "power attack takes 5 off the native roll, so the native accuracy carries it");
        _calls.Should().NotContain(call => call.StartsWith("DamageAbility"));
    }

    [Test]
    public void The_container_builds_one_part_that_the_twin_pistol_ability_and_the_paired_ranged_cycle_share()
    {
        var services = new ServiceCollection();
        CompositionRoot.RegisterServerServices(services);
        using var provider = ContainerHost.Create(services);

        var part = provider.GetRequiredService<ICombatShotProfileService>();
        part.Should().BeOfType<CombatShotProfileService>();
        Held(provider.GetRequiredService<ITwinPistolAbilityService>(), "_shotProfile").Should().BeSameAs(part);
        Held(provider.GetRequiredService<ICombatPairedRangedCycleService>(), "_shotProfile").Should().BeSameAs(part);
    }

    private static object? Held(object holder, string field) =>
        holder.GetType().GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(holder);
}
