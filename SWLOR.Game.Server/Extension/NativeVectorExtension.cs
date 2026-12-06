using NWN.Native.API;

namespace SWLOR.Game.Server.Extension
{
    /// <summary>
    /// Value helpers for NWN.Native vectors. NWN.Native's Vector == and Equals compare the native
    /// pointers behind two wrappers, not their coordinates, so two different position fields never
    /// compare equal even when they hold the same point. Compare coordinates with these instead.
    /// </summary>
    public static class NativeVectorExtension
    {
        /// <summary>
        /// Whether two vectors hold exactly the same coordinates, as the engine's own Vector operator==
        /// compares them.
        /// </summary>
        public static bool HasSameCoordinates(this Vector a, Vector b)
        {
            return a.x == b.x && a.y == b.y && a.z == b.z;
        }

        /// <summary>
        /// The squared length of the vector, computed from its coordinates.
        /// </summary>
        public static float LengthSquared(this Vector v)
        {
            return v.x * v.x + v.y * v.y + v.z * v.z;
        }
    }
}
