namespace SWLOR.Game.Server.Domain.Foundation
{
    /// <summary>
    /// Pops a recorder attribution when disposed. The default value is inactive, which is what
    /// every Begin* call returns while no recording is running.
    /// </summary>
    public readonly struct CombatRecordAttributionScope : IDisposable
    {
        private readonly ICombatRecording _recording;
        private readonly int _restoreDepthPlusOne;

        internal CombatRecordAttributionScope(ICombatRecording recording, int restoreDepth)
        {
            _recording = recording;
            _restoreDepthPlusOne = restoreDepth + 1;
        }

        public void Dispose()
        {
            if (_restoreDepthPlusOne > 0)
                _recording.RestoreAttributionDepth(_restoreDepthPlusOne - 1);
        }
    }
}
