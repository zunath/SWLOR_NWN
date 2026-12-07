using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

public class HeadLodColorRefreshTests
{
    private Type _world;
    private Type _refresh;

    [OneTimeSetUp]
    public void CompileProductionLoopAndWriterWithControlledNativeCalls()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln")))
            root = root.Parent;
        root.Should().NotBeNull();
        var folder = Path.Combine(root.FullName, "SWLOR.Game.Server", "Feature", "AppearanceDefinition", "TintMap");
        var serviceMethods = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(folder, "TintMapService.cs")))
            .GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(method => method.Identifier.ValueText is "CaptureLodHeadColors" or "RefreshLodHeadColors" or "WriteMaterialColor");
        var source = $$"""
            using System;
            using System.Linq;
            using System.Collections.Generic;
            using SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;
            using SWLOR.NWN.API.NWScript.Enum;
            using SWLOR.NWN.API.NWScript.Enum.Creature;
            using SWLOR.NWN.API.NWScript.Enum.Item;
            using static World;
            public static class World
            {
                public static uint OBJECT_SELF => ExecutingActor;
                public static uint ExecutingActor = 42;
                public static uint Actual = 42;
                public static bool Valid = true, Playable = true, HasHelmet, HelmetVisible;
                public static bool IsPlayer = true, InArea = true;
                public static uint Area = 7;
                public static int ColorReads, CoatReads, Coat;
                public static int Head = 316, BasePhenotype;
                public static bool UnequippedItemValid = true;
                public static BaseItem UnequippedBaseItem = BaseItem.Helmet;
                public static int HeadProjectionRefreshes;
                public static AppearanceType Appearance = AppearanceType.Human;
                public static Gender Sex = Gender.Female;
                public static string Uuid = "actor-a";
                public static readonly HashSet<string> Lods = new(StringComparer.OrdinalIgnoreCase);
                public static readonly HashSet<string> AuthoredHeads = new(StringComparer.OrdinalIgnoreCase);
                public static readonly HashSet<uint> AdditionalPlayers = new();
                public static readonly List<TintMapMaterialSelection> Selections = new();
                public static readonly List<Action> Callbacks = new();
                public static readonly List<bool> Cancelled = new();
                public static readonly List<object[]> Writes = new();
                public static readonly List<object[]> CoatCalls = new();
                public static readonly Dictionary<TintMapLayerType, TintMapColorSelection> Colors = new();
                public static int ResourceQueries;
                public static bool GetIsObjectValid(uint actor) => actor == 7 || actor == 8 || (actor == 11 ? UnequippedItemValid : actor == 9 ? HasHelmet : actor == 100 || Valid && (actor == Actual || AdditionalPlayers.Contains(actor)));
                public static bool GetIsPC(uint actor) => IsPlayer;
                public static uint GetArea(uint actor) => InArea ? Area : 0u;
                public static int Get2DARowCount(string table) => table == "headloddefs" ? AuthoredHeads.Count : throw new Exception(table);
                public static string Get2DAString(string table, string column, int row) =>
                    table == "headloddefs" && column == "MODEL" ? AuthoredHeads.OrderBy(name => name).ElementAt(row) : throw new Exception(table);
                public static uint StringToObject(string value) => uint.Parse(value);
                public static BaseItem GetBaseItemType(uint item) => UnequippedBaseItem;
                public static ObjectType GetObjectType(uint actor) => actor == 100 ? ObjectType.Invalid : ObjectType.Creature;
                public static AppearanceType GetAppearanceType(uint actor) => Appearance;
                public static Gender GetGender(uint actor) => Sex;
                public static string GetObjectUUID(uint actor) => AdditionalPlayers.Contains(actor) ? $"player-{actor}" : Uuid;
                public static uint GetObjectByUUID(string uuid) => Valid && uuid == Uuid ? Actual : 0;
                public static uint GetExitingObject() => Actual;
                public static int GetCreatureBodyPart(CreaturePart part, uint actor) => Head;
                public static uint GetItemInSlot(InventorySlot slot, uint actor) => HasHelmet ? 9u : 0u;
                public static string ResManGetAliasFor(string name, ResType type)
                { ResourceQueries++; return Lods.Contains(name) && type == ResType.LOD ? "HAK:test" : ""; }
                public static void SetMaterialShaderUniformVec4(uint actor, string material, string parameter,
                    float x, float y = 0, float z = 0, float w = 0) => Writes.Add([actor, material, parameter, x, y, z, w]);
                public static void Start() { ExecutingActor = Actual; HeadLodColorRefresh.Update(OBJECT_SELF, Selections); }
                public static void Step()
                {
                    ExecutingActor = 100;
                    for (var i = 0; i < Callbacks.Count; i++)
                        if (!Cancelled[i]) Callbacks[i]();
                }
            }
            namespace SWLOR.Game.Server.Core
            {
                public static class Scheduler
                {
                    private sealed class Subscription(int index) : IDisposable
                    { public void Dispose() => World.Cancelled[index] = true; }
                    public static IDisposable ScheduleRepeating(Action action, TimeSpan interval)
                    {
                        if (interval != TimeSpan.FromSeconds(0.5)) throw new Exception("Unexpected refresh period");
                        var index = World.Callbacks.Count;
                        World.Callbacks.Add(action); World.Cancelled.Add(false);
                        return new Subscription(index);
                    }
                }
            }
            namespace SWLOR.NWN.API.NWNX
            {
                public static class EventsPlugin
                { public static string GetEventData(string key) => "11"; }
            }
            namespace SWLOR.Game.Server.Feature.AppearanceDefinition.RacialAppearance
            {
                public static class RacialAppearanceRegistry
                { public static bool TryGet(AppearanceType value, out object result) { result = null; return World.Playable; } }
            }
            namespace SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap
            {
                public static class TintMapModelResolver
                {
                    public static IReadOnlyList<TintMapMaterialSelection> GetCurrentSelections(uint creature)
                    {
                        if (creature != World.Actual) throw new Exception("Resolver lost its creature identity");
                        return World.Selections;
                    }
                }
                public static class RobeModelRenderer
                { public static int GetBasePhenotype(uint actor) => World.BasePhenotype; }
                public static class HelmetModelRenderer
                {
                    public static bool IsShownByOwner(uint helmet) => World.HelmetVisible;
                    public static void Apply(uint creature, IReadOnlyList<TintMapMaterialSelection> selections) => World.HeadProjectionRefreshes++;
                }
                public static class ProgFxCoatRenderer
                {
                    public static int GetCoat(uint actor) { World.CoatReads++; return World.Coat; }
                    public static IReadOnlyList<string> CaptureCoatedMaterials(IReadOnlyList<TintMapMaterialSelection> selections) =>
                        selections.Select(selection => selection.Material.Resref).Distinct().ToArray();
                    public static void ReplayCapturedCoat(uint creature, IReadOnlyList<string> materials, int coat, int sequence) =>
                        World.CoatCalls.Add(new object[] { creature, materials.ToArray(), false, sequence, coat });
                    public static void Apply(uint creature, IReadOnlyList<TintMapMaterialSelection> selections,
                        bool reset, int sequence = 0) => World.CoatCalls.Add(new object[]
                            { creature, selections.Select(selection => selection.Material.Resref).ToArray(), reset, sequence });
                }
                public static class TintMapService
                {
                    {{string.Join(Environment.NewLine, serviceMethods)}}
                    private static TintMapColorSelection GetEffectiveColor(uint actor, TintMapMaterialSelection selection, TintMapLayerType layer)
                    {
                        World.ColorReads++;
                        if (actor != World.Actual || selection.PaletteSource != World.Actual || selection.CreaturePaletteSource != World.Actual)
                            throw new Exception("Deferred selections lost their creature identity");
                        return World.Colors.TryGetValue(layer, out var value) ? value : new(17, null);
                    }
                }
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
            .Split(Path.PathSeparator).Append(typeof(TintMapService).Assembly.Location)
            .Append(typeof(ObjectType).Assembly.Location).Distinct()
            .Select(path => MetadataReference.CreateFromFile(path));
        var trees = new[] { CSharpSyntaxTree.ParseText(source) }.Concat(
            new[] { "HeadLodColorRefresh.cs", "HeadLodColorRefreshSession.cs" }
                .Select(name => CSharpSyntaxTree.ParseText("using static World;\n" + File.ReadAllText(Path.Combine(folder, name)))));
        var compilation = CSharpCompilation.Create("HeadLodRefreshHarness", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        result.Success.Should().BeTrue(string.Join(Environment.NewLine, result.Diagnostics));
        var assembly = Assembly.Load(stream.ToArray());
        _world = assembly.GetType("World")!;
        _refresh = assembly.GetType(typeof(HeadLodColorRefresh).FullName!)!;
    }

    [SetUp]
    public void Reset()
    {
        _refresh.GetMethod("Clear")!.Invoke(null, null);
        Get<List<Action>>("Callbacks").Clear(); Get<List<bool>>("Cancelled").Clear();
        Writes.Clear();
        ((List<object[]>)_world.GetField("CoatCalls")!.GetValue(null)!).Clear(); Selections.Clear(); Get<HashSet<string>>("Lods").Clear(); Colors.Clear();
        Set("Actual", 42u); Set("ExecutingActor", 42u); Set("Valid", true); Set("Playable", true);
        Set("IsPlayer", true); Set("InArea", true); Set("ColorReads", 0); Set("CoatReads", 0); Set("Coat", 0);
        Set("Area", 7u);
        Get<HashSet<uint>>("AdditionalPlayers").Clear();
        Set("HasHelmet", false); Set("HelmetVisible", false); Set("Head", 316); Set("BasePhenotype", 0);
        Set("UnequippedItemValid", true); Set("UnequippedBaseItem", BaseItem.Helmet);
        Set("HeadProjectionRefreshes", 0);
        Set("Appearance", AppearanceType.Human); Set("Sex", Gender.Female); Set("Uuid", "actor-a");
        Set("ResourceQueries", 0);
        Get<HashSet<string>>("Lods").Add("pfh0_head316");
        Get<HashSet<string>>("AuthoredHeads").Clear(); Get<HashSet<string>>("AuthoredHeads").Add("pfh0_head316");
        Selections.Add(Selection("pfh0_head316", "head_mat", Enum.GetValues<TintMapLayerType>()));
        Selections.Add(Selection("pfh0_chest001", "outfit_mat", Enum.GetValues<TintMapLayerType>(), true));
    }

    [Test]
    public void CoatingReplayUsesOnlyTheHeadMaterialsAndTheCurrentRefreshSequence()
    {
        var calls = (List<object[]>)_world.GetField("CoatCalls")!.GetValue(null)!;
        Call("Start");
        Call("Step");
        calls.Should().HaveCount(2);
        foreach (var row in calls)
        {
            ((string[])row[1]).Should().Equal("head_mat");
            ((bool)row[2]).Should().BeFalse();
        }
        calls.Select(row => (int)row[3]).Should().Equal(1, 2);
    }

    [Test]
    public void OnlyHeadRowsRefreshAndEveryPaletteScalarKeepsItsValue()
    {
        Call("Start");
        Writes.Should().HaveCount(10);
        Writes.Should().OnlyContain(row => (uint)row[0] == 42 && (string)row[1] == "head_mat" && (float)row[4] == 1);
        foreach (var layer in Enum.GetValues<TintMapLayerType>())
            Writes.Single(row => (string)row[2] == TintMapMaterialRegistry.GetLayer(layer).UniformName)[3]
                .Should().Be(TintMapMaterialRegistry.GetPaletteCoordinate(layer, 17));
        Writes.Clear(); Call("Step");
        Writes.Should().HaveCount(10).And.OnlyContain(row => (string)row[1] == "head_mat" && (float)row[4] == 2);
    }

    [Test]
    public void DeferredModuleCallbackKeepsTheOriginalCreatureAndPaletteSources()
    {
        Call("Start"); Call("Step");
        Get<uint>("ExecutingActor").Should().Be(100);
        Writes.Should().HaveCount(20).And.OnlyContain(row => (uint)row[0] == 42);
    }

    [Test]
    public void ColorPublicationsReplaceTheCachedRgbOrPresetBeforeTheNextTick()
    {
        Call("Start");
        var color = new TintMapColor(144, 76, 68);
        foreach (var layer in Enum.GetValues<TintMapLayerType>()) Colors[layer] = new(17, color);
        Call("Start");
        Writes.Clear(); Call("Step");
        Writes.Should().HaveCount(10).And.OnlyContain(row => (float)row[3] == TintMapShaderColor.Encode(color));
        Colors[TintMapLayerType.Hair] = new(7, null);
        Call("Start");
        Writes.Clear(); Call("Step");
        Writes.Single(row => (string)row[2] == "rowHair")[3]
            .Should().Be(TintMapMaterialRegistry.GetPaletteCoordinate(TintMapLayerType.Hair, 7));
        Writes.Where(row => (string)row[2] != "rowHair").Should()
            .OnlyContain(row => (float)row[3] == TintMapShaderColor.Encode(color));
    }

    [Test]
    public void RepeatedPublicationsKeepOneTimerAndResourceLookup()
    {
        Call("Start"); Call("Start"); Call("Start");
        Get<List<Action>>("Callbacks").Should().ContainSingle();
        Get<int>("ResourceQueries").Should().Be(1);
    }

    [TestCase("missing-lod")]
    [TestCase("unsupported-species")]
    [TestCase("large-phenotype")]
    [TestCase("visible-helmet")]
    [TestCase("shared-outfit-material")]
    [TestCase("npc")]
    [TestCase("no-area")]
    [TestCase("redirect-only")]
    public void IneligibleTargetsNeverStartARefresh(string reason)
    {
        if (reason == "missing-lod") Get<HashSet<string>>("Lods").Clear();
        if (reason == "unsupported-species") Set("Playable", false);
        if (reason == "large-phenotype") Set("BasePhenotype", 2);
        if (reason == "visible-helmet") { Set("HasHelmet", true); Set("HelmetVisible", true); }
        if (reason == "shared-outfit-material") Selections.Add(Selection("pfh0_chest001", "head_mat", [TintMapLayerType.Metal1], true));
        if (reason == "npc") Set("IsPlayer", false);
        if (reason == "no-area") Set("InArea", false);
        if (reason == "redirect-only") Get<HashSet<string>>("AuthoredHeads").Clear();
        Call("Start");
        Writes.Should().BeEmpty(); Get<List<Action>>("Callbacks").Should().BeEmpty();
    }

    [Test]
    public void HiddenHelmetAndNormalBaseRobeRemainEligible()
    {
        Set("HasHelmet", true); Set("HelmetVisible", false); Set("BasePhenotype", 0);
        Call("Start"); Call("Step");
        Writes.Should().HaveCount(20);
    }

    [Test]
    public void ReplaysDoNotResolveColorsOrScanCoatingEffectsAgain()
    {
        Call("Start");
        for (var tick = 0; tick < 20; tick++) Call("Step");
        Get<int>("ColorReads").Should().Be(10);
        Get<int>("CoatReads").Should().Be(1);
        Writes.Should().HaveCount(210);
    }

    [TestCase(1)]
    [TestCase(10)]
    [TestCase(60)]
    [TestCase(100)]
    public void ManyPlayerSessionsReplayOnlyCachedRows(int count)
    {
        var players = Get<HashSet<uint>>("AdditionalPlayers");
        var coats = Get<List<object[]>>("CoatCalls");
        for (var index = 0; index < count; index++)
        {
            var actor = 1000u + (uint)index;
            players.Add(actor); Set("Actual", actor);
            Selections.Clear();
            Selections.Add(new("pfh0_head316", new("test", "head_mat", Enum.GetValues<TintMapLayerType>()),
                actor, actor, false, AppearanceArmor.Invalid));
            Call("Start");
        }
        Writes.Should().HaveCount(count * 10);
        Get<int>("ColorReads").Should().Be(count * 10);
        Get<int>("CoatReads").Should().Be(count);
        var durations = new List<double>();
        for (var tick = 0; tick <= 20; tick++)
        {
            Writes.Clear(); coats.Clear();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Call("Step"); watch.Stop();
            if (tick != 0) durations.Add(watch.Elapsed.TotalMilliseconds);
            Writes.Should().HaveCount(count * 10);
            coats.Should().HaveCount(count);
            Writes.Select(row => (uint)row[0]).Distinct().Should().HaveCount(count);
        }
        Get<int>("ColorReads").Should().Be(count * 10);
        Get<int>("CoatReads").Should().Be(count);
        durations.Sort();
        TestContext.Progress.WriteLine($"Managed replay harness: {count} player sessions, {count*10} color writes and {count} coat calls/tick; median {durations[durations.Count/2]:F3} ms; max {durations[^1]:F3} ms. Controlled native stubs; not server/network timing.");
    }

    [Test]
    public void CoatingPublicationsReplaceTheCapturedCoat()
    {
        Call("Start"); Set("Coat", 3); Call("Start"); Call("Step");
        var calls = Get<List<object[]>>("CoatCalls");
        calls.Select(row => (int)row[4]).Should().Equal(0, 3, 3);
        Get<int>("CoatReads").Should().Be(2);
    }

    [Test]
    public void AreaExitCancelsUntilTheDestinationPublishesItsColors()
    {
        Call("Start"); _refresh.GetMethod("OnAreaExit")!.Invoke(null, null);
        Writes.Clear(); Call("Step"); Writes.Should().BeEmpty();
        Call("Start"); Writes.Should().HaveCount(10);
        Get<List<bool>>("Cancelled").Should().Equal(true, false);
    }

    [Test]
    public void AreaChangeWithoutExitCallbackAlsoCancelsTheOldSession()
    {
        Call("Start"); Set("Area", 8u);
        Writes.Clear(); Call("Step"); Writes.Should().BeEmpty();
        Call("Start"); Writes.Should().HaveCount(10);
        Get<List<bool>>("Cancelled").Should().Equal(true, false);
    }

    [TestCase("head")]
    [TestCase("gender")]
    [TestCase("appearance")]
    [TestCase("destroyed")]
    [TestCase("reused-id")]
    [TestCase("helmet")]
    public void StaleTargetsCancelWithoutPublishingAnotherRow(string reason)
    {
        Call("Start"); Writes.Clear();
        switch (reason)
        {
            case "head": Set("Head", 15); break;
            case "gender": Set("Sex", Gender.Male); break;
            case "appearance": Set("Appearance", AppearanceType.Cathar); break;
            case "destroyed": Set("Valid", false); break;
            case "reused-id": Set("Uuid", "actor-b"); break;
            case "helmet": Set("HasHelmet", true); Set("HelmetVisible", true); break;
        }
        Call("Step");
        Writes.Should().BeEmpty(); Get<List<bool>>("Cancelled").Should().OnlyContain(value => value);
    }

    [Test]
    public void ReplacedSessionCannotBeTouchedByItsOlderQueuedCallback()
    {
        Call("Start");
        var older = Get<List<Action>>("Callbacks")[0];
        Set("Uuid", "actor-b"); Call("Start"); Writes.Clear();
        older(); Writes.Should().BeEmpty();
        Call("Step"); Writes.Should().HaveCount(10);
    }

    [Test]
    public void LeavingOrReloadingCancelsTheOwnedTimer()
    {
        Call("Start");
        _refresh.GetMethod("OnExit")!.Invoke(null, null);
        Writes.Clear(); Call("Step"); Writes.Should().BeEmpty();
        Call("Start"); _refresh.GetMethod("Clear")!.Invoke(null, null);
        Writes.Clear(); Call("Step"); Writes.Should().BeEmpty();
    }

    [Test]
    public void SequenceWrapsWithinExactPositiveFloatsAndNeverFallsBackToZero()
    {
        Call("Start");
        for (var tick = 0; tick < 4095; tick++) Call("Step");
        Writes.Should().OnlyContain(row => (float)row[4] >= 1 && (float)row[4] <= 4095);
        Writes[^1][4].Should().Be(1f);
    }

    [Test]
    public void HelmetRemovalPublishesHeadColorsBeforeAnyDeferredCallback()
    {
        Set("HasHelmet", true); Set("HelmetVisible", true); Call("Start");
        Writes.Should().BeEmpty();
        Set("HasHelmet", false);
        _refresh.GetMethod("OnHelmetUnequipped")!.Invoke(null, null);
        Writes.Should().HaveCount(10).And.OnlyContain(row => (string)row[1] == "head_mat");
        Get<int>("HeadProjectionRefreshes").Should().Be(1);
        Get<List<Action>>("Callbacks").Should().ContainSingle();
        Call("Start");
        Get<List<Action>>("Callbacks").Should().ContainSingle();
    }

    [TestCase(false, BaseItem.Helmet)]
    [TestCase(true, BaseItem.Armor)]
    public void NonHelmetOrInvalidUnequipDoesNotPublish(bool valid, BaseItem itemType)
    {
        Set("UnequippedItemValid", valid); Set("UnequippedBaseItem", itemType);
        _refresh.GetMethod("OnHelmetUnequipped")!.Invoke(null, null);
        Writes.Should().BeEmpty(); Get<List<Action>>("Callbacks").Should().BeEmpty();
        Get<int>("HeadProjectionRefreshes").Should().Be(0);
    }

    [Test]
    public void OrdinaryHeadUnequipDoesNotChangeItsProjectionOrStartATimer()
    {
        Set("Head", 15); Get<HashSet<string>>("Lods").Clear();
        _refresh.GetMethod("OnHelmetUnequipped")!.Invoke(null, null);
        Writes.Should().BeEmpty(); Get<List<Action>>("Callbacks").Should().BeEmpty();
        Get<int>("HeadProjectionRefreshes").Should().Be(0);
    }

    private T Get<T>(string field) => (T)_world.GetField(field)!.GetValue(null)!;
    private void Set(string field, object value) => _world.GetField(field)!.SetValue(null, value);
    private void Call(string method) => _world.GetMethod(method)!.Invoke(null, null);
    private List<object[]> Writes => Get<List<object[]>>("Writes");
    private List<TintMapMaterialSelection> Selections => Get<List<TintMapMaterialSelection>>("Selections");
    private Dictionary<TintMapLayerType, TintMapColorSelection> Colors => Get<Dictionary<TintMapLayerType, TintMapColorSelection>>("Colors");
    private static TintMapMaterialSelection Selection(string model, string material, TintMapLayerType[] layers, bool item = false) =>
        new(model, new("test", material, layers), item ? 10u : 42u, 42, item, AppearanceArmor.Invalid);
}
