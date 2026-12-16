using System.Text;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SWLOR.Game.Server.Service.AreaEditorService;

namespace SWLOR.Game.Server.Tests.Service.AreaEditorService;

public class AreaEditorDrawingTests
{
    /// <summary>Checks text is written as valid JSON whatever characters it holds.</summary>
    [TestCase("Grass")]
    [TestCase("Road \"North\"")]
    [TestCase("back\\slash")]
    [TestCase("tab\there")]
    [TestCase("café")]
    [TestCase("")]
    public void Text_RoundTripsThroughJson(string value)
    {
        var json = AreaEditorDrawing.Text(value);

        ((string)JToken.Parse(json)).Should().Be(value);
        json.Should().MatchRegex("^[ -~]*$", "the game reads single-byte text, so anything else is written as an escape");
    }

    /// <summary>Checks no text at all is written as an empty text, not as a missing value.</summary>
    [Test]
    public void Text_Null_IsEmptyText()
    {
        AreaEditorDrawing.Text(null).Should().Be("\"\"");
    }

    /// <summary>Checks colours, rectangles and numbers are written the way the game reads them.</summary>
    [Test]
    public void Values_AreWrittenAsNuiJson()
    {
        JObject.Parse(AreaEditorDrawing.Color(1, 2, 3)).ToString(Newtonsoft.Json.Formatting.None)
            .Should().Be("{\"r\":1,\"g\":2,\"b\":3,\"a\":255}");
        AreaEditorDrawing.Rect(1, 2.5f, 3, 4).Should().Be("{\"x\":1.0,\"y\":2.5,\"w\":3.0,\"h\":4.0}");
        AreaEditorDrawing.Number(1234.5f).Should().Be("1234.5", "numbers never use a thousands separator or a decimal comma");
        AreaEditorDrawing.Bind("Name").Should().Be("{\"bind\":\"Name\"}");
    }

    /// <summary>
    /// Checks drawing items written one after another form the row template of a list: every item that
    /// changes from row to row is marked as reading arrays, and a fixed item is not.
    /// </summary>
    [Test]
    public void Items_FormTheRowTemplateOfAList()
    {
        var json = new StringBuilder();
        AreaEditorDrawing.BeginRows(json, "canvas", 100, 20, 5, "Rows");
        AreaEditorDrawing.AppendRowRect(json, "Colors", 0, 0, 10, 10);
        AreaEditorDrawing.AppendRowPatch(json, "Shown", AreaEditorDrawing.Color(1, 2, 3), 0, 0, 10, 10);
        AreaEditorDrawing.AppendRowImage(json, "ImageShown", "Images", 0, 0, 20, 20);
        AreaEditorDrawing.AppendRowText(json, "Texts", 0, 0, 20, 10, AreaEditorDrawing.Color(255, 255, 255));
        AreaEditorDrawing.AppendLine(json, 0, 0, 10, 10, 1, AreaEditorDrawing.Color(1, 2, 3));
        AreaEditorDrawing.AppendRowLine(json, "LineShown", 0, -40, 0, 20, 1, AreaEditorDrawing.Color(1, 2, 3));
        AreaEditorDrawing.EndRows(json, 100);

        var list = JObject.Parse(json.ToString())["children"]![0]!["children"]![0]!;
        ((string)list["type"]!).Should().Be("list");
        ((string)list["id"]!).Should().Be("canvas");
        ((float)list["width"]!).Should().Be(100f + 2 * AreaEditorDrawing.ListInset);
        ((float)list["height"]!).Should().Be(100f + 2 * AreaEditorDrawing.ListInset, "five rows, twenty pixels from one to the next, and the list's edge");
        ((float)list["row_height"]!).Should().Be(20f - AreaEditorDrawing.RowGap);
        ((string)list["row_count"]!["bind"]!).Should().Be("Rows");

        var cell = (JArray)list["row_template"]![0]!;
        ((float)cell[1]!).Should().Be(100f);
        ((bool)cell[2]!).Should().BeFalse();
        var element = cell[0]!;
        element["id"].Should().BeNull();

        var items = (JArray)element["draw_list"]!;
        items.Select(item => (int)item["type"]!).Should().Equal(7, 7, 5, 4, 6, 6);
        ((bool)items[5]["arrayBinds"]!).Should().BeTrue();
        ((string)items[5]["enabled"]!["bind"]!).Should().Be("LineShown");
        ((float)items[5]["a"]!["y"]!).Should().Be(-40f, "a row may draw above itself");
        items.Take(4).Should().OnlyContain(item => (bool)item["arrayBinds"]!);
        items[4]["arrayBinds"].Should().BeNull();
        ((string)items[0]["color"]!["bind"]!).Should().Be("Colors");
        ((string)items[1]["enabled"]!["bind"]!).Should().Be("Shown");
        ((string)items[2]["enabled"]!["bind"]!).Should().Be("ImageShown");
        ((string)items[2]["image"]!["bind"]!).Should().Be("Images");
        ((string)items[3]["text"]!["bind"]!).Should().Be("Texts");
    }

    /// <summary>Checks the colour that draws nothing is fully see-through.</summary>
    [Test]
    public void Clear_IsSeeThrough()
    {
        ((int)JObject.Parse(AreaEditorDrawing.Clear)["a"]!).Should().Be(0);
    }

    /// <summary>Checks a list of entries is a JSON array, empty included.</summary>
    [Test]
    public void JsonList_WritesAnArray()
    {
        var list = new AreaEditorJsonList();
        list.ToString().Should().Be("[]");

        list.Add(AreaEditorDrawing.Text("a"));
        list.Add(AreaEditorDrawing.Text("b"));

        list.Count.Should().Be(2);
        list.ToString().Should().Be("[\"a\",\"b\"]");
        list.ToString().Should().Be("[\"a\",\"b\"]", "reading the list does not change it");
    }
}
