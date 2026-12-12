using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Feature.AppearanceDefinition.AppearancePreview;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.Game.Server.Feature.AppearanceDefinition.RacialAppearance;
using SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.AstromechService;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Service;

public class AstromechSpeciesTests
{
    private static readonly SkillType[] HumanoidOnlySkills =
    {
        SkillType.Force, SkillType.Armor, SkillType.FirstAid, SkillType.BeastMastery, SkillType.Vibroblade,
        SkillType.Vibroknife, SkillType.Lightsaber, SkillType.HeavyVibroblade, SkillType.Spear, SkillType.TwinBlade,
        SkillType.Saberstaff, SkillType.Katar, SkillType.Staff, SkillType.Pistol, SkillType.Rifle, SkillType.Throwing,
        SkillType.Mimicry, SkillType.Unarmed, SkillType.TwinPistol, SkillType.Performance
    };

    private static readonly SkillType[] SharedSkills =
    {
        SkillType.Piloting, SkillType.Engineering, SkillType.Smithery, SkillType.Fabrication, SkillType.Gathering,
        SkillType.Agriculture, SkillType.Espionage, SkillType.Devices, SkillType.Leadership, SkillType.Basic,
        SkillType.Droidspeak
    };

    private static SkillAttribute Details(SkillType skill) => skill.GetAttribute<SkillType, SkillAttribute>();

    private static Player MaxedAstromech()
    {
        var player = new Player { BodyFrame = BodyFrame.Astromech, CharacterType = CharacterType.Standard };
        foreach (var skill in Enum.GetValues<SkillType>())
            player.Skills[skill] = new PlayerSkill { Rank = 50 };
        return player;
    }

    [Test]
    public void OnlyTheAstromechHasTheAstromechBodyFrame()
    {
        Race.GetBodyFrame(RacialType.Astromech).Should().Be(BodyFrame.Astromech);
        foreach (var race in Enum.GetValues<RacialType>().Where(race => race != RacialType.Astromech))
            Race.GetBodyFrame(race).Should().Be(BodyFrame.Humanoid, $"{race} has the humanoid body");
    }

    [Test]
    public void ExistingCharactersDefaultToTheHumanoidFrame()
    {
        // Saved records carry no BodyFrame value, so the default must be the body every existing character has.
        new Player().BodyFrame.Should().Be(BodyFrame.Humanoid);
        ((int)BodyFrame.Humanoid).Should().Be(0);
    }

    [Test]
    public void MachinesAreBothDroidSpeciesAndTheMachineCreatureTypes()
    {
        Race.IsMechanical(RacialType.Droid).Should().BeTrue();
        Race.IsMechanical(RacialType.Astromech).Should().BeTrue();
        Race.IsMechanical(RacialType.Robot).Should().BeTrue();
        Race.IsMechanical(RacialType.Construct).Should().BeTrue();
        Race.IsMechanical(RacialType.Human).Should().BeFalse();
        Race.IsMechanical(RacialType.Wookiee).Should().BeFalse();
    }

    [Test]
    public void SkillsThatNeedAHumanoidBodyAreClosedToAstromechs()
    {
        var closed = Enum.GetValues<SkillType>()
            .Where(skill => skill != SkillType.Invalid)
            .Where(skill => Details(skill).BodyFrameRestriction == BodyFrameRestriction.HumanoidOnly);

        closed.Should().BeEquivalentTo(HumanoidOnlySkills);
        foreach (var skill in HumanoidOnlySkills)
        {
            Details(skill).IsAvailableTo(CharacterType.Standard, BodyFrame.Astromech).Should().BeFalse($"{skill} is closed");
            Details(skill).BodyFrameRestriction.Allows(BodyFrame.Humanoid).Should().BeTrue($"{skill} stays open to humanoids");
        }
    }

    [Test]
    public void SharedSkillsStayOpenToAstromechs()
    {
        foreach (var skill in SharedSkills)
            Details(skill).IsAvailableTo(CharacterType.Standard, BodyFrame.Astromech).Should().BeTrue($"{skill} is shared");
    }

    [Test]
    public void AStandardHumanoidKeepsTheSkillsItHadBeforeBodyFrames()
    {
        foreach (var skill in Enum.GetValues<SkillType>().Where(skill => skill != SkillType.Invalid))
        {
            if (Details(skill).BodyFrameRestriction == BodyFrameRestriction.AstromechOnly)
            {
                Details(skill).IsAvailableTo(CharacterType.Standard, BodyFrame.Humanoid)
                    .Should().BeFalse($"{skill} belongs to astromechs");
                continue;
            }

            Details(skill).IsAvailableTo(CharacterType.Standard, BodyFrame.Humanoid)
                .Should().Be(Details(skill).IsAvailableToCharacterType(CharacterType.Standard), $"{skill} is unchanged");
        }
    }

    [Test]
    public void APerkBehindAClosedSkillCannotBeBoughtAtAnyRank()
    {
        var astromech = MaxedAstromech();

        new PerkRequirementSkill(SkillType.Pistol, 0).CheckRequirements(astromech, null)
            .Should().Contain("cannot be trained by your species");
        new PerkRequirementSkill(SkillType.Piloting, 50).CheckRequirements(astromech, null).Should().BeEmpty();

        var humanoid = MaxedAstromech();
        humanoid.BodyFrame = BodyFrame.Humanoid;
        new PerkRequirementSkill(SkillType.Pistol, 50).CheckRequirements(humanoid, null).Should().BeEmpty();
    }

    [Test]
    public void NoPerkOfAHumanoidOnlyLineIsOpenToAnAstromech()
    {
        using var perks = new DroidPerkCacheScope();
        var astromech = MaxedAstromech();
        var closedNames = HumanoidOnlySkills.Select(skill => Details(skill).Name).ToArray();
        var open = new List<string>();

        foreach (var (perk, detail) in Perk.GetAllPerks().Where(entry => entry.Value.GroupType == PerkGroupType.Player))
        {
            var category = detail.Category.GetAttribute<PerkCategoryType, PerkCategoryAttribute>().Name;
            var family = category.Split(" - ")[0];
            // A requirement the astromech's own equivalent skill can meet (Chassis for Armor) does not close a perk.
            var gatedBySkill = detail.PerkLevels.Values.SelectMany(level => level.Requirements)
                .OfType<PerkRequirementSkill>()
                .Any(requirement => HumanoidOnlySkills.Contains(requirement.Type) &&
                                    !(requirement.AcceptsFrameEquivalent &&
                                      SkillBodyFrames.GetFrameEquivalent(requirement.Type, BodyFrame.Astromech) != requirement.Type));
            if (!closedNames.Contains(family) && !gatedBySkill)
                continue;

            var firstLevel = detail.PerkLevels.OrderBy(level => level.Key).First().Value;
            if (firstLevel.Requirements.All(requirement =>
                    string.IsNullOrWhiteSpace(requirement.CheckRequirements(astromech, null))))
            {
                open.Add($"{perk} ({category})");
            }
        }

        string.Join(", ", open).Should().BeEmpty("an astromech with every rank must still be refused each humanoid-only perk");
    }

    [Test]
    public void ChassisStandsInForArmorOnAnAstromech()
    {
        Details(SkillType.Chassis).BodyFrameRestriction.Should().Be(BodyFrameRestriction.AstromechOnly);
        Details(SkillType.Chassis).ContributesToSkillCap.Should().BeTrue();
        Details(SkillType.Chassis).CombatPointCategory.Should().Be(Details(SkillType.Armor).CombatPointCategory);
        Details(SkillType.Chassis).MaxRank.Should().Be(Details(SkillType.Armor).MaxRank);

        SkillBodyFrames.GetDefenseSkill(BodyFrame.Humanoid).Should().Be(SkillType.Armor);
        SkillBodyFrames.GetDefenseSkill(BodyFrame.Astromech).Should().Be(SkillType.Chassis);
        SkillBodyFrames.GetFrameEquivalent(SkillType.Armor, BodyFrame.Humanoid).Should().Be(SkillType.Armor);
        SkillBodyFrames.GetFrameEquivalent(SkillType.Pistol, BodyFrame.Astromech).Should().Be(SkillType.Pistol);
    }

    [Test]
    public void ArmorPerksOpenToChassisRankExceptTheOnesThatNeedHands()
    {
        using var perks = new DroidPerkCacheScope();
        var astromech = MaxedAstromech();
        astromech.Skills[SkillType.Chassis] = new PlayerSkill { Rank = 4 };
        astromech.Skills[SkillType.Armor] = new PlayerSkill { Rank = 50 };

        string FirstLevel(PerkType perk) => string.Join("|", Perk.GetAllPerks()[perk].PerkLevels
            .OrderBy(level => level.Key).First().Value.Requirements
            .Select(requirement => requirement.CheckRequirements(astromech, null))
            .Where(error => !string.IsNullOrWhiteSpace(error)));

        // Armor rank on the record is ignored: the astromech's Chassis rank is what counts.
        FirstLevel(PerkType.Alertness).Should().Contain("rank is 4");
        astromech.Skills[SkillType.Chassis].Rank = 50;
        foreach (var perk in new[] { PerkType.Provoke, PerkType.Alertness, PerkType.TreasureHunter, PerkType.CreditFinder })
            FirstLevel(perk).Should().BeEmpty($"{perk} asks for Armor rank, which Chassis rank meets");
        foreach (var perk in new[] { PerkType.DualWield, PerkType.Doublehand })
            FirstLevel(perk).Should().Contain("cannot be trained by your species", $"{perk} needs hands");

        var humanoid = MaxedAstromech();
        humanoid.BodyFrame = BodyFrame.Humanoid;
        humanoid.Skills[SkillType.Chassis] = new PlayerSkill { Rank = 0 };
        Perk.GetAllPerks()[PerkType.Doublehand].PerkLevels.Values
            .SelectMany(level => level.Requirements)
            .Select(requirement => requirement.CheckRequirements(humanoid, null))
            .Should().OnlyContain(error => string.IsNullOrWhiteSpace(error));
    }

    [Test]
    public void ThePerkListOffersAnAstromechOnlyPerksItCanTake()
    {
        using var perks = new DroidPerkCacheScope();
        var astromech = MaxedAstromech();
        var humanoid = MaxedAstromech();
        humanoid.BodyFrame = BodyFrame.Humanoid;
        var hiddenFromSharedLines = new List<PerkType>();

        foreach (var (perk, detail) in Perk.GetAllPerks().Where(entry => entry.Value.GroupType == PerkGroupType.Player))
        {
            var firstLevel = detail.PerkLevels.OrderBy(level => level.Key).First().Value;
            var skillRefusals = firstLevel.Requirements.OfType<PerkRequirementSkill>()
                .Select(requirement => requirement.CheckRequirements(astromech, null))
                .Where(error => !string.IsNullOrWhiteSpace(error))
                .ToList();
            var category = detail.Category.GetAttribute<PerkCategoryType, PerkCategoryAttribute>();
            var lineOpen = category.BodyFrameRestriction.Allows(BodyFrame.Astromech);

            // Listed exactly when a maxed astromech's skills meet the first rank of a line its body may use.
            PerkBodyFrames.IsOpenTo(detail, BodyFrame.Astromech).Should().Be(lineOpen && skillRefusals.Count == 0,
                $"{perk} is listed for an astromech only if it can be bought");
            if (lineOpen && skillRefusals.Count > 0)
                hiddenFromSharedLines.Add(perk);

            // Nothing a humanoid could take before is taken off its list.
            PerkBodyFrames.IsOpenTo(detail, BodyFrame.Humanoid).Should().Be(
                category.BodyFrameRestriction.Allows(BodyFrame.Humanoid),
                $"{perk} stays listed for a humanoid wherever its line is");
        }

        hiddenFromSharedLines.Should().BeEquivalentTo(new[] { PerkType.DualWield, PerkType.Doublehand },
            "the hand perks are the only shared-line perks an astromech can never take");
        PerkBodyFrames.IsOpenTo(Perk.GetAllPerks()[PerkType.Provoke], BodyFrame.Astromech).Should().BeTrue(
            "General perks that Chassis rank opens stay listed");
    }

    [Test]
    public void AnAstromechBuysTheGeneralPerksWithChassisAndIsToldSo()
    {
        using var perks = new DroidPerkCacheScope();
        var skills = (Dictionary<SkillType, SkillAttribute>)typeof(Skill)
            .GetField("_allSkills", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var originalSkills = new Dictionary<SkillType, SkillAttribute>(skills);
        foreach (var skill in Enum.GetValues<SkillType>())
            skills[skill] = skill.GetAttribute<SkillType, SkillAttribute>();
        try
        {
            // An astromech that has trained Chassis and nothing else.
            var astromech = new Player { BodyFrame = BodyFrame.Astromech, CharacterType = CharacterType.Standard };
            astromech.Skills[SkillType.Chassis] = new PlayerSkill { Rank = 50 };

            var general = Perk.GetAllPerks()
                .Where(entry => entry.Value.Category == PerkCategoryType.General &&
                                PerkBodyFrames.IsOpenTo(entry.Value, BodyFrame.Astromech))
                .ToDictionary(entry => entry.Key, entry => entry.Value);
            general.Keys.Should().BeEquivalentTo(new[]
            {
                PerkType.Provoke, PerkType.Alertness, PerkType.TreasureHunter, PerkType.CreditFinder
            }, "every General perk but the hand perks is open to a droid");

            foreach (var (perk, detail) in general)
            foreach (var (level, perkLevel) in detail.PerkLevels)
            foreach (IPerkRequirement requirement in perkLevel.Requirements.OfType<PerkRequirementSkill>())
            {
                var rank = ((PerkRequirementSkill)requirement).RequiredRank;
                requirement.CheckRequirements(astromech, null).Should().BeEmpty(
                    $"Chassis rank alone opens {perk} rank {level}");
                requirement.GetRequirementText(BodyFrame.Astromech).Should().Be($"Chassis rank {rank}",
                    $"the Perks window names the skill an astromech trains for {perk} rank {level}");
                requirement.GetRequirementText(BodyFrame.Humanoid).Should().Be($"Armor rank {rank}");
                requirement.RequirementText.Should().Be($"Armor rank {rank}");
            }
        }
        finally
        {
            skills.Clear();
            foreach (var (skill, detail) in originalSkills)
                skills[skill] = detail;
        }
    }

    private static Func<IPerkRequirement, bool> Meets(Player player) =>
        requirement => string.IsNullOrWhiteSpace(requirement.CheckRequirements(player, null));

    [Test]
    public void ChassisDecayRefundsTheGeneralPerkLevelsAnAstromechNoLongerMeets()
    {
        using var perks = new DroidPerkCacheScope();

        // Chassis stands for Armor in every General perk an astromech can own, so its decay re-checks them all.
        var checkedOnChassisDecay = Perk.GetPerksWithRequirementMetBy(SkillType.Chassis);
        checkedOnChassisDecay.Should().Contain(new[]
        {
            PerkType.Provoke, PerkType.Alertness, PerkType.TreasureHunter, PerkType.CreditFinder
        });
        checkedOnChassisDecay.Should().NotContain(new[] { PerkType.DualWield, PerkType.Doublehand },
            "the hand perks read Armor on every body and never open to an astromech");

        var alertness = Perk.GetPerkDetails(PerkType.Alertness);

        // Chassis fell from 25 to 24: rank 2 (Chassis 25) goes, rank 1 (Chassis 5) stays.
        var astromech = new Player { BodyFrame = BodyFrame.Astromech, CharacterType = CharacterType.Standard };
        astromech.Skills[SkillType.Chassis] = new PlayerSkill { Rank = 24 };
        astromech.Perks[PerkType.Alertness] = 2;
        Perk.RefundUnmetPerkLevels(astromech, PerkType.Alertness, Meets(astromech)).Should().Equal(2);
        astromech.Perks[PerkType.Alertness].Should().Be(1);
        astromech.UnallocatedSP.Should().Be(alertness.PerkLevels[2].Price);

        // Chassis fell from 5 to 4: the last rank goes and its SP comes back.
        astromech.Skills[SkillType.Chassis].Rank = 4;
        Perk.RefundUnmetPerkLevels(astromech, PerkType.Alertness, Meets(astromech)).Should().Equal(1);
        astromech.Perks[PerkType.Alertness].Should().Be(0);
        astromech.UnallocatedSP.Should().Be(alertness.PerkLevels[2].Price + alertness.PerkLevels[1].Price);

        // A rank that still meets every level keeps the perk.
        var kept = new Player { BodyFrame = BodyFrame.Astromech, CharacterType = CharacterType.Standard };
        kept.Skills[SkillType.Chassis] = new PlayerSkill { Rank = 5 };
        kept.Perks[PerkType.Alertness] = 1;
        Perk.RefundUnmetPerkLevels(kept, PerkType.Alertness, Meets(kept)).Should().BeEmpty();
        kept.Perks[PerkType.Alertness].Should().Be(1);
        kept.UnallocatedSP.Should().Be(0);
    }

    [Test]
    public void ArmorDecayStillRefundsAHumanoidsGeneralPerkLevels()
    {
        using var perks = new DroidPerkCacheScope();

        Perk.GetPerksWithRequirementMetBy(SkillType.Armor).Should().Contain(new[]
        {
            PerkType.Provoke, PerkType.Alertness, PerkType.TreasureHunter, PerkType.CreditFinder,
            PerkType.DualWield, PerkType.Doublehand
        });

        var humanoid = new Player { CharacterType = CharacterType.Standard };
        humanoid.Skills[SkillType.Armor] = new PlayerSkill { Rank = 4 };
        humanoid.Skills[SkillType.Chassis] = new PlayerSkill { Rank = 0 };
        humanoid.Perks[PerkType.Alertness] = 1;
        Perk.RefundUnmetPerkLevels(humanoid, PerkType.Alertness, Meets(humanoid)).Should().Equal(1);
        humanoid.Perks[PerkType.Alertness].Should().Be(0);
        humanoid.UnallocatedSP.Should().Be(Perk.GetPerkDetails(PerkType.Alertness).PerkLevels[1].Price);
    }

    [Test]
    public void ArmamentsDecayRefundsTheArmamentsPerkLevelsAnAstromechNoLongerMeets()
    {
        using var perks = new DroidPerkCacheScope();

        // Armaments perks ask for Armaments itself. Staff and Rifle perks stay humanoid-only (an astromech
        // never owns one), so Armaments decay has nothing of theirs to re-check.
        var armamentsPerks = Perk.GetPerksWithRequirementMetBy(SkillType.Armaments);
        armamentsPerks.Should().NotBeEmpty();
        foreach (var perk in Perk.GetPerksWithRequirementMetBy(SkillType.Staff)
                     .Concat(Perk.GetPerksWithRequirementMetBy(SkillType.Rifle)))
            PerkBodyFrames.IsOpenTo(Perk.GetPerkDetails(perk), BodyFrame.Astromech)
                .Should().BeFalse($"{perk} needs a humanoid body, so Armaments never stands for its skill");

        var (perkType, detail) = armamentsPerks
            .Select(perk => (perk, Perk.GetPerkDetails(perk)))
            .First(entry => entry.Item2.PerkLevels[1].Requirements.OfType<PerkRequirementSkill>()
                .Any(requirement => requirement.Type == SkillType.Armaments && requirement.RequiredRank > 0));
        var rank = detail.PerkLevels[1].Requirements.OfType<PerkRequirementSkill>()
            .Single(requirement => requirement.Type == SkillType.Armaments).RequiredRank;

        var astromech = new Player { BodyFrame = BodyFrame.Astromech, CharacterType = CharacterType.Standard };
        astromech.Skills[SkillType.Armaments] = new PlayerSkill { Rank = rank - 1 };
        astromech.Perks[perkType] = 1;
        Perk.RefundUnmetPerkLevels(astromech, perkType, Meets(astromech)).Should().Equal(1);
        astromech.Perks[perkType].Should().Be(0);
        astromech.UnallocatedSP.Should().Be(detail.PerkLevels[1].Price);
    }

    [Test]
    public void AstromechsSpeakOnlyDroidspeakAndWookieesOnlyShyriiwook()
    {
        Language.GetOnlySpokenLanguage(RacialType.Astromech).Should().Be(SkillType.Droidspeak);
        Language.GetOnlySpokenLanguage(RacialType.Wookiee).Should().Be(SkillType.Shyriiwook);
        Language.GetOnlySpokenLanguage(RacialType.Droid).Should().Be(SkillType.Invalid);
        Language.GetOnlySpokenLanguage(RacialType.Human).Should().Be(SkillType.Invalid);
        Language.GetOnlySpokenLanguageMessage(RacialType.Astromech).Should().Contain("Droidspeak");
        Language.GetOnlySpokenLanguageMessage(RacialType.Wookiee).Should().Be("Wookiees can only speak Shyriiwook.");
    }

    [Test]
    public void AnAstromechPlayerEquipsOnlyAstromechModules()
    {
        var none = Array.Empty<RacialType>();
        var astromechOnly = new[] { RacialType.Astromech };
        var droidOnly = new[] { RacialType.Droid };

        Item.GetRacialEquipError(RacialType.Astromech, true, BaseItem.Armor, none).Should().NotBeEmpty();
        Item.GetRacialEquipError(RacialType.Astromech, true, BaseItem.Pistol, none).Should().NotBeEmpty();
        // A fishing rod is the one ordinary item an astromech holds: Agriculture is open to it.
        Item.GetRacialEquipError(RacialType.Astromech, true, Item.FishingRodBaseItem, none).Should().BeEmpty();
        Item.GetRacialEquipError(RacialType.Astromech, true, BaseItem.Armor, droidOnly).Should().NotBeEmpty();
        Item.GetRacialEquipError(RacialType.Astromech, true, BaseItem.Armor, astromechOnly).Should().BeEmpty();
        Item.GetRacialEquipError(RacialType.Astromech, false, BaseItem.Pistol, none)
            .Should().BeEmpty("astromech creatures keep their creature gear");

        Item.GetRacialEquipError(RacialType.Human, true, BaseItem.Armor, astromechOnly)
            .Should().Be("This item may only be equipped by Astromechs.");
        Item.GetRacialEquipError(RacialType.Droid, true, BaseItem.Armor, astromechOnly).Should().NotBeEmpty();
    }

    [Test]
    public void TheDroidEquipRulesAreUnchanged()
    {
        var none = Array.Empty<RacialType>();
        var droidOnly = new[] { RacialType.Droid };

        Item.GetRacialEquipError(RacialType.Human, true, BaseItem.Armor, none).Should().BeEmpty();
        Item.GetRacialEquipError(RacialType.Human, true, BaseItem.Armor, droidOnly)
            .Should().Be("This item may only be equipped by Droids.");
        Item.GetRacialEquipError(RacialType.Droid, true, BaseItem.Armor, droidOnly).Should().BeEmpty();
        Item.GetRacialEquipError(RacialType.Droid, true, BaseItem.Armor, none)
            .Should().Be("Droids may not equip that item.");
        Item.GetRacialEquipError(RacialType.Droid, true, BaseItem.Pistol, none).Should().BeEmpty();
    }

    [Test]
    public void EveryDesignHasADomeABarrelAndTwoLegsInTheHak()
    {
        var haks = Path.Combine(FindRepositoryRoot().FullName, "SWLOR_Haks");
        var definition = new AstromechRacialAppearanceDefinition();
        var designs = Enumerable.Range(1, AstromechBody.DesignCount).ToArray();

        definition.MaleHeads.Should().Equal(designs);
        definition.FemaleHeads.Should().Equal(designs);
        definition.Torsos.Should().Equal(designs);
        definition.RightThigh.Should().Equal(designs);
        definition.LeftThigh.Should().Equal(designs);
        foreach (var absent in new[]
                 {
                     definition.Pelvis, definition.RightBicep, definition.RightForearm, definition.RightHand,
                     definition.RightShin, definition.RightFoot, definition.LeftBicep, definition.LeftForearm,
                     definition.LeftHand, definition.LeftShin, definition.LeftFoot
                 })
        {
            absent.Should().Equal(0);
        }

        var tintModels = Rows(Path.Combine(haks, "sw_2da", "tintmap.2da"))
            .Select(row => row.Length > 1 ? row[1] : string.Empty)
            .ToHashSet();
        var parts = new[]
        {
            ("sw_pt_head", "head"), ("sw_pt_chest", "chest"), ("sw_pt_lthigh", "legl"), ("sw_pt_rthigh", "legr")
        };
        foreach (var gender in new[] { "m", "f" })
        foreach (var design in designs)
        foreach (var (folder, part) in parts)
        {
            var model = $"p{gender}r0_{part}{design:D3}";
            File.Exists(Path.Combine(haks, folder, model + ".mdl")).Should().BeTrue($"{model} is a part the editor offers");
            tintModels.Should().Contain(model, "a part without a tint row cannot be painted");
        }

        foreach (var root in new[] { "pmr0", "pfr0" })
            File.Exists(Path.Combine(haks, "sw_pt_root", root + ".mdl")).Should().BeTrue();
    }

    [Test]
    public void ANewAstromechStartsInTheFirstDesignWithNoHumanoidParts()
    {
        Race.LoadRaces();

        foreach (var gender in new[] { Gender.Male, Gender.Female })
        {
            var appearance = Race.GetDefaultAppearance(RacialType.Astromech, gender);

            appearance.AppearanceType.Should().Be(AppearanceType.Astromech);
            new[] { appearance.HeadId, appearance.TorsoId, appearance.RightThighId, appearance.LeftThighId }
                .Should().OnlyContain(part => part == AstromechBody.DefaultDesign);
            new[]
            {
                appearance.NeckId, appearance.PelvisId, appearance.RightBicepId, appearance.RightForearmId,
                appearance.RightHandId, appearance.RightShinId, appearance.RightFootId, appearance.LeftBicepId,
                appearance.LeftForearmId, appearance.LeftHandId, appearance.LeftShinId, appearance.LeftFootId
            }.Should().OnlyContain(part => part == 0);
        }
    }

    [Test]
    public void WornPlatingIsDrawnAsTheWearersBarrel()
    {
        // Torso 240 has no model on any body; a client that first meets the plating with it draws no barrel.
        for (var design = 1; design <= AstromechBody.DesignCount; design++)
            AstromechBody.GetWornTorso(AstromechBody.PlatingTorso, design).Should().Be(340 + design);

        AstromechBody.GetWornTorso(AstromechBody.PlatingTorso, 0).Should().Be(0, "a barrel that is no design draws as itself");
        AstromechBody.GetWornTorso(0, 3).Should().Be(0);
        AstromechBody.GetWornTorso(3, 5).Should().Be(3, "only the plating number is replaced");
    }

    [Test]
    public void ADomeIsSeatedOnTheBarrelItIsWornWith()
    {
        for (var design = 1; design <= AstromechBody.DesignCount; design++)
            AstromechBody.GetDomeOffset(design, design).Should().Be(0f, "a matched dome and barrel already meet");

        AstromechBody.GetDomeOffset(4, 3).Should().BeApproximately(0.078f, 0.0005f, "a low dome is raised onto a tall barrel");
        AstromechBody.GetDomeOffset(3, 4).Should().BeApproximately(-0.078f, 0.0005f);
        AstromechBody.GetDomeOffset(0, 3).Should().Be(0f);
        AstromechBody.GetDomeOffset(3, 104).Should().Be(0f, "a part that is not a chassis design is left where it is");
    }

    [Test]
    public void TheDomeKeepsItsSize()
    {
        var definition = new AstromechRacialAppearanceDefinition();

        definition.MinimumHeadScale.Should().Be(1f);
        definition.MaximumHeadScale.Should().Be(1f);
        RacialAppearanceRegistry.TryGet(AppearanceType.Astromech, out var registered).Should().BeTrue();
        registered.Should().BeOfType<AstromechRacialAppearanceDefinition>();
    }

    [Test]
    public void ABareChassisIsPaintedOnItsPaintAndEyeLayersOnly()
    {
        foreach (var layer in new[]
                 {
                     TintMapLayerType.Metal1, TintMapLayerType.Metal2, TintMapLayerType.Cloth1, TintMapLayerType.Cloth2,
                     TintMapLayerType.Leather1
                 })
        {
            AstromechBody.TryGetBarePaint(layer, out var colorId).Should().BeTrue();
            colorId.Should().BeInRange(0, TintMapMaterialRegistry.PaletteColorCount - 1);
        }

        AstromechBody.TryGetBarePaint(TintMapLayerType.Skin, out _).Should().BeFalse();
        AstromechBody.TryGetBarePaint(TintMapLayerType.Leather2, out _).Should().BeFalse();
    }

    [Test]
    public void ABareChassisShowsItsLensGlassInTheTrimAndItsLampsInTheAccent()
    {
        // The glass and the lamps looked like the trim and the accent while they shared those dyes.
        AstromechBody.TryGetBarePaint(TintMapLayerType.Metal1, out var glass).Should().BeTrue();
        AstromechBody.TryGetBarePaint(TintMapLayerType.Metal2, out var trim).Should().BeTrue();
        AstromechBody.TryGetBarePaint(TintMapLayerType.Leather1, out var lamps).Should().BeTrue();
        AstromechBody.TryGetBarePaint(TintMapLayerType.Cloth1, out var accent).Should().BeTrue();

        TintMapPaletteColors.GetColor(TintMapLayerType.Metal1, glass).Should().Be(
            TintMapPaletteColors.GetColor(TintMapLayerType.Metal2, trim));
        TintMapPaletteColors.GetColor(TintMapLayerType.Leather1, lamps).Should().Be(
            TintMapPaletteColors.GetColor(TintMapLayerType.Cloth1, accent));
    }

    [Test]
    public void EveryDomeDyesItsEyeApartFromItsPaint()
    {
        var haks = Path.Combine(FindRepositoryRoot().FullName, "SWLOR_Haks");
        var layers = Rows(Path.Combine(haks, "sw_2da", "tintmap.2da"))
            .Where(row => row.Length > 3 && row[1].Contains("r0_head"))
            .ToDictionary(row => row[1], row => row[3].Split(',').Select(int.Parse).ToArray());
        var lensDomes = new[] { 1, 2, 3, 4, 5 };
        var lampDomes = new[] { 4, 6, 7, 8 };

        foreach (var gender in new[] { "m", "f" })
        foreach (var design in Enumerable.Range(1, 8))
        {
            var dyed = layers[$"p{gender}r0_head{design:D3}"];
            dyed.Should().Contain(new[]
            {
                (int)TintMapLayerType.Metal2, (int)TintMapLayerType.Cloth1, (int)TintMapLayerType.Cloth2
            });
            dyed.Contains((int)TintMapLayerType.Metal1).Should().Be(lensDomes.Contains(design),
                $"dome {design} dyes lens glass apart from its trim only when it has a lens");
            dyed.Contains((int)TintMapLayerType.Leather1).Should().Be(lampDomes.Contains(design),
                $"dome {design} dyes lamps apart from its accent panels only when it has lamps of its own");
            (lensDomes.Contains(design) || lampDomes.Contains(design)).Should().BeTrue();
        }
    }

    [Test]
    public void ModulesBringOnlyTheirDyes()
    {
        var definition = ArmorAppearanceCatalog.Definitions[AppearanceType.Astromech];

        foreach (var styles in new[]
                 {
                     definition.Helmet, definition.Cloak, definition.Neck, definition.Belt,
                     definition.Pelvis, definition.Shoulder, definition.Bicep, definition.Forearm, definition.Hand,
                     definition.Thigh, definition.Shin, definition.Foot, definition.Robe
                 })
        {
            styles.Should().Equal(0);
        }

        // The torso is the plating number: it draws nothing either, and exists for the plating's inventory icon.
        definition.Torso.Should().Equal(AstromechBody.PlatingTorso);
    }

    [Test]
    public void ThePlatingTorsoHasAnIconAndAPictureButNoModel()
    {
        var haks = Path.Combine(FindRepositoryRoot().FullName, "SWLOR_Haks");
        var number = AstromechBody.PlatingTorso.ToString("D3");

        var row = Row(Path.Combine(haks, "sw_2da", "parts_chest.2da"), AstromechBody.PlatingTorso);
        row.Skip(1).Should().OnlyContain(cell => cell != "****", "the engine reads the part row of a worn torso");

        // No body may have a model under the number, or plating would draw it in place of the wearer's own body.
        Directory.GetFiles(Path.Combine(haks, "sw_pt_chest"), $"p???_chest{number}.mdl").Should().BeEmpty();
        new GeneralArmorAppearanceDefinition().Torso.Should().NotContain(AstromechBody.PlatingTorso);
        new DroidArmorAppearanceDefinition().Torso.Should().NotContain(AstromechBody.PlatingTorso);

        foreach (var gender in new[] { "m", "f" })
        {
            File.Exists(Path.Combine(haks, "sw_pt_root", $"ip{gender}_chest{number}.plt")).Should().BeTrue(
                "an armor icon is built from its part numbers");
            foreach (var view in new[] { "f", "b", "a" })
                File.Exists(Path.Combine(haks, "sw_part_previews", $"ap{gender}r0_chest{number}{view}.dds")).Should().BeTrue();
            AppearancePartNames.Get($"p{gender}r0_chest{number}", "?").Should().Be("Plating");
        }
    }

    [Test]
    public void EveryWornPlatingTorsoIsItsBarrelUnderThePlatingIcon()
    {
        // Run tools/AstromechPlatingTorsos.py after a barrel model or the plating icon changes.
        var haks = Path.Combine(FindRepositoryRoot().FullName, "SWLOR_Haks");
        var parts = Path.Combine(haks, "sw_pt_chest");
        var latin1 = System.Text.Encoding.Latin1;
        var numbers = Enumerable.Range(1, AstromechBody.DesignCount)
            .Select(design => AstromechBody.WornPlatingTorsoBase + design)
            .ToArray();

        foreach (var gender in new[] { "m", "f" })
        {
            var icon = File.ReadAllBytes(Path.Combine(haks, "sw_pt_root",
                $"ip{gender}_chest{AstromechBody.PlatingTorso:D3}.plt"));
            for (var design = 1; design <= AstromechBody.DesignCount; design++)
            {
                var number = AstromechBody.WornPlatingTorsoBase + design;
                var barrel = $"p{gender}r0_chest{design:D3}";
                var worn = $"p{gender}r0_chest{number:D3}";
                var expected = latin1.GetString(File.ReadAllBytes(Path.Combine(parts, barrel + ".mdl")))
                    .Replace(barrel, worn);
                latin1.GetString(File.ReadAllBytes(Path.Combine(parts, worn + ".mdl"))).Should()
                    .Be(expected, $"{worn} is {barrel} under the worn plating's number");
                File.ReadAllBytes(Path.Combine(haks, "sw_pt_root", $"ip{gender}_chest{number:D3}.plt")).Should()
                    .Equal(icon, "a worn plating keeps the plating icon");
            }
        }

        // The copies name their barrels' materials, so each is painted through the same tint rows.
        var tintRows = Rows(Path.Combine(haks, "sw_2da", "tintmap.2da"))
            .Where(row => row.Length > 3 && row[1] != "****")
            .ToLookup(row => row[1], row => (Material: row[2], Layers: row[3]));
        foreach (var gender in new[] { "m", "f" })
        {
            for (var design = 1; design <= AstromechBody.DesignCount; design++)
            {
                var barrel = $"p{gender}r0_chest{design:D3}";
                var worn = $"p{gender}r0_chest{AstromechBody.WornPlatingTorsoBase + design:D3}";
                tintRows[worn].Should().BeEquivalentTo(tintRows[barrel], $"{worn} is painted like {barrel}");
                tintRows[worn].Should().NotBeEmpty();
            }
        }

        foreach (var number in numbers)
        {
            Row(Path.Combine(haks, "sw_2da", "parts_chest.2da"), number).Skip(1).Should()
                .OnlyContain(cell => cell != "****", "the engine reads the part row of a worn torso");
            Directory.GetFiles(parts, $"p???_chest{number:D3}.mdl").Select(Path.GetFileName).Should()
                .BeEquivalentTo(new[] { $"pmr0_chest{number:D3}.mdl", $"pfr0_chest{number:D3}.mdl" },
                    "the number is reserved for the astromech's worn plating");
        }

        // Clients are sent these numbers; no item or editor list carries them.
        new GeneralArmorAppearanceDefinition().Torso.Should().NotIntersectWith(numbers);
        new DroidArmorAppearanceDefinition().Torso.Should().NotIntersectWith(numbers);
        new AstromechArmorAppearanceDefinition().Torso.Should().NotIntersectWith(numbers);
    }

    [Test]
    public void EveryAstromechPortraitShipsInTheHakAtEverySize()
    {
        var haks = Path.Combine(FindRepositoryRoot().FullName, "SWLOR_Haks");
        var registered = Rows(Path.Combine(haks, "sw_2da", "portraits.2da"))
            .Where(row => row.Length > 3 && row[3] == ((int)RacialType.Astromech).ToString())
            .Select(row => "po_" + row[1])
            .Distinct()
            .ToList();

        registered.Should().HaveCount(AstromechBody.DesignCount);
        registered.Should().Contain(Astromech.DefaultPortrait);
        foreach (var portrait in registered)
        {
            (portrait.Length + 1).Should().BeLessThanOrEqualTo(16, "a resource name holds 16 characters");
            foreach (var size in new[] { "l", "m", "s", "t" })
                File.Exists(Path.Combine(haks, "sw_portrait", portrait + size + ".dds")).Should().BeTrue(
                    $"{portrait}{size} is a portrait size the game asks for");
        }
    }

    [Test]
    public void EveryToolBlueprintHasAHeldModelAndAnIconOfItsOwnItemClass()
    {
        var root = FindRepositoryRoot().FullName;
        var haks = Path.Combine(root, "SWLOR_Haks");
        var baseItems = Path.Combine(haks, "sw_2da", "baseitems.2da");
        var columns = Columns(baseItems);
        var classes = new Dictionary<int, string>
        {
            [(int)BaseItem.ShockProd] = Row(baseItems, (int)BaseItem.ShockProd)[columns["ItemClass"]].ToLowerInvariant(),
            [(int)BaseItem.BlasterMount] = Row(baseItems, (int)BaseItem.BlasterMount)[columns["ItemClass"]].ToLowerInvariant()
        };

        // A held item is drawn on the dynamic body, so a tool cannot borrow the staff or rifle item class it copies.
        classes[(int)BaseItem.ShockProd].Should().Be("wampr");
        classes[(int)BaseItem.BlasterMount].Should().Be("wambl");

        // Crafted, reward and looted tools alike.
        var tools = 0;
        foreach (var blueprint in Directory.GetFiles(Path.Combine(root, "Module", "uti"), "am_*.uti.json"))
        {
            using var item = System.Text.Json.JsonDocument.Parse(File.ReadAllText(blueprint, System.Text.Encoding.Latin1));
            var fields = item.RootElement;
            if (!classes.TryGetValue(fields.GetProperty("BaseItem").GetProperty("value").GetInt32(), out var itemClass))
                continue;
            tools++;
            foreach (var (letter, field) in new[] { ("b", "ModelPart1"), ("m", "ModelPart2"), ("t", "ModelPart3") })
            {
                var part = $"{itemClass}_{letter}_{fields.GetProperty(field).GetProperty("value").GetInt32():D3}";
                File.Exists(Path.Combine(haks, "sw_weapon", part + ".mdl")).Should().BeTrue(
                    $"{Path.GetFileName(blueprint)} is drawn from {part}");
                Directory.GetFiles(Path.Combine(haks, "sw_weapon"), $"i{part}.*").Should().NotBeEmpty(
                    $"{Path.GetFileName(blueprint)} shows the icon i{part}");
            }
        }

        tools.Should().BeGreaterThan(30, "the crafted, reward and looted tools are all checked");
    }

    [Test]
    public void ASavedFrameThatDiffersFromTheSpeciesIsCorrectedAtLogin()
    {
        // A record restored or imported without the field reads as Humanoid.
        var restored = new Player();
        SWLOR.Game.Server.Feature.PlayerInitialization.ReconcileBodyFrame(restored, BodyFrame.Astromech).Should().BeTrue();
        restored.BodyFrame.Should().Be(BodyFrame.Astromech);
        SWLOR.Game.Server.Feature.PlayerInitialization.ReconcileBodyFrame(restored, BodyFrame.Astromech).Should()
            .BeFalse("a record that agrees is not saved again");

        var humanoid = new Player();
        SWLOR.Game.Server.Feature.PlayerInitialization.ReconcileBodyFrame(humanoid, BodyFrame.Humanoid).Should().BeFalse();
        humanoid.BodyFrame.Should().Be(BodyFrame.Humanoid);

        var login = File.ReadAllText(Path.Combine(FindRepositoryRoot().FullName, "SWLOR.Game.Server", "Feature", "PlayerInitialization.cs"));
        login.Should().Contain("var changed = ReconcileBodyFrame(dbPlayer, Race.GetBodyFrame(player));");
    }

    [Test]
    public void TheChassisPlaysOnlyTheClipsItHas()
    {
        AstromechAnimations.CanPlay(Animation.FireForgetTaunt).Should().BeTrue();
        AstromechAnimations.CanPlay(Animation.FireForgetHeadTurnLeft).Should().BeTrue();
        AstromechAnimations.CanPlay(AstromechAnimations.Rest).Should().BeTrue();
        AstromechAnimations.CanPlay(Animation.LoopingSitCross).Should().BeFalse();
        AstromechAnimations.CanPlay(Animation.FireForgetBow).Should().BeFalse();
        AstromechAnimations.CanPlay(Animation.LoopingMeditate).Should().BeFalse();
    }

    [Test]
    public void FiringAnAstromechToolNeverSpendsIt()
    {
        var baseItems = Path.Combine(FindRepositoryRoot().FullName, "SWLOR_Haks", "sw_2da", "baseitems.2da");
        var columns = Columns(baseItems);
        // The engine feeds ammunition only to these native base items (bows, crossbows, the sling). Any other
        // ranged weapon in hand is spent itself on each shot, the way a dart is.
        var fedByTheEngine = new[] { 6, 7, 8, 11, 61 };
        var rangedTools = 0;

        foreach (var tool in new[] { BaseItem.ShockProd, BaseItem.BlasterMount })
        {
            if (Row(baseItems, (int)tool)[columns["RangedWeapon"]] == "****")
                continue;

            rangedTools++;
            fedByTheEngine.Should().NotContain((int)tool);
            BlasterMountAmmunition.IsNeverSpent(tool).Should().BeTrue(
                $"the engine would spend the {tool} itself on its first shot");
        }

        rangedTools.Should().Be(1, "the blaster mount is the astromech's ranged tool");
        foreach (var weapon in new[] { BaseItem.Rifle, BaseItem.Sling, BaseItem.Shuriken, BaseItem.Dart, BaseItem.ThrowingAxe })
            BlasterMountAmmunition.IsNeverSpent(weapon).Should().BeFalse($"the engine's own ammunition rules still apply to the {weapon}");
    }

    [Test]
    public void TheHakDataMatchesTheSpecies()
    {
        var haks = Path.Combine(FindRepositoryRoot().FullName, "SWLOR_Haks", "sw_2da");
        var race = Row(Path.Combine(haks, "racialtypes.2da"), (int)RacialType.Astromech);
        var raceColumns = Columns(Path.Combine(haks, "racialtypes.2da"));

        race[raceColumns["Label"]].Should().Be("Astromech");
        race[raceColumns["PlayerRace"]].Should().Be("1");
        race[raceColumns["Appearance"]].Should().Be(((int)AppearanceType.Astromech).ToString());

        Rows(Path.Combine(haks, "cls_pres_stand.2da")).Should().Contain(row => row.Contains("170"),
            "the Standard class must be offered to the species in character creation");
        Rows(Path.Combine(haks, "cls_pres_force.2da")).Should().NotContain(row => row.Contains("170"),
            "an astromech can never be Force sensitive");

        // Playable species are part-based: the body is drawn from part models named for the race letter.
        var appearanceColumns = Columns(Path.Combine(haks, "appearance.2da"));
        var appearance = Row(Path.Combine(haks, "appearance.2da"), (int)AppearanceType.Astromech);
        appearance[appearanceColumns["RACE"]].Should().Be("R");
        appearance[appearanceColumns["MODELTYPE"]].Should().Be("P");
        appearance[appearanceColumns["RACIALTYPE"]].Should().Be(((int)RacialType.Astromech).ToString());
        Rows(Path.Combine(haks, "appearance.2da")).Should().NotContain(
            row => int.Parse(row[0]) > (int)AppearanceType.Astromech,
            "the astromech is one appearance; its designs are parts");

        var soundset = Row(Path.Combine(haks, "soundset.2da"), Astromech.SoundSetId);
        soundset[1].Should().Be("Astromech");

        // The item property that asks for a skill rank picks the skill from this table.
        Row(Path.Combine(haks, "iprp_skill.2da"), (int)SkillType.Chassis)[2].Should().Be("Chassis");
    }

    private static List<string[]> Rows(string path)
    {
        return File.ReadAllLines(path).Skip(3)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(Tokens)
            .ToList();
    }

    private static string[] Row(string path, int index)
    {
        return Rows(path).Single(row => row[0] == index.ToString());
    }

    private static Dictionary<string, int> Columns(string path)
    {
        var names = Tokens(File.ReadAllLines(path)[2]);
        return names.Select((name, index) => (name, index)).ToDictionary(entry => entry.name, entry => entry.index + 1);
    }

    private static string[] Tokens(string line)
    {
        return System.Text.RegularExpressions.Regex.Matches(line, "\"[^\"]*\"|\\S+")
            .Select(match => match.Value.Trim('"'))
            .ToArray();
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")) &&
                Directory.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server")))
            {
                return directory;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Repository root was not found.");
    }
}
