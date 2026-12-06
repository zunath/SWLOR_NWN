namespace SWLOR.Game.Server.Service.CombatService
{
    /// <summary>
    /// Stack built by consecutive weapon hits on one target (Sustained Fire).
    /// Switching targets, or going longer than the stack's duration without a hit, restarts it at one stack.
    /// </summary>
    public sealed class RangedRepeatedTargetStack
    {
        public uint Target { get; private set; }
        public int Stacks { get; private set; }
        public DateTime LastHit { get; private set; }

        public RangedRepeatedTargetStack(uint target, DateTime now)
        {
            Target = target;
            LastHit = now;
        }

        /// <summary>
        /// Records a weapon hit on <paramref name="target"/> at <paramref name="now"/>.
        /// Returns true when the hit raised the stack or restarted it at one stack,
        /// false when it was already at the cap.
        /// </summary>
        public bool RegisterHit(uint target, int maxStacks, DateTime now, int durationSeconds)
        {
            if (target != Target ||
                durationSeconds > 0 && (now - LastHit).TotalSeconds > durationSeconds)
            {
                // A new target or a lapsed stack starts over at one stack, which counts as a gain.
                Target = target;
                Stacks = 1;
                LastHit = now;
                return true;
            }

            var previousStacks = Stacks;
            Stacks = Math.Min(Stacks + 1, Math.Max(1, maxStacks));
            LastHit = now;
            return Stacks > previousStacks;
        }

        /// <summary>
        /// Overhead text for a hit that raised the stack.
        /// </summary>
        public static string GetStackText(int stacks, int maxStacks, int damageBonus)
        {
            return $"Sustained Fire {stacks}/{maxStacks} (+{damageBonus} DMG)";
        }
    }
}
