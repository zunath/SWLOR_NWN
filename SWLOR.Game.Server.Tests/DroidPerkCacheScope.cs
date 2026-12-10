using System.Reflection;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.PerkService;
using SWLOR.Game.Server.Service.SkillService;

namespace SWLOR.Game.Server.Tests;

// Install real definition data without PerkBuilder.Build's native icon lookup.
internal sealed class DroidPerkCacheScope : IDisposable
{
    private readonly Dictionary<PerkType, PerkDetail> _cache = GetCache<Dictionary<PerkType, PerkDetail>>("_allPerks");
    private readonly Dictionary<PerkType, Dictionary<int, int>> _tiers = GetCache<Dictionary<PerkType, Dictionary<int, int>>>("_perkLevelTiers");
    private readonly Dictionary<PerkType, PerkDetail> _original;
    private readonly Dictionary<PerkType, Dictionary<int, int>> _originalTiers;
    private readonly Dictionary<SkillType, List<PerkType>> _bySkill = GetCache<Dictionary<SkillType, List<PerkType>>>("_perksWithSkillRequirement");
    private readonly Dictionary<SkillType, List<PerkType>> _originalBySkill;

    public DroidPerkCacheScope()
    {
        _original = new(_cache);
        _originalTiers = new(_tiers);
        _originalBySkill = _bySkill.ToDictionary(entry => entry.Key, entry => new List<PerkType>(entry.Value));
        _cache.Clear();
        _tiers.Clear();
        _bySkill.Clear();
        try
        {
            foreach (var type in typeof(IPerkListDefinition).Assembly.GetTypes()
                         .Where(type => !type.IsAbstract && typeof(IPerkListDefinition).IsAssignableFrom(type)))
            {
                var definition = Activator.CreateInstance(type)!;
                foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                             .Where(method => method.ReturnType == typeof(void) && method.GetParameters().Length == 0 && !method.Name.Contains('<'))
                             .OrderBy(method => method.MetadataToken))
                    method.Invoke(definition, null);
                var builder = type.GetField("_builder", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(definition)!;
                var definitions = (Dictionary<PerkType, PerkDetail>)typeof(PerkBuilder)
                    .GetField("_perks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(builder)!;
                foreach (var (perk, detail) in definitions)
                {
                    _cache.Add(perk, detail);
                    _tiers.Add(perk, detail.PerkLevels.ToDictionary(entry => entry.Key, entry => Math.Clamp(
                        entry.Value.Requirements.OfType<PerkRequirementSkill>().Select(requirement => requirement.RequiredRank)
                            .DefaultIfEmpty(0).Max() / 10 + 1, 1, 5)));
                    foreach (var requirement in detail.PerkLevels.Values.SelectMany(level => level.Requirements).OfType<PerkRequirementSkill>())
                        Perk.IndexSkillRequirement(perk, requirement);
                }
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _cache.Clear();
        foreach (var entry in _original)
            _cache.Add(entry.Key, entry.Value);
        _tiers.Clear();
        foreach (var entry in _originalTiers)
            _tiers.Add(entry.Key, entry.Value);
        _bySkill.Clear();
        foreach (var entry in _originalBySkill)
            _bySkill.Add(entry.Key, entry.Value);
    }

    private static T GetCache<T>(string name) => (T)typeof(Perk).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
}
