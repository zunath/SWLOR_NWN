using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Enumeration;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Abilities;

/// <summary>
/// The animation preview catalog over stand-ins for the four services it reads: what it builds from the catalogs, what it plays
/// and who may use it. The entries' categories and names are checked against the real ability definitions by
/// <c>AnimationDebugTests</c> and <c>NativeAnimationPreviewTests</c>.
/// </summary>
[TestFixture]
public class AnimationPreviewCatalogServiceTests
{
    private const uint Creature = 31;
    private const uint Master = 32;

    private int _abilityReads;
    private int _perkReads;
    private List<(string Member, object?[] Arguments)> _played = null!;
    private string _levelOf = nameof(AuthorizationLevel.Player);
    private readonly List<uint> _authorized = new();

    [SetUp]
    public void SetUp()
    {
        _abilityReads = 0;
        _perkReads = 0;
        _levelOf = nameof(AuthorizationLevel.Player);
        _authorized.Clear();
    }

    private AnimationPreviewCatalogService NewService()
    {
        var abilities = ScriptedProxy.Create<IAbilityCatalog>(out var abilityProxy);
        abilityProxy.On("GetAllAbilityDetails", _ =>
        {
            _abilityReads++;
            return new Dictionary<FeatType, AbilityDetail>();
        });
        var perks = ScriptedProxy.Create<IPerkService>(out var perkProxy);
        perkProxy.On("GetAllPerks", _ =>
        {
            _perkReads++;
            return new Dictionary<PerkType, PerkDetail>();
        });
        var authorization = ScriptedProxy.Create<IAuthorizationService>(out var authorizationProxy);
        authorizationProxy.On("GetAuthorizationLevel", args =>
        {
            _authorized.Add((uint)args[0]!);
            return Enum.Parse<AuthorizationLevel>(_levelOf);
        });
        var animation = ScriptedProxy.Create<INamedAnimationService>(out var animationProxy);
        _played = new List<(string, object?[])>();
        animationProxy.On("Play", args =>
        {
            _played.Add(("Play", args));
            return "clip-token";
        });
        animationProxy.On("PlayNativePreview", args =>
        {
            _played.Add(("PlayNativePreview", args));
            return "native-token";
        });
        return new AnimationPreviewCatalogService(abilities, authorization, animation, perks);
    }

    [Test]
    public void The_entries_are_built_on_demand_from_the_ability_and_perk_catalogs()
    {
        var service = NewService();

        var entries = service.Entries;

        _abilityReads.Should().Be(1);
        _perkReads.Should().Be(1);
        entries.Select(entry => entry.Id).Should().BeEquivalentTo(service.Clips.Keys);
        _ = service.Entries;
        _abilityReads.Should().Be(2, "the catalogs hold the data, so each read builds again and keeps no copy");
    }

    [Test]
    public void The_module_cache_handler_builds_the_entries_once_so_a_bad_entry_stops_the_boot()
    {
        var service = NewService();

        service.CacheCategories();

        _abilityReads.Should().Be(1);
        _perkReads.Should().Be(1);
    }

    [Test]
    public void The_clip_table_is_built_once_per_instance_and_holds_the_same_clips_in_every_instance()
    {
        var first = NewService();
        var second = NewService();

        first.Clips.Should().BeSameAs(first.Clips);
        first.Clips.Should().NotBeSameAs(second.Clips, "each build of the service has a table of its own");
        first.Clips.Keys.Should().BeEquivalentTo(AnimationPreviewCatalogService.CreateClips().Keys);
        foreach (var (id, clip) in first.Clips)
            second.Clips[id].Should().BeSameAs(clip, "the clips are the authored statics, not copies");
    }

    [Test]
    public void The_entries_of_no_abilities_are_the_authored_clips_in_the_Other_category_or_the_one_their_entry_gives()
    {
        var entries = NewService().CreateEntries(Array.Empty<AbilityDetail>());

        entries.Should().NotBeEmpty();
        entries.Select(entry => entry.DisplayName).Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
        entries.Should().OnlyContain(entry => entry.Categories.Count > 0);
    }

    [Test]
    public void An_entry_with_a_clip_plays_that_clip_on_the_creature()
    {
        var service = NewService();
        var entry = service.CreateEntries(Array.Empty<AbilityDetail>()).First(item => !item.NativeAnimation.HasValue);

        var token = service.Play(entry, Creature);

        token.Should().Be("clip-token");
        _played.Should().ContainSingle().Which.Arguments.Take(2).Should().Equal(Creature, entry.Clip);
    }

    [Test]
    public void An_entry_with_a_native_animation_plays_it_at_its_speed_and_not_the_clip()
    {
        var service = NewService();
        var native = new AnimationPreviewCatalogService.Entry("Id", "Name", AuthoredAnimation.RiotBlade, new[] { "Force" },
            Animation.SaberThrow, 2f, 3f);

        var token = service.Play(native, Creature);

        token.Should().Be("native-token");
        var call = _played.Should().ContainSingle().Subject;
        call.Member.Should().Be("PlayNativePreview");
        call.Arguments.Should().Equal(Creature, Animation.SaberThrow, 2f);
    }

    [Test]
    public void A_search_of_given_entries_reads_no_catalog()
    {
        var service = NewService();
        var entries = new[]
        {
            new AnimationPreviewCatalogService.Entry("RiotBlade", "Riot Blade", AuthoredAnimation.RiotBlade, new[] { "Vibroblade" }),
        };

        service.Search("riot", "Vibroblade", entries).Should().ContainSingle();
        service.Search("riot", "Force", entries).Should().BeEmpty();
        _abilityReads.Should().Be(0);
    }

    [Test]
    public void A_search_without_entries_searches_the_registered_ones()
    {
        var service = NewService();
        var any = service.Clips.Keys.First();

        service.Search(any).Should().Contain(entry => entry.Id == any);
        _abilityReads.Should().Be(1);
    }

    [Test]
    public void A_creature_a_dm_possesses_is_judged_by_its_dm()
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetIsDMPossessed", args => (uint)args[0]! == Creature);
        engine.SetReturnHandler("GetMaster", _ => Master);
        using var engineScope = NWScriptRuntime.Override(engine);
        var service = NewService();

        _levelOf = nameof(AuthorizationLevel.DM);
        service.CanUse(Creature).Should().BeTrue();

        _authorized.Should().Equal(Master);
    }

    [Test]
    public void A_player_is_allowed_only_where_the_environment_allows_players()
    {
        var engine = new FakeNWScript();
        engine.SetReturnHandler("GetIsDMPossessed", _ => false);
        using var engineScope = NWScriptRuntime.Override(engine);
        var service = NewService();
        var environment = ApplicationSettings.Get().ServerEnvironment;

        _levelOf = nameof(AuthorizationLevel.Player);

        service.CanUse(Creature).Should().Be(AnimationPreviewCatalogService.IsAllowed(environment, AuthorizationLevel.Player));
    }

    [Test]
    public void The_pure_checks_stay_static_so_tools_need_no_container()
    {
        AnimationPreviewCatalogService.IsAllowed(ServerEnvironmentType.Test, AuthorizationLevel.Player).Should().BeTrue();
        AnimationPreviewCatalogService.IsAllowed(ServerEnvironmentType.Production, AuthorizationLevel.Player).Should().BeFalse();
        AnimationPreviewCatalogService.IsAllowed(ServerEnvironmentType.Production, AuthorizationLevel.DM).Should().BeTrue();
        AnimationPreviewCatalogService.IsAllowed(ServerEnvironmentType.Production, AuthorizationLevel.Admin).Should().BeTrue();
    }
}
