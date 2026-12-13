using System;
using System.Numerics;

namespace SWLOR.Game.Server.Feature
{
    internal sealed class HighcrestLibraryPupil
    {
        public HighcrestLibraryPupil(string resref, uint home, uint[] streetAndHall, uint mat)
        {
            Resref = resref;
            Route = new uint[streetAndHall.Length + 2];
            Route[0] = home;
            Array.Copy(streetAndHall, 0, Route, 1, streetAndHall.Length);
            Route[Route.Length - 1] = mat;
        }

        public string Resref { get; }
        public uint[] Route { get; }
        public uint Creature { get; set; } = OBJECT_INVALID;
        public int TargetIndex { get; set; }
        public int Direction { get; set; }
        public uint WalkTarget { get; set; } = OBJECT_INVALID;
        public Vector3 LastPosition { get; set; }
        public int StillTicks { get; set; }
    }
}
