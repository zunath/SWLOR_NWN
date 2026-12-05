using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.Game.Server.Service.PerformanceService;

namespace SWLOR.Game.Server.Tests.Feature;

public class MeleeWeaponCarryTests
{
    private static IEnumerable<string> InstrumentResrefs => PerformanceInstrumentCatalog.Resrefs;

    [TestCaseSource(nameof(InstrumentResrefs))]
    public void PlayableInstrumentsKeepTheirNativeCarry(string resref)
    {
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, resref).Should().BeFalse();
    }

    [TestCase("violin_m")]
    [TestCase("violin_f")]
    public void EquippedViolinAndRightHandBowKeepNativeCarry(string violinResref)
    {
        // Both violin models occupy the offhand and pair with the right-hand
        // polearm-classified violin_bow. Neither prop should receive sw_nohold.
        PerformanceInstrumentCatalog.TryGetFamily(violinResref, out var family).Should().BeTrue();
        PerformanceInstrumentCatalog.RequiresBow(family).Should().BeTrue();
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, violinResref).Should().BeFalse();
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, "violin_bow").Should().BeFalse();
    }

    [TestCase("violin_bow")]
    [TestCase("VIOLIN_BOW")]
    public void ViolinBowIsExcludedEvenThoughItIsNotInPlayableInstrumentCatalog(string bowResref)
    {
        PerformanceInstrumentCatalog.TryGetFamily(bowResref, out _).Should().BeFalse();
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, bowResref).Should().BeFalse();
    }

    [TestCase(AnimationWeaponGrip.TwoHanded)]
    [TestCase(AnimationWeaponGrip.Polearm)]
    public void MeleeWeaponsUseLoweredCarry(AnimationWeaponGrip grip)
    {
        MeleeWeaponCarry.UsesLoweredCarry(grip, "melee_weapon").Should().BeTrue();
    }

    [Test]
    public void OneHandedWeaponsKeepTheirNativeCarry()
    {
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.OneHanded, "melee_weapon").Should().BeFalse();
    }

    [Test]
    public void PreEquippedNpcCarryIsSynchronizedOnSpawn()
    {
        var scripts = typeof(MeleeWeaponCarry).GetMethod(nameof(MeleeWeaponCarry.OnCreatureSpawn))!
            .GetCustomAttributes(typeof(NWNEventHandler), false)
            .Cast<NWNEventHandler>()
            .Select(attribute => attribute.Script);

        scripts.Should().Contain(ScriptName.OnCreatureSpawnAfter);
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.TwoHanded, "npc_saberstaff").Should().BeTrue();
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, "npc_polearm").Should().BeTrue();
    }

    [Test]
    public void RemovingLastWeaponClearsCarryAliasesAndActiveFlag()
    {
        var mappings = new Dictionary<string, string> { ["1hreadyr"] = "untouched" };
        var active = false;
        void Replace(string source, string destination)
        {
            if (destination.Length == 0) mappings.Remove(source);
            else mappings[source] = destination;
        }

        MeleeWeaponCarry.ApplyMappings(true, active, Replace, value => active = value);
        active.Should().BeTrue();
        mappings["plpause1"].Should().Be(NamedAnimationPlayback.NoHoldName);
        MeleeWeaponCarry.ApplyMappings(false, active, Replace, value => active = value);
        active.Should().BeFalse();
        mappings.Keys.Should().Equal("1hreadyr");
    }

    [Test]
    public void NativeUnequipAfterIsRegistered()
    {
        var scripts = typeof(MeleeWeaponCarry).GetMethod(nameof(MeleeWeaponCarry.OnNativeUnequipAfter))!
            .GetCustomAttributes(typeof(NWNEventHandler), false)
            .Cast<NWNEventHandler>()
            .Select(attribute => attribute.Script);
        scripts.Should().Contain(ScriptName.OnItemUnequipAfter);
    }

    [Test]
    public void LoginResolvesCarryBeforeKatarAndPistolMappings()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null &&
               (!File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")) ||
                !Directory.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server"))))
            directory = directory.Parent;

        directory.Should().NotBeNull("the login wiring source should be available for review");
        var source = File.ReadAllText(Path.Combine(
            directory!.FullName, "SWLOR.Game.Server", "Feature", "SavedAnimationMappings.cs"));

        var clear = source.IndexOf("ReplaceObjectAnimation(player, source);", StringComparison.Ordinal);
        var carry = source.IndexOf("MeleeWeaponCarry.Synchronize(player);", StringComparison.Ordinal);
        var katar = source.IndexOf("KatarAnimationRemap.SynchronizeOnLogin(player);", StringComparison.Ordinal);
        var pistol = source.IndexOf("PistolAnimationRemap.SynchronizeOnLogin(player);", StringComparison.Ordinal);

        clear.Should().BeGreaterThanOrEqualTo(0);
        carry.Should().BeGreaterThan(clear);
        katar.Should().BeGreaterThan(carry, "Power Glove movement mappings must be applied after carry cleanup");
        pistol.Should().BeGreaterThan(katar);
    }
}
