namespace SWLOR.Game.Server.Domain.Combat
{
    /// <summary>
    /// The sound and hum of a held lightsaber or saberstaff. Everything it does runs from its event handlers on
    /// <see cref="LightsaberAudioService"/>; the members other code calls read no service and are static there. Static callers reach
    /// the container's instance of this interface through <c>GameServices.LightsaberAudio</c>.
    /// </summary>
    public interface ILightsaberAudioService
    {
    }
}
