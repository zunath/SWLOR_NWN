using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// The temporary hit point rules sit in Character and tell the combat recorder through <see cref="ITemporaryHitPointRecording"/>,
/// which the recorder's damage part extends, so the rules' call text binds to a Character member and no upward edge exists.
/// </summary>
[TestFixture]
public class TemporaryHitPointRecordingTests
{
    private static readonly string[] RecordMembers =
    {
        "RecordTemporaryHitPointPoolRemoving", "RecordTemporaryHitPointsGranted", "RecordTemporaryHitPointsTrimmed",
    };

    [Test]
    public void ThePortDeclaresTheThreeRecordMembersAndTheDamagePartExtendsIt()
    {
        typeof(ITemporaryHitPointRecording).GetMethods().Select(method => method.Name).Should().BeEquivalentTo(RecordMembers);
        typeof(ICombatRecordDamageService).GetInterfaces().Should().Contain(typeof(ITemporaryHitPointRecording));
        typeof(ICombatRecordDamageService).GetMethods().Select(method => method.Name).Should().NotIntersectWith(RecordMembers);
        typeof(ITemporaryHitPointRecording).Namespace.Should().Be("SWLOR.Game.Server.Domain.Character");
    }

    [Test]
    public void TheContainersDamagePartAnswersThePort()
    {
        using var facades = new FacadeContainer();
        using var installed = facades.Install();

        var port = (ITemporaryHitPointRecording)facades.Get<ICombatRecordDamageService>();

        port.Should().BeSameAs(facades.Get<ICombatRecordDamageService>());
        port.Should().BeOfType<CombatRecordDamageService>();
    }

    [Test]
    public void ThePortMembersKeepTheirSignatures()
    {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;
        var removing = typeof(ITemporaryHitPointRecording).GetMethod("RecordTemporaryHitPointPoolRemoving", Flags)!;
        var trimmed = typeof(ITemporaryHitPointRecording).GetMethod("RecordTemporaryHitPointsTrimmed", Flags)!;
        var granted = typeof(ITemporaryHitPointRecording).GetMethod("RecordTemporaryHitPointsGranted", Flags)!;

        removing.GetParameters().Select(parameter => parameter.ParameterType).Should().Equal(typeof(uint));
        trimmed.GetParameters().Select(parameter => parameter.ParameterType).Should().Equal(typeof(uint), typeof(string), typeof(int), typeof(int));
        granted.GetParameters().Select(parameter => parameter.ParameterType)
            .Should().Equal(typeof(uint), typeof(uint), typeof(string), typeof(int), typeof(float));
        new[] { removing, trimmed, granted }.Should().OnlyContain(method => method.ReturnType == typeof(void));
    }

    [Test]
    public void TheMovedRulesNameNoCombatOrContentNamespace()
    {
        var path = Path.Combine(FindRepositoryRoot(), "SWLOR.Game.Server", "Domain", "Character", "TemporaryHitPointEffects.cs");
        var source = File.ReadAllText(path);

        source.Should().Contain("namespace SWLOR.Game.Server.Domain.Character");
        source.Should().NotContain("SWLOR.Game.Server.Domain.Combat");
        source.Should().NotContain("SWLOR.Game.Server.Feature");
        source.Should().Contain("CombatRecordDamage.RecordTemporaryHitPointPoolRemoving(");
        source.Should().Contain("CombatRecordDamage.RecordTemporaryHitPointsGranted(");
        source.Should().Contain("CombatRecordDamage.RecordTemporaryHitPointsTrimmed(");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;

        return directory?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate SWLOR.Game.Server.sln from the test directory.");
    }
}
