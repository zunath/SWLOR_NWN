using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Feature;

namespace SWLOR.Game.Server.Tests.Feature;

[TestFixture]
public class GasTrapTests
{
    [Test]
    public void EveryStockGasCloudScript_IsReplaced()
    {
        // Spelled as the base game's NW_T1_Gas*C trap scripts pass them to EffectAreaOfEffect.
        ScriptsOf(typeof(GasTrap), nameof(GasTrap.PoisonEnteringCreature)).Should().BeEquivalentTo(
            "NW_T1_GasMinoC1", "NW_T1_GasAvgC1", "NW_T1_GasStrC1", "NW_T1_GasDeadC1");
    }

    [Test]
    public void NativePoisonCleanup_RunsAtLogin()
    {
        ScriptsOf(typeof(PlayerTemporaryEffects), nameof(PlayerTemporaryEffects.RemoveNativeAfflictionsOnLogin))
            .Should().Equal(ScriptName.OnModuleEnter);
    }

    private static string[] ScriptsOf(System.Type type, string method)
    {
        return type.GetMethod(method, BindingFlags.Public | BindingFlags.Static)!
            .GetCustomAttributes<NWNEventHandler>()
            .Select(handler => handler.Script)
            .ToArray();
    }
}
