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
        typeof(GasTrap).GetMethod(nameof(GasTrap.PoisonEnteringCreature), BindingFlags.Public | BindingFlags.Static)!
            .GetCustomAttributes<NWNEventHandler>()
            .Select(handler => handler.Script)
            .Should().BeEquivalentTo("NW_T1_GasMinoC1", "NW_T1_GasAvgC1", "NW_T1_GasStrC1", "NW_T1_GasDeadC1");
    }
}
