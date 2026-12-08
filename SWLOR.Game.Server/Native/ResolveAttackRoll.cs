using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Foundation;

namespace SWLOR.Game.Server.Native
{
    /// <summary>
    /// The install of the native attack roll hook, the attack result constants the roll parts write, and the test for a
    /// landed result. The roll itself is <see cref="SWLOR.Game.Server.Domain.Combat.ICombatAttackRollService"/>.
    /// </summary>
    public sealed unsafe class ResolveAttackRoll
    {
        private readonly IHookControl _hooks;

        public ResolveAttackRoll(IHookControl hooks)
        {
            _hooks = hooks;
        }

        // Attack result constants
        internal const int AttackResultAutomaticHit = 7;
        internal const int AttackResultRegularHit = 1;
        internal const int AttackResultDeflect = 2;
        internal const int AttackResultCriticalHit = 3;
        internal const int AttackResultMiss = 4;

        // Default values
        internal const int DefaultMissedBy = 1;
        internal const int DefaultToHitMod = 1;
        internal const int DefaultToHitRoll = 1;

        [BootPhase(BootReload.NativeHook)]
        [NWNEventHandler(ScriptName.OnModuleLoad)]
        public void RegisterHook()
        {
            _hooks.Enable(NativeHookId.ResolveAttackRoll);
        }

        /// <summary>
        /// Returns whether the native attack result represents a landed hit. The damage-roll hook
        /// also runs for attacks that the engine later discards, so on-hit riders must use this
        /// result instead of treating every damage calculation as a successful attack.
        /// </summary>
        internal static bool IsSuccessfulAttackResult(int attackResultType)
        {
            return attackResultType == AttackResultAutomaticHit ||
                   attackResultType == AttackResultRegularHit ||
                   attackResultType == AttackResultCriticalHit;
        }
    }
}
