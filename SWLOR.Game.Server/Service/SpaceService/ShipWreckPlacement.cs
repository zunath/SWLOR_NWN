using System;
using System.Numerics;

namespace SWLOR.Game.Server.Service.SpaceService
{
    /// <summary>
    /// Where a destroyed ship's wreck appears and how large it is drawn. A ship's loot container is created where the
    /// ship died, so the wreck is set behind the ship, clear of the container, and shrunk to the ship's size: one wreck
    /// model is shared by every Small, Medium and Large ship, and at full size it is about 10 m across, which buried a
    /// small fighter's loot.
    /// </summary>
    public static class ShipWreckPlacement
    {
        /// <summary>How far, in meters, the Small, Medium and Large wreck model reaches from its origin at full size.</summary>
        public const float WreckRadius = 5.5f;

        /// <summary>How far, in meters, the Capital wreck model reaches from its origin.</summary>
        public const float CapitalWreckRadius = 11.5f;

        /// <summary>The gap, in meters, kept between the wreck's edge and the loot container.</summary>
        public const float LootClearance = 2f;

        /// <summary>Distance, in meters, the wreck's origin keeps from the area's outer boundary.</summary>
        public const float EdgeMargin = 0.5f;

        /// <summary>The size the wreck model is drawn at for a ship of this size (1 is the model's own size).</summary>
        public static float Scale(ShipSize size) =>
            size switch
            {
                ShipSize.Small => 0.4f,
                ShipSize.Medium => 0.6f,
                ShipSize.Large => 0.85f,
                _ => 1f
            };

        /// <summary>How far, in meters, the wreck's origin is set from where the ship died.</summary>
        public static float Offset(ShipSize size) =>
            (size == ShipSize.Capital ? CapitalWreckRadius : WreckRadius) * Scale(size) + LootClearance;

        /// <summary>The directions tried for the wreck, relative to the ship's facing: behind, ahead, the sides, then the diagonals.</summary>
        private static readonly float[] _directions = { 180f, 0f, 90f, 270f, 135f, 225f, 45f, 315f };

        /// <summary>
        /// The wreck's position: <see cref="Offset"/> meters from where the ship died, behind it when that is inside the
        /// area, otherwise in the first of the other <see cref="_directions"/> that is. When none fits (an area smaller
        /// than the wreck), the spot kept inside the area that lies farthest from the loot.
        /// </summary>
        /// <param name="shipPosition">Where the ship died.</param>
        /// <param name="facing">The ship's facing in degrees (0 is east, counter-clockwise).</param>
        /// <param name="size">The ship's size.</param>
        /// <param name="areaWidth">The area's width in meters.</param>
        /// <param name="areaHeight">The area's height in meters.</param>
        public static Vector3 GetPosition(Vector3 shipPosition, float facing, ShipSize size, float areaWidth, float areaHeight)
        {
            // The loot container is kept inside the area the same way (CorpsePlacement), so measure from there.
            var loot = Clamp(shipPosition, areaWidth, areaHeight);
            var offset = Offset(size);
            var best = loot;
            var bestDistance = -1f;

            foreach (var direction in _directions)
            {
                var radians = (facing + direction) * MathF.PI / 180f;
                var candidate = loot + new Vector3(MathF.Cos(radians), MathF.Sin(radians), 0f) * offset;
                if (IsInside(candidate, areaWidth, areaHeight))
                    return candidate;

                var clamped = Clamp(candidate, areaWidth, areaHeight);
                var distance = Vector2.Distance(new Vector2(clamped.X, clamped.Y), new Vector2(loot.X, loot.Y));
                if (distance > bestDistance)
                {
                    best = clamped;
                    bestDistance = distance;
                }
            }

            return best;
        }

        private static Vector3 Clamp(Vector3 position, float areaWidth, float areaHeight) =>
            new(Math.Clamp(position.X, EdgeMargin, Math.Max(EdgeMargin, areaWidth - EdgeMargin)),
                Math.Clamp(position.Y, EdgeMargin, Math.Max(EdgeMargin, areaHeight - EdgeMargin)),
                position.Z);

        private static bool IsInside(Vector3 position, float areaWidth, float areaHeight) =>
            position.X >= EdgeMargin && position.X <= areaWidth - EdgeMargin &&
            position.Y >= EdgeMargin && position.Y <= areaHeight - EdgeMargin;
    }
}
