using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>
/// The checks of the mutation requirements (P5-12h): the bodies that were the members of the three rule types, now on
/// <see cref="BeastIncubationService"/>. The check reads the weekday overrides the instance keeps; the description is a static member
/// that reads no service. Every concrete rule type must have a case in each member, found by reflection over the interface's
/// implementations.
/// </summary>
[TestFixture]
public class MutationRequirementCheckTests
{
    private const string PlayerId = "player-1";

    private BeastIncubationService _incubation = null!;

    [SetUp]
    public void SetUp()
    {
        // The mutation checks read only the weekday overrides the instance keeps, so no service is needed.
        _incubation = new BeastIncubationService(null!, null!, null!, null!, null!, null!, null!, null!, null!);
    }

    [Test]
    public void A_day_of_week_requirement_is_met_on_a_listed_day_and_names_today_otherwise()
    {
        var job = new IncubationJob { PlayerId = PlayerId };
        _incubation.SetIncubationDayOverride(PlayerId, DayOfWeek.Monday);

        _incubation.CheckRequirements(new MutationRequirementDayOfWeek(DayOfWeek.Monday), job).Should().BeEmpty();
        _incubation.CheckRequirements(new MutationRequirementDayOfWeek(DayOfWeek.Thursday, DayOfWeek.Wednesday), job)
            .Should().Be("Must be completed on Wednesday or Thursday (server time, UTC). Today is Monday.");
        _incubation.CheckRequirements(new MutationRequirementDayOfWeek(DayOfWeek.Tuesday), job)
            .Should().Be("Must be completed on Tuesday (server time, UTC). Today is Monday.");
    }

    [Test]
    public void A_day_of_week_requirement_reads_the_server_day_for_a_job_with_no_player()
    {
        var today = DateTime.UtcNow.DayOfWeek;

        _incubation.CheckRequirements(new MutationRequirementDayOfWeek(today), null!).Should().BeEmpty();
        _incubation.CheckRequirements(new MutationRequirementDayOfWeek(today), new IncubationJob()).Should().BeEmpty();
    }

    [Test]
    public void An_enzyme_requirement_names_the_first_color_the_job_lacks()
    {
        var job = new IncubationJob();
        job.LyaseColors[EnzymeColorType.Orange] = 1;
        job.IsomeraseColors[EnzymeColorType.Yellow] = 1;
        var requirement = new MutationRequirementEnzyme
        {
            LyaseEnzymeColors = { [EnzymeColorType.Orange] = 1 },
            IsomeraseEnzymeColors = { [EnzymeColorType.Yellow] = 2 },
            HydrolaseEnzymeColors = { [EnzymeColorType.Red] = 1 }
        };

        _incubation.CheckRequirements(requirement, job).Should().Be("Required Yellow isomerase enzymes: 2. This job only has: 1.");

        job.IsomeraseColors[EnzymeColorType.Yellow] = 2;
        _incubation.CheckRequirements(requirement, job).Should().Be("Required Red hydrolase enzymes: 1. This job only has: 0.");

        job.HydrolaseColors[EnzymeColorType.Red] = 1;
        _incubation.CheckRequirements(requirement, job).Should().BeEmpty();

        job.LyaseColors[EnzymeColorType.Orange] = 0;
        _incubation.CheckRequirements(requirement, job).Should().Be("Required Orange lyase enzymes: 1. This job only has: 0.");
    }

    [Test]
    public void A_minimum_chance_requirement_compares_the_percent_to_the_tenths_of_a_percent_the_job_holds()
    {
        var requirement = new MutationRequirementMinimumChance(20);

        _incubation.CheckRequirements(requirement, new IncubationJob { MutationChance = 199 })
            .Should().Be("Minimum chance not met. Required: 20, you have: 199.");
        _incubation.CheckRequirements(requirement, new IncubationJob { MutationChance = 200 }).Should().BeEmpty();
        requirement.MinimumChanceRequired.Should().Be(20);
    }

    [Test]
    public void The_descriptions_are_what_the_field_notes_print()
    {
        var enzyme = new MutationRequirementEnzyme
        {
            LyaseEnzymeColors = { [EnzymeColorType.Orange] = 2 },
            HydrolaseEnzymeColors = { [EnzymeColorType.Red] = 1 }
        };

        BeastIncubationService.GetRequirementDescription(enzyme).Should().Be("2x Orange Lyase, 1x Red Hydrolase");
        BeastIncubationService.GetRequirementDescription(new MutationRequirementEnzyme()).Should().BeEmpty();
        BeastIncubationService.GetRequirementDescription(new MutationRequirementMinimumChance(25)).Should().Be("Mutation chance at least 25%");
        BeastIncubationService.GetRequirementDescription(new MutationRequirementDayOfWeek(DayOfWeek.Friday, DayOfWeek.Monday))
            .Should().Be("Only on Monday or Friday (server time, UTC)");
    }

    [Test]
    public void An_unknown_rule_type_has_no_case_in_either_member()
    {
        var rule = new UnknownRule();

        var check = () => _incubation.CheckRequirements(rule, new IncubationJob());
        var description = () => BeastIncubationService.GetRequirementDescription(rule);

        check.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*UnknownRule*");
        description.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void Every_concrete_rule_type_has_a_case_in_both_members()
    {
        var ruleTypes = typeof(IMutationRequirement).Assembly.GetTypes()
            .Where(type => typeof(IMutationRequirement).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false })
            .ToList();
        ruleTypes.Should().BeEquivalentTo(new[]
        {
            typeof(MutationRequirementDayOfWeek), typeof(MutationRequirementEnzyme), typeof(MutationRequirementMinimumChance)
        });

        foreach (var type in ruleTypes)
        {
            var rule = (IMutationRequirement)RuntimeHelpers.GetUninitializedObject(type);

            // A case may fail on the values the uninitialized rule lacks, but never with the error of a missing case.
            Run(() => _incubation.CheckRequirements(rule, new IncubationJob()), $"{type.Name} check");
            Run(() => BeastIncubationService.GetRequirementDescription(rule), $"{type.Name} description");
        }
    }

    [Test]
    public void The_rule_types_hold_only_their_values()
    {
        foreach (var type in new[] { typeof(MutationRequirementDayOfWeek), typeof(MutationRequirementEnzyme), typeof(MutationRequirementMinimumChance) })
        {
            type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(method => !method.IsSpecialName)
                .Select(method => method.Name)
                .Should().NotContain(new[] { "CheckRequirements", "GetRequirementDescription" }, $"{type.Name} keeps its values");
        }
    }

    private sealed class UnknownRule : IMutationRequirement
    {
    }

    private static void Run(Action action, string what)
    {
        try
        {
            action();
        }
        catch (ArgumentOutOfRangeException error)
        {
            Assert.Fail($"{what} has no case: {error.Message}");
        }
        catch (Exception)
        {
            // The case ran and read a value the uninitialized rule does not hold.
        }
    }
}
