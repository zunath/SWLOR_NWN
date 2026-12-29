namespace SWLOR.Toolset.Domain.Render
{
    /// <summary>
    /// Helmet 223's mask reflects its own six-face environment, <c>texture9</c>, which only its game
    /// shader can read. The area viewport reflects a sphere map seen from the camera, so the faces are
    /// baked into one as they appear to a camera looking north.
    /// </summary>
    public static class AuthoredMaskReflection
    {
        private const int SphereSize = 256;
        private const int FaceSize = 64;
        private const int FaceColumns = 4;
        private const int FaceRows = 2;

        public static TextureImage? BakeSphereMap(TextureImage faces)
        {
            ArgumentNullException.ThrowIfNull(faces);
            if (faces.Width != FaceSize * FaceColumns || faces.Height != FaceSize * FaceRows)
                return null;

            var pixels = new byte[SphereSize * SphereSize * 4];
            for (var y = 0; y < SphereSize; y++)
            {
                for (var x = 0; x < SphereSize; x++)
                {
                    // The viewport maps a view-space reflection to this disc; its rim is straight away from the camera.
                    var normalX = (x + 0.5) / SphereSize * 2 - 1;
                    var normalY = 1 - (y + 0.5) / SphereSize * 2;
                    var normalZ = Math.Sqrt(Math.Max(0, 1 - normalX * normalX - normalY * normalY));
                    var (right, up, back) = normalZ > 0
                        ? (2 * normalZ * normalX, 2 * normalZ * normalY, 2 * normalZ * normalZ - 1)
                        : (0, 0, -1);
                    // Looking north, the camera's right is east (+X), its up is +Z and behind it is south (-Y).
                    SampleFace(faces, right, -back, up, pixels.AsSpan((y * SphereSize + x) * 4, 4));
                }
            }

            return new TextureImage
            {
                Width = SphereSize,
                Height = SphereSize,
                Pixels = pixels,
                SourceFormat = faces.SourceFormat
            };
        }

        /// <summary>
        /// The face lookup of <c>SampleAuthoredMetal</c> in <c>fs_rv_kotor223</c>, filtered like the game does.
        /// </summary>
        internal static void SampleFace(TextureImage faces, double x, double y, double z, Span<byte> rgba)
        {
            var (absX, absY, absZ) = (Math.Abs(x), Math.Abs(y), Math.Abs(z));
            double u, v;
            int column, row;
            if (absX >= Math.Max(absY, absZ))
                (u, v, column, row) = (-Math.Sign(x) * z / absX, -y / absX, x > 0 ? 0 : 1, 0);
            else if (absY >= absZ)
                (u, v, column, row) = (x / absY, Math.Sign(y) * z / absY, y > 0 ? 2 : 3, 0);
            else
                (u, v, column, row) = (Math.Sign(z) * x / absZ, -y / absZ, z > 0 ? 0 : 1, 1);

            var texelX = Math.Clamp((u * 0.5 + 0.5) * FaceSize - 0.5, 0, FaceSize - 1);
            var texelY = Math.Clamp((v * 0.5 + 0.5) * FaceSize - 0.5, 0, FaceSize - 1);
            var (left, bottom) = ((int)texelX, (int)texelY);
            var (blendX, blendY) = (texelX - left, texelY - bottom);
            for (var channel = 0; channel < 3; channel++)
            {
                var lower = Texel(left, bottom, channel) * (1 - blendX) + Texel(left + 1, bottom, channel) * blendX;
                var upper = Texel(left, bottom + 1, channel) * (1 - blendX) + Texel(left + 1, bottom + 1, channel) * blendX;
                rgba[channel] = (byte)Math.Round(lower * (1 - blendY) + upper * blendY);
            }
            rgba[3] = byte.MaxValue;

            // Shader rows count from the bottom; decoded images are top-first.
            int Texel(int faceX, int faceY, int channel) => faces.Pixels[
                ((faces.Height - 1 - (row * FaceSize + Math.Min(faceY, FaceSize - 1))) * faces.Width +
                 column * FaceSize + Math.Min(faceX, FaceSize - 1)) * 4 + channel];
        }
    }
}
