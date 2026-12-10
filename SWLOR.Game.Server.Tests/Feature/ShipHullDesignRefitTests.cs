using System.Text.RegularExpressions;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.MigrationDefinition;
using SWLOR.Game.Server.Feature.ShipDefinition;
using SWLOR.Game.Server.Feature.ShipRewardDefinition;
using SWLOR.Game.Server.Service.SpaceService;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// The Ship Management Refit Design control: the server must learn which design the player picked, and every design
/// must be a real change from the ship's Standard model, for new ships and for ships converted from retired hulls.
/// </summary>
public class ShipHullDesignRefitTests
{
    [Test]
    public void RefitDesign_TheDesignPickerIsWatched_SoTheRefitReadsThePlayersChoice()
    {
        var root = FindRepositoryRoot();
        var definition = File.ReadAllText(Path.Combine(root,
            "SWLOR.Game.Server", "Feature", "GuiDefinition", "ShipManagementDefinition.cs"));
        var viewModel = File.ReadAllText(Path.Combine(root,
            "SWLOR.Game.Server", "Feature", "GuiDefinition", "ViewModel", "ShipManagementViewModel.cs"));

        // Every selection the player makes in this window reaches the server only through a watch; an unwatched one
        // keeps the server's own value, which made every Refit read the ship's current design.
        var selections = Regex.Matches(definition, @"\.Bind(?:SelectedIndex|SelectedValue)\(model => model\.(\w+)\)")
            .Select(x => x.Groups[1].Value)
            .ToList();
        selections.Should().Contain("SelectedHullDesignIndex");

        var initialize = ExtractMethod(viewModel, "protected override void Initialize", "private PlayerShip GetSelectedShip");
        var firstLoad = initialize.IndexOf("LoadPage();", StringComparison.Ordinal);
        firstLoad.Should().BeGreaterThanOrEqualTo(0);
        foreach (var property in selections)
            initialize.IndexOf($"WatchOnClient(model => model.{property});", StringComparison.Ordinal)
                .Should().BeGreaterThan(firstLoad, $"{property} must be assigned by the first load, then watched");

        var refit = ExtractMethod(viewModel, "public Action OnClickRefitDesign", "private void CompleteRefit");
        refit.Should().Contain("_hullDesignAppearances[SelectedHullDesignIndex]");

        // A second confirmation for a design another refit already gave the ship must not take the fee again.
        var complete = ExtractMethod(viewModel, "private void CompleteRefit", "/// <summary>");
        var recheck = complete.IndexOf("appearance == Space.GetShipAppearance(dbShip, shipDetail)", StringComparison.Ordinal);
        recheck.Should().BeGreaterThan(complete.IndexOf("GetShipToRefit(shipId)", StringComparison.Ordinal));
        recheck.Should().BeLessThan(complete.IndexOf("CreditPayments.NewMark", StringComparison.Ordinal));
    }

    [Test]
    public void RefitDesign_EveryDesignDiffersFromItsShipsStandardModelAndFromItsOtherDesigns()
    {
        var hulls = RevampShipCatalog.Hulls.ToDictionary(x => x.Tag);
        foreach (var group in RevampRewardCatalog.HullDesigns.GroupBy(x => x.ShipTag))
        {
            hulls.Should().ContainKey(group.Key);
            var standard = hulls[group.Key].Appearance;
            foreach (var design in group)
                design.Appearance.Should().NotBe(standard, $"{design.ShipName} {design.Name} must be a change from Standard");

            group.Select(x => x.Appearance).Should().OnlyHaveUniqueItems($"each {group.Key} design is its own look");
        }
    }

    [Test]
    public void RefitDesign_RepublicGunship_RefitsBetweenStandardAndPatternB()
    {
        var gunship = RevampShipCatalog.Hulls.Single(x => x.Tag == "sd_republicgunsh");
        var patternB = HullDesignRules.DesignsFor("sd_republicgunsh").Single(x => x.Name == "Pattern B");
        var unlocked = new Dictionary<string, DateTime> { [HullDesignRules.Key(patternB)] = DateTime.UtcNow };

        HullDesignRules.ShipAppearance("sd_republicgunsh", gunship.Appearance, 0).Should().Be(gunship.Appearance);
        HullDesignRules.CanRefitTo("sd_republicgunsh", gunship.Appearance, patternB.Appearance, unlocked).Should().BeTrue();
        HullDesignRules.ShipAppearance("sd_republicgunsh", gunship.Appearance, (int)patternB.Appearance)
            .Should().Be(patternB.Appearance);
        HullDesignRules.CanRefitTo("sd_republicgunsh", gunship.Appearance, gunship.Appearance, unlocked).Should().BeTrue();
    }

    [Test]
    public void RefitDesign_ConvertedLegacyShipsShowTheirDesign_AndCanRefitToStandardAndBack()
    {
        var hulls = RevampShipCatalog.Hulls.ToDictionary(x => x.Tag);
        var converted = 0;
        foreach (var legacy in LegacySpaceItemCatalog.Hulls)
        {
            var design = HullDesignRules.DesignsFor(legacy.ShipTag).FirstOrDefault(x => (int)x.Appearance == legacy.Appearance);
            if (design == null)
                continue;

            converted++;
            var standard = hulls[legacy.ShipTag].Appearance;
            var unlocked = new Dictionary<string, DateTime> { [HullDesignRules.Key(design)] = DateTime.UtcNow };

            // A converted ship stores its old model as its design (PlayerShipConversion) and its owner unlocks it.
            var shown = HullDesignRules.ShipAppearance(legacy.ShipTag, standard, legacy.Appearance);
            shown.Should().Be(design.Appearance, legacy.Resref);
            shown.Should().NotBe(standard, $"{legacy.Resref} must be able to refit to Standard");
            HullDesignRules.DesignName(legacy.ShipTag, standard, shown).Should().Be(design.Name);
            HullDesignRules.CanRefitTo(legacy.ShipTag, standard, standard, unlocked).Should().BeTrue(legacy.Resref);
            HullDesignRules.CanRefitTo(legacy.ShipTag, standard, design.Appearance, unlocked).Should().BeTrue(legacy.Resref);
        }

        converted.Should().BeGreaterThan(0);
        LegacySpaceItemCatalog.Hulls.Where(x => x.Resref is "sdeed_consular" or "sdeed_mule")
            .Should().OnlyContain(x => x.ShipTag == "sd_republicgunsh" && x.Appearance == (int)(AppearanceType)10063);
    }

    private static string ExtractMethod(string source, string startMarker, string endMarker)
    {
        var start = source.IndexOf(startMarker, StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, startMarker);
        var end = source.IndexOf(endMarker, start + startMarker.Length, StringComparison.Ordinal);
        end.Should().BeGreaterThan(start, endMarker);
        return source[start..end];
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); directory != null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
                return directory.FullName;
        throw new DirectoryNotFoundException("Could not locate SWLOR_NWN repository root.");
    }
}
