#nullable enable
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Creatures;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// Builds the <see cref="AIContext"/> a profile engine test needs: the services the context reads (the companion target authority, enmity,
/// the enmity attack target and stealth) are forwarded to the installed container, as the decision service passes its own.
/// </summary>
public static class TestAIContext
{
    public static AIContext Create(
        uint self,
        AITriggerType trigger,
        uint eventTarget,
        AIProfile profile,
        AIState state,
        IReadOnlyList<uint> allies) =>
        new(
            FacadeForwarder.For<ICompanionTargetAuthorityService>(),
            FacadeForwarder.For<IEnmityService>(),
            FacadeForwarder.For<IEnmityAttackService>(),
            FacadeForwarder.For<IStealthService>(),
            self,
            trigger,
            eventTarget,
            profile,
            state,
            allies);
}
