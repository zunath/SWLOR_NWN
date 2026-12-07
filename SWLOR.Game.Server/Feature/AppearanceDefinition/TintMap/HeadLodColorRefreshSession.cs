using System;
using System.Collections.Generic;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap
{
    internal sealed class HeadLodColorRefreshSession
    {
        public uint Creature { get; init; }
        public uint Area { get; init; }
        public string Uuid { get; init; }
        public string Model { get; init; }
        public AppearanceType Appearance { get; init; }
        public Gender Gender { get; init; }
        public int Head { get; init; }
        public IReadOnlyList<TintMapMaterialSelection> Selections { get; set; }
        public IReadOnlyList<(string Material, TintMapLayerType Layer, TintMapColorSelection Color)> Colors { get; set; }
        public IReadOnlyList<string> CoatedMaterials { get; set; }
        public int Coat { get; set; }
        public int Sequence { get; set; }
        public IDisposable Subscription { get; set; }
    }
}
