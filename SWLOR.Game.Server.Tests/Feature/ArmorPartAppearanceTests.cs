using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.Game.Server.Service.AstromechService;
using SWLOR.Game.Server.Service.GuiService.Component;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

public class ArmorPartAppearanceTests
{
    [Test]
    public void ResolveUsesTheSlotsModelNameAndPhenotypeFallback()
    {
        var models = new HashSet<string> { "pfh0_legl024", "pfh0_legr024", "pmh0_legl030", "pfh2_chest004" };
        Assert.That(ArmorPartAppearance.ResolveModel("pfh0", AppearanceArmor.LeftThigh, 24, _ => 0, models.Contains),
            Is.EqualTo("pfh0_legl024"));
        Assert.That(ArmorPartAppearance.ResolveModel("pfh2", AppearanceArmor.RightThigh, 24, _ => 0, models.Contains),
            Is.EqualTo("pfh0_legr024"));
        Assert.That(ArmorPartAppearance.ResolveModel("pfh2", AppearanceArmor.Torso, 4, _ => 0, models.Contains),
            Is.EqualTo("pfh2_chest004"));
        Assert.That(ArmorPartAppearance.ResolveModel("pfh0", AppearanceArmor.LeftThigh, 30, _ => 0, models.Contains),
            Is.Empty);
        Assert.That(ArmorPartAppearance.ResolveModel("pfh0", AppearanceArmor.Robe, 20, _ => 0, _ => true),
            Is.Empty);
    }

    [Test]
    public void FemaleBodiesSkipThighsThatOnlyMalesHave()
    {
        var models = new HashSet<string> { "pfh0_legl023", "pfh0_legl024", "pmh0_legl023", "pmh0_legl024", "pmh0_legl030" };
        var options = new[] { 0, 23, 24, 30 }.Select(value => new GuiComboEntry(value.ToString(), value)).ToArray();

        var female = ArmorPartAppearance.FilterOptions("pfh0", AppearanceArmor.LeftThigh, options, _ => 0, models.Contains);
        var male = ArmorPartAppearance.FilterOptions("pmh0", AppearanceArmor.LeftThigh, options, _ => 0, models.Contains);

        Assert.That(female.Select(option => option.Value), Is.EqualTo(new[] { 0, 23, 24 }));
        Assert.That(male.Select(option => option.Value), Is.EqualTo(new[] { 0, 23, 24, 30 }));
    }

    [Test]
    public void CreaturesWithoutModularBodiesKeepEveryOption()
    {
        var options = new[] { 0, 30 }.Select(value => new GuiComboEntry(value.ToString(), value)).ToArray();
        var kept = ArmorPartAppearance.FilterOptions(string.Empty, AppearanceArmor.LeftThigh, options, _ => 0, _ => false);
        Assert.That(kept.Select(option => option.Value), Is.EqualTo(new[] { 0, 30 }));
    }

    [Test]
    public void SavedPartsTheBodyCannotRenderAreFound()
    {
        var models = new HashSet<string> { "pfh0_legr024", "pfh0_shinl001", "pfh0_chest004" };
        var saved = new Dictionary<AppearanceArmor, int>
        {
            [AppearanceArmor.LeftThigh] = 30,
            [AppearanceArmor.RightThigh] = 24,
            [AppearanceArmor.LeftShin] = 23,
            [AppearanceArmor.Torso] = 4,
            [AppearanceArmor.Neck] = 258,
        };

        var parts = ArmorPartAppearance.FindUnrenderableParts("pfh0",
            part => saved.TryGetValue(part, out var style) ? style : 0, _ => 0, models.Contains);

        // The neck has its own repair; unset slots (zero) always render the body part.
        Assert.That(parts, Is.EquivalentTo(new[] { AppearanceArmor.LeftThigh, AppearanceArmor.LeftShin }));
        Assert.That(ArmorPartAppearance.FindUnrenderableParts(string.Empty, _ => 30, _ => 0, _ => false), Is.Empty);
    }

    [Test]
    public void ThePlatingTorsoNeedsNoModel()
    {
        // Astromech Chassis Plating carries a torso with no model on any body: it shows the wearer's own body,
        // so it is never repaired away and the editor keeps offering it.
        Assert.That(ArmorPartAppearance.IsRenderable("pmr0", AppearanceArmor.Torso, AstromechBody.PlatingTorso,
            _ => 0, _ => false), Is.True);
        Assert.That(ArmorPartAppearance.FindUnrenderableParts("pmr0",
            part => part == AppearanceArmor.Torso ? AstromechBody.PlatingTorso : 0, _ => 0, _ => false), Is.Empty);
        Assert.That(ArmorPartAppearance.IsRenderable("pmr0", AppearanceArmor.LeftThigh, AstromechBody.PlatingTorso,
            _ => 0, _ => false), Is.False, "only the torso slot carries the plating number");
    }

    [Test]
    public void RepairsUseAStyleTheWearersCatalogOffers()
    {
        var human = ArmorAppearanceCatalog.Definitions[AppearanceType.Human];
        var droid = ArmorAppearanceCatalog.Definitions[AppearanceType.Droid];
        var parts = new[]
        {
            AppearanceArmor.Torso, AppearanceArmor.Pelvis, AppearanceArmor.LeftBicep, AppearanceArmor.LeftForearm,
            AppearanceArmor.LeftHand, AppearanceArmor.LeftThigh, AppearanceArmor.LeftShin, AppearanceArmor.LeftFoot,
        };

        foreach (var definition in new[] { human, droid })
        {
            foreach (var part in parts)
            {
                var styles = ArmorAppearanceCatalog.GetStyles(definition, part);
                Assert.That(styles, Does.Contain(ArmorPartAppearance.GetRepairStyle(styles, _ => true)), $"{definition.GetType().Name} {part}");
            }
        }

        // Zero (the wearer's own body part) wins where offered; otherwise the first style the body renders.
        Assert.That(ArmorPartAppearance.GetRepairStyle(ArmorAppearanceCatalog.GetStyles(human, AppearanceArmor.LeftThigh), _ => true), Is.EqualTo(0));
        Assert.That(ArmorPartAppearance.GetRepairStyle(ArmorAppearanceCatalog.GetStyles(human, AppearanceArmor.LeftShin), _ => true), Is.EqualTo(0));
        Assert.That(ArmorPartAppearance.GetRepairStyle(ArmorAppearanceCatalog.GetStyles(droid, AppearanceArmor.Torso), _ => true), Is.EqualTo(0));
        Assert.That(ArmorPartAppearance.GetRepairStyle(new[] { 5, 7, 9 }, style => style == 7), Is.EqualTo(7));
    }

    [Test]
    public void CatalogsOfferNoShoulderOrBeltThatShowsNothing()
    {
        foreach (var (type, definition) in ArmorAppearanceCatalog.Definitions)
        {
            Assert.That(definition.Shoulder, Does.Not.Contain(1).And.Not.Contain(2).And.Contain(0), $"{type} shoulder");
            Assert.That(definition.Belt, Does.Not.Contain(1).And.Not.Contain(2).And.Contain(0), $"{type} belt");
        }
    }

    [TestCase(AppearanceArmor.LeftShoulder, "shol")]
    [TestCase(AppearanceArmor.RightShoulder, "shor")]
    [TestCase(AppearanceArmor.Belt, "belt")]
    public void SavedShouldersAndBeltsAtStyleOneOrTwoRepairToNoPart(AppearanceArmor part, string model)
    {
        // The models exist, but the engine draws the wearer's own (empty) body part for these styles.
        var models = new HashSet<string> { $"pfh0_{model}001", $"pfh0_{model}002" };
        var human = ArmorAppearanceCatalog.Definitions[AppearanceType.Human];

        foreach (var style in new[] { 1, 2 })
        {
            Assert.That(ArmorPartAppearance.IsRenderable("pfh0", part, style, _ => 0, models.Contains), Is.False);
            var repairs = ArmorPartAppearance.PlanRepairs(human, 0, "pfh0",
                saved => saved == part ? style : 0, _ => 0, models.Contains);
            Assert.That(repairs, Is.EquivalentTo(new Dictionary<AppearanceArmor, int> { [part] = 0 }));
        }
    }

    [TestCase(AppearanceArmor.Torso, "chest")]
    [TestCase(AppearanceArmor.Pelvis, "pelvis")]
    [TestCase(AppearanceArmor.LeftBicep, "bicepl")]
    [TestCase(AppearanceArmor.LeftForearm, "forel")]
    [TestCase(AppearanceArmor.LeftHand, "handl")]
    [TestCase(AppearanceArmor.LeftThigh, "legl")]
    [TestCase(AppearanceArmor.LeftShin, "shinl")]
    [TestCase(AppearanceArmor.LeftFoot, "footl")]
    public void SavedBareStylesAreNotRepaired(AppearanceArmor part, string model)
    {
        // Styles 1 and 2 show the wearer's own bare body part, so saved armor keeps them.
        var models = new HashSet<string> { $"pfh0_{model}001", $"pfh0_{model}002" };
        foreach (var definition in new[] { ArmorAppearanceCatalog.Definitions[AppearanceType.Human], ArmorAppearanceCatalog.Definitions[AppearanceType.Droid] })
        foreach (var style in new[] { 1, 2 })
        {
            Assert.That(ArmorPartAppearance.PlanRepairs(definition, 0, "pfh0",
                saved => saved == part ? style : 0, _ => 0, models.Contains), Is.Empty, $"{part} {style}");
        }
    }

    [Test]
    public void StylesOneAndTwoAreNeverOffered()
    {
        // Styles 1 and 2 add no armor part. Xisifer: drop them where 0 ("None") is offered, and every list
        // offers None (EveryPlayableBodyOffersNoneOnEveryArmorPart).
        foreach (var (type, definition) in ArmorAppearanceCatalog.Definitions)
        foreach (var part in ArmorParts)
        {
            var styles = ArmorAppearanceCatalog.GetStyles(definition, part);
            if (type == AppearanceType.Astromech && part == AppearanceArmor.Torso)
            {
                // Its one torso style is the plating number, which draws nothing and carries the plating's icon.
                Assert.That(styles, Is.EqualTo(new[] { AstromechBody.PlatingTorso }));
                continue;
            }

            Assert.That(styles, Does.Not.Contain(1).And.Not.Contain(2), $"{type} {part}");
        }
    }

    [Test]
    public void NoCatalogOffersStyleTwo()
    {
        // Style 2 shows the wearer's own body part like 0 and 1, while its preview pictured another model.
        foreach (var (type, definition) in ArmorAppearanceCatalog.Definitions)
        foreach (var part in ArmorParts)
        {
            Assert.That(ArmorAppearanceCatalog.GetStyles(definition, part), Does.Not.Contain(2), $"{type} {part}");
        }
    }

    [Test]
    public void SavedBareStylesStayEditableOnBareSlotsOnly()
    {
        // Moving saved 1 or 2 would change how parts take dyes, so they stay and the editor still accepts
        // them. Shoulders, belts and robes show nothing at 1 or 2 and are repaired instead.
        foreach (var (type, definition) in ArmorAppearanceCatalog.Definitions)
        foreach (var part in ArmorParts)
        {
            foreach (var style in new[] { 1, 2 })
                Assert.That(ArmorAppearanceCatalog.AcceptsSavedStyle(definition, part, style), Is.EqualTo(BareSlots.Contains(part)),
                    $"{type} {part} {style}");
            foreach (var style in ArmorAppearanceCatalog.GetStyles(definition, part))
                Assert.That(ArmorAppearanceCatalog.AcceptsSavedStyle(definition, part, style), Is.True, $"{type} {part} {style}");
            Assert.That(ArmorAppearanceCatalog.AcceptsSavedStyle(definition, part, 9999), Is.False, $"{type} {part}");
        }
        Assert.That(ArmorAppearanceCatalog.AcceptsSavedStyle(ArmorAppearanceCatalog.Definitions[AppearanceType.Human], AppearanceArmor.Neck, 0), Is.True,
            "the editor offers None for the neck");
    }

    [TestCase(AppearanceType.Human, AppearanceArmor.Neck, 1, 0)]
    [TestCase(AppearanceType.Human, AppearanceArmor.Neck, 2, 0)]
    [TestCase(AppearanceType.Human, AppearanceArmor.Torso, 1, 0)]
    [TestCase(AppearanceType.Human, AppearanceArmor.LeftFoot, 2, 0)]
    [TestCase(AppearanceType.Human, AppearanceArmor.LeftShin, 1, 0)]
    [TestCase(AppearanceType.Human, AppearanceArmor.LeftShin, 2, 0)]
    [TestCase(AppearanceType.Human, AppearanceArmor.Belt, 2, 2)]
    [TestCase(AppearanceType.Human, AppearanceArmor.Torso, 3, 3)]
    [TestCase(AppearanceType.Human, AppearanceArmor.Torso, 0, 0)]
    [TestCase(AppearanceType.Droid, AppearanceArmor.Neck, 1, 0)]
    [TestCase(AppearanceType.Droid, AppearanceArmor.Torso, 1, 0)]
    [TestCase(AppearanceType.Droid, AppearanceArmor.Torso, 2, 0)]
    [TestCase(AppearanceType.Droid, AppearanceArmor.LeftShin, 1, 0)]
    [TestCase(AppearanceType.Droid, AppearanceArmor.Torso, 200, 200)]
    public void RetainedBareStylesShowAsTheListsBareOption(AppearanceType type, AppearanceArmor part, int saved, int shown)
    {
        // A retained 1 or 2 looks exactly like the list's bare option, and its own picture shows a model the
        // armor never draws.
        Assert.That(ArmorAppearanceCatalog.DisplayedStyle(ArmorAppearanceCatalog.Definitions[type], part, saved), Is.EqualTo(shown));
    }

    private static readonly AppearanceArmor[] BareSlots =
    {
        AppearanceArmor.Neck, AppearanceArmor.Torso, AppearanceArmor.Pelvis, AppearanceArmor.LeftBicep,
        AppearanceArmor.RightBicep, AppearanceArmor.LeftForearm, AppearanceArmor.RightForearm,
        AppearanceArmor.LeftHand, AppearanceArmor.RightHand, AppearanceArmor.LeftThigh, AppearanceArmor.RightThigh,
        AppearanceArmor.LeftShin, AppearanceArmor.RightShin, AppearanceArmor.LeftFoot, AppearanceArmor.RightFoot,
    };

    private static readonly AppearanceArmor[] ArmorParts =
    {
        AppearanceArmor.Neck, AppearanceArmor.Torso, AppearanceArmor.Belt, AppearanceArmor.Pelvis,
        AppearanceArmor.LeftShoulder, AppearanceArmor.RightShoulder, AppearanceArmor.LeftBicep,
        AppearanceArmor.RightBicep, AppearanceArmor.LeftForearm, AppearanceArmor.RightForearm,
        AppearanceArmor.LeftHand, AppearanceArmor.RightHand, AppearanceArmor.LeftThigh, AppearanceArmor.RightThigh,
        AppearanceArmor.LeftShin, AppearanceArmor.RightShin, AppearanceArmor.LeftFoot, AppearanceArmor.RightFoot,
        AppearanceArmor.Robe,
    };

    [Test]
    public void OnlyPlayableAppearancesAreRepaired()
    {
        var models = new HashSet<string> { "pfh0_legl001", "pfh0_shinl001" };
        int Saved(AppearanceArmor part) => part == AppearanceArmor.LeftThigh ? 30 : part == AppearanceArmor.LeftShin ? 23 : 0;

        var human = ArmorPartAppearance.PlanRepairs(ArmorAppearanceCatalog.Definitions[AppearanceType.Human], 0, "pfh0",
            Saved, _ => 0, models.Contains);
        var unsupported = ArmorPartAppearance.PlanRepairs(null, 0, "pfe0", Saved, _ => 0, _ => false);
        var large = ArmorPartAppearance.PlanRepairs(ArmorAppearanceCatalog.Definitions[AppearanceType.Human], 2, "pfh2",
            Saved, _ => 0, _ => false);

        Assert.That(human, Is.EquivalentTo(new Dictionary<AppearanceArmor, int>
        {
            [AppearanceArmor.LeftThigh] = 0,
            [AppearanceArmor.LeftShin] = 0,
        }));
        Assert.That(unsupported, Is.Empty);
        Assert.That(large, Is.Empty);
    }
}
