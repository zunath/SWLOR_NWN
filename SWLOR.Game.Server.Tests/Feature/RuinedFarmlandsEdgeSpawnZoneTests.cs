using FluentAssertions;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Feature;

/// <summary>
/// Dantooine - Ruined Farmlands opens onto the void past the map on its west, south and east edges. Random spawns
/// use the baked 2 m walkmesh lattice, whose edge column sits 2 m in, and a Thune's body reaches about 3 m from its
/// centre, so Thunes there hung over the void; behind the large rock on the east edge they stood wedged between the
/// rock and the void. No Spawn Zones cover the edge column and leave the next one in spawnable.
/// </summary>
public class RuinedFarmlandsEdgeSpawnZoneTests
{
    private const string Area = "dan_destroyfarm";

    [TestCase(128f, 84f, TestName = "East edge between the large rock and the void")]
    [TestCase(128f, 88f, TestName = "East edge north of the large rock")]
    [TestCase(128f, 40f, TestName = "East edge, south half")]
    [TestCase(128f, 120f, TestName = "East edge, north half")]
    [TestCase(2f, 60f, TestName = "West edge")]
    [TestCase(2f, 2f, TestName = "South-west corner")]
    [TestCase(60f, 2f, TestName = "South edge")]
    [TestCase(126f, 2f, TestName = "South-east corner")]
    public void OpenEdgeColumn_IsNoSpawnZone(float x, float y)
    {
        ViscaraWildlifeSpawnZoneTests.LoadNoSpawnZones(Area).Should().Contain(
            zone => ViscaraWildlifeSpawnZoneTests.IsInside(x, y, zone),
            $"a Thune spawned at ({x}, {y}) in {Area} hangs over the void past the map edge");
    }

    [TestCase(126f, 84f, TestName = "In front of the large rock on the east edge")]
    [TestCase(126f, 40f, TestName = "Next column in from the east edge")]
    [TestCase(4f, 60f, TestName = "Next column in from the west edge")]
    [TestCase(60f, 4f, TestName = "Next row in from the south edge")]
    [TestCase(120f, 83f, TestName = "Open field west of the large rock")]
    public void GroundInsideTheEdgeColumn_StaysSpawnable(float x, float y)
    {
        ViscaraWildlifeSpawnZoneTests.LoadNoSpawnZones(Area).Should().NotContain(
            zone => ViscaraWildlifeSpawnZoneTests.IsInside(x, y, zone),
            $"({x}, {y}) in {Area} keeps a Thune's whole body inside the map and must keep receiving spawns");
    }
}
