using FluentAssertions;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// Dantooine - Ruined Farmlands opens onto the void past the map on its west, south and east edges. A Thune's body
/// reaches about 3 m from its centre, so Thunes spawned on the bake's edge column (2 m in) hung over the void, and behind
/// the large rock on the east edge they stood wedged between the rock and the void. Random walks head for spawn points,
/// so No Spawn Zones 5 m deep along those edges also keep wandering Thunes (nudged about 2 m by their neighbours) and their
/// paths around the rock off the edge. The next column in (6 m) stays spawnable.
/// </summary>
public class RuinedFarmlandsEdgeSpawnZoneTests
{
    private const string Area = "dan_destroyfarm";

    [TestCase(128f, 84f, TestName = "East edge between the large rock and the void")]
    [TestCase(126f, 86f, TestName = "East edge on the large rock")]
    [TestCase(126f, 40f, TestName = "East edge, south half")]
    [TestCase(128f, 120f, TestName = "East edge, north half")]
    [TestCase(4f, 60f, TestName = "West edge")]
    [TestCase(2f, 2f, TestName = "South-west corner")]
    [TestCase(60f, 4f, TestName = "South edge")]
    [TestCase(126f, 2f, TestName = "South-east corner")]
    public void OpenEdgeStrip_IsNoSpawnZone(float x, float y)
    {
        ViscaraWildlifeSpawnZoneTests.LoadNoSpawnZones(Area).Should().Contain(
            zone => ViscaraWildlifeSpawnZoneTests.IsInside(x, y, zone),
            $"a Thune at ({x}, {y}) in {Area} hangs over the void past the map edge");
    }

    [TestCase(124f, 84f, TestName = "West of the large rock on the east edge")]
    [TestCase(124f, 40f, TestName = "Next column in from the east edge")]
    [TestCase(6f, 60f, TestName = "Next column in from the west edge")]
    [TestCase(60f, 6f, TestName = "Next row in from the south edge")]
    [TestCase(120f, 83f, TestName = "Open field west of the large rock")]
    public void GroundInsideTheEdgeStrip_StaysSpawnable(float x, float y)
    {
        ViscaraWildlifeSpawnZoneTests.LoadNoSpawnZones(Area).Should().NotContain(
            zone => ViscaraWildlifeSpawnZoneTests.IsInside(x, y, zone),
            $"({x}, {y}) in {Area} keeps a Thune's whole body inside the map and must keep receiving spawns");
    }
}
