using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>
/// The help text of <c>/spawnegg help</c>: the module cache handler lists the beast types the catalog knows by name, twenty to a
/// line after the usage, and a rerun (a hot reload) builds the same lines again instead of adding to them.
/// </summary>
[TestFixture]
public class BeastEggHelpServiceTests
{
    public class ScriptedBeasts : DispatchProxy
    {
        public List<BeastType> Types { get; set; } = new();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name != nameof(IBeastMasteryService.GetAllBeastTypes))
                throw new NotSupportedException(targetMethod.Name);

            return Types;
        }
    }

    private ScriptedBeasts _beasts = null!;
    private BeastEggHelpService _service = null!;

    [SetUp]
    public void SetUp()
    {
        var beasts = DispatchProxy.Create<IBeastMasteryService, ScriptedBeasts>();
        _beasts = (ScriptedBeasts)(object)beasts;
        _beasts.Types = Enum.GetValues<BeastType>().Where(type => type != BeastType.Invalid).Take(25).Reverse().ToList();
        _service = new BeastEggHelpService(beasts);
    }

    [Test]
    public void A_new_service_has_no_help_line()
    {
        _service.SpawnBeastEggHelpMessages.Should().BeEmpty();
    }

    [Test]
    public void CacheSpawnBeastEggHelp_lists_the_beast_types_by_name_twenty_to_a_line_after_the_usage()
    {
        _service.CacheSpawnBeastEggHelp();

        var names = _beasts.Types.Select(type => type.ToString()).OrderBy(name => name).ToList();
        _service.SpawnBeastEggHelpMessages.Should().Equal(
            "Usage: /spawnegg <beast type>",
            "Available beast types:",
            string.Join(", ", names.Take(20)),
            string.Join(", ", names.Skip(20)));
    }

    [Test]
    public void A_rerun_builds_the_same_lines_again()
    {
        _service.CacheSpawnBeastEggHelp();
        var first = _service.SpawnBeastEggHelpMessages.ToList();

        _service.CacheSpawnBeastEggHelp();

        _service.SpawnBeastEggHelpMessages.Should().Equal(first);
    }
}
