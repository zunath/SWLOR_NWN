using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Companions;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Companions;

/// <summary>
/// How the companion lookup gets the droid instruction rules: it cannot take them by its constructor (the perks they read take the
/// lookup), so they register with it at boot and it builds the droid controller reader from them.
/// </summary>
[TestFixture]
public class CompanionLookupInstructionsTests
{
    private static readonly FieldInfo ReaderField = typeof(CompanionLookup).GetField("_reader", BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static readonly FieldInfo InstructionsField = typeof(DroidControllerReader).GetField("_instructions", BindingFlags.Instance | BindingFlags.NonPublic)!;

    [Test]
    public void The_lookup_has_no_reader_until_the_rules_register()
    {
        ReaderField.GetValue(new CompanionLookup()).Should().BeNull();
    }

    [Test]
    public void Registering_the_rules_builds_the_reader_from_them_and_registering_again_replaces_it()
    {
        var lookup = new CompanionLookup();
        var first = TestDroidInstructions.Create();
        var second = TestDroidInstructions.Create();

        ((IDroidInstructionsRegistry)lookup).RegisterInstructions(first);
        var firstReader = ReaderField.GetValue(lookup);
        InstructionsField.GetValue(firstReader).Should().BeSameAs(first);

        lookup.RegisterInstructions(second);
        var secondReader = ReaderField.GetValue(lookup);
        secondReader.Should().NotBeSameAs(firstReader);
        InstructionsField.GetValue(secondReader).Should().BeSameAs(second);
    }

    [Test]
    public void The_rules_register_themselves_with_the_registry_they_were_built_with()
    {
        var lookup = new CompanionLookup();
        var rules = new DroidInstructionsService(ScriptedProxy.Create<SWLOR.Game.Server.Domain.Character.IPerkService>(out _), lookup);

        rules.RegisterInstructions();

        InstructionsField.GetValue(ReaderField.GetValue(lookup)).Should().BeSameAs(rules);
    }
}
