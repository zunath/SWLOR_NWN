using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Domain.Abilities;

/// <summary>
/// The animation clips a DM or tester can preview in game: the logic that used to be static in <c>AnimationPreviewCatalog</c>, moved here
/// unchanged. The clip table is built once per instance by the static <see cref="CreateClips"/>; the pure checks stay static on this class. Static callers reach the container's
/// instance of <see cref="IAnimationPreviewCatalogService"/> through <c>GameServices.AnimationPreviewCatalog</c>.
/// </summary>
public class AnimationPreviewCatalogService : IAnimationPreviewCatalogService
{
    private readonly IAbilityCatalog _abilityCatalog;
    private readonly IAuthorizationService _authorization;
    private readonly INamedAnimationService _namedAnimation;
    private readonly IPerkService _perk;

    public AnimationPreviewCatalogService(
        IAbilityCatalog abilityCatalog,
        IAuthorizationService authorization,
        INamedAnimationService namedAnimation,
        IPerkService perk)
    {
        _abilityCatalog = abilityCatalog;
        _authorization = authorization;
        _namedAnimation = namedAnimation;
        _perk = perk;
    }

    public const string OtherCategory = "Other";
    public sealed record Entry(string Id, string DisplayName, AnimationClip Clip, IReadOnlyList<string> Categories,
        Animation? NativeAnimation = null, float NativeAnimationSpeed = 1f, float NativeAnimationDuration = 0f)
    {
        public string DurationText => NativeAnimation.HasValue ? "Native" : $"{Clip.Duration:0.##}s";
        public float PreviewDuration => NativeAnimation.HasValue ? NativeAnimationDuration / NativeAnimationSpeed : Clip.Duration;
    }

    public IReadOnlyDictionary<string, AnimationClip> Clips { get; } = CreateClips();

    public static IReadOnlyDictionary<string, AnimationClip> CreateClips()
    {
        var clips = ActiveAbilityAnimationCatalog.Entries.ToDictionary(entry => entry.Id, entry => entry.Clip,
            StringComparer.OrdinalIgnoreCase);
        foreach (var field in typeof(AuthoredAnimation)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(AnimationClip)))
            clips[field.Name] = (AnimationClip)field.GetValue(null);
        return new ReadOnlyDictionary<string, AnimationClip>(clips);
    }

    /// <summary>
    /// The preview entries of every authored clip and the abilities registered now. Built on demand from the ability
    /// and perk catalogs, which hold the data, so this class keeps no state of its own.
    /// </summary>
    public IReadOnlyList<Entry> Entries => CreateEntries(_abilityCatalog.GetAllAbilityDetails().Values, _perk.GetAllPerks());

    /// <summary>
    /// Plays an entry's clip on a creature, or its native animation when it has one.
    /// </summary>
    public string Play(Entry entry, uint creature) => entry.NativeAnimation.HasValue
        ? _namedAnimation.PlayNativePreview(creature, entry.NativeAnimation.Value, entry.NativeAnimationSpeed)
        : _namedAnimation.Play(creature, entry.Clip);

    /// <summary>
    /// Builds the catalog once when the module caches, so a duplicate or invalid entry stops the boot as it always did.
    /// </summary>
    [BootPhase(BootReload.Rerun)]
    [NWNEventHandler(ScriptName.OnModuleCacheAfter)]
    public void CacheCategories() => _ = Entries;

    public IReadOnlyList<Entry> CreateEntries(IEnumerable<AbilityDetail> abilities,
        IReadOnlyDictionary<PerkType, PerkDetail> perks = null,
        IEnumerable<AbilityAnimationEntry> authoredEntries = null)
    {
        // Some buffs and casts declare their perk without a combat skill. Use that perk's category
        // when needed; keep shared clips in every category where they have a playback binding.
        var categories = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var nativePreviews = new Dictionary<string, (Animation Animation, float Speed, float Duration)>(StringComparer.OrdinalIgnoreCase);
        var authored = (authoredEntries ?? ActiveAbilityAnimationCatalog.Entries)
            .ToDictionary(entry => entry.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var entry in authored.Values)
        {
            if (!categories.TryGetValue(entry.Clip.Name, out var names))
                categories[entry.Clip.Name] = names = new(StringComparer.OrdinalIgnoreCase);
            names.Add(entry.Category);
        }
        foreach (var ability in abilities)
        {
            if (ability.NativeAnimationPreview.HasValue && ability.PreviewAnimation != null)
            {
                var key = ability.PreviewAnimation.Name;
                var native = (Animation: ability.NativeAnimationPreview.Value, Speed: ability.NativeAnimationPreviewSpeed,
                    Duration: ability.NativeAnimationPreviewDuration);
                if (!float.IsFinite(native.Speed) || native.Speed <= 0f)
                    throw new InvalidOperationException($"Invalid native preview speed for animation '{key}'.");
                if (!float.IsFinite(native.Duration) || native.Duration <= 0f ||
                    !float.IsFinite(native.Duration / native.Speed) || native.Duration / native.Speed > 600f)
                    throw new InvalidOperationException($"Invalid native preview duration for animation '{key}'.");
                if (nativePreviews.TryGetValue(key, out var previous) && previous != native)
                    throw new InvalidOperationException($"Conflicting native previews for animation '{key}'.");
                nativePreviews[key] = native;
            }
            var skill = typeof(SkillType).GetField(ability.SkillType.ToString())?.GetCustomAttribute<SkillAttribute>();
            var category = ability.SkillType != SkillType.Invalid && skill is { IsActive: true } ? skill.Name : null;
            if (category == null && perks != null && perks.TryGetValue(ability.EffectiveLevelPerkType, out var perk) && perk.IsActive)
            {
                var metadata = typeof(PerkCategoryType).GetField(perk.Category.ToString())?.GetCustomAttribute<PerkCategoryAttribute>();
                if (metadata is { IsActive: true }) category = metadata.Name.Split(" - ", 2)[0];
            }
            if (category == null) continue;
            foreach (var clip in new[] { ability.AuthoredAnimation, ability.QueuedAttackAnimation, ability.PreviewAnimation })
            {
                if (clip == null) continue;
                if (!categories.TryGetValue(clip.Name, out var names)) categories[clip.Name] = names = new(StringComparer.OrdinalIgnoreCase);
                names.Add(category);
            }
        }
        return Array.AsReadOnly(Clips.Select(pair => new Entry(pair.Key,
                authored.TryGetValue(pair.Key, out var metadata) ? metadata.DisplayName :
                    Regex.Replace(pair.Key, "(?<=[a-z0-9])(?=[A-Z])", " "), pair.Value,
                Array.AsReadOnly(categories.TryGetValue(pair.Value.Name, out var names)
                    ? names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray()
                    : new[] { OtherCategory }),
                nativePreviews.TryGetValue(pair.Value.Name, out var native) ? native.Animation : null,
                nativePreviews.TryGetValue(pair.Value.Name, out var nativeSpeed) ? nativeSpeed.Speed : 1f,
                nativePreviews.TryGetValue(pair.Value.Name, out var nativeDuration) ? nativeDuration.Duration : 0f))
            .OrderBy(entry => entry.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    public Entry[] Search(string query, string category = null, IEnumerable<Entry> entries = null) =>
        (entries ?? Entries).Where(entry => (string.IsNullOrEmpty(category) ||
            entry.Categories.Contains(category, StringComparer.OrdinalIgnoreCase)) && Matches(entry, query)).ToArray();

    public static bool Matches(Entry entry, string query)
    {
        var text = Normalize(query);
        return Normalize(entry.DisplayName).Contains(text, StringComparison.OrdinalIgnoreCase) ||
               Normalize(entry.Id).Contains(text, StringComparison.OrdinalIgnoreCase) ||
               Normalize(entry.Clip.Name).Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string value) => string.Concat((value ?? "").Where(c => !char.IsWhiteSpace(c) && c != '_'));

    public static bool IsAllowed(ServerEnvironmentType environment, AuthorizationLevel authorization) =>
        environment == ServerEnvironmentType.Test || (authorization & (AuthorizationLevel.DM | AuthorizationLevel.Admin)) != 0;

    public bool CanUse(uint player) => ApplicationSettings.Get().ServerEnvironment == ServerEnvironmentType.Test ||
        IsAllowed(ApplicationSettings.Get().ServerEnvironment, _authorization.GetAuthorizationLevel(GetController(player)));

    public static uint GetController(uint actor) => GetIsDMPossessed(actor) ? GetMaster(actor) : actor;
}
