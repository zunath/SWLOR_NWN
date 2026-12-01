namespace SWLOR.Game.Server.Domain.Character
{
    /// <summary>
    /// What the temporary hit point rules tell the combat recorder: a pool about to be removed or replaced, a pool granted and
    /// a pool cut back to the cap. Character owns the interface and the combat record damage service extends it, so the
    /// recorder calls of <see cref="TemporaryHitPointEffects"/> keep their text and bind to Character (supply rule 3 of
    /// MaintainabilityRefactorDomainOrder.md).
    /// </summary>
    public interface ITemporaryHitPointRecording
    {
        /// <summary>
        /// Called before a keyed temporary-HP pool is removed or replaced. During a hit on that
        /// creature, what each pool had left is kept, so the hit's absorption is measured against
        /// that remainder instead of treating the removed pool as fully absorbed.
        /// </summary>
        void RecordTemporaryHitPointPoolRemoving(uint creature);

        /// <summary>
        /// Records a pool cut back to fit the temporary HP cap, credited to whoever granted it.
        /// </summary>
        void RecordTemporaryHitPointsTrimmed(uint target, string effectKey, int trimmed, int remaining);

        void RecordTemporaryHitPointsGranted(uint source, uint target, string effectKey, int amount, float durationSeconds);
    }
}
