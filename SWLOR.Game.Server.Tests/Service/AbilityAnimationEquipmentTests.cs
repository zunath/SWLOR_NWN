using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AbilityService;
using SWLOR.Game.Server.Service.AnimationService;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;
using Grip = SWLOR.Game.Server.Service.AnimationService.AnimationWeaponGrip;
using Requirement = SWLOR.Game.Server.Service.AnimationService.AnimationEquipmentRequirement;

namespace SWLOR.Game.Server.Tests.Service;

public class AbilityAnimationEquipmentTests
{
    [Test]
    public void OnlyTheHandsDecideTheGrip() => Enum.GetValues<InventorySlot>().Where(AbilityAnimationEquipment.IsHand)
        .Should().BeEquivalentTo(new[] { InventorySlot.RightHand, InventorySlot.LeftHand });

    // Shipped baseitems rows: WeaponWield, WeaponSize, WeaponType, creature size.
    [TestCase(BaseItem.GreatSword, null, 4, 3, 3, Grip.TwoHanded)]
    [TestCase(BaseItem.HeavyFlail, null, 4, 1, 3, Grip.TwoHanded)]
    [TestCase(BaseItem.WarHammer, null, 3, 1, 3, Grip.OneHanded)]
    [TestCase(BaseItem.LightMace, null, 2, 1, 3, Grip.OneHanded)]
    [TestCase(BaseItem.ShortSpear, 4, 4, 4, 3, Grip.Polearm)]
    [TestCase(BaseItem.QuarterStaff, 4, 4, 1, 3, Grip.Polearm)]
    [TestCase(BaseItem.DireMace, 8, 4, 1, 3, Grip.Polearm)]
    [TestCase(BaseItem.TwoBladedSword, 8, 4, 3, 3, Grip.Polearm)]
    [TestCase(BaseItem.Longsword, null, 3, 3, 3, Grip.OneHanded)]
    [TestCase(BaseItem.Longsword, null, 3, 3, 2, Grip.TwoHanded)]
    [TestCase(BaseItem.GreatSword, null, 4, 3, 2, Grip.Unknown)]
    [TestCase(BaseItem.Pistol, 10, 2, 2, 3, Grip.Pistol)]
    [TestCase(BaseItem.Rifle, 6, 4, 2, 3, Grip.Rifle)]
    [TestCase(BaseItem.Dart, 11, 2, 2, 3, Grip.Throwing)]
    [TestCase(BaseItem.SmallShield, 7, null, null, 3, Grip.Shield)]
    [TestCase(BaseItem.Katar, null, 2, 2, 3, Grip.Unarmed)]
    [TestCase(BaseItem.PowerGlove, null, 1, 1, 3, Grip.Unarmed)]
    [TestCase(BaseItem.Invalid, null, null, null, 3, Grip.Empty)]
    [TestCase(BaseItem.Longsword, null, null, null, 3, Grip.Unknown)]
    [TestCase(BaseItem.Longsword, 99, 3, 3, 3, Grip.Unknown)]
    [TestCase(BaseItem.Longsword, null, 3, 3, 0, Grip.Unknown)]
    public void NativeWeaponDataDeterminesGripInsteadOfSkillLists(BaseItem item, int? wield, int? size,
        int? weaponType, int creatureSize, Grip expected) =>
        AbilityAnimationEquipment.ResolveGrip(item, wield, size, weaponType, creatureSize).Should().Be(expected);

    // Every weapon whose idle grip keeps a native holding layer, read from the shipped baseitems rows.
    [TestCase(BaseItem.Rifle, AnimationWeaponHold.Rifle)]
    [TestCase(BaseItem.Cannon, AnimationWeaponHold.Rifle)]
    [TestCase(BaseItem.GreatSword, AnimationWeaponHold.Shoulder)]
    [TestCase(BaseItem.QuarterStaff, AnimationWeaponHold.Shoulder)]
    [TestCase(BaseItem.Saberstaff, AnimationWeaponHold.Shoulder)]
    [TestCase(BaseItem.Halberd, AnimationWeaponHold.Shoulder)]
    [TestCase(BaseItem.TwinElectroBlade, AnimationWeaponHold.Shoulder)]
    [TestCase(BaseItem.Longsword, AnimationWeaponHold.None)]
    [TestCase(BaseItem.Pistol, AnimationWeaponHold.None)]
    [TestCase(BaseItem.Katar, AnimationWeaponHold.None)]
    public void MainHandWeaponDeterminesTheNativeHoldLayer(BaseItem item, AnimationWeaponHold expected)
    {
        var rows = Test2daHelper.Read2da(new FileInfo(Path.Combine(RepositoryRoot(), "SWLOR_Haks/sw_2da/baseitems.2da")));
        var row = rows[(int)item];
        int? Read(string column) => int.TryParse(row[column], out var value) ? value : null;
        var grip = AbilityAnimationEquipment.ResolveGrip(item, Read("WeaponWield"), Read("WeaponSize"), Read("WeaponType"), 3);
        AbilityAnimationEquipment.ResolveHold(item, grip).Should().Be(expected);
    }

    [TestCase(Requirement.OneHanded, Grip.OneHanded, Grip.Empty, true)]
    [TestCase(Requirement.OneHanded, Grip.OneHanded, Grip.OneHanded, false)]
    [TestCase(Requirement.OneHanded, Grip.OneHanded, Grip.Shield, false)]
    [TestCase(Requirement.OneHandedWithOffHand, Grip.OneHanded, Grip.Empty, true)]
    [TestCase(Requirement.OneHandedWithOffHand, Grip.OneHanded, Grip.OneHanded, true)]
    [TestCase(Requirement.OneHandedWithOffHand, Grip.OneHanded, Grip.Shield, true)]
    [TestCase(Requirement.OneHandedWithOffHand, Grip.TwoHanded, Grip.Empty, false)]
    [TestCase(Requirement.OneHandedWithOffHand, Grip.Empty, Grip.OneHanded, false)]
    [TestCase(Requirement.OneHandedWithOffHand, Grip.Pistol, Grip.Shield, false)]
    [TestCase(Requirement.OneHandedWithOffHand, Grip.OneHanded, Grip.CompanionPistol, false)]
    [TestCase(Requirement.OneHandedWithOffHand, Grip.OneHanded, Grip.Unknown, false)]
    [TestCase(Requirement.OneHanded, Grip.TwoHanded, Grip.Empty, false)]
    [TestCase(Requirement.WeaponAndShield, Grip.OneHanded, Grip.Shield, true)]
    [TestCase(Requirement.WeaponAndShield, Grip.OneHanded, Grip.OneHanded, false)]
    [TestCase(Requirement.WeaponAndShield, Grip.OneHanded, Grip.Empty, false)]
    [TestCase(Requirement.TwoHanded, Grip.TwoHanded, Grip.Empty, true)]
    [TestCase(Requirement.TwoHanded, Grip.Polearm, Grip.Empty, false)]
    [TestCase(Requirement.TwoHanded, Grip.OneHanded, Grip.OneHanded, false)]
    [TestCase(Requirement.TwoHanded, Grip.TwoHanded, Grip.Shield, false)]
    [TestCase(Requirement.Polearm, Grip.Polearm, Grip.Empty, true)]
    [TestCase(Requirement.Polearm, Grip.TwoHanded, Grip.Empty, false)]
    [TestCase(Requirement.Polearm, Grip.OneHanded, Grip.Empty, false)]
    [TestCase(Requirement.Polearm, Grip.Polearm, Grip.OneHanded, false)]
    [TestCase(Requirement.DualWield, Grip.OneHanded, Grip.OneHanded, true)]
    [TestCase(Requirement.DualWield, Grip.Polearm, Grip.Empty, false)]
    [TestCase(Requirement.Unarmed, Grip.Unarmed, Grip.Unarmed, true)]
    [TestCase(Requirement.Unarmed, Grip.Unarmed, Grip.Empty, true)]
    [TestCase(Requirement.Unarmed, Grip.Empty, Grip.Empty, true)]
    [TestCase(Requirement.Unarmed, Grip.Unarmed, Grip.OneHanded, false)]
    [TestCase(Requirement.Unarmed, Grip.Unarmed, Grip.Shield, false)]
    [TestCase(Requirement.Pistol, Grip.Pistol, Grip.Empty, true)]
    [TestCase(Requirement.Pistol, Grip.Pistol, Grip.Shield, false)]
    [TestCase(Requirement.Pistol, Grip.Rifle, Grip.Empty, false)]
    [TestCase(Requirement.PistolWithOffHand, Grip.Pistol, Grip.Empty, true)]
    [TestCase(Requirement.PistolWithOffHand, Grip.Pistol, Grip.Shield, true)]
    [TestCase(Requirement.PistolWithOffHand, Grip.Pistol, Grip.CompanionPistol, true)]
    [TestCase(Requirement.PistolWithOffHand, Grip.Pistol, Grip.OneHanded, false)]
    [TestCase(Requirement.PistolWithOffHand, Grip.Pistol, Grip.Unknown, false)]
    [TestCase(Requirement.PistolWithOffHand, Grip.Rifle, Grip.Empty, false)]
    [TestCase(Requirement.PistolWithOffHand, Grip.Empty, Grip.CompanionPistol, false)]
    [TestCase(Requirement.Rifle, Grip.Rifle, Grip.Empty, true)]
    [TestCase(Requirement.Rifle, Grip.Pistol, Grip.Empty, false)]
    [TestCase(Requirement.Throwing, Grip.Throwing, Grip.Empty, true)]
    [TestCase(Requirement.Throwing, Grip.Throwing, Grip.Shield, false)]
    [TestCase(Requirement.Throwing, Grip.OneHanded, Grip.Empty, false)]
    [TestCase(Requirement.OneHanded, Grip.Unknown, Grip.Empty, false)]
    [TestCase(Requirement.Unrestricted, Grip.Unknown, Grip.Unknown, true)]
    public void AuthoredMotionRequiresTheCorrectGripAndOffHand(Requirement requirement, Grip mainHand, Grip offHand, bool expected) =>
        AbilityAnimationEquipment.IsCompatible(requirement, mainHand, offHand).Should().Be(expected);

    [TestCase(BaseItem.Lightsaber, Grip.OneHanded, Grip.Empty, true)]
    [TestCase(BaseItem.Electroblade, Grip.OneHanded, Grip.Empty, true)]
    [TestCase(BaseItem.BastardSword, Grip.OneHanded, Grip.Empty, true)]
    [TestCase(BaseItem.BattleAxe, Grip.OneHanded, Grip.Empty, true)]
    [TestCase(BaseItem.Katana, Grip.OneHanded, Grip.Empty, true)]
    [TestCase(BaseItem.Longsword, Grip.OneHanded, Grip.Empty, true)]
    [TestCase(BaseItem.Scimitar, Grip.OneHanded, Grip.Empty, true)]
    [TestCase(BaseItem.GreatSword, Grip.TwoHanded, Grip.Empty, true)]
    [TestCase(BaseItem.Longsword, Grip.TwoHanded, Grip.Empty, true)]
    [TestCase(BaseItem.Lightsaber, Grip.OneHanded, Grip.Shield, false)]
    [TestCase(BaseItem.Electroblade, Grip.OneHanded, Grip.CompanionPistol, false)]
    [TestCase(BaseItem.Longsword, Grip.OneHanded, Grip.OneHanded, false)]
    [TestCase(BaseItem.GreatSword, Grip.TwoHanded, Grip.Shield, false)]
    [TestCase(BaseItem.Longsword, Grip.Unknown, Grip.Empty, false)]
    [TestCase(BaseItem.Dagger, Grip.OneHanded, Grip.Empty, false)]
    [TestCase(BaseItem.LightMace, Grip.OneHanded, Grip.Empty, false)]
    [TestCase(BaseItem.WarHammer, Grip.OneHanded, Grip.Empty, false)]
    [TestCase(BaseItem.Saberstaff, Grip.Polearm, Grip.Empty, false)]
    [TestCase(BaseItem.Pistol, Grip.Pistol, Grip.Empty, false)]
    [TestCase(BaseItem.Invalid, Grip.Empty, Grip.Empty, false)]
    public void HeavyBladeMotionsKeepAnEmptyOffHandAndOnlyAddEligibleOneHandedBlades(
        BaseItem weapon, Grip mainHand, Grip offHand, bool expected) =>
        AbilityAnimationEquipment.IsCompatible(Requirement.HeavyBladeWithFreeOffHand, mainHand, offHand, weapon)
            .Should().Be(expected);

    [Test]
    public void GenericTwoHandedMotionStillRejectsASingleLightsaber() =>
        AbilityAnimationEquipment.IsCompatible(Requirement.TwoHanded, Grip.OneHanded, Grip.Empty, BaseItem.Lightsaber)
            .Should().BeFalse();

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    public void PowerGlovePairRetainsEveryAuthoredUnarmedClip(int creatureSize)
    {
        var rows = Test2daHelper.Read2da(new FileInfo(Path.Combine(RepositoryRoot(), "SWLOR_Haks/sw_2da/baseitems.2da")));
        Grip ReadGrip(BaseItem item)
        {
            var row = rows[(int)item];
            int? Read(string column) => int.TryParse(row[column], out var value) ? value : null;
            return AbilityAnimationEquipment.ResolveGrip(item, Read("WeaponWield"), Read("WeaponSize"), Read("WeaponType"), creatureSize);
        }

        var mainHand = ReadGrip(BaseItem.PowerGlove);
        var offHand = ReadGrip(BaseItem.CompanionPowerGlove);
        var entries = ActiveAbilityAnimationCatalog.Entries.Where(entry => entry.Category == "Unarmed").ToArray();
        var abilities = typeof(IAbilityListDefinition).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(IAbilityListDefinition).IsAssignableFrom(type) &&
                type.Namespace == "SWLOR.Game.Server.Feature.AbilityDefinition.Unarmed")
            .SelectMany(type => ((IAbilityListDefinition)Activator.CreateInstance(type)!).BuildAbilities())
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        AbilityAnimationBinding.Apply(abilities, entries);

        entries.Should().NotBeEmpty();
        foreach (var entry in entries)
        foreach (var feat in entry.Feats)
        {
            var ability = abilities[feat];
            var compatible = AbilityAnimationEquipment.IsCompatible(ability.AnimationEquipmentRequirement, mainHand, offHand);
            compatible.Should().BeTrue($"{feat} must accept the real glove and its nonweapon cosmetic companion");
            var clip = ability.UsesAuthoredImpactAnimation
                ? AbilityAnimationBinding.ImpactClip(ability, true, compatible)
                : AbilityAnimationBinding.ActivationClip(ability, true, 0f, compatible);
            clip.Should().BeSameAs(entry.Clip, feat.ToString());
        }
    }

    [Test]
    public void ManifestAndCatalogExplicitlyAgreeOnEveryEquipmentRequirement()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "design/animations/active-abilities.json")));
        var manifest = document.RootElement.EnumerateArray().ToDictionary(row => row.GetProperty("Id").GetString()!);
        ActiveAbilityAnimationCatalog.Entries.Select(entry => entry.Id).Should().BeEquivalentTo(manifest.Keys);
        var weaponCategories = new[] { "Heavy Vibroblade", "Vibroblade", "Vibroknife", "Lightsaber", "Spear", "Staff",
            "Saberstaff", "Twin Blade", "Katar", "Pistol", "Rifle", "Throwing" };
        foreach (var entry in ActiveAbilityAnimationCatalog.Entries)
        {
            var declared = manifest[entry.Id].GetProperty("EquipmentRequirement").GetString();
            Enum.GetNames<Requirement>().Should().Contain(declared);
            entry.EquipmentRequirement.ToString().Should().Be(declared, entry.Id);
            if (weaponCategories.Contains(entry.Category))
                entry.EquipmentRequirement.Should().NotBe(Requirement.Unrestricted, entry.Id);
        }
    }

    [Test]
    public void AuthoredWeaponFamiliesAndShieldRecipesHaveTheCorrespondingRequirements()
    {
        var catalog = ActiveAbilityAnimationCatalog.Entries.ToDictionary(entry => entry.Id);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "design/animations"), "choreographies.json", SearchOption.AllDirectories))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var motion in document.RootElement.EnumerateArray())
            {
                var id = motion.GetProperty("Id").GetString()!;
                var sources = motion.GetProperty("Beats").EnumerateArray().Select(beat => beat.GetProperty("SourceAnimation").GetString()).ToArray();
                var expected = sources.Contains("plreadyr") ? Requirement.Polearm :
                    sources.Any(source => source!.StartsWith("2h")) ? Requirement.TwoHanded :
                    sources.Contains("1hreadyr") ? Requirement.OneHanded : (Requirement?)null;
                if (expected == Requirement.OneHanded)
                    catalog[id].EquipmentRequirement.Should().BeOneOf(Requirement.OneHanded, Requirement.OneHandedWithOffHand);
                else if (expected.HasValue)
                    catalog[id].EquipmentRequirement.Should().Be(
                        expected == Requirement.TwoHanded && catalog[id].Category == "Heavy Vibroblade"
                            ? Requirement.HeavyBladeWithFreeOffHand : expected.Value, id);
            }
        }
        using var recipe = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "design/animations/vibroblade/recipe.json")));
        foreach (var motion in recipe.RootElement.GetProperty("motions").EnumerateArray())
        {
            var requirement = catalog[motion.GetProperty("id").GetString()!].EquipmentRequirement;
            if (motion.GetProperty("shield").GetBoolean()) requirement.Should().Be(Requirement.WeaponAndShield);
            else requirement.Should().BeOneOf(Requirement.OneHanded, Requirement.OneHandedWithOffHand);
        }
    }

    [Test]
    public void SupportedOffHandsRetainTheBoundCustomAnimationForEveryAbilityRank()
    {
        var abilities = typeof(IAbilityListDefinition).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(IAbilityListDefinition).IsAssignableFrom(type))
            .SelectMany(type => ((IAbilityListDefinition)Activator.CreateInstance(type)!).BuildAbilities())
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        AbilityAnimationBinding.Apply(abilities, ActiveAbilityAnimationCatalog.Entries);

        var expanded = ActiveAbilityAnimationCatalog.Entries.Where(entry => entry.EquipmentRequirement is
            Requirement.OneHandedWithOffHand or Requirement.PistolWithOffHand).ToArray();
        expanded.Should().NotBeEmpty();
        foreach (var entry in expanded)
        {
            var mainHand = entry.EquipmentRequirement == Requirement.OneHandedWithOffHand ? Grip.OneHanded : Grip.Pistol;
            var secondWeapon = mainHand == Grip.OneHanded ? Grip.OneHanded : Grip.CompanionPistol;
            foreach (var offHand in new[] { Grip.Empty, secondWeapon, Grip.Shield })
            foreach (var feat in entry.Feats)
            {
                var ability = abilities[feat];
                var compatible = AbilityAnimationEquipment.IsCompatible(ability.AnimationEquipmentRequirement, mainHand, offHand);
                compatible.Should().BeTrue($"{feat} supports {mainHand}/{offHand}");
                var selected = ability.UsesAuthoredImpactAnimation
                    ? AbilityAnimationBinding.ImpactClip(ability, true, compatible)
                    : ability.ActivationType == AbilityActivationType.Weapon
                        ? AbilityAnimationBinding.QueuedClip(ability, true, compatible)
                        : AbilityAnimationBinding.ActivationClip(ability, true, equipmentCompatible: compatible);
                selected.Should().BeSameAs(entry.Clip, $"{feat} retains its custom motion with {offHand}");
            }
        }
    }

    [TestCase("ImbuementStance")]
    [TestCase("AssassinsStance")]
    [TestCase("GamblerStance")]
    [TestCase("DeadMansHand")]
    public void FreeHandWeaponPreparationKeepsItsEmptyOffHandRequirement(string id)
    {
        var entry = ActiveAbilityAnimationCatalog.Entries.Single(entry => entry.Id == id);
        var mainHand = entry.Category == "Pistol" ? Grip.Pistol : Grip.OneHanded;
        var secondWeapon = mainHand == Grip.Pistol ? Grip.CompanionPistol : Grip.OneHanded;
        AbilityAnimationEquipment.IsCompatible(entry.EquipmentRequirement, mainHand, Grip.Empty).Should().BeTrue();
        AbilityAnimationEquipment.IsCompatible(entry.EquipmentRequirement, mainHand, secondWeapon).Should().BeFalse();
        AbilityAnimationEquipment.IsCompatible(entry.EquipmentRequirement, mainHand, Grip.Shield).Should().BeFalse();
    }

    [Test]
    public void IncompatibleEquipmentCannotPlayAnyRestrictedAbilityRankAndDoesNotChangeGameplay()
    {
        var allAbilities = typeof(IAbilityListDefinition).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(IAbilityListDefinition).IsAssignableFrom(type))
            .SelectMany(type => ((IAbilityListDefinition)Activator.CreateInstance(type)!).BuildAbilities())
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (var entry in ActiveAbilityAnimationCatalog.Entries.Where(entry => entry.EquipmentRequirement != Requirement.Unrestricted))
        {
            var abilities = entry.Feats.ToDictionary(feat => feat, feat => allAbilities[feat]);
            var original = abilities.ToDictionary(pair => pair.Key, pair =>
                (pair.Value.ActivationAction, pair.Value.ImpactAction, pair.Value.ActivationDelay, pair.Value.ActivationType,
                    pair.Value.ImpactDelay, pair.Value.IsChanneled));
            AbilityAnimationBinding.Apply(abilities, new[] { entry });
            AbilityAnimationBinding.Apply(abilities, new[] { entry });
            foreach (var (feat, ability) in abilities)
            {
                ability.AnimationEquipmentRequirement.Should().Be(entry.EquipmentRequirement);
                var compatible = AbilityAnimationEquipment.IsCompatible(ability.AnimationEquipmentRequirement, Grip.Unknown, Grip.Unknown);
                compatible.Should().BeFalse();
                AbilityAnimationBinding.ActivationClip(ability, true, 0, compatible).Should().BeNull(entry.Id);
                AbilityAnimationBinding.ImpactClip(ability, true, compatible).Should().BeNull(entry.Id);
                AbilityAnimationBinding.QueuedClip(ability, true, compatible).Should().BeNull(entry.Id);
                if (ability.AuthoredAnimation != null)
                    AbilityAnimationBinding.ActivationType(ability, true, 0, compatible).Should().Be(
                        !ability.HasGeneratedAnimationBinding ? Animation.Invalid
                        : ability.UsesImmediateAuthoredAnimation && ability.NativeAnimationType == Animation.Invalid ? Animation.CastOutAnimation
                        : ability.NativeAnimationType, entry.Id);
                (ability.ActivationAction, ability.ImpactAction, ability.ActivationDelay, ability.ActivationType,
                    ability.ImpactDelay, ability.IsChanneled).Should().Be(original[feat]);
                ability.PreviewAnimation.Should().BeSameAs(entry.Clip);
                AbilityAnimationBinding.ActivationClip(ability, true, equipmentCompatible: true).Should().BeSameAs(ability.AuthoredAnimation);
                AbilityAnimationBinding.ImpactClip(ability, true, true).Should().BeSameAs(ability.AuthoredImpactAnimation);
                AbilityAnimationBinding.QueuedClip(ability, true, true).Should().BeSameAs(ability.QueuedAttackAnimation);
            }
        }
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "design/animations/active-abilities.json"))) return directory.FullName;
        throw new DirectoryNotFoundException("Could not locate the animation manifest.");
    }
}
