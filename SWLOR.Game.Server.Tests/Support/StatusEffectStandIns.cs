#nullable enable
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The constructor arguments a test passes to a service that names a status effect by key, when the test's subclass answers every
/// other status call itself: the first answers the key lookup, the second also answers <c>CreateStatusEffect</c> and every typed
/// creator, both with the real key table and factory (<see cref="StatusEffectKeyAnswers"/>).
/// </summary>
public static class StatusEffectStandIns
{
    /// <summary>A stand-in of the status effect service that answers the key lookup.</summary>
    public static IStatusEffectService Keys()
    {
        var statusEffect = ScriptedProxy.Create<IStatusEffectService>(out var calls);
        calls.ScriptKeys();
        return statusEffect;
    }

    /// <summary>A stand-in of the application service that answers the key lookup and builds effects.</summary>
    public static IStatusEffectApplicationService Factory()
    {
        var application = ScriptedProxy.Create<IStatusEffectApplicationService>(out var calls);
        calls.ScriptFactory();
        return application;
    }
}
