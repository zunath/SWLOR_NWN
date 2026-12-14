namespace SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance
{
    public class GreatSwordAppearanceDefinition : WeaponAppearanceBaseDefinition
    {
        public override bool IsSimple => false;

        // Rare drops of this type come with unique parts that only that weapon may use.
        public override bool KeepsOwnParts => true;

        public override int[] TopParts { get; } =
        {
            101, 102, 103, 104, 105, 108, 109, 110, 111, 112, 113, 114, 115, 117, 119, 120, 121, 122, 123, 124, 125, // Color #1
            201, 202, 203, 204, 205, 207, 208, 209, 210, 211, 212, 213, 214, 215, 217, 219, 220, 221, 222, 223, 224, 225, // Color #2
            301, 302, 303, 304, 305, 307, 308, 309, 310, 311, 312, 313, 314, 315, 317, 319, 320, 321, 322, 323, 324, 325, // Color #3
            401, 402, 403, 404, 405, 407, 408, 409, 411, 412, 413, 414, 415, 417, 419, 420, 421, 422, 423, 424, 425, // Color #4
            501, // Color #5
            // Color #6
            // Color #7
            // Color #8
            // Color #9
        };
        public override int[] MiddleParts { get; } =
        {
            101, 102, 103, 104, 109, 110, 111, 112, 113, 114, 115, 116, 117, 118, 120, 121, 123, 124, 125, // Color #1
            201, 202, 203, 208, 209, 210, 211, 212, 213, 214, 215, 216, 217, 218, 221, 223, 224, 225, // Color #2
            301, 302, 303, 304, 308, 309, 310, 311, 312, 313, 314, 315, 316, 317, 318, 321, 323, 324, 325, // Color #3
            401, 402, 403, 404, 407, 408, 409, 410, 411, 412, 413, 414, 416, 417, 418, 421, 423, 424, 425, // Color #4
            501, // Color #5
            // Color #6
            // Color #7
            // Color #8
            // Color #9
        };
        public override int[] BottomParts { get; } =
        {
            101, 102, 103, 104, 105, 108, 109, 110, 111, 112, 113, 114, 115, 119, 120, 121, 122, 123, 124, 125, // Color #1
            201, 202, 203, 204, 205, 207, 208, 209, 210, 211, 212, 213, 214, 215, 219, 220, 221, 222, 223, 224, 225, // Color #2
            301, 302, 303, 304, 305, 307, 308, 309, 310, 311, 312, 313, 314, 315, 319, 320, 321, 322, 323, 324, 325, // Color #3
            401, 402, 403, 404, 405, 407, 408, 409, 410, 411, 412, 413, 414, 415, 419, 420, 422, 423, 424, 425, // Color #4
            501, // Color #5
            // Color #6
            // Color #7
            // Color #8
            // Color #9
        };
    }
}
