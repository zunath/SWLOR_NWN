using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Combat;

/// <summary>When <see cref="LightsaberAudio"/> gives a saber its hum back.</summary>
[TestFixture]
public class LightsaberAudioTests
{
    private const uint Player = 11;

    [Test]
    public void RestoreAfterHidden_does_nothing_for_a_creature_that_is_gone()
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetIsObjectValid", _ => false);
        using var engineScope = NWScriptRuntime.Override(engine);

        LightsaberAudio.RestoreAfterHidden(Player);

        engine.CallsTo("ApplyEffectToObject").Should().BeEmpty();
    }

    [Test]
    public void RestoreAfterHidden_waits_while_the_player_is_still_in_stealth()
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetIsObjectValid", _ => true);
        engine.SetReturnHandler("GetActionMode", args => (ActionMode)args[1]! == ActionMode.Stealth);
        using var engineScope = NWScriptRuntime.Override(engine);

        LightsaberAudio.RestoreAfterHidden(Player);

        engine.CallsTo("ApplyEffectToObject").Should().BeEmpty("the hum is the give-away stealth hides");
        engine.CallsTo("GetItemInSlot").Should().BeEmpty("the held sabers are not even counted");
    }
}
