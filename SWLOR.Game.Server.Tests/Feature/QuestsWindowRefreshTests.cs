using System.Reflection;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Feature.GuiDefinition.RefreshEvent;
using SWLOR.Game.Server.Service.GuiService;
using SWLOR.Game.Server.Service.QuestService;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// The real Quests window view model, compiled against in-memory player and quest lookups, must redraw
/// the selected quest's counts on objective progress and keep the player's selection across refreshes.
/// </summary>
public class QuestsWindowRefreshTests
{
    private const string Harness = "QuestsWindowHarness";
    private Assembly _harness = null!;
    private Player _player = null!;
    private Dictionary<string, QuestDetail> _quests = null!;
    private CountingObjective _first = null!;
    private CountingObjective _second = null!;

    [OneTimeSetUp]
    public void CompileActualQuestsWindowWithInMemoryLookups()
    {
        var root = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SWLOR.Game.Server.sln"))) root = root.Parent;
        root.Should().NotBeNull();
        var viewModel = File.ReadAllText(Path.Combine(root!.FullName, "SWLOR.Game.Server", "Feature", "GuiDefinition",
                "ViewModel", "QuestsViewModel.cs"))
            .Replace("namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel", "namespace " + Harness);
        var boundaries = $$"""
            namespace {{Harness}}
            {
                public static class Native
                {
                    public static int SelectedRow;
                    public static string GetObjectUUID(uint player) => "player";
                    public static int NuiGetEventArrayIndex() => SelectedRow;
                    public static void SendMessageToPC(uint player, string text) { }
                }
                public static class DB
                {
                    public static SWLOR.Game.Server.Entity.Player Current;
                    public static T Get<T>(string id) => (T)(object)Current;
                }
                public static class Quest
                {
                    public static Dictionary<string, QuestDetail> Quests = new();
                    public static QuestDetail GetQuestByIdOrDefault(string id) => Quests.TryGetValue(id, out var quest) ? quest : null;
                    public static void AbandonQuest(uint player, string id) { }
                }
            }
            """;
        var imports = $"""
            global using System;
            global using System.Collections.Generic;
            global using SWLOR.Game.Server.Service.QuestService;
            global using static {Harness}.Native;
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(Player).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(Harness,
            [CSharpSyntaxTree.ParseText(imports), CSharpSyntaxTree.ParseText(boundaries), CSharpSyntaxTree.ParseText(viewModel)],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        result.Success.Should().BeTrue(string.Join(Environment.NewLine, result.Diagnostics));
        _harness = Assembly.Load(stream.ToArray());
    }

    [SetUp]
    public void Reset()
    {
        _first = new CountingObjective("Raiders", 5);
        _second = new CountingObjective("Ore", 3);
        _quests = new Dictionary<string, QuestDetail>
        {
            ["first"] = NewQuest("first", "First Quest", _first),
            ["second"] = NewQuest("second", "Second Quest", _second)
        };
        _player = new Player("player")
        {
            Quests = new()
            {
                ["first"] = new PlayerQuest { CurrentState = 1 },
                ["second"] = new PlayerQuest { CurrentState = 1 }
            }
        };
        _harness.GetType($"{Harness}.DB")!.GetField("Current")!.SetValue(null, _player);
        _harness.GetType($"{Harness}.Quest")!.GetField("Quests")!.SetValue(null, _quests);
    }

    private static QuestDetail NewQuest(string id, string name, IQuestObjective objective)
    {
        var quest = new QuestDetail { QuestId = id, Name = name };
        quest.States[1] = new QuestStateDetail { JournalText = name + " step one" };
        quest.States[1].AddObjective(objective);
        quest.States[2] = new QuestStateDetail { JournalText = name + " step two" };
        return quest;
    }

    /// <summary>Opens the window's list and selects the given row, as a click on it would.</summary>
    private dynamic OpenWithSelection(int row)
    {
        dynamic window = Activator.CreateInstance(_harness.GetType($"{Harness}.QuestsViewModel")!)!;
        window.Refresh(new QuestAcquiredRefreshEvent("first"));
        _harness.GetType($"{Harness}.Native")!.GetField("SelectedRow")!.SetValue(null, row);
        ((Action)window.OnClickQuest()).Invoke();
        return window;
    }

    [Test]
    public void ObjectiveProgress_RedrawsTheSelectedQuestsCountsAndKeepsTheSelection()
    {
        var window = OpenWithSelection(1);
        ((string)window.ActiveQuestDescription).Should().Contain("0 / 3 Ore");

        _second.Done = 2;
        window.Refresh(new QuestObjectiveProgressedRefreshEvent("second"));

        ((string)window.ActiveQuestDescription).Should().Contain("2 / 3 Ore");
        ((string)window.ActiveQuestName).Should().Be("Second Quest");
        ((GuiBindingList<bool>)window.QuestToggles).Should().Equal(false, true);
    }

    [Test]
    public void ObjectiveProgressOnAnotherQuest_DoesNotRebuildTheWindow()
    {
        var window = OpenWithSelection(1);
        var names = (GuiBindingList<string>)window.QuestNames;
        var reads = _second.Reads;

        _first.Done = 1;
        window.Refresh(new QuestObjectiveProgressedRefreshEvent("first"));

        _second.Reads.Should().Be(reads);
        _first.Reads.Should().Be(0);
        ((GuiBindingList<string>)window.QuestNames).Should().BeSameAs(names);
    }

    [Test]
    public void QuestStateAdvance_KeepsTheSelectedQuestAndShowsItsNextStep()
    {
        var window = OpenWithSelection(1);

        _player.Quests["second"].CurrentState = 2;
        window.Refresh(new QuestProgressedRefreshEvent("second"));

        ((string)window.ActiveQuestName).Should().Be("Second Quest");
        ((string)window.ActiveQuestDescription).Should().StartWith("Second Quest step two");
        ((GuiBindingList<bool>)window.QuestToggles).Should().Equal(false, true);
    }

    [Test]
    public void CompletingTheSelectedQuest_ClearsTheSelection()
    {
        var window = OpenWithSelection(1);

        _player.Quests["second"].DateLastCompleted = DateTime.UtcNow;
        window.Refresh(new QuestCompletedRefreshEvent("second"));

        ((string)window.ActiveQuestName).Should().Be("[Select a Quest]");
        ((GuiBindingList<string>)window.QuestNames).Should().Equal("First Quest");
        ((GuiBindingList<bool>)window.QuestToggles).Should().Equal(false);
    }

    [Test]
    public void CompletingAnotherQuest_KeepsTheSelectedQuestAtItsNewRow()
    {
        var window = OpenWithSelection(1);

        _player.Quests["first"].DateLastCompleted = DateTime.UtcNow;
        window.Refresh(new QuestCompletedRefreshEvent("first"));

        ((string)window.ActiveQuestName).Should().Be("Second Quest");
        ((GuiBindingList<bool>)window.QuestToggles).Should().Equal(true);

        _second.Done = 1;
        window.Refresh(new QuestObjectiveProgressedRefreshEvent("second"));
        ((string)window.ActiveQuestDescription).Should().Contain("1 / 3 Ore");
    }

    private sealed class CountingObjective(string name, int amount) : IQuestObjective
    {
        public int Done { get; set; }
        public int Reads { get; private set; }
        public void Initialize(uint player, string questId) { }
        public void Advance(uint player, string questId) => Done++;
        public bool IsComplete(uint player, string questId) => Done >= amount;

        public string GetCurrentStateText(uint player, string questId)
        {
            Reads++;
            return $"{Done} / {amount} {name}";
        }
    }
}
