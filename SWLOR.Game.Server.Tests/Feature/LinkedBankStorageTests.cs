using System.Reflection;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Economy;
using SWLOR.Game.Server.Domain.Items;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Feature;

public class LinkedBankStorageTests
{
    [Test]
    public void BankService_UsesCanonicalStorageIdAndCap()
    {
        var bank = new BankService(new InMemoryDBService(), FacadeForwarder.For<IItemInventoryService>(), FacadeForwarder.For<IItemDisplayService>());
        bank.GetItemCountText(5).Should().Be("5 / 120 Items");
        bank.GetStoragePercentage(240).Should().Be(1f);

        // The constants live on the instance; the static facade is gone.
        var serviceType = typeof(BankService);
        var storageId = serviceType.GetField("StorageId", BindingFlags.NonPublic | BindingFlags.Static);
        var maxItems = serviceType.GetField("MaxItems", BindingFlags.NonPublic | BindingFlags.Static);

        storageId.Should().NotBeNull();
        storageId!.IsLiteral.Should().BeTrue();
        storageId.GetRawConstantValue().Should().Be("GLOBAL_BANK");
        maxItems.Should().NotBeNull();
        maxItems!.IsLiteral.Should().BeTrue();
        maxItems.GetRawConstantValue().Should().Be(120);
        serviceType.Assembly.GetType("SWLOR.Game.Server.Service.Bank").Should().BeNull();
    }

    [Test]
    public void BankService_OwnsBankOperations()
    {
        GetPublicBankMethod(nameof(BankService.GetItemCount), typeof(string))
            .ReturnType
            .Should()
            .Be(typeof(long));
        GetPublicBankMethod(nameof(BankService.SearchItems), typeof(string), typeof(string), typeof(int))
            .ReturnType
            .Should()
            .Be(typeof(BankItemPage));
        GetPublicBankMethod(nameof(BankService.GetDepositFailure), typeof(uint), typeof(uint))
            .ReturnType
            .Should()
            .Be(typeof(string));
        GetPublicBankMethod(nameof(BankService.DepositItem), typeof(uint), typeof(uint))
            .ReturnType
            .Should()
            .Be(typeof(InventoryItem));
        GetPublicBankMethod(nameof(BankService.WithdrawItem), typeof(uint), typeof(string))
            .ReturnType
            .Should()
            .Be(typeof(string));
        GetPublicBankMethod(nameof(BankService.GetCityBankAccessFailure), typeof(uint), typeof(uint))
            .ReturnType
            .Should()
            .Be(typeof(string));
        GetPublicBankMethod(nameof(BankService.SetCityBankId), typeof(uint), typeof(string))
            .ReturnType
            .Should()
            .Be(typeof(void));
        GetPublicBankMethod(nameof(BankService.NormalizeStorageId), typeof(InventoryItem))
            .ReturnType
            .Should()
            .Be(typeof(bool));
    }

    [Test]
    public void BankService_ConstrainsItemQueriesToGlobalBankStorage()
    {
        var db = new InMemoryDBService();
        var bank = new BankService(db, FacadeForwarder.For<IItemInventoryService>(), FacadeForwarder.For<IItemDisplayService>());

        bank.GetItemCount("player-id");
        bank.SearchItems("player-id", string.Empty, 0);

        db.Queries.Should().HaveCount(2);
        foreach (var query in db.Queries.Cast<DBQuery<InventoryItem>>())
        {
            var queryString = query.BuildQuery().QueryString;

            queryString.Should().Contain("@StorageId:GLOBAL_BANK");
            queryString.Should().Contain("@PlayerId:player\\-id");
        }
    }

    [Test]
    public void BankService_SearchQueryFiltersByNameOnlyWhenSearchTextIsGiven()
    {
        var bank = new BankService(new InMemoryDBService(), FacadeForwarder.For<IItemInventoryService>(), FacadeForwarder.For<IItemDisplayService>());
        var method = GetPrivateBankMethod("BuildSearchQuery", typeof(string), typeof(string));

        var all = ((DBQuery<InventoryItem>)method.Invoke(bank, new object[] { "player-id", string.Empty })!)
            .BuildQuery().QueryString;
        var filtered = ((DBQuery<InventoryItem>)method.Invoke(bank, new object[] { "player-id", "Wood" })!)
            .BuildQuery().QueryString;

        all.Should().Contain("@StorageId:GLOBAL_BANK").And.NotContain("@Name:");
        filtered.Should().Contain("@StorageId:GLOBAL_BANK").And.Contain("@Name:");

        // Pages need a fixed order: oldest deposit first, so the newest deposit is on the last page.
        var query = (DBQuery<InventoryItem>)method.Invoke(bank, new object[] { "player-id", "Wood" })!;
        var sortField = typeof(DBQuery<InventoryItem>).GetProperty("SortByField", BindingFlags.NonPublic | BindingFlags.Instance);
        var ascending = typeof(DBQuery<InventoryItem>).GetProperty("IsAscending", BindingFlags.NonPublic | BindingFlags.Instance);
        sortField!.GetValue(query).Should().Be(nameof(InventoryItem.DepositedTicks));
        ascending!.GetValue(query).Should().Be(true);
        typeof(InventoryItem).GetProperty(nameof(InventoryItem.DepositedTicks))!
            .GetCustomAttribute<IndexedAttribute>().Should().NotBeNull("the sort field must be indexed");
    }

    [Test]
    public void BankService_SearchItemsLoadsOnePageAndClampsThePageIndex()
    {
        // An unpaged DB search stops at 50 rows, which hid the newest deposits in banks holding more than 50 items.
        var itemsPerPage = typeof(BankService).GetField("ItemsPerPage", BindingFlags.NonPublic | BindingFlags.Static);
        itemsPerPage.Should().NotBeNull();
        itemsPerPage!.GetRawConstantValue().Should().Be(20);

        // The code now lives in the instance class; the facade only forwards.
        var root = FindRepositoryRoot();
        var source = File.ReadAllText(Path.Combine(root.FullName, "SWLOR.Game.Server", "Domain", "Economy", "BankService.cs"));
        var start = source.IndexOf("public BankItemPage SearchItems", StringComparison.Ordinal);
        var end = source.IndexOf("private DBQuery<InventoryItem> BuildSearchQuery", StringComparison.Ordinal);

        start.Should().BeGreaterThan(0);
        end.Should().BeGreaterThan(start);
        var body = source.Substring(start, end - start);
        body.Should().Contain("_db.SearchCount(BuildSearchQuery(playerId, searchText))");
        body.Should().Contain("GuiPaginationState.Create(matchCount, ItemsPerPage, pageIndex)");
        body.Should().Contain(".AddPaging(ItemsPerPage, ItemsPerPage * pagination.SelectedPageIndex)");
    }

    [TestCase(0, 0, 0, 1)]
    [TestCase(61, 0, 0, 4)]
    [TestCase(61, int.MaxValue, 3, 4)]
    [TestCase(60, 3, 2, 3)]
    [TestCase(120, 5, 5, 6)]
    public void BankPaging_ClampsToTheLastPageOfTwentyItems(long matchCount, int requested, int expectedPage, int expectedPageCount)
    {
        var pagination = SWLOR.Game.Server.Domain.UI.GuiPaginationState.Create(matchCount, 20, requested);

        pagination.SelectedPageIndex.Should().Be(expectedPage);
        pagination.PageNumbers.Count.Should().Be(expectedPageCount);
    }

    [Test]
    public void BankWindow_PagesItsListAndReloadsAfterDepositAndWithdraw()
    {
        var root = FindRepositoryRoot();
        var guiDirectory = Path.Combine(root.FullName, "SWLOR.Game.Server", "Feature", "GuiDefinition");
        var definition = File.ReadAllText(Path.Combine(guiDirectory, "BankDefinition.cs"));
        var viewModel = File.ReadAllText(Path.Combine(guiDirectory, "ViewModel", "BankViewModel.cs"));

        definition.Should().Contain("col.AddPagination(");
        definition.Should().Contain("model => model.PageNumbers");
        definition.Should().Contain("model => model.SelectedPageIndex");
        viewModel.Should().Contain("WatchOnClient(model => model.SelectedPageIndex);");
        viewModel.Should().Contain("Bank.SearchItems(playerId, SearchText, pageIndex)");
        viewModel.Should().Contain("LoadPage(int.MaxValue);");
        viewModel.Should().Contain("LoadPage(SelectedPageIndex);");
        viewModel.Should().NotContain("ItemNames.Add(");
        viewModel.Should().NotContain("ItemNames.RemoveAt(");
    }

    [Test]
    public void BankViewModel_DelegatesBankOperationsToBankService()
    {
        var root = FindRepositoryRoot();
        var source = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "ViewModel",
            "BankViewModel.cs"));

        source.Should().Contain("Bank.GetItemCount(playerId)");
        source.Should().Contain("Bank.SearchItems(playerId, SearchText, pageIndex)");
        source.Should().Contain("Bank.GetDepositFailure(Player, item)");
        source.Should().Contain("Bank.DepositItem(Player, item)");
        source.Should().Contain("Bank.WithdrawItem(Player, itemId)");
        source.Should().Contain("Bank.GetItemCountText(itemCount)");
        source.Should().NotContain("InventoryItem.BankStorageId");
        source.Should().NotContain("BankStorage.");
        source.Should().NotContain("Bank.MaxItems");
        source.Should().NotContain("new DBQuery<InventoryItem>");
        source.Should().NotContain("ObjectPlugin.Serialize");
        source.Should().NotContain("ObjectPlugin.Deserialize");
        source.Should().NotContain("ItemDisplay.IsLegacyItem");
        source.Should().NotContain("AddFieldSearch(nameof(InventoryItem.StorageId)");
    }

    [Test]
    public void RetiredBankStorageUpgradeType_IsRemovedFromPropertyUpgradeTypes()
    {
        var removedUpgradeName = "BankLevel";

        Enum.GetNames(typeof(PropertyUpgradeType)).Should().NotContain(removedUpgradeName);
        ((int)PropertyUpgradeType.MedicalCenterLevel).Should().Be(3);
        ((int)PropertyUpgradeType.StarportLevel).Should().Be(4);
        ((int)PropertyUpgradeType.CantinaLevel).Should().Be(5);
    }

    [Test]
    public void CityManagement_NoLongerExposesRetiredBankStorageUpgradeUiOrActions()
    {
        var root = FindRepositoryRoot();
        var definition = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "ManageCityDefinition.cs"));
        var viewModel = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "GuiDefinition",
            "ViewModel",
            "ManageCityViewModel.cs"));
        var removedUpgradeAction = "UpgradeBank";
        var removedUpgradeEnabledFlag = "CanUpgradeBanks";
        var removedUpgradeName = "BankUpgrade";
        var removedUpgradeTooltip = "GetBankUpgrade";

        definition.Should().NotContain("Upgrade Banks");
        definition.Should().NotContain(removedUpgradeName);
        viewModel.Should().NotContain(removedUpgradeAction);
        viewModel.Should().NotContain(removedUpgradeEnabledFlag);
        viewModel.Should().NotContain(removedUpgradeTooltip);
    }

    [Test]
    public void BankBuildingTerminals_UseCityIdOnlyForAccessGate()
    {
        var root = FindRepositoryRoot();
        var source = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR.Game.Server",
            "Feature",
            "PropertyLayoutDefinition",
            "BankLayoutDefinition.cs"));

        source.Should().Contain("GameServices.Bank.GetCityBankAccessFailure(player, bank)");
        source.Should().Contain("GameServices.Bank.SetCityBankId(placeable, cityId)");
        source.Should().Contain("SetEventScript(placeable, EventScript.Placeable_OnUsed, ScriptName.OnOpenPropertyBank)");
        source.Should().NotContain("GetLocalString(bank");
        source.Should().NotContain("SetLocalString(placeable");
        source.Should().NotContain("StorageIdLocalName");
        source.Should().NotContain("StorageItemLimitLocalName");
        source.Should().NotContain("PropertyUpgradeType.BankLevel");
    }

    [Test]
    public void BankTerminalsInPaletteAndAreas_DoNotCarryStorageConfiguration()
    {
        var root = FindRepositoryRoot();
        var bankFiles = new List<string>
        {
            Path.Combine(root.FullName, "Module", "utp", "bank_term.utp.json")
        };

        bankFiles.AddRange(Directory
            .GetFiles(Path.Combine(root.FullName, "Module", "git"), "*.git.json")
            .Where(path => File.ReadAllText(path).Contains("\"value\": \"open_bank\"")));

        bankFiles.Should().NotBeEmpty();

        foreach (var file in bankFiles)
        {
            var jObject = JObject.Parse(File.ReadAllText(file));
            var bankVarTables = FindBankVarTables(jObject).ToList();

            bankVarTables.Should().NotBeEmpty(file);

            foreach (var table in bankVarTables)
            {
                table.Should().NotContainKey("STORAGE_ID", file);
                table.Should().NotContainKey("STORAGE_ITEM_LIMIT", file);
            }
        }
    }

    [Test]
    public void LoadHint_DescribesLinkedBankStorage()
    {
        const int customTlkOffset = 16777216;
        const int bankLoadHintTlkId = 79776;

        var root = FindRepositoryRoot();
        var loadHints = File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR_Haks",
            "sw_2da",
            "loadhints.2da"));
        var tlk = JObject.Parse(File.ReadAllText(Path.Combine(
            root.FullName,
            "SWLOR_Haks",
            "sw_tlk",
            "sw_tlk.tlk.json")));
        var text = tlk["entries"]?
            .OfType<JObject>()
            .Single(entry => entry["id"]?.Value<int>() == bankLoadHintTlkId)["text"]?
            .Value<string>();

        loadHints.Should().Contain((customTlkOffset + bankLoadHintTlkId).ToString());
        text.Should().Contain("All bank terminals access the same storage");
        text.Should().NotContain("not linked");
    }

    private static IEnumerable<Dictionary<string, object>> FindBankVarTables(JToken token)
    {
        if (token is JObject jObject)
        {
            if (jObject["OnUsed"]?["value"]?.Value<string>() == "open_bank")
            {
                yield return jObject["VarTable"]?["value"] is JArray varTable
                    ? ReadVarTable(varTable)
                    : new Dictionary<string, object>();
            }

            foreach (var child in jObject.Properties().Select(property => property.Value))
            {
                foreach (var result in FindBankVarTables(child))
                {
                    yield return result;
                }
            }
        }
        else if (token is JArray jArray)
        {
            foreach (var child in jArray)
            {
                foreach (var result in FindBankVarTables(child))
                {
                    yield return result;
                }
            }
        }
    }

    private static Dictionary<string, object> ReadVarTable(JArray varTable)
    {
        var result = new Dictionary<string, object>();

        foreach (var entry in varTable.OfType<JObject>())
        {
            var name = entry["Name"]?["value"]?.Value<string>();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var value = entry["Value"]?["value"];
            if (value == null)
                continue;

            result[name] = value.Type == JTokenType.Integer
                ? (object)value.Value<int>()
                : value.Value<string>();
        }

        return result;
    }

    private static MethodInfo GetPublicBankMethod(string name, params Type[] parameterTypes)
    {
        var method = typeof(BankService).GetMethod(
            name,
            BindingFlags.Public | BindingFlags.Instance,
            null,
            parameterTypes,
            null);

        method.Should().NotBeNull();
        return method!;
    }

    private static MethodInfo GetPrivateBankMethod(string name, params Type[] parameterTypes)
    {
        var method = typeof(BankService).GetMethod(
            name,
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            parameterTypes,
            null);

        method.Should().NotBeNull();
        return method!;
    }

    private static DirectoryInfo FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);

        // Walk to the .sln rather than .git: in a git worktree .git is a file, not a directory.
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
        {
            directory = directory.Parent;
        }

        return directory ?? throw new DirectoryNotFoundException("Could not locate repository root.");
    }
}
