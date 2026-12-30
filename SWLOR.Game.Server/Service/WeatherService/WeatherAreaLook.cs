namespace SWLOR.Game.Server.Service.WeatherService
{
    /// <summary>
    /// The sky and fog an area shows when no storm covers them.
    /// </summary>
    /// <param name="Skybox">The skybox, as a row of skyboxes.2da.</param>
    /// <param name="SunFogAmount">How thick the fog is by day.</param>
    /// <param name="MoonFogAmount">How thick the fog is by night.</param>
    /// <param name="SunFogColor">The fog colour by day, as 0xRRGGBB.</param>
    /// <param name="MoonFogColor">The fog colour by night, as 0xRRGGBB.</param>
    public sealed record WeatherAreaLook(int Skybox, int SunFogAmount, int MoonFogAmount, int SunFogColor, int MoonFogColor);
}
