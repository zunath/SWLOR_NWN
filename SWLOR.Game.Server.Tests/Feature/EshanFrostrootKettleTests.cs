using System.Linq;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Feature;

public class EshanFrostrootKettleTests
{
    [Test]
    public void SouthPatioHasOneSellerOneReadableSignAndOneShop()
    {
        using var git = Read("Module/git/sc_eshfarmland.git.json");
        using var gic = Read("Module/gic/sc_eshfarmland.gic.json");
        var area = git.RootElement;
        foreach (var list in new[] { "Creature List", "Placeable List", "StoreList" })
            Rows(area, list).Count().Should().Be(Rows(gic.RootElement, list).Count(), list);

        var seller = Tagged(area, "Creature List", "es_frost_tessa");
        Text(seller, "Conversation").Should().Be("es_frost_tessa");
        Text(seller, "ScriptDialogue").Should().Be("dialog_start");
        Value(seller, "XPosition").GetDouble().Should().BeInRange(57.5, 59.5);
        Value(seller, "YPosition").GetDouble().Should().BeInRange(10.5, 12);
        Rows(area, "Creature List").Count(c => Text(c, "Tag") == "esh_cafe_cael").Should().Be(1);

        var sign = Tagged(area, "Placeable List", "es_frost_sign");
        Text(sign, "OnUsed").Should().Be("generic_convo");
        Value(sign, "Useable").GetInt32().Should().Be(1);
        var route = Rows(sign, "VarTable").Single(v => Text(v, "Name") == "CONVERSATION");
        Text(route, "Value").Should().Be("es_frost_sign");
        Value(sign, "LocName").GetProperty("0").GetString().Should().Be("The Frostroot Kettle");

        var store = Tagged(area, "StoreList", "es_frost_shop");
        var tea = Rows(store, "StoreList").Where(row => row.TryGetProperty("ItemList", out _))
            .SelectMany(row => Rows(row, "ItemList")).Single();
        Text(tea, "TemplateResRef").Should().Be("es_frost_tea");
        Rows(tea, "PropertiesList").Should().BeEmpty();
        Value(tea, "Infinite").GetInt32().Should().Be(1);
        using var source = Read("Module/uti/es_frost_tea.uti.json");
        Rows(source.RootElement, "PropertiesList").Should().BeEmpty();
        Value(tea, "Cost").GetInt32().Should().Be(Value(source.RootElement, "Cost").GetInt32());
    }

    [Test]
    public void TessaOpensTheLocalTeaShopAndTheSignShowsItsName()
    {
        using var seller = Read("SWLOR.Game.Server/ConversationData/es_frost_tessa.conversation.json");
        var shop = seller.RootElement.GetProperty("Choices").GetProperty("shop");
        var action = shop.GetProperty("Actions").EnumerateArray().Single();
        action.GetProperty("Key").GetString().Should().Be("action-open-store");
        action.GetProperty("Arguments").EnumerateArray().Single().GetString().Should().Be("es_frost_shop");
        using var sign = Read("SWLOR.Game.Server/ConversationData/es_frost_sign.conversation.json");
        sign.RootElement.GetProperty("Nodes").GetProperty("greeting").GetProperty("Text")[0]
            .GetProperty("Text").GetString().Should().StartWith("The Frostroot Kettle.");
    }

    private static JsonElement Tagged(JsonElement e, string list, string tag) =>
        Rows(e, list).Single(r => Text(r, "Tag") == tag);
    private static JsonElement.ArrayEnumerator Rows(JsonElement e, string key) => Value(e, key).EnumerateArray();
    private static JsonElement Value(JsonElement e, string key) => e.GetProperty(key).GetProperty("value");
    private static string Text(JsonElement e, string key) => Value(e, key).GetString()!;

    private static JsonDocument Read(string path)
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName, path), Encoding.Latin1));
    }
}
