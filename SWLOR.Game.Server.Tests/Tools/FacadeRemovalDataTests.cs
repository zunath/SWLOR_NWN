using FluentAssertions;
using NUnit.Framework;
using SWLOR.FacadeRemoval;
using SWLOR.Game.Server.Tests.Composition;

namespace SWLOR.Game.Server.Tests.Tools;

/// <summary>
/// Keeps the facade removal data in step with the rest of the branch: <c>tools/Refactor/RemovedFacades.json</c> lists
/// exactly the facades of the services and further classes <c>ConvertedServices.json</c> lists (plus member-only entries for types the
/// branch keeps outside <c>Service/</c>, whose listed members moved to services), the names
/// that are also namespace segments are written explicitly, and every handler of a removed facade is renamed to a line of
/// the handler order manifest.
/// </summary>
[TestFixture]
public class FacadeRemovalDataTests
{
    // Names a namespace hides from the imported GameServices property (Domain.Combat, Feature.AbilityDefinition.Mimicry, ...).
    private static readonly string[] HiddenNames = ["Combat", "Mimicry", "Performance", "Prospecting"];

    private static string Root => RepositoryLocator.Find(TestContext.CurrentContext.TestDirectory)!;

    private static IReadOnlyList<RemovedFacade> Data => RemovedFacadeList.Load(Path.Combine(Root, "tools", "Refactor", "RemovedFacades.json"));

    [Test]
    public void The_data_lists_exactly_the_facades_of_the_converted_services()
    {
        var listed = ConvertedServiceFixtures.Load()
            .Where(service => service.RemovedFacade is not null)
            .Select(service => service.RemovedFacade!)
            .OrderBy(name => name, StringComparer.Ordinal);

        Data.Where(facade => KeptType(facade) == null).Select(facade => facade.FullName).Should().Equal(listed);
        Data.Select(facade => facade.Facade).Should().BeInAscendingOrder(StringComparer.Ordinal);
        Data.Should().Contain(facade => facade.Facade == "Taxi").And.Contain(facade => facade.Facade == "ServerTask");
    }

    [Test]
    public void Every_moved_member_of_a_kept_type_is_a_member_of_its_owner_and_left_the_type()
    {
        // A type master keeps outside Service/ whose public members moved to services (UsePerkFeat): its entry lists only the moved
        // members, so the sync rewrites master's callers of those, and the type keeps the members it does not list.
        var kept = Data.Where(facade => KeptType(facade) != null).ToList();
        kept.Should().Contain(facade => facade.Facade == "UsePerkFeat");

        foreach (var facade in kept)
        {
            facade.Constants.Should().BeEmpty($"{facade.Facade} stays a type, so none of its constants moved");
            AssertOwnersHoldTheMembers(facade);
            var declared = KeptType(facade)!.GetMethods(All).Select(method => method.Name).ToHashSet(StringComparer.Ordinal);
            facade.Members!.Should().OnlyContain(member => !declared.Contains(member.Name),
                $"a member the entry lists left {facade.Facade}, or the sync would rewrite a call to one it keeps");
        }
    }

    // A member-only entry for a type the branch keeps outside SWLOR.Game.Server.Service under a name no converted service has:
    // that type, or null for the facade of a converted service.
    private static Type? KeptType(RemovedFacade facade)
    {
        if (facade.Members == null || facade.Facade.Contains('.') || ConvertedNames.Contains(facade.Name))
            return null;

        return ServerAssembly.GetTypes().SingleOrDefault(type =>
            type.Name == facade.Facade && !type.IsNested && type.Namespace != RemovedFacade.ServiceNamespace);
    }

    private static HashSet<string> ConvertedNames => ConvertedServiceFixtures.Load().Select(service => service.Name).ToHashSet(StringComparer.Ordinal);

    private static System.Reflection.Assembly ServerAssembly => typeof(SWLOR.Game.Server.Composition.CompositionRoot).Assembly;

    private const System.Reflection.BindingFlags All = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly;

    private static void AssertOwnersHoldTheMembers(RemovedFacade facade)
    {
        const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
        // An accessor owner is the interface its property returns (I<Owner>Service, or I<Owner> for a store such as
        // AbilityImpactState); that interface may extend another one.
        var interfaces = ServerAssembly.GetTypes().Where(type => type.IsInterface && type.Namespace!.StartsWith("SWLOR.Game.Server.Domain.", StringComparison.Ordinal)).ToList();
        foreach (var member in facade.Members!)
        {
            var owner = member.IsAccessorProperty
                ? interfaces.SingleOrDefault(type => type.Name == $"I{member.Owner}Service") ?? interfaces.Single(type => type.Name == $"I{member.Owner}")
                : ServerAssembly.GetType(member.Owner, throwOnError: true)!;
            owner.GetInterfaces().Prepend(owner).SelectMany(type => type.GetMethods(Any))
                .Should().Contain(method => method.Name == member.Name,
                $"{member.Owner} holds {member.Name}, which the tool rewrites the call to");
        }
    }

    [Test]
    public void A_name_that_is_also_a_namespace_segment_is_written_explicitly()
    {
        Data.Where(facade => HiddenNames.Contains(facade.Name)).Should().OnlyContain(facade => facade.Explicit,
            "a namespace of the same name hides the imported property, so callers write GameServices.<Name>");
    }

    [TestCase("Combat")]
    [TestCase("Ability")]
    [TestCase("Stat")]
    [TestCase("Item")]
    [TestCase("Skill")]
    [TestCase("TwinPistolEquipment")]
    public void Every_member_of_a_split_facade_is_a_member_of_its_owner(string facadeName)
    {
        // Combat's members went to its parts, its service and its rules; Ability's go to its parts as the ability split
        // moves them, the rest stay on Ability; Stat's go to its parts as the stat split moves them, the rest stay
        // on Stat; Item's go to its parts as the item split moves them, the rest stay on Item; Skill's go to its rank, weapon
        // and XP parts; the Twin Pistol requirement skill went to the item requirement part, the rest stay on TwinPistolEquipment.
        var facade = Data.Single(candidate => candidate.Facade == facadeName);
        facade.IsSplit.Should().BeTrue($"{facadeName}'s members went to more than one class");
        AssertOwnersHoldTheMembers(facade);

        foreach (var constant in facade.Constants)
            ServerAssembly.GetType(constant.Owner, throwOnError: true)!.GetField(constant.Name).Should().NotBeNull($"{constant.Owner} holds the constant {constant.Name}");
    }

    [Test]
    public void Every_handler_of_a_removed_facade_is_renamed_to_a_line_of_the_manifest()
    {
        var manifest = File.ReadAllLines(Path.Combine(Root, "SWLOR.Game.Server", "Core", "ScriptHandlerOrder.txt"))
            .Select(line => line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length == 2 && (parts[0] == "action" || parts[0] == "conditional"))
            .Select(parts => parts[1])
            .ToHashSet(StringComparer.Ordinal);
        var renames = ConvertedServiceFixtures.HandlerRenames()
            .Where(rename => Data.Any(facade => rename.Master.StartsWith(facade.FullName + ".", StringComparison.Ordinal)))
            .ToList();

        renames.Should().Contain(("SWLOR.Game.Server.Service.Taxi.LoadTaxiDestinations", "SWLOR.Game.Server.Domain.World.TaxiService.LoadTaxiDestinations"));
        renames.Should().OnlyContain(rename => manifest.Contains(rename.Branch) && !manifest.Contains(rename.Master),
            "the manifest line keeps its position and takes the instance method's name");
    }
}
