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
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

public class MeleeWeaponCarryTests
{
    private static IEnumerable<string> InstrumentResrefs => PerformanceInstrumentCatalog.Resrefs;

    [TestCaseSource(nameof(InstrumentResrefs))]
    public void PlayableInstrumentsKeepTheirNativeCarry(string resref)
    {
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, resref, 3, "WPlHb", "").Should().BeFalse();
    }

    [TestCase("violin_m")]
    [TestCase("violin_f")]
    public void EquippedViolinAndRightHandBowKeepNativeCarry(string violinResref)
    {
        // Both violin models occupy the offhand and pair with the right-hand
        // polearm-classified violin_bow. Neither prop should receive sw_nohold.
        PerformanceInstrumentCatalog.TryGetFamily(violinResref, out var family).Should().BeTrue();
        PerformanceInstrumentCatalog.RequiresBow(family).Should().BeTrue();
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, violinResref, 3, "WPlHb", "").Should().BeFalse();
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, "violin_bow", 3, "WPlHb", "").Should().BeFalse();
    }

    [TestCase("violin_bow")]
    [TestCase("VIOLIN_BOW")]
    public void ViolinBowIsExcludedEvenThoughItIsNotInPlayableInstrumentCatalog(string bowResref)
    {
        PerformanceInstrumentCatalog.TryGetFamily(bowResref, out _).Should().BeFalse();
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, bowResref, 3, "WPlHb", "").Should().BeFalse();
    }

    [TestCase(AnimationWeaponGrip.TwoHanded)]
    [TestCase(AnimationWeaponGrip.Polearm)]
    public void MeleeWeaponsUseLoweredCarry(AnimationWeaponGrip grip)
    {
        MeleeWeaponCarry.UsesLoweredCarry(grip, "melee_weapon", 3, "WPlHb", "").Should().BeTrue();
    }

    // Values come from the baseitems.2da pinned by this PR's SWLOR_Haks submodule.
    [TestCase(13, null, 4, 3, "WSwGs", 3, true)]  // greatsword, Medium creature
    [TestCase(13, null, 4, 3, "WSwGs", 4, false)] // greatsword, Large creature
    [TestCase(13, null, 4, 3, "WSwGs", 2, false)] // too large for Small creature
    [TestCase(50, 4, 4, 2, "WDbQs", 3, true)]    // quarterstaff
    [TestCase(511, 8, 4, 3, "WDbLsbr", 3, true)] // saberstaff
    [TestCase(537, 8, 4, 3, "WDbSw", 3, true)]   // twin electroblade
    [TestCase(1, null, 3, 3, "WSwLs", 3, false)] // longsword
    [TestCase(1, null, 3, 3, "WSwLs", 2, true)]  // relative size makes it two-handed
    [TestCase(7, 6, 4, 1, "WBwXl", 3, false)]   // rifle
    [TestCase(310, null, 1, 1, "WSwDp", 3, false)] // katar
    [TestCase(314, 4, 1, 2, "WMgFs", 3, false)]  // fashion accessory
    [TestCase(325, 4, 3, 2, "WFlwr", 3, false)]  // flowers
    [TestCase(327, 4, 3, 2, "WClfr", 3, false)]  // crystal flowers
    public void NativeBaseItemRowsResolveCarry(int baseItem, int? wield, int size, int weaponType,
        string itemClass, int creatureSize, bool expected)
    {
        var grip = AbilityAnimationEquipment.ResolveGrip((BaseItem)baseItem, wield, size, weaponType, creatureSize);
        MeleeWeaponCarry.UsesLoweredCarry(grip, "custom_item", weaponType, itemClass, "").Should().Be(expected);
    }

    [TestCase("strings", false)]
    [TestCase("STRINGS", false)]
    [TestCase("BowedStrings", false)]
    [TestCase("None", true)]
    [TestCase("invalid_family", true)]
    [TestCase("", true)]
    public void LocalInstrumentFamilyControlsCarry(string localFamily, bool expected)
    {
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, "custom_instrument", 2, "WDbQs", localFamily)
            .Should().Be(expected);
    }

    [Test]
    public void CatalogFamilyTakesPrecedenceOverItemLocal()
    {
        PerformanceInstrumentCatalog.TryGetFamily("guitar", "Horns", out var family).Should().BeTrue();
        family.Should().Be(PerformanceInstrumentFamily.Strings);
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, "guitar", 2, "WDbQs", "invalid")
            .Should().BeFalse();
    }

    [TestCase(null)]
    [TestCase(0)]
    [TestCase(5)]
    public void NonMeleeWeaponTypesKeepNativeCarry(int? weaponType)
    {
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, "custom_prop", weaponType, "WPlHb", "")
            .Should().BeFalse();
    }

    [TestCase(true, "plpause1", "", "sw_nohold")]
    [TestCase(false, "plpause1", "", "")]
    [TestCase(true, "plpause1", "another_animation", "another_animation")]
    [TestCase(true, "walk_swordr", "", "")]
    public void RestoringIdleRespectsCurrentCarryAndExplicitReplacements(bool loweredCarry, string source,
        string replacement, string expected)
    {
        MeleeWeaponCarry.ResolveRestoredMapping(source, replacement, () => loweredCarry).Should().Be(expected);
    }

    [TestCase(true, "walk_swordr", true)]
    [TestCase(true, "run_swordr", true)]
    [TestCase(true, "1hreadyr", false)]
    [TestCase(false, "walk_swordr", false)]
    [TestCase(false, "run_swordr", false)]
    public void KatarRemapPreservesOnlyActiveCarryMovementMappings(bool loweredCarry, string source, bool expected)
    {
        MeleeWeaponCarry.PreservesCarryMapping(loweredCarry, source).Should().Be(expected);
    }

    [Test]
    public void OneHandedWeaponsKeepTheirNativeCarry()
    {
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.OneHanded, "melee_weapon", 3, "WPlHb", "").Should().BeFalse();
    }

    [Test]
    public void PreEquippedNpcCarryIsSynchronizedOnSpawn()
    {
        var scripts = typeof(MeleeWeaponCarry).GetMethod(nameof(MeleeWeaponCarry.OnCreatureSpawn))!
            .GetCustomAttributes(typeof(NWNEventHandler), false)
            .Cast<NWNEventHandler>()
            .Select(attribute => attribute.Script);

        scripts.Should().Contain(ScriptName.OnCreatureSpawnAfter);
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.TwoHanded, "npc_saberstaff", 3, "WPlHb", "").Should().BeTrue();
        MeleeWeaponCarry.UsesLoweredCarry(AnimationWeaponGrip.Polearm, "npc_polearm", 3, "WPlHb", "").Should().BeTrue();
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
        mappings["walk_swordr"].Should().Be(NamedAnimationPlayback.NoHoldName);
        mappings["run_swordr"].Should().Be(NamedAnimationPlayback.NoHoldName);
        mappings["1hreadyr"].Should().Be("untouched");
        MeleeWeaponCarry.ApplyMappings(false, active, Replace, value => active = value);
        active.Should().BeFalse();
        mappings.Keys.Should().Equal("1hreadyr");
    }

    [Test]
    public void InactiveCarryDoesNotOverwriteOtherOwnersMappings()
    {
        MeleeWeaponCarry.ApplyMappings(false, false,
            (_, _) => Assert.Fail("Inactive carry must not clear other owners' mappings."),
            _ => Assert.Fail("Inactive carry needs no flag update."));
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
