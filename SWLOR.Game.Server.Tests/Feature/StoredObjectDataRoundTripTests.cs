#nullable enable
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.MigrationDefinition;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// The saved-object reader and writer and each of its migration parts read and write the same bytes as before the
/// split into the Foundation reader (<c>StoredObjectData</c>) and the content migrations (<c>StoredObjectMigrations</c>).
/// The tests look the members up by name in either type, so the same file runs at the base (one class) and at the head (two);
/// the expected hashes were taken from the base. Server migration 32 holds the stale economy flag part now (master folded it, with
/// the dish repair, into <c>MigrateSavedObject</c>), so it is searched too.
/// </summary>
[TestFixture]
public class StoredObjectDataRoundTripTests
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly Assembly Server = typeof(HeadgearSlotMigration).Assembly;
    private static readonly Type Document = Server.GetTypes().Single(type => type.Name == "StoredObjectData" && type.Namespace!.StartsWith("SWLOR.Game.Server."));
    private static readonly Type[] Homes = new[] { "StoredObjectMigrations", "StoredObjectData", "_32_NextReleaseServerMigration" }
        .Select(name => Server.GetTypes().SingleOrDefault(type => type.Name == name && type.Namespace!.StartsWith("SWLOR.Game.Server.")))
        .Where(type => type != null).Select(type => type!).ToArray();
    private static readonly Type NodeType = Document.GetNestedType("Node", BindingFlags.NonPublic)!;

    private FacadeContainer _container = null!;
    private IDisposable _scope = null!;

    [SetUp]
    public void InstallContainer()
    {
        // The migration parts read the game's catalogs through the service lookup.
        _container = new FacadeContainer();
        _scope = _container.Install();
    }

    [TearDown]
    public void DisposeContainer()
    {
        _scope.Dispose();
        _container.Dispose();
    }

    private static MethodInfo Member(string name, Type? firstParameter = null) => Homes
        .SelectMany(home => home.GetMethods(All | BindingFlags.DeclaredOnly))
        .Single(method => method.Name == name && (firstParameter == null || method.GetParameters()[0].ParameterType == firstParameter));

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes))[..16];
    private static string Sha(string base64) => Sha(Convert.FromBase64String(base64));

    [Test]
    public void A_saved_character_file_reads_and_writes_the_same_bytes()
    {
        var bytes = Convert.FromBase64String(Encode(Character(), "BIC "));

        var document = Activator.CreateInstance(Document, All, null, new object[] { bytes }, null)!;
        var written = (byte[])Document.GetMethod("SerializeBytes", All)!.Invoke(document, null)!;

        written.Should().Equal(bytes);
    }

    [Test]
    public void A_saved_item_reads_and_writes_the_same_bytes_through_the_string_form()
    {
        var data = Encode(Item("rt_ring", 12));

        var document = Activator.CreateInstance(Document, All, null, new object[] { Convert.FromBase64String(data) }, null)!;
        var written = (string)Document.GetMethod("Serialize", All)!.Invoke(document, null)!;

        written.Should().Be(data);
    }

    [Test]
    public void The_generic_field_writes_save_the_bytes_they_always_did()
    {
        var item = Item("rt_ring", 12);
        Member("WritePart").Invoke(null, new[] { item, "ModelPart1", 300 });
        Member("WriteLocalInteger").Invoke(null, new[] { item, "ROUND_TRIP", 7 });
        Member("WriteLocalInteger").Invoke(null, new[] { item, "ROUND_TRIP", 9 });
        var parts = Member("ReadPart").Invoke(null, new[] { item, "ModelPart1" });
        var local = Member("ReadLocalInteger").Invoke(null, new[] { item, "ROUND_TRIP" });

        parts.Should().Be(300);
        local.Should().Be(9);
        Sha(Encode(item)).Should().Be(Expected("generic-writes"));
    }

    [Test]
    public void A_root_string_is_set_and_read_back_in_the_form_the_headgear_repair_saves()
    {
        var data = Encode(Item("rt_ring", 12));

        var set = (string)Member("SetRootString").Invoke(null, new object[] { data, "DROID_ITEM_ID", "round-trip" })!;
        var read = (string?)Member("ReadRootString").Invoke(null, new object[] { set, "DROID_ITEM_ID" });

        read.Should().Be("round-trip");
        Sha(set).Should().Be(Expected("root-string"));
    }

    [Test]
    public void An_item_taken_out_of_a_character_is_saved_as_a_standalone_item_without_its_position()
    {
        var item = Item("rt_ring", 12, ("Repos_PosX", 3), ("Repos_Posy", 4));

        var uti = (string)Document.GetMethod("ItemToUti", All)!.Invoke(null, new[] { item })!;

        Sha(uti).Should().Be(Expected("item-to-uti"));
    }

    [TestCase("MigrateEnzymeData")]
    [TestCase("MigrateSavedObject")]
    [TestCase("MigratePelvisData")]
    [TestCase("MigrateSavedArtwork")]
    public void A_part_that_has_nothing_to_change_reads_the_item_and_leaves_its_bytes_alone(string part)
    {
        var data = Encode(Item("rt_ring", 12));
        var arguments = new object?[] { data, null };

        var changed = (bool)Member(part).Invoke(null, arguments)!;

        changed.Should().BeFalse();
        ((string?)arguments[1] ?? data).Should().Be(data);
    }

    [Test]
    public void The_force_weapon_and_headgear_parts_hand_back_an_item_they_do_not_change_untouched()
    {
        var data = Encode(Item("rt_ring", 12));

        ((string)Member("RemoveForceWeaponEnhancements", typeof(string)).Invoke(null, new object[] { data })!).Should().Be(data);
        ((string)Member("RepairHeadgearSlots").Invoke(null, new object[] { data })!).Should().Be(data);
        Member("GetEquipmentSlotCorrection").Invoke(null, new object[] { data }).Should().BeNull();
        ((bool)Member("IsLegacyHeadgearRoot").Invoke(null, new object[] { data })!).Should().BeFalse();
    }

    [Test]
    public void A_furniture_rename_and_the_retired_appearances_leave_an_item_they_do_not_know_alone()
    {
        var item = Item("rt_ring", 12);

        ((bool)Member("RenameFurnitureItem").Invoke(null, new[] { item })!).Should().BeFalse();
        ((bool)Member("MigrateRetiredAppearances").Invoke(null, new object?[] { item, true, null })!).Should().BeFalse();
        Sha(Encode(item)).Should().Be(Sha(Encode(Item("rt_ring", 12))));
    }

    private static string Expected(string name) => Hashes[name];

    // Taken from the base (b828bbcb6a) by running these same tests there.
    private static readonly Dictionary<string, string> Hashes = new()
    {
        ["generic-writes"] = "679A473B22DDCFA3",
        ["root-string"] = "868FDE06139D5BD4",
        ["item-to-uti"] = "973B2E6600C33A13",
    };

    private static object Character() => Node(uint.MaxValue,
        Text("UUID", "round-trip-character"),
        Scalar(0, "IsDM", 0),
        List("ItemList", Item("rt_ring", 12, ("Repos_PosX", 1), ("Repos_Posy", 2))),
        List("Equip_ItemList", Item("rt_helm", 0)));

    private static object Item(string resref, int baseItem, params (string Name, int Value)[] extra)
    {
        var fields = new List<object>
        {
            Resref(resref),
            Scalar(5, "BaseItem", baseItem),
            Scalar(0, "ModelPart1", 4),
            Text("Tag", "rt_tag"),
            Scalar(2, "StackSize", 1),
        };
        foreach (var (name, value) in extra)
            fields.Add(Scalar(0, name, value));
        fields.Add(List("PropertiesList", Node(0,
            Scalar(2, "PropertyName", 29), Scalar(2, "Subtype", 0), Scalar(0, "CostTable", 7), Scalar(2, "CostValue", 5),
            Scalar(0, "Param1", 255), Scalar(0, "Param1Value", 255), Scalar(0, "ChanceAppear", 100),
            Scalar(0, "UsesPerDay", 255), Scalar(0, "Useable", 1), Text("CustomTag", ""))));
        return Node(uint.MaxValue, fields.ToArray());
    }

    private static object Node(uint type, params object[] fields)
    {
        var node = Activator.CreateInstance(NodeType, true)!;
        NodeType.GetField("Type")!.SetValue(node, type);
        var list = (System.Collections.IList)NodeType.GetField("Fields")!.GetValue(node)!;
        foreach (var field in fields) list.Add(field);
        return node;
    }

    private static object Field(uint type, string name, byte[]? data = null, params object[] children)
    {
        object? list = null;
        if (type == 15)
        {
            list = Activator.CreateInstance(typeof(List<>).MakeGenericType(NodeType))!;
            foreach (var child in children) ((System.Collections.IList)list).Add(child);
        }
        return Document.GetMethod("MakeField", All)!.Invoke(null, new[] { (object)type, name, data, list })!;
    }

    private static object Scalar(uint type, string name, int value) => Field(type, name, BitConverter.GetBytes(value));

    private static object Text(string name, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return Field(10, name, BitConverter.GetBytes(bytes.Length).Concat(bytes).ToArray());
    }

    private static object Resref(string resref)
    {
        var bytes = Encoding.ASCII.GetBytes(resref);
        return Field(11, "TemplateResRef", new[] { (byte)bytes.Length }.Concat(bytes).ToArray());
    }

    private static object List(string name, params object[] children) => Field(15, name, null, children);

    private static string Encode(object root, string fileType = "UTI ")
    {
        NodeType.GetField("Type")!.SetValue(root, uint.MaxValue);
        var document = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(Document);
        Document.GetField("_header", All)!.SetValue(document, Encoding.ASCII.GetBytes(fileType + "V3.2"));
        Document.GetField("_root", All)!.SetValue(document, root);
        return (string)Document.GetMethod("Serialize", All)!.Invoke(document, null)!;
    }
}
