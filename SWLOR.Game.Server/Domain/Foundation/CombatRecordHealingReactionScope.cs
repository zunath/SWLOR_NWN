namespace SWLOR.Game.Server.Domain.Foundation
{
    /// <summary>
    /// Holds the events of reactions to a heal that is about to be applied, so they are written
    /// after that heal. Disposing ends the reaction; the default value is inactive.
    /// </summary>
    public readonly struct CombatRecordHealingReactionScope : IDisposable
    {
        private readonly ICombatRecording _recording;
        private readonly bool _isActive;

        internal CombatRecordHealingReactionScope(ICombatRecording recording, bool isActive)
        {
            _recording = recording;
            _isActive = isActive;
        }

        public void Dispose()
        {
            if (_isActive)
                _recording.EndHealingReaction();
        }
    }
}
