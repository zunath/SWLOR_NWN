#nullable enable
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Circuit;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Forge;
using SWLOR.Game.Server.Domain.Crafting.Minigame.Gathering;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.Game.Server.Domain.Crafting;

namespace SWLOR.Game.Server.Tests.Domain;

/// <summary>
/// The status effect calls of the services that name an effect by key reach the status services with the same class, the same
/// instance and the same arguments the generic and typed calls gave them. Each service's other tests replace these calls with
/// their own stand-ins, so this fixture is the one that runs the bodies.
/// </summary>
[TestFixture]
public class StatusEffectKeyConsumerTests
{
    private const uint Creature = 1001;
    private const uint Other = 2002;

    [Test]
    public void StealthAndRestAreFoundRemovedAndAppliedThroughTheirKeys()
    {
        var calls = new List<string>();
        var statusEffect = ScriptedProxy.Create<IStatusEffectService>(out var statusCalls);
        statusCalls.ScriptKeys()
            .On(nameof(IStatusEffectService.HasStatusEffect), args =>
            {
                calls.Add($"Has {args[0]} {((Type)args[1]!).Name}");
                return true;
            })
            .On(nameof(IStatusEffectService.RemoveStatusEffect), args =>
            {
                calls.Add($"Remove {((Type)args[0]!).Name} {args[1]}");
                return null;
            });
        var application = ScriptedProxy.Create<IStatusEffectApplicationService>(out var applicationCalls);
        applicationCalls.ScriptFactory()
            .On(nameof(IStatusEffectApplicationService.ApplyStatusEffect), args =>
            {
                calls.Add($"Apply {args[0]} {args[1]} {args[2]!.GetType().Name} {args[3]}");
                return true;
            });
        var stealth = new TestStealth(new Lazy<IStatusEffectService>(() => statusEffect), new Lazy<IStatusEffectApplicationService>(() => application));

        stealth.Has().Should().BeTrue();
        stealth.Remove();
        stealth.Apply().Should().BeTrue();
        stealth.HasRest().Should().BeTrue();
        stealth.RemoveRest();

        calls.Should().Equal(
            $"Has {Creature} {nameof(StealthStatusEffect)}",
            $"Remove {nameof(StealthStatusEffect)} {Creature}",
            $"Apply {Creature} {Creature} {nameof(StealthStatusEffect)} 0",
            $"Has {Creature} {nameof(RestStatusEffect)}",
            $"Remove {nameof(RestStatusEffect)} {Creature}");
    }

    [Test]
    public void ABeastIsPutToRestWithTheRestClassForNoDuration()
    {
        var applied = new List<string>();
        var application = ScriptedProxy.Create<IStatusEffectApplicationService>(out var applicationCalls);
        applicationCalls.ScriptKeys()
            .On(nameof(IStatusEffectApplicationService.ApplyStatusEffect), args =>
            {
                applied.Add($"{args[0]} {args[1]} {((Type)args[2]!).Name} {args[3]}");
                return true;
            });
        var beastEvents = new TestBeastEvents(application);

        beastEvents.Rest(Creature);

        applied.Should().Equal($"{Creature} {Creature} {nameof(RestStatusEffect)} 0");
    }

    [Test]
    public void ACompanionIsCheckedForAndReleasedFromRestWithTheRestClass()
    {
        var calls = new List<string>();
        var statusEffect = ScriptedProxy.Create<IStatusEffectService>(out var statusCalls);
        statusCalls.ScriptKeys()
            .On(nameof(IStatusEffectService.HasStatusEffect), args =>
            {
                calls.Add($"Has {args[0]} {((Type)args[1]!).Name}");
                return true;
            })
            .On(nameof(IStatusEffectService.RemoveStatusEffect), args =>
            {
                calls.Add($"Remove {args[0]} {((Type)args[1]!).Name} {args[2]}");
                return null;
            });
        var control = new TestCompanionControl(statusEffect);

        control.Has(Creature).Should().BeTrue();
        control.Remove(Creature);

        calls.Should().Equal($"Has {Creature} {nameof(RestStatusEffect)}", $"Remove {Creature} {nameof(RestStatusEffect)} False");
    }

    [Test]
    public void ATrapAppliesABleedInstanceFromTheOwnerToTheVictim()
    {
        var applied = new List<string>();
        var application = ScriptedProxy.Create<IStatusEffectApplicationService>(out var applicationCalls);
        applicationCalls.ScriptFactory()
            .On(nameof(IStatusEffectApplicationService.ApplyStatusEffect), args =>
            {
                applied.Add($"{args[0]} {args[1]} {args[2]!.GetType().Name} {args[3]}");
                return true;
            });
        var traps = new TestTraps(application);

        traps.Bleed(Creature, Other);

        applied.Should().Equal($"{Creature} {Other} {nameof(BleedStatusEffect)} 30");
    }

    [Test]
    public void TheCraftingStyleKeysNameTheEffectClassTheTablesNamedBefore()
    {
        var keys = new[]
        {
            (CircuitStylesService.StatusEffectKeyOf(CircuitStyle.Overclock), typeof(OverclockStatusEffect)),
            (CircuitStylesService.StatusEffectKeyOf(CircuitStyle.SafeMode), typeof(SafeModeStatusEffect)),
            (ForgeStylesService.StatusEffectKeyOf(ForgeStyle.HotForging), typeof(HotForgingStatusEffect)),
            (ForgeStylesService.StatusEffectKeyOf(ForgeStyle.ColdWorking), typeof(ColdWorkingStatusEffect)),
            (GatheringStylesService.StatusEffectKeyOf(GatheringStyle.StripMining), typeof(StripMiningStatusEffect)),
            (GatheringStylesService.StatusEffectKeyOf(GatheringStyle.CarefulHands), typeof(CarefulHandsStatusEffect))
        };

        foreach (var (key, type) in keys)
            StatusEffectKeyAnswers.Resolve(key).Should().Be(type);
        CircuitStylesService.StatusEffectKeyOf(CircuitStyle.None).Should().Be(StatusEffectKey.Invalid);
        ForgeStylesService.StatusEffectKeyOf(ForgeStyle.None).Should().Be(StatusEffectKey.Invalid);
        GatheringStylesService.StatusEffectKeyOf(GatheringStyle.None).Should().Be(StatusEffectKey.Invalid);
    }

    private sealed class TestStealth : StealthService
    {
        public TestStealth(Lazy<IStatusEffectService> statusEffect, Lazy<IStatusEffectApplicationService> application)
            : base(null!, null!, statusEffect, application, null!, null!)
        {
        }

        public bool Has() => HasStealthStatus(Creature);

        public void Remove() => RemoveStealthStatus(Creature);

        public bool Apply() => ApplyStealthStatus(Creature);

        public bool HasRest() => HasRestStatus(Creature);

        public void RemoveRest() => RemoveRestStatus(Creature);
    }

    private sealed class TestBeastEvents : BeastEventService
    {
        public TestBeastEvents(IStatusEffectApplicationService statusEffect)
            : base(null!, null!, null!, statusEffect, null!, null!, null!, null!)
        {
        }

        public void Rest(uint beast) => ApplyRestStatusEffect(beast);
    }

    private sealed class TestCompanionControl : CompanionControlService
    {
        public TestCompanionControl(IStatusEffectService statusEffect)
            : base(null!, null!, null!, null!, null!, statusEffect, null!, null!, null!, null!, Array.Empty<IAbilityActivationInterruption>())
        {
        }

        public bool Has(uint creature) => HasRestStatusEffect(creature);

        public void Remove(uint creature) => RemoveRestStatusEffect(creature);
    }

    private sealed class TestTraps : TrapsService
    {
        public TestTraps(IStatusEffectApplicationService statusEffect)
            : base(null!, null!, null!, null!, null!, null!, null!, null!, null!, statusEffect)
        {
        }

        public void Bleed(uint owner, uint victim) => ApplyBleed(owner, victim);
    }
}
