using FluentAssertions;
using Newtonsoft.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service.CraftService;
using SWLOR.Game.Server.Service.CraftService.Research;

namespace SWLOR.Game.Server.Tests.Service.Research;

/// <summary>
/// A research job whose RecipeType the running build does not define (kept through a rollback that kept the database) is dormant:
/// it holds no terminal, so other players can use it, and the owner's view and the completion never reach it, so nothing throws and
/// nothing is granted or destroyed.
/// </summary>
[TestFixture]
public class ResearchTerminalRulesTests
{
    private const RecipeType Undefined = (RecipeType)999999;
    private static readonly RecipeType Defined = Enum.GetValues<RecipeType>().First(x => x != RecipeType.Invalid);
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    private static bool IsDefined(RecipeType recipe) => recipe != RecipeType.Invalid && Enum.IsDefined(recipe);

    private static ResearchJob Job(string id, string playerId, RecipeType recipe, int startedMinutesAgo, int completesInMinutes) => new()
    {
        Id = id,
        ParentPropertyId = "terminal-1",
        PlayerId = playerId,
        Recipe = recipe,
        Level = 2,
        SerializedItem = "blueprint-bytes",
        DateStarted = Now.AddMinutes(-startedMinutesAgo),
        DateCompleted = Now.AddMinutes(completesInMinutes),
        StartSequence = 7,
    };

    [Test]
    public void UndefinedRecipe_IsNotDefined()
    {
        Enum.IsDefined(Undefined).Should().BeFalse();
        IsDefined(Defined).Should().BeTrue();
    }

    [Test]
    public void DormantJobAlone_LeavesTheTerminalFree()
    {
        // In progress or complete, the dormant job holds nothing: another player opens the recipe list and starts work.
        var jobs = new[] { Job("dormant", "owner", Undefined, 120, 60) };
        ResearchTerminalRules.SelectActiveJob(jobs, IsDefined).Should().BeNull();

        var completed = new[] { Job("dormant", "owner", Undefined, 120, -60) };
        ResearchTerminalRules.SelectActiveJob(completed, IsDefined).Should().BeNull();
    }

    [Test]
    public void DefinedJob_HoldsTheTerminalBesideADormantOne()
    {
        var jobs = new[]
        {
            Job("dormant", "owner", Undefined, 120, 60),
            Job("other", "visitor", Defined, 10, 30),
        };

        ResearchTerminalRules.SelectActiveJob(jobs, IsDefined)!.Id.Should().Be("other");
    }

    [Test]
    public void WhenTheRecipeReturns_TheOlderJobHoldsTheTerminalFirst()
    {
        // A build that defines the recipe again sees both jobs; the one started first is served first, the other after it.
        var jobs = new[]
        {
            Job("other", "visitor", Defined, 10, 30),
            Job("restored", "owner", Defined, 120, -60),
        };

        ResearchTerminalRules.SelectActiveJob(jobs, IsDefined)!.Id.Should().Be("restored");
    }

    [Test]
    public void DormantJobsOwnedBy_FindsOnlyThePlayersOwnDormantJobs()
    {
        var jobs = new[]
        {
            Job("dormant", "owner", Undefined, 120, 60),
            Job("other-dormant", "someone", Undefined, 120, 60),
            Job("live", "owner", Defined, 10, 30),
        };

        ResearchTerminalRules.DormantJobsOwnedBy(jobs, "owner", IsDefined).Select(x => x.Id).Should().Equal("dormant");
        ResearchTerminalRules.DormantJobsOwnedBy(jobs, "visitor", IsDefined).Should().BeEmpty();
    }

    [Test]
    public void Rules_LeaveTheSavedJobUnchanged()
    {
        var jobs = new List<ResearchJob> { Job("dormant", "owner", Undefined, 120, -60), Job("other", "visitor", Defined, 10, 30) };
        var before = JsonConvert.SerializeObject(jobs);

        ResearchTerminalRules.SelectActiveJob(jobs, IsDefined);
        ResearchTerminalRules.DormantJobsOwnedBy(jobs, "owner", IsDefined);

        JsonConvert.SerializeObject(jobs).Should().Be(before);
        var json = JsonConvert.SerializeObject(jobs[0]);
        json.Should().Contain("\"Recipe\":999999");
        JsonConvert.DeserializeObject<ResearchJob>(json)!.Recipe.Should().Be(Undefined);
    }

    [Test]
    public void DormantJobMessage_IsPlainAscii()
    {
        ResearchTerminalRules.DormantJobMessage.Should().NotBeNullOrWhiteSpace();
        ResearchTerminalRules.DormantJobMessage.All(c => c < 128).Should().BeTrue();
    }

    [Test]
    public void TerminalAndWindows_NeverReachADormantJobsRecipe()
    {
        var craft = UndefinedStructureRulesTests.ReadSource("SWLOR.Game.Server", "Service", "Craft.cs");
        var terminal = UndefinedStructureRulesTests.ExtractMethod(craft, "public static void UseResearchTerminal()");
        terminal.Should().Contain("ResearchTerminalRules.SelectActiveJob(jobs, RecipeExists)");
        terminal.Should().Contain("ResearchTerminalRules.DormantJobsOwnedBy(jobs, playerId, RecipeExists)");
        terminal.Should().Contain("ResearchTerminalRules.DormantJobMessage");
        terminal.Should().NotContain("FirstOrDefault()");

        var view = UndefinedStructureRulesTests.ReadSource("SWLOR.Game.Server", "Feature", "GuiDefinition", "ViewModel", "ResearchViewModel.cs");
        UndefinedStructureRulesTests.ExtractMethod(view, "private ResearchJob GetJob()")
            .Should().Contain("ResearchExperimentService.GetActiveJob(_researchTerminalPropertyId)");
        UndefinedStructureRulesTests.ExtractMethod(view, "public Action ClickCompleteJob()")
            .Should().Contain("if (!Craft.TryGetRecipe(dbJob.Recipe, out var recipe))");

        var experiment = UndefinedStructureRulesTests.ReadSource("SWLOR.Game.Server", "Feature", "GuiDefinition", "ViewModel", "ResearchExperimentViewModel.cs");
        UndefinedStructureRulesTests.ExtractMethod(experiment, "protected override void Initialize(ResearchExperimentPayload initialPayload)")
            .Should().Contain("if (!Craft.TryGetRecipe(job.Recipe, out var recipe))");

        var service = UndefinedStructureRulesTests.ReadSource("SWLOR.Game.Server", "Service", "CraftService", "Research", "ResearchExperimentService.cs");
        UndefinedStructureRulesTests.ExtractMethod(service, "public static int GrantExperimentXp(uint player, ResearchJob job)")
            .Should().Contain("if (!Craft.RecipeExists(job.Recipe))");
        UndefinedStructureRulesTests.ExtractMethod(service, "public static int GrantCompletionXp(uint player, ResearchJob job, int level)")
            .Should().Contain("!Craft.RecipeExists(job.Recipe)");
        UndefinedStructureRulesTests.ExtractMethod(service, "public static ResearchJob GetActiveJob(string terminalPropertyId)")
            .Should().Contain("ResearchTerminalRules.SelectActiveJob(");
    }
}
