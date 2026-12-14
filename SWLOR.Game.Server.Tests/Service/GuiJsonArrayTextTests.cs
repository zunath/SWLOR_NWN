using NUnit.Framework;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.GuiService.Component;

namespace SWLOR.Game.Server.Tests.Service;

public class GuiJsonArrayTextTests
{
    [Test]
    public void IntsAndBoolsWriteJsonArrays()
    {
        Assert.That(GuiJsonArrayText.FromInts(new GuiBindingList<int> { 0, -5, 240 }), Is.EqualTo("[0,-5,240]"));
        Assert.That(GuiJsonArrayText.FromInts(new GuiBindingList<int>()), Is.EqualTo("[]"));
        Assert.That(GuiJsonArrayText.FromBools(new GuiBindingList<bool> { true, false }), Is.EqualTo("[true,false]"));
    }

    [Test]
    public void ComboEntriesWriteLabelValuePairsWithEscapes()
    {
        var entries = new GuiBindingList<GuiComboEntry> { new("12", 12), new(@"Say ""hi"" \ go", 3) };
        Assert.That(GuiJsonArrayText.TryFromComboEntries(entries, out var json), Is.True);
        Assert.That(json, Is.EqualTo(@"[[""12"",12],[""Say \""hi\"" \\ go"",3]]"));
    }

    [TestCase("café")]
    [TestCase("line\nbreak")]
    [TestCase(null)]
    public void TextOutsidePrintableAsciiKeepsTheEngineEncoding(string label)
    {
        Assert.That(GuiJsonArrayText.TryFromComboEntries(
            new GuiBindingList<GuiComboEntry> { new("1", 1), new(label, 2) }, out _), Is.False);
        Assert.That(GuiJsonArrayText.TryFromStrings(new GuiBindingList<string> { "ok", label }, out _), Is.False);
    }
}
