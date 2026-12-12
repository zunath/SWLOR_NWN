using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service.NPCService;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// Every saved objective counter change must tell an open Quests window to redraw, even while
/// the quest stays on the same state (a player report: kill counts froze until the window was reopened).
/// The real objective classes and the real item collector handler run against recording boundaries.
/// </summary>
public class QuestObjectiveProgressRefreshTests
{
    private const string Harness = "QuestObjectiveRefreshHarness";
    private Assembly _harness = null!;

    [OneTimeSetUp]
    public void CompileActualObjectivesAndCollectorWithRecordingBoundaries()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln"))) root = root.Parent;
        root.Should().NotBeNull();
        var service = Path.Combine(root!.FullName, "SWLOR.Game.Server", "Service");
        string Objective(string file) => File.ReadAllText(Path.Combine(service, "QuestService", file))
            .Replace("namespace SWLOR.Game.Server.Service.QuestService", "namespace " + Harness);
        var collector = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(service, "Quest.cs"))).GetRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.Text == "DisturbItemCollector")
            .WithAttributeLists(default).ToFullString();
        var boundaries = """
            namespace QuestObjectiveRefreshHarness
            {
                public enum ObjectType { Creature = 1, Placeable = 64 }
                public enum DisturbType { Added, Removed }
                public static class Native
                {
                    public const uint OBJECT_SELF = 900;
                    public static uint Disturber = 1, DisturbedItem = 500;
                    public static int StackSize = 1;
                    public static string GetObjectUUID(uint player) => "player" + player;
                    public static DisturbType GetInventoryDisturbType() => DisturbType.Added;
                    public static void SendMessageToPC(uint player, string text) { }
                    public static uint GetLocalObject(uint target, string name) => name == "QUEST_OWNER" ? 800u : Disturber;
                    public static string GetLocalString(uint target, string name) => "quest";
                    public static uint GetLastDisturbed() => Disturber;
                    public static uint GetInventoryDisturbItem() => DisturbedItem;
                    public static string GetResRef(uint item) => "ore";
                    public static int GetItemStackSize(uint item) => StackSize;
                    public static void SetItemStackSize(uint item, int size) { }
                    public static bool GetIsObjectValid(uint target) => target != 0;
                    public static ObjectType GetObjectType(uint target) => ObjectType.Placeable;
                    public static void DestroyObject(uint target, float delay = 0f) { }
                    public static void AssignCommand(uint target, Action action) { }
                    public static void ActionStartConversation(uint target, string dialog, bool isPrivate, bool hello) { }
                }
                public static class DB
                {
                    public static readonly Dictionary<string, SWLOR.Game.Server.Entity.Player> Players = new();
                    public static T Get<T>(string id) => Players.TryGetValue(id, out var player) ? (T)(object)player : default;
                    public static void Set<T>(T value) { }
                }
                public static class Gui
                {
                    public static readonly List<(uint Player, object Event)> Published = new();
                    public static void PublishRefreshEvent<T>(uint player, T value) => Published.Add((player, value));
                }
                public static class ColorToken { public static string Green(string text) => text; }
                public static class Cache { public static string GetItemNameByResref(string resref) => resref; }
                public static class Item
                {
                    public static bool IsPlayerProducedItem(uint item) => true;
                    public static void ReturnItem(uint player, uint item) { }
                    public static void ReduceItemStack(uint item, int amount) { }
                }
                public static class ObjectPlugin
                {
                    public static string Serialize(uint item) => "item";
                    public static uint Deserialize(string item) => 501;
                }
                public static class Conversation { public static bool TryStartAssigned(uint player, uint owner) => true; }
                public class NpcGroupDetail { public string Name => "Raiders"; }
                public static class NPCGroup { public static NpcGroupDetail GetNPCGroup(NPCGroupType group) => new(); }
                public class StateDetail
                {
                    public readonly List<IQuestObjective> Objectives = new();
                    public IEnumerable<IQuestObjective> GetObjectives() => Objectives;
                }
                public class QuestDetail
                {
                    public string QuestId = "quest";
                    public string Name = "Quest";
                    public Action<uint, uint> CollectedItemHandler;
                    public readonly Dictionary<int, StateDetail> States = new() { [1] = new StateDetail() };
                }
                public static class Quest
                {
                    public static QuestDetail Current = new();
                    public static int Advances;
                    public static QuestDetail GetQuestById(string id) => Current;
                    public static QuestDetail GetQuestByIdOrDefault(string id) => id == Current.QuestId ? Current : null;
                    public static bool AdvanceQuest(uint player, uint source, string questId) { Advances++; return false; }
                    public static void ReleaseItemCollectorPlayer(uint container) { }
                    public static void DestroyItemCollector(uint container) { }
                    COLLECTOR
                }
            }
            """.Replace("COLLECTOR", collector);
        var imports = $"""
            global using System;
            global using System.Collections.Generic;
            global using System.Linq;
            global using SWLOR.Game.Server.Entity;
            global using SWLOR.Game.Server.Service.NPCService;
            global using SWLOR.Game.Server.Service.QuestService;
            global using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
            global using static {Harness}.Native;
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(Player).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(Harness,
            [
                CSharpSyntaxTree.ParseText(imports), CSharpSyntaxTree.ParseText(boundaries),
                CSharpSyntaxTree.ParseText(Objective("QuestObjectives.cs")),
                CSharpSyntaxTree.ParseText(Objective("KillTargetObjective.cs")),
                CSharpSyntaxTree.ParseText(Objective("CombatObjective.cs"))
            ],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        result.Success.Should().BeTrue(string.Join(Environment.NewLine, result.Diagnostics));
        _harness = Assembly.Load(stream.ToArray());
    }

    [SetUp]
    public void Reset()
    {
        Players.Clear();
        Published.Clear();
        var quest = _harness.GetType($"{Harness}.Quest")!;
        quest.GetField("Current")!.SetValue(null, Activator.CreateInstance(_harness.GetType($"{Harness}.QuestDetail")!));
        quest.GetField("Advances")!.SetValue(null, 0);
        Native.GetField("Disturber")!.SetValue(null, 1u);
        Native.GetField("StackSize")!.SetValue(null, 1);
    }

    private Type Native => _harness.GetType($"{Harness}.Native")!;

    private Dictionary<string, Player> Players =>
        (Dictionary<string, Player>)_harness.GetType($"{Harness}.DB")!.GetField("Players")!.GetValue(null)!;

    private List<(uint Player, object Event)> Published =>
        (List<(uint Player, object Event)>)_harness.GetType($"{Harness}.Gui")!.GetField("Published")!.GetValue(null)!;

    private PlayerQuest AddQuest(uint player)
    {
        var quest = new PlayerQuest { CurrentState = 1 };
        Players["player" + player] = new Player("player" + player) { Quests = new() { ["quest"] = quest } };
        return quest;
    }

    private dynamic NewObjective(string type, params object[] arguments)
    {
        var objectiveType = _harness.GetType($"{Harness}.{type}")!;
        var constructor = objectiveType.GetConstructors().Single();
        var parameters = constructor.GetParameters();
        var values = parameters.Select((parameter, index) =>
            index < arguments.Length ? arguments[index] : parameter.DefaultValue).ToArray();
        return constructor.Invoke(values);
    }

    private void ShouldPublishProgressFor(params uint[] players)
    {
        Published.Select(entry => entry.Player).Should().Equal(players);
        Published.Select(entry => entry.Event).Should().AllBeOfType<QuestObjectiveProgressedRefreshEvent>()
            .And.AllSatisfy(refresh => ((QuestObjectiveProgressedRefreshEvent)refresh).QuestId.Should().Be("quest"));
    }

    [Test]
    public void KillCredit_RefreshesEachCreditedPartyMembersQuestWindowBeforeTheObjectiveCompletes()
    {
        var objective = NewObjective("KillTargetObjective", NPCGroupType.Viscara_ValleyCairnmogs, 3);
        var leader = AddQuest(1);
        var member = AddQuest(2);
        leader.KillProgresses[NPCGroupType.Viscara_ValleyCairnmogs] = 3;
        member.KillProgresses[NPCGroupType.Viscara_ValleyCairnmogs] = 3;

        objective.Advance(1u, "quest");
        objective.Advance(2u, "quest");

        leader.KillProgresses[NPCGroupType.Viscara_ValleyCairnmogs].Should().Be(2);
        member.KillProgresses[NPCGroupType.Viscara_ValleyCairnmogs].Should().Be(2);
        ShouldPublishProgressFor(1u, 2u);
        ((string)objective.GetCurrentStateText(1u, "quest")).Should().StartWith("1 / 3");
    }

    [Test]
    public void KillCredit_DoesNotRefreshWhenNoCounterChanged()
    {
        var objective = NewObjective("KillTargetObjective", NPCGroupType.Viscara_ValleyCairnmogs, 3);
        AddQuest(1).KillProgresses[NPCGroupType.Viscara_ValleyCairnmogs] = 0;
        AddQuest(2);

        objective.Advance(1u, "quest");
        objective.Advance(2u, "quest");

        Published.Should().BeEmpty();
    }

    [Test]
    public void CollectItemObjectiveAdvance_RefreshesTheQuestWindow()
    {
        var objective = NewObjective("CollectItemObjective", "ore", 4);
        var quest = AddQuest(1);
        quest.ItemProgresses["ore"] = 4;

        objective.Advance(1u, "quest");

        quest.ItemProgresses["ore"].Should().Be(3);
        ShouldPublishProgressFor(1u);
    }

    [Test]
    public void CombatObjectiveAdvance_RefreshesTheQuestWindow()
    {
        var objective = NewObjective("CombatObjective", "shots", "Land shots", 5);
        var quest = AddQuest(1);
        quest.CombatProgresses["shots"] = 5;

        objective.Advance(1u, "quest");

        quest.CombatProgresses["shots"].Should().Be(4);
        ShouldPublishProgressFor(1u);
    }

    [Test]
    public void PartialItemTurnIn_RefreshesTheQuestWindowBeforeTheQuestAdvances()
    {
        var detail = _harness.GetType($"{Harness}.Quest")!.GetField("Current")!.GetValue(null)!;
        dynamic states = detail.GetType().GetField("States")!.GetValue(detail)!;
        dynamic objectives = states[1].GetType().GetField("Objectives").GetValue(states[1]);
        objectives.Add(NewObjective("CollectItemObjective", "ore", 5));
        var quest = AddQuest(1);
        quest.ItemProgresses["ore"] = 5;
        Native.GetField("StackSize")!.SetValue(null, 2);

        _harness.GetType($"{Harness}.Quest")!.GetMethod("DisturbItemCollector")!.Invoke(null, null);

        quest.ItemProgresses["ore"].Should().Be(3);
        ShouldPublishProgressFor(1u);
        _harness.GetType($"{Harness}.Quest")!.GetField("Advances")!.GetValue(null).Should().Be(1);
    }
}
