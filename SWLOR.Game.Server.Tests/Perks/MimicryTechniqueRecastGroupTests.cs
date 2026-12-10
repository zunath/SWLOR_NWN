using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AbilityDefinition.Mimicry;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Perks;

/// <summary>
/// A player can hold a Mimicry technique and the skill-line ability it copies at the same
/// time, so a shared recast group puts both on cooldown when either is used. NPC originals
/// may share a group with their technique; player skill-line abilities may not.
/// </summary>
public class MimicryTechniqueRecastGroupTests
{
    private FacadeContainer _facades = null!;
    private IDisposable _facadeScope = null!;

    [OneTimeSetUp]
    public void BuildFacades() => _facades = new FacadeContainer();

    [SetUp]
    public void InstallFacades() => _facadeScope = _facades.Install();

    [TearDown]
    public void RemoveFacades() => _facadeScope?.Dispose();

    [OneTimeTearDown]
    public void DisposeFacades() => _facades.Dispose();

    private static readonly string MimicryNamespace = typeof(SuppressingShotTechniqueAbilityDefinition).Namespace!;
    private static readonly string NpcNamespace = typeof(Game.Server.Feature.AbilityDefinition.NPC.SuppressingShotAbilityDefinition).Namespace!;

    private static IEnumerable<(Type Definition, FeatType Feat, AbilityDetail Detail)> BuildAllAbilities()
    {
        var definitionTypes = typeof(IAbilityListDefinition).Assembly
            .GetTypes()
            .Where(t => typeof(IAbilityListDefinition).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract);

        foreach (var type in definitionTypes)
        {
            var instance = (IAbilityListDefinition)Activator.CreateInstance(type)!;
            foreach (var (feat, detail) in instance.BuildAbilities())
                yield return (type, feat, detail);
        }
    }

    /// <summary>Ensures no Mimicry technique shares a recast group with a player skill-line ability.</summary>
    [Test]
    public void MimicryTechniques_DoNotShareRecastGroupsWithPlayerSkillLineAbilities()
    {
        var abilities = BuildAllAbilities().ToList();
        var techniques = abilities
            .Where(a => a.Detail.IsMimicryTechnique)
            .ToList();
        techniques.Should().NotBeEmpty();
        techniques.Should().OnlyContain(a => a.Definition.Namespace == MimicryNamespace,
            "every Mimicry technique is defined in the Mimicry namespace");

        var playerGroups = abilities
            .Where(a => a.Definition.Namespace != MimicryNamespace && a.Definition.Namespace != NpcNamespace)
            .Where(a => a.Detail.RecastGroup != RecastGroup.Invalid)
            .ToLookup(a => a.Detail.RecastGroup, a => a.Feat);

        var conflicts = techniques
            .Where(t => playerGroups.Contains(t.Detail.RecastGroup))
            .Select(t => $"{t.Feat} uses {t.Detail.RecastGroup}, shared with {string.Join(", ", playerGroups[t.Detail.RecastGroup])}")
            .ToList();

        conflicts.Should().BeEmpty();
    }

    /// <summary>Ensures the Suppressing Shot technique and the Rifle line recast separately.</summary>
    [Test]
    public void SuppressingShotTechnique_RecastsApartFromRifleSuppressingShot()
    {
        var abilities = new Dictionary<FeatType, AbilityDetail>();
        foreach (var (_, feat, detail) in BuildAllAbilities())
            abilities.TryAdd(feat, detail);

        abilities[FeatType.SuppressingShotTechnique].RecastGroup.Should().Be(RecastGroup.SuppressingShotTechnique);
        abilities[FeatType.SuppressingShot1].RecastGroup.Should().Be(RecastGroup.SuppressingShot);
        abilities[FeatType.SuppressingShot].RecastGroup.Should().Be(RecastGroup.SuppressingShot,
            "the NPC original keeps its group");
    }
}
