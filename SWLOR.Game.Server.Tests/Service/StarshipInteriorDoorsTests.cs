#nullable enable
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.PropertyLayoutDefinition;
using SWLOR.Game.Server.Service.PropertyService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// A player's walk stops at a closed door, so every starship interior opens its unlocked doors when the property system
/// creates it. The walk itself is checked in the engine (StarshipInteriorWalkEngineTests).
/// </summary>
public class StarshipInteriorDoorsTests
{
    [Test]
    public void EveryStarshipLayout_OpensItsUnlockedDoorsOnSpawn()
    {
        var layouts = new StarshipLayoutDefinition().Build();

        layouts.Should().NotBeEmpty();
        foreach (var (type, layout) in layouts)
        {
            layout.OnSpawnAction.Should().NotBeNull($"{type} opens its interior doors when it spawns");
            layout.OnSpawnAction!.Method.Should().BeSameAs(typeof(StarshipInteriorDoors).GetMethod(nameof(StarshipInteriorDoors.OpenUnlocked)),
                $"{type} spawns through the starship door opener");
        }
    }
}
