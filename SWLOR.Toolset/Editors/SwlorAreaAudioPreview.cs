using Nwn.Authoring.Areas.Properties;
using Nwn.Toolset.Avalonia.Areas.Properties;
using SWLOR.Toolset.Domain.Editors;
using SWLOR.Toolset.Services;

namespace SWLOR.Toolset.Editors
{
    /// <summary>
    /// Plays the area's chosen music or ambient sound through the toolset's sound preview, so a
    /// builder hears a track before they keep it.
    /// </summary>
    public sealed class SwlorAreaAudioPreview : IAreaAudioPreview
    {
        private readonly LookupOptionProvider _lookups;
        private readonly SoundPreviewService _player;

        public SwlorAreaAudioPreview(LookupOptionProvider lookups, SoundPreviewService player)
        {
            _lookups = lookups ?? throw new ArgumentNullException(nameof(lookups));
            _player = player ?? throw new ArgumentNullException(nameof(player));
        }

        public bool IsAvailable => _player.IsAvailable;

        /// <summary>The reason the last <see cref="Play"/> heard nothing, or null when it started.</summary>
        public string? LastError { get; private set; }

        public bool Play(AreaPropertyFieldId field, long value)
        {
            var key = field switch
            {
                AreaPropertyFieldId.MusicDay or AreaPropertyFieldId.MusicNight or AreaPropertyFieldId.MusicBattle =>
                    LookupKeys.AmbientMusic,
                AreaPropertyFieldId.AmbientSndDay or AreaPropertyFieldId.AmbientSndNight => LookupKeys.AmbientSounds,
                _ => null
            };
            var resRef = key == null ? null : _lookups.AudioResourceFor(key, value);
            if (resRef == null)
            {
                LastError = null;
                return false;
            }

            LastError = _player.Play(resRef);
            return LastError == null;
        }

        public void Stop() => _player.Stop();
    }
}
