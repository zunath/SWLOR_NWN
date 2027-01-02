using System.Text.Json;
using FluentAssertions;
using FluentAssertions.Execution;
using NUnit.Framework;
using SWLOR.Game.Server.Service.CombatService;
using SWLOR.Game.Server.Service.SkillService;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

public class StoreInventoryTests
{
    private static readonly StoreWeaponExpectation[] PlanetaryGeneralStores =
    {
        new("cz220_merchant", "CZ-220 Merchant", 2),
        new("veles_gen_merch", "Veles Colony General Store", 4),
        new("moncala_gen_merc", "Mon Cala General Store", 6),
        new("korr_general", "Korriban General Store", 6),
        new("hutlar_gen_merch", "Hutlar General Store", 8),
        new("dat_gen_merch", "Dathomir General Store", 9),
        new("tat_gen_merch", "Tatooine General Store", 9),
    };

    private static readonly string[] NormalWeaponBases =
    {
        "knife",
        "greatsword",
        "longsword",
        "katar",
        "staff",
        "twinblade",
        "spear",
        "pistol",
        "rifle",
        "shuriken",
    };

    private static readonly string[] NormalTierPrefixes =
    {
        "b",
        "fld",
        "tit",
        "vet",
        "del",
        "prm",
        "proto",
        "asc",
        "oph",
    };

    private static readonly string[] ElectrobladeTiers =
    {
        "electroblade_1",
        "fld_electroblade",
        "electroblade_2",
        "vet_electroblade",
        "electroblade_3",
        "prm_electroblade",
        "electroblade_4",
        "asc_electroblade",
        "electroblade_5",
    };

    private static readonly string[] TwinElectrobladeTiers =
    {
        "twin_elec_1",
        "fld_twinelec",
        "twin_elec_2",
        "vet_twinelec",
        "twin_elec_3",
        "prm_twinelec",
        "twin_elec_4",
        "asc_twinelec",
        "twin_elec_5",
    };

    // Food shop blueprints that must buy nothing from players, with the areas known to hold a placed copy.
    private static readonly Dictionary<string, string[]> FoodShopAreas = new()
    {
        ["czerkasodas"] = new[] { "veles_exterior" },
        ["dwellerwater"] = new[] { "dan_kinrathcave" },
        ["snackvendor"] = new[] { "veles_exterior", "veles_tradecon" },
    };

    [Test]
    public void StoreBlueprints_SellOnlyIdentifiedItems()
    {
        var root = FindRepositoryRoot();
        var unidentified = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root.FullName, "Module", "uti"), "*.uti.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.TryGetProperty("Identified", out var identified) &&
                identified.GetProperty("value").GetInt32() == 0)
                unidentified.Add(document.RootElement.GetProperty("TemplateResRef").GetProperty("value").GetString()!);
        }

        var failures = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root.FullName, "Module", "utm"), "*.utm.json"))
        {
            var store = Path.GetFileName(path).Replace(".utm.json", "", StringComparison.OrdinalIgnoreCase);
            failures.AddRange(ReadStoreBlueprintItems(root, store)
                .Where(unidentified.Contains)
                .Select(item => $"{store}: sells '{item}', which is unidentified, so buyers cannot see its properties."));
        }

        failures.Should().BeEmpty(string.Join(Environment.NewLine, failures));
    }

    [Test]
    public void PlacedStores_SellOnlyIdentifiedItems()
    {
        var root = FindRepositoryRoot();
        var failures = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root.FullName, "Module", "git"), "*.git.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            CollectUnidentifiedStoreItems(document.RootElement, false, Path.GetFileName(path), failures);
        }

        failures.Should().BeEmpty(string.Join(Environment.NewLine, failures));
    }

    private static void CollectUnidentifiedStoreItems(JsonElement element, bool insideStore, string file, List<string> failures)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
                CollectUnidentifiedStoreItems(child, insideStore, file, failures);
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            if (insideStore &&
                element.TryGetProperty("TemplateResRef", out var resref) &&
                element.TryGetProperty("Identified", out var identified) &&
                identified.GetProperty("value").GetInt32() == 0)
                failures.Add($"{file}: a placed store sells '{resref.GetProperty("value").GetString()}', which is unidentified, so buyers cannot see its properties.");

            foreach (var property in element.EnumerateObject())
                CollectUnidentifiedStoreItems(property.Value, insideStore || property.Name == "StoreList", file, failures);
        }
    }

    [Test]
    public void PlanetaryGeneralStoreBlueprints_CarryCumulativeWeaponTiers()
    {
        var root = FindRepositoryRoot();

        foreach (var store in PlanetaryGeneralStores)
        {
            var items = ReadStoreBlueprintItems(root, store.Resref).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var expectedWeapons = BuildExpectedWeapons(store.WeaponTierCount).ToArray();

            items.Should().Contain(expectedWeapons, $"{store.Name} should sell all weapon tiers up to its planetary tier");
        }
    }

    [TestCase("czerkasoda", "Czerka Soda", 211, 4, 1)]
    [TestCase("packaged_pickle", "Packaged pickle", 311, 142, 11)]
    [TestCase("hot_chips", "Hot Chips", 311, 170, 11)]
    [TestCase("czerky_jerky", "Czerky Jerky(tm)", 311, 155, 11)]
    public void VelesVendingMachine_PreservesItsStock(
        string resref, string name, int baseItem, int model, int cost)
    {
        var root = FindRepositoryRoot();
        using var area = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Module", "git", "veles_exterior.git.json")));
        var store = area.RootElement.GetProperty("StoreList").GetProperty("value").EnumerateArray()
            .Single(store => GetWrappedString(store, "Tag") == "czerka_soda");
        using var storeBlueprint = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Module", "utm", "czerkasodas.utm.json")));
        var stock = ReadStoreItemData(store).ToArray();
        var blueprintStock = ReadStoreItemData(storeBlueprint.RootElement).ToArray();
        stock.Should().HaveCount(4);
        blueprintStock.Should().HaveCount(4);
        var placedItem = stock.Single(item => GetWrappedString(item, "TemplateResRef") == resref);
        var blueprintEntry = blueprintStock.Single(item => GetWrappedString(item, "InventoryRes") == resref);
        GetWrappedInt(placedItem, "Infinite").Should().Be(1);
        GetWrappedInt(blueprintEntry, "Infinite").Should().Be(1);

        using var itemBlueprint = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Module", "uti", $"{resref}.uti.json")));
        foreach (var item in new[] { placedItem, itemBlueprint.RootElement })
        {
            item.GetProperty("LocalizedName").GetProperty("value").GetProperty("0").GetString().Should().Be(name);
            GetWrappedInt(item, "BaseItem").Should().Be(baseItem);
            GetWrappedInt(item, "xModelPart1").Should().Be(model);
            GetWrappedInt(item, "Cost").Should().Be(cost);
            if (TryGetWrappedArray(item, "VarTable", out var variables))
                variables.EnumerateArray().Should().NotContain(variable =>
                    GetWrappedString(variable, "Name") == "NO_ECONOMY" && GetWrappedInt(variable, "Value") == 1);
        }
        JsonElement.DeepEquals(placedItem.GetProperty("PropertiesList"),
            itemBlueprint.RootElement.GetProperty("PropertiesList")).Should().BeTrue();
    }

    [Test]
    public void FoodShops_BuyNothingFromPlayers()
    {
        var root = FindRepositoryRoot();
        using var scope = new AssertionScope();

        foreach (var resref in FoodShopAreas.Keys)
        {
            using var blueprint = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Module", "utm", $"{resref}.utm.json")));
            AssertBuysNothing(blueprint.RootElement, $"the {resref} blueprint");
        }

        var foundAreas = FoodShopAreas.Keys.ToDictionary(resref => resref, _ => new List<string>());
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root.FullName, "Module", "git"), "*.git.json"))
        {
            // Area files reach 25 MB, so parse only the ones that name a food shop, or that hold a JSON escape which could hide its name.
            var text = File.ReadAllText(file);
            if (!text.Contains(@"\u", StringComparison.Ordinal) && !FoodShopAreas.Keys.Any(resref => text.Contains($"\"{resref}\"", StringComparison.Ordinal)))
                continue;

            using var document = JsonDocument.Parse(text);
            if (!TryGetWrappedArray(document.RootElement, "StoreList", out var stores))
                continue;

            var area = Path.GetFileName(file).Replace(".git.json", "", StringComparison.OrdinalIgnoreCase);
            foreach (var store in stores.EnumerateArray())
            {
                var resref = GetWrappedString(store, "ResRef");
                if (!foundAreas.TryGetValue(resref, out var areas))
                    continue;

                areas.Add(area);
                AssertBuysNothing(store, $"the {resref} store placed in {area}");
            }
        }

        foreach (var (resref, areas) in FoodShopAreas)
            foundAreas[resref].Should().Contain(areas, $"the placed copies of {resref} must be checked");
    }

    private static void AssertBuysNothing(JsonElement store, string name)
    {
        // A block list misses every base item nobody listed. A buy-only list refuses everything outside it,
        // and gold is never an inventory item, so a gold-only list buys nothing.
        // The engine drops the buy-only list when the store also has a block list, so that one must stay empty.
        ReadBaseItems(store, "WillOnlyBuy").Should()
            .Equal(new[] { (int)BaseItem.Gold }, $"{name} must refuse every player item");
        ReadBaseItems(store, "WillNotBuy").Should()
            .BeEmpty($"{name} must not have a block list, which makes the engine ignore the buy-only list");
        GetWrappedInt(store, "MarkUp").Should().Be(100, $"{name} must keep its selling prices");
    }

    private static int[] ReadBaseItems(JsonElement store, string list) =>
        TryGetWrappedArray(store, list, out var entries)
            ? entries.EnumerateArray().Select(entry => GetWrappedInt(entry, "BaseItem")).ToArray()
            : Array.Empty<int>();

    [Test]
    public void VelesOutfitters_SellTheCompleteAccessoryInventory()
    {
        var root = FindRepositoryRoot();
        using var area = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Module", "git", "veles_tradecon.git.json")));
        var store = area.RootElement.GetProperty("StoreList").GetProperty("value").EnumerateArray()
            .Single(store => GetWrappedString(store, "Tag") == "NIGHT_ACCESSORY_SHOP");
        GetWrappedString(store, "ResRef").Should().Be("night_accessory");
        var stock = ReadStoreItemData(store).ToArray();
        var resrefs = stock.Select(item => GetWrappedString(item, "TemplateResRef")).ToArray();
        resrefs.Should().HaveCount(83).And.OnlyHaveUniqueItems()
            .And.BeEquivalentTo(ReadStoreBlueprintItems(root, "night_accessory"));
        resrefs.Should().Contain(new[] { "night_cigar", "night_cigarette" });
        foreach (var item in stock)
        {
            GetWrappedInt(item, "Infinite").Should().Be(1);
            var resref = GetWrappedString(item, "TemplateResRef");
            using var blueprint = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Module", "uti", $"{resref}.uti.json")));
            foreach (var field in new[] { "LocalizedName", "BaseItem", "Cost", "PropertiesList" })
                JsonElement.DeepEquals(item.GetProperty(field), blueprint.RootElement.GetProperty(field)).Should()
                    .BeTrue($"{resref} must retain its authored {field}");
        }

        foreach (var name in new[] { "Ressa Jellin", "Varko Jellin" })
        {
            var npc = area.RootElement.GetProperty("Creature List").GetProperty("value").EnumerateArray()
                .Single(npc => npc.GetProperty("FirstName").GetProperty("value").GetProperty("0").GetString() == name);
            GetWrappedString(npc, "Conversation").Should().Be("night_viscaccess");
            GetWrappedString(npc, "ScriptDialogue").Should().Be("dialog_start");
        }
        using var conversation = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "SWLOR.Game.Server", "ConversationData", "night_viscaccess.conversation.json")));
        var storeActions = conversation.RootElement.GetProperty("Choices").EnumerateObject()
            .SelectMany(choice => choice.Value.GetProperty("Actions").EnumerateArray())
            .Where(action => action.GetProperty("Key").GetString() == "action-open-store").ToArray();
        storeActions.Should().ContainSingle();
        storeActions[0].GetProperty("Arguments")[0].GetString().Should().Be("NIGHT_ACCESSORY_SHOP");
    }

    [Test]
    public void SplitPinCook_SellsTheMenuWithoutBuyingPlayerItems()
    {
        var root = FindRepositoryRoot();
        using var blueprint = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Module", "utm", "ns_spin_menu.utm.json")));
        using var diner = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Module", "git", "ns_spindiner.git.json")));
        var cook = diner.RootElement.GetProperty("StoreList").GetProperty("value").EnumerateArray()
            .Single(store => GetWrappedString(store, "ResRef") == "ns_spin_menu");

        foreach (var store in new[] { blueprint.RootElement, cook })
        {
            // Gold cannot be sold from inventory. A block list would override the gold-only list.
            store.GetProperty("WillOnlyBuy").GetProperty("value").EnumerateArray()
                .Select(entry => GetWrappedInt(entry, "BaseItem")).Should().Equal((int)BaseItem.Gold);
            store.GetProperty("WillNotBuy").GetProperty("value").GetArrayLength().Should().Be(0);
            GetWrappedInt(store, "MarkUp").Should().Be(100);
        }
    }

    [Test]
    public void PlacedPlanetaryGeneralStores_MatchBlueprintInventory()
    {
        var root = FindRepositoryRoot();
        var expectedItemsByStore = PlanetaryGeneralStores.ToDictionary(
            store => store.Resref,
            store => ReadStoreBlueprintItems(root, store.Resref).ToArray(),
            StringComparer.OrdinalIgnoreCase);
        var foundStores = PlanetaryGeneralStores.ToDictionary(
            store => store.Resref,
            _ => 0,
            StringComparer.OrdinalIgnoreCase);
        var findings = new List<string>();

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root.FullName, "Module", "git"), "*.git.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            if (!TryGetWrappedArray(document.RootElement, "StoreList", out var stores))
                continue;

            var storeIndex = 0;
            foreach (var store in stores.EnumerateArray())
            {
                var storeResref = GetWrappedString(store, "ResRef");
                if (!expectedItemsByStore.TryGetValue(storeResref, out var expectedItems))
                {
                    storeIndex++;
                    continue;
                }

                foundStores[storeResref]++;
                var placedItems = ReadPlacedStoreItems(store).ToArray();

                // Compare inventory as multisets, not sequences: the toolset reshuffles store panes
                // on every save, so pane/item order is not stable, but the set of items sold must match.
                var missing = expectedItems.Where(item => !placedItems.Contains(item, StringComparer.OrdinalIgnoreCase)).ToArray();
                var extra = placedItems.Where(item => !expectedItems.Contains(item, StringComparer.OrdinalIgnoreCase)).ToArray();
                if (missing.Length > 0 || extra.Length > 0 || placedItems.Length != expectedItems.Length)
                {
                    findings.Add(
                        $"{Path.GetRelativePath(root.FullName, file)} store[{storeIndex}] {storeResref} does not match its UTM blueprint. " +
                        $"Missing: {string.Join(", ", missing)}. Extra: {string.Join(", ", extra)}.");
                }

                storeIndex++;
            }
        }

        foundStores.Should().OnlyContain(entry => entry.Value > 0, "each planetary general store should have at least one placed instance");
        findings.Should().BeEmpty(string.Join("\n", findings));
    }

    [Test]
    public void PlacedStoreItems_DoNotProvideForceConversion()
    {
        var root = FindRepositoryRoot();
        var findings = new List<string>();
        var checkedItems = 0;

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root.FullName, "Module", "git"), "*.git.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            if (!TryGetWrappedArray(document.RootElement, "StoreList", out var stores))
                continue;

            foreach (var store in stores.EnumerateArray())
            foreach (var item in ReadStoreItemData(store))
            {
                checkedItems++;
                if (!TryGetWrappedArray(item, "PropertiesList", out var properties))
                    continue;

                if (properties.EnumerateArray().Any(property =>
                        property.GetProperty("PropertyName").GetProperty("value").GetInt32() == (int)ItemPropertyType.WeaponDamageType &&
                        property.GetProperty("Subtype").GetProperty("value").GetInt32() == (int)CombatDamageType.Force))
                    findings.Add($"{Path.GetFileName(file)} / {GetWrappedString(store, "ResRef")} / {GetWrappedString(item, "TemplateResRef")}");
            }
        }

        checkedItems.Should().BeGreaterThan(5000, "the audit must cover the placed store corpus");
        findings.Should().BeEmpty("new merchant purchases must not carry retired Force conversion: " + string.Join(", ", findings));
    }

    [Test]
    public void PlacedStoreItems_UseBlueprintEquipmentRequirements()
    {
        var root = FindRepositoryRoot();
        var requirementsByResref = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var findings = new List<string>();
        var checkedItems = 0;

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root.FullName, "Module", "git"), "*.git.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            if (!TryGetWrappedArray(document.RootElement, "StoreList", out var stores))
                continue;

            foreach (var store in stores.EnumerateArray())
            foreach (var item in ReadStoreItemData(store))
            {
                var resref = GetWrappedString(item, "TemplateResRef");
                var blueprintFile = Path.Combine(root.FullName, "Module", "uti", $"{resref}.uti.json");
                if (string.IsNullOrWhiteSpace(resref) || !File.Exists(blueprintFile))
                    continue;

                if (!requirementsByResref.TryGetValue(resref, out var expected))
                {
                    using var blueprint = JsonDocument.Parse(File.ReadAllText(blueprintFile));
                    expected = ReadEquipmentRequirements(blueprint.RootElement);
                    requirementsByResref.Add(resref, expected);
                }

                checkedItems++;
                if (!ReadEquipmentRequirements(item).SequenceEqual(expected))
                    findings.Add($"{Path.GetFileName(file)} / {GetWrappedString(store, "ResRef")} / {resref}");
            }
        }

        checkedItems.Should().BeGreaterThan(5000, "the audit must cover the placed store corpus");
        findings.Should().BeEmpty("store copies must not retain retired perk IDs after their blueprints change: " + string.Join(", ", findings));
    }

    [Test]
    public void GuildStoreBlueprintItems_UseValidSkillRequirements()
    {
        var root = FindRepositoryRoot();
        var checkedRequirements = 0;
        foreach (var storeFile in Directory.EnumerateFiles(Path.Combine(root.FullName, "Module", "utm"), "gp_*.utm.json"))
        {
            using var store = JsonDocument.Parse(File.ReadAllText(storeFile));
            foreach (var resref in ReadStoreItems(store.RootElement, item => GetWrappedString(item, "InventoryRes")))
            {
                var blueprintFile = Path.Combine(root.FullName, "Module", "uti", $"{resref}.uti.json");
                if (!File.Exists(blueprintFile))
                    continue;

                using var blueprint = JsonDocument.Parse(File.ReadAllText(blueprintFile));
                if (!TryGetWrappedArray(blueprint.RootElement, "PropertiesList", out var properties))
                    continue;

                foreach (var property in properties.EnumerateArray())
                {
                    var type = (ItemPropertyType)GetWrappedInt(property, "PropertyName");
                    type.Should().NotBe(ItemPropertyType.UseLimitationPerk, $"guild item {resref} must not reference retired weapon/armor perks");
                    if (type != ItemPropertyType.RequiresSkill)
                        continue;

                    checkedRequirements++;
                    var skill = (SkillType)GetWrappedInt(property, "Subtype");
                    Enum.IsDefined(skill).Should().BeTrue($"guild item {resref} must require an existing skill");
                    skill.Should().NotBe(SkillType.Invalid, $"guild item {resref} must have a usable requirement");
                    GetWrappedInt(property, "CostValue").Should().BeInRange(0, 50, $"guild item {resref} must be usable within the skill cap");
                }
            }
        }

        checkedRequirements.Should().BeGreaterThan(100);
    }

    [TestCase(1, 0)]
    [TestCase(2, 10)]
    [TestCase(3, 20)]
    [TestCase(4, 30)]
    [TestCase(5, 40)]
    public void HunterRifles_RequireRifleSkillInsteadOfRetiredPerks(int tier, int requiredRank)
    {
        var root = FindRepositoryRoot();
        using var blueprint = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Module", "uti", $"h_rifle_{tier}.uti.json")));
        var properties = blueprint.RootElement.GetProperty("PropertiesList").GetProperty("value").EnumerateArray().ToArray();
        properties.Should().NotContain(property => GetWrappedInt(property, "PropertyName") == (int)ItemPropertyType.UseLimitationPerk);
        var requirement = properties.Single(property => GetWrappedInt(property, "PropertyName") == (int)ItemPropertyType.RequiresSkill);
        GetWrappedInt(requirement, "Subtype").Should().Be((int)SkillType.Rifle);
        GetWrappedInt(requirement, "CostValue").Should().Be(requiredRank);
    }

    private static IEnumerable<JsonElement> ReadStoreItemData(JsonElement store)
    {
        if (!TryGetWrappedArray(store, "StoreList", out var panes))
            yield break;
        foreach (var pane in panes.EnumerateArray())
        {
            if (!TryGetWrappedArray(pane, "ItemList", out var items))
                continue;
            foreach (var item in items.EnumerateArray())
                yield return item;
        }
    }

    private static string[] ReadEquipmentRequirements(JsonElement item)
    {
        if (!TryGetWrappedArray(item, "PropertiesList", out var properties))
            return Array.Empty<string>();

        return properties.EnumerateArray()
            .Where(property => (ItemPropertyType)GetWrappedInt(property, "PropertyName") is
                ItemPropertyType.UseLimitationPerk or ItemPropertyType.RequiresSkill or ItemPropertyType.RequiresStat)
            .Select(property => string.Join("/", new[] { "PropertyName", "Subtype", "CostTable", "CostValue", "Param1", "Param1Value" }
                .Select(field => GetWrappedInt(property, field))))
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
    }

    private static int GetWrappedInt(JsonElement element, string propertyName) =>
        element.GetProperty(propertyName).GetProperty("value").GetInt32();

    private static IEnumerable<string> BuildExpectedWeapons(int tierCount)
    {
        foreach (var weaponBase in NormalWeaponBases)
        {
            foreach (var prefix in NormalTierPrefixes.Take(tierCount))
            {
                var normalizedPrefix = prefix == "proto" && weaponBase == "longsword"
                    ? "pro"
                    : prefix;

                yield return $"{normalizedPrefix}_{weaponBase}";
            }
        }

        foreach (var resref in ElectrobladeTiers.Take(tierCount))
        {
            yield return resref;
        }

        foreach (var resref in TwinElectrobladeTiers.Take(tierCount))
        {
            yield return resref;
        }
    }

    private static IReadOnlyList<string> ReadStoreBlueprintItems(DirectoryInfo root, string storeResref)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(
            root.FullName,
            "Module",
            "utm",
            $"{storeResref}.utm.json")));

        return ReadStoreItems(document.RootElement, item => GetWrappedString(item, "InventoryRes")).ToArray();
    }

    private static IEnumerable<string> ReadPlacedStoreItems(JsonElement store)
    {
        return ReadStoreItems(store, item =>
        {
            var resref = GetWrappedString(item, "TemplateResRef");
            return string.IsNullOrWhiteSpace(resref)
                ? GetWrappedString(item, "Tag")
                : resref;
        });
    }

    private static IEnumerable<string> ReadStoreItems(JsonElement store, Func<JsonElement, string> readResref)
    {
        if (!TryGetWrappedArray(store, "StoreList", out var panes))
            yield break;

        foreach (var pane in panes.EnumerateArray())
        {
            if (!TryGetWrappedArray(pane, "ItemList", out var items))
                continue;

            foreach (var item in items.EnumerateArray())
            {
                var resref = readResref(item);
                if (!string.IsNullOrWhiteSpace(resref))
                    yield return resref;
            }
        }
    }

    private static bool TryGetWrappedArray(JsonElement element, string propertyName, out JsonElement array)
    {
        if (element.TryGetProperty(propertyName, out var wrapper) &&
            wrapper.TryGetProperty("value", out array) &&
            array.ValueKind == JsonValueKind.Array)
        {
            return true;
        }

        array = default;
        return false;
    }

    private static string GetWrappedString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var wrapper) &&
               wrapper.TryGetProperty("value", out var value)
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        directory.Should().NotBeNull("the repository root should be discoverable from the test directory");
        return directory!;
    }

    private sealed record StoreWeaponExpectation(string Resref, string Name, int WeaponTierCount);
}
