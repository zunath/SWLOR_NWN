namespace SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap
{
    /// <summary>
    /// Lossless RGB transport through the existing scalar material parameter. Palette UVs
    /// occupy [0, 1); custom RGB is the packed 24-bit color plus one, a whole number in
    /// [1, 2^24]. The client does not upload the float it receives: it prints the
    /// parameter with "%f" (six decimals) and parses that text again, so a fractional
    /// encoding loses its low bits (RGB 21,11,1 arrived as 21,10,254, bright blue).
    /// Every whole number up to 2^24 is an exact float and prints exactly.
    /// Keep the inverse in the seven tint shaders in sync.
    /// </summary>
    public static class TintMapShaderColor
    {
        public static float Encode(TintMapColor color)
        {
            var packed = (color.Red << 16) | (color.Green << 8) | color.Blue;
            return packed + 1f;
        }
    }
}
