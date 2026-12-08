#nullable enable
using SWLOR.Game.Server.Domain.Combat;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The dying part of the death service with its one seam answered by the test: the call into the damage taken part is written to
/// <see cref="Calls"/> and answered by <see cref="PreventFatal"/>.
/// </summary>
internal sealed class TestDeathDying : DeathDyingService
{
    public TestDeathDying()
        : base(FacadeForwarder.For<ICombatDamageTakenService>())
    {
    }

    public List<string> Calls { get; } = new();
    public bool PreventFatal { get; set; }

    protected override bool TryPreventFatalDamageAndGrantTemporaryHP(uint defender, int damage, bool restoreToOneHP)
    {
        Calls.Add($"TryPreventFatalDamage:{defender}:{damage}:{restoreToOneHP}");
        return PreventFatal;
    }
}
