using System.Reflection;
using FluentAssertions;
using Newtonsoft.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Domain.Space;
using SWLOR.Game.Server.Domain.World;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.Game.Server.Tests.Core.CarriedFrom;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Core;

/// <summary>
/// The runtime state a hot reload carries (<see cref="ReloadStateCarrier"/>): every <see cref="ReloadStateKind.Carried"/> field
/// can be written and read back to the same content, shared objects stay shared, collections are refilled in place, a failure in one
/// class leaves the others carried, and what cannot cross a reload (a delegate, a type of another assembly) is refused.
/// </summary>
[TestFixture]
public class ReloadStateCarrierTests
{
    private static readonly Assembly Game = ScriptHandlerTestSupport.GameAssembly;

    private static ReloadStateCarrier Carrier() => new(Game, new JsonConverter[]
    {
        new AbilityDetailReloadConverter(() => new Dictionary<FeatType, AbilityDetail>()),
    });

    private static IEnumerable<TestCaseData> CarriedClasses()
    {
        return ReloadStateCarrier.CarriedClasses(Game).Select(entry => new TestCaseData(entry.Type).SetArgDisplayNames(entry.Type.Name));
    }

    [Test]
    public void TheCarriedClassesAreTheReviewedOnes()
    {
        ReloadStateCarrier.CarriedClasses(Game).Select(entry => entry.Type.Name).Should().Contain(new[]
        {
            nameof(StatusEffectService), nameof(PartyRosterService), nameof(AbilityAuraService), "CombatActivityService", "CombatPointService",
            "EnmityService", nameof(PlayerNameOverrideService), "PvpCombatService", "TemporaryStatModifierService", nameof(ShuttleStateService),
            nameof(MimicryWitnessService), nameof(CombatAttackWeaponService),
        });
    }

    [Test]
    public void EveryCarriedFieldHasACarriableType()
    {
        var problems = ReloadStateCarrier.CarriedClasses(Game)
            .SelectMany(entry => entry.Fields)
            .SelectMany(field => ReloadStateCarrier.Problems(field.FieldType, Game, type => type == typeof(AbilityDetail),
                    ScriptHandlerTestSupport.ServerContainer.IsRegistered)
                .Select(problem => $"{field.DeclaringType!.FullName}.{field.Name}: {problem}"))
            .ToArray();

        // A field of a carried object that holds a service the container registers is left out, as the carry leaves it out
        // (the content factory builds the object with the new build's services); one the registrations miss is checked as data.
        problems.Should().BeEmpty("a carried field must hold data only: no delegates, no object-typed members, no foreign objects, no services");
    }

    [TestCaseSource(nameof(CarriedClasses))]
    public void EachCarriedClassComesBackWithTheSameContent(Type type)
    {
        var fields = ReloadStateCarrier.CarriedClasses(Game).Single(entry => entry.Type == type).Fields;
        var saved = fields.Where(field => field.IsStatic).ToDictionary(field => field, field => field.GetValue(null));
        try
        {
            var before = ReloadCarrySamples.Owner(type, fields);
            foreach (var field in fields)
                SetSample(field, before, ReloadCarrySamples.Create(field.FieldType));
            var hasher = new ReloadDigestHasher(Game);
            var expected = fields.ToDictionary(field => field.Name, field => hasher.Hash(field.GetValue(field.IsStatic ? null : before)));

            var text = Carrier().Write(fields, before);

            var after = ReloadCarrySamples.Owner(type, fields);
            foreach (var field in fields)
                SetSample(field, after, ReloadCarrySamples.EmptyCollection(field.FieldType));
            Carrier().Read(fields, after, text);

            foreach (var field in fields)
                hasher.Hash(field.GetValue(field.IsStatic ? null : after)).Should().Be(expected[field.Name], $"{type.Name}.{field.Name} is carried as it was");
        }
        finally
        {
            foreach (var (field, value) in saved)
                SetSample(field, null, value);
        }
    }

    [Test]
    public void TheEnmityTablesAreCarriedByTheTablePartAloneUnderTheirOwnKeysAndComeBackThroughTheParts()
    {
        var carried = ReloadStateCarrier.CarriedClasses(Game);
        carried.Select(entry => entry.Type.Name).Should().NotContain(new[] { "EnmityChangeService", "EnmityAttackService" },
            "the change and attack parts hold no carried state, so no reload key names them");
        var fields = carried.Single(entry => entry.Type == typeof(EnmityService)).Fields;
        fields.Select(field => field.Name).OrderBy(name => name, StringComparer.Ordinal).Should()
            .Equal("_creatureToEnemies", "_enemyEnmityTables", "_proximityEnmityAmounts");

        var before = new EnmityService();
        before.AddEnmity(1, 100, 50);
        before.AddEnmity(2, 100, 30);
        before.AddEnmity(1, 101, 8);
        before.AddProximityEnmity(1, 101, 8);
        before.RecordAttackCommand(100, 1, new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc));
        var text = Carrier().Write(fields, before);

        var after = new EnmityService();
        Carrier().Read(fields, after, text);

        after.GetEnmityTable(100).Should().Equal(before.GetEnmityTable(100));
        after.GetEnmityTable(101).Should().Equal(before.GetEnmityTable(101));
        after.GetEnemiesOf(1).Should().Equal(before.GetEnemiesOf(1));
        after.HasProximityEnmity(1, 101).Should().BeTrue();
        after.GetProximityEnmityAmount(1, 101).Should().Be(8);
        after.TryGetAttackCommand(100, out _, out _).Should().BeFalse("the attack-command memory is runtime state a reload does not carry");
    }

    [Test]
    public void StatusEffectsKeepTheirTypeFieldsAndSharedInstances()
    {
        var fields = FieldsOf(StatusEffectInternals.CoreType);
        var service = ReloadCarrySamples.Owner(StatusEffectInternals.CoreType, fields);
        var effects = new CreatureStatusEffect();
        var venom = new VenomStatusEffect();
        venom.RestartDuration(5);
        effects.Add(venom);
        var guard = new GuardedStatusEffect();
        guard.RestartDuration(-1);
        effects.Add(guard);
        SetField(service, "_creatureEffects", new Dictionary<uint, CreatureStatusEffect> { [42u] = effects });

        var text = Carrier().Write(fields, service);
        var copy = ReloadCarrySamples.Owner(StatusEffectInternals.CoreType, fields);
        SetField(copy, "_creatureEffects", new Dictionary<uint, CreatureStatusEffect>());
        Carrier().Read(fields, copy, text);

        var carried = ((Dictionary<uint, CreatureStatusEffect>)FieldOf(StatusEffectInternals.CoreType, "_creatureEffects").GetValue(copy))[42u];
        var all = carried.GetAllEffects();
        all.Select(effect => effect.GetType()).Should().BeEquivalentTo(new[] { typeof(VenomStatusEffect), typeof(GuardedStatusEffect) });
        all.Select(effect => effect.Id).Should().BeEquivalentTo(new[] { venom.Id, guard.Id }, "the native effect tags name the status effect ids");
        carried.GetAllTickEffects().Should().OnlyContain(effect => all.Contains(effect), "an effect in two sets is one object again");
        all.OfType<VenomStatusEffect>().Single().DurationTicks.Should().Be(5);
        all.OfType<GuardedStatusEffect>().Single().DurationTicks.Should().Be(-1);
    }

    [Test]
    public void ALoggedOutPlayersEffectsKeepTheirCreatureTheTimeAndTheirEffects()
    {
        var fields = FieldsOf(StatusEffectInternals.SessionType);
        var session = ReloadCarrySamples.Owner(StatusEffectInternals.SessionType, fields);
        var held = LoggedOutPlayers(42u, out var venom);
        SetField(session, "_loggedOutPlayerEffects", held);

        var text = Carrier().Write(fields, session);
        var copy = ReloadCarrySamples.Owner(StatusEffectInternals.SessionType, fields);
        SetField(copy, "_loggedOutPlayerEffects", Activator.CreateInstance(StatusEffectInternals.LoggedOutField.FieldType));
        Carrier().Read(fields, copy, text);

        var carried = (System.Collections.IDictionary)FieldOf(StatusEffectInternals.SessionType, "_loggedOutPlayerEffects").GetValue(copy)!;
        carried.Keys.Cast<string>().Should().Equal("player-1");
        var entry = carried["player-1"]!;
        entry.GetType().GetProperty("Creature")!.GetValue(entry).Should().Be(42u);
        entry.GetType().GetProperty("LoggedOutAt")!.GetValue(entry).Should().Be(ReloadCarrySamples.SampleTime);
        ((CreatureStatusEffect)entry.GetType().GetProperty("Effects")!.GetValue(entry)!).GetAllEffects().Should().ContainSingle()
            .Which.Id.Should().Be(venom.Id);
    }

    [Test]
    public void AReloadFromTheParentBuildReadsTheTrackersAndTheLoggedOutEffectsFromTheOneTextTheStatusEffectServiceWrote()
    {
        // The parent build carried both tables in StatusEffectService, one text under its name. The tracker part (same name) reads
        // its table from it and skips the logged-out one; the session part finds nothing under its own name and reads the
        // logged-out table from the same text, taken once.
        const string former = ReloadStateCarrier.KeyPrefix + "SWLOR.Game.Server.Domain.Character.StatusEffectService";
        var coreFields = FieldsOf(StatusEffectInternals.CoreType);
        var core = ReloadCarrySamples.Owner(StatusEffectInternals.CoreType, coreFields);
        var tracked = new CreatureStatusEffect();
        tracked.Add(new VenomStatusEffect());
        SetField(core, "_creatureEffects", new Dictionary<uint, CreatureStatusEffect> { [7u] = tracked });
        var sessionFields = FieldsOf(StatusEffectInternals.SessionType);
        var session = ReloadCarrySamples.Owner(StatusEffectInternals.SessionType, sessionFields);
        SetField(session, "_loggedOutPlayerEffects", LoggedOutPlayers(42u, out _));
        var parentText = Newtonsoft.Json.Linq.JObject.Parse(Carrier().Write(coreFields, core));
        parentText.Merge(Newtonsoft.Json.Linq.JObject.Parse(Carrier().Write(sessionFields, session)));
        var store = new Dictionary<string, string> { [former] = parentText.ToString(Formatting.None) };

        var freshCore = ReloadCarrySamples.Owner(StatusEffectInternals.CoreType, coreFields);
        SetField(freshCore, "_creatureEffects", new Dictionary<uint, CreatureStatusEffect>());
        var freshSession = ReloadCarrySamples.Owner(StatusEffectInternals.SessionType, sessionFields);
        SetField(freshSession, "_loggedOutPlayerEffects", Activator.CreateInstance(StatusEffectInternals.LoggedOutField.FieldType));
        var taken = new List<string>();
        using var engine = NoPlayersOnline();

        Carrier().Invoking(carrier => carrier.AdoptAll(
            type => type == StatusEffectInternals.CoreType ? freshCore : type == StatusEffectInternals.SessionType ? freshSession : null,
            key =>
            {
                taken.Add(key);
                return store.TryGetValue(key, out var text) ? text : null;
            })).Should().NotThrow();

        ((Dictionary<uint, CreatureStatusEffect>)FieldOf(StatusEffectInternals.CoreType, "_creatureEffects").GetValue(freshCore)!)[7u]
            .GetAllEffects().Should().ContainSingle().Which.Should().BeOfType<VenomStatusEffect>();
        var carried = (System.Collections.IDictionary)FieldOf(StatusEffectInternals.SessionType, "_loggedOutPlayerEffects").GetValue(freshSession)!;
        carried.Keys.Cast<string>().Should().Equal("player-1");
        taken.Count(key => key == former).Should().Be(1, "each key is taken once");
    }

    [Test]
    public void TheTrackersAreAdoptedBeforeTheSessionSettlesThemAndNoClassSitsBetweenThem()
    {
        // ReloadStateCarrier.AdoptAll walks the carried classes in the ordinal order of their full names and calls
        // OnCarriedStateAdopted right after it reads a class's fields. The session part's adoption settles the creatures the
        // tracker part holds (and notifies the stat listener), so the tracker part's name has to sort first. Before the status effect split both
        // tables were one class's, so nothing else was adopted between them; nothing is now.
        var names = ReloadStateCarrier.CarriedClasses(Game).Select(entry => entry.Type.FullName).ToList();
        var tracker = names.IndexOf(typeof(StatusEffectService).FullName);
        var session = names.IndexOf(typeof(StatusEffectSessionService).FullName);
        tracker.Should().BeGreaterThanOrEqualTo(0);
        session.Should().Be(tracker + 1, "the session part follows the tracker part directly in the adoption order");
        string.CompareOrdinal(names[tracker], names[session]).Should().BeNegative();
        typeof(StatusEffectService).GetInterfaces().Should().NotContain(typeof(IReloadStateAdopter), "the session part settles the carried effects");
        typeof(StatusEffectSessionService).GetInterfaces().Should().Contain(typeof(IReloadStateAdopter));

        // And the adoption itself: the session part's adoption sees the trackers the tracker part just took from the same carry.
        var trackerFields = FieldsOf(typeof(StatusEffectService));
        var changed = new List<uint>();
        var written = NewTrackers(new Dictionary<uint, CreatureStatusEffect> { [42u] = new CreatureStatusEffect() }, changed);
        var trackers = NewTrackers(new Dictionary<uint, CreatureStatusEffect>(), changed);
        var sessionService = new StatusEffectSessionService(trackers, null!, null!, null!, null!, null!);
        var store = new Dictionary<string, string>
        {
            [ReloadStateCarrier.KeyPrefix + typeof(StatusEffectService).FullName] = Carrier().Write(trackerFields, written),
            [ReloadStateCarrier.KeyPrefix + typeof(StatusEffectSessionService).FullName] = "{\"_loggedOutPlayerEffects\":{}}",
        };
        using var engine = NoPlayersOnline();

        Carrier().Invoking(carrier => carrier.AdoptAll(
            type => type == typeof(StatusEffectService) ? trackers : type == typeof(StatusEffectSessionService) ? sessionService : null,
            key => store.TryGetValue(key, out var text) ? text : null)).Should().NotThrow();

        changed.Should().Equal(new[] { 42u }, "the session part's adoption recomputes the movement rate of the creature the tracker part carried");
    }

    private static StatusEffectService NewTrackers(Dictionary<uint, CreatureStatusEffect> table, List<uint> changed)
    {
        var trackers = (StatusEffectService)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(StatusEffectService));
        FieldOf(typeof(StatusEffectService), "_creatureEffects").SetValue(trackers, table);
        FieldOf(typeof(StatusEffectService), "_statEffectListeners").SetValue(trackers, new List<IStatEffectListener> { new MovementProbe(changed) });
        return trackers;
    }

    private static object LoggedOutPlayers(uint creature, out VenomStatusEffect venom)
    {
        var effects = new CreatureStatusEffect();
        venom = new VenomStatusEffect();
        venom.RestartDuration(5);
        effects.Add(venom);
        var table = (System.Collections.IDictionary)Activator.CreateInstance(StatusEffectInternals.LoggedOutField.FieldType)!;
        var entryType = StatusEffectInternals.LoggedOutField.FieldType.GenericTypeArguments[1];
        table["player-1"] = Activator.CreateInstance(entryType, creature, effects, ReloadCarrySamples.SampleTime);
        return table;
    }

    private sealed class MovementProbe : IStatEffectListener
    {
        private readonly List<uint> _changed;

        public MovementProbe(List<uint> changed) => _changed = changed;

        public void OnStatusEffectsRestored(uint player)
        {
        }

        public void OnStatAdjustingEffectsChanged(uint creature) => _changed.Add(creature);
    }

    [Test]
    public void ACollectionIsRefilledInPlaceAndTimesKeepTheirKind()
    {
        var fields = FieldsOf(typeof(MusicService));
        var music = ReloadCarrySamples.Owner(typeof(MusicService), fields);
        SetField(music, "_lastBattleThemeCombat", new Dictionary<uint, DateTime> { [9u] = ReloadCarrySamples.SampleTime });
        var text = Carrier().Write(fields, music);

        var copy = ReloadCarrySamples.Owner(typeof(MusicService), fields);
        var existing = new Dictionary<uint, DateTime> { [1u] = DateTime.MinValue };
        SetField(copy, "_lastBattleThemeCombat", existing);
        Carrier().Read(fields, copy, text);

        FieldOf(typeof(MusicService), "_lastBattleThemeCombat").GetValue(copy).Should().BeSameAs(existing);
        existing.Should().Equal(new Dictionary<uint, DateTime> { [9u] = ReloadCarrySamples.SampleTime });
        existing[9u].Kind.Should().Be(DateTimeKind.Utc);
    }

    [Test]
    public void ADictionaryWithATupleKeyIsWrittenAsPairs()
    {
        var converter = new ReloadCarryPairDictionaryConverter();
        var value = new Dictionary<(uint, uint), DateTime> { [(1u, 2u)] = ReloadCarrySamples.SampleTime };
        var settings = new JsonSerializerSettings { Converters = { converter }, DateTimeZoneHandling = DateTimeZoneHandling.RoundtripKind };

        var text = JsonConvert.SerializeObject(value, settings);
        text.Should().StartWith("[[");
        JsonConvert.DeserializeObject<Dictionary<(uint, uint), DateTime>>(text, settings).Should().Equal(value);
        converter.CanConvert(typeof(Dictionary<uint, int>)).Should().BeFalse();
    }

    [Test]
    public void ADelegateAndAForeignTypeAreRefused()
    {
        ReloadStateCarrier.Problems(typeof(Dictionary<uint, Action>), Game).Should().ContainSingle().Which.Should().Contain("delegate");
        ReloadStateCarrier.Problems(typeof(List<object>), Game).Should().ContainSingle().Which.Should().Contain("object");
        ReloadStateCarrier.Problems(typeof(Dictionary<uint, System.Text.StringBuilder>), Game).Should().ContainSingle()
            .Which.Should().Contain("StringBuilder");
        ReloadStateCarrier.Problems(typeof(Dictionary<(uint, uint), List<DateTime>>), Game).Should().BeEmpty();

        var binder = new ReloadCarryBinder(Game);
        binder.Invoking(b => b.BindToName(typeof(System.Text.StringBuilder), out _, out _)).Should().Throw<JsonSerializationException>();
        binder.Invoking(b => b.BindToType(null, "System.Text.StringBuilder")).Should().Throw<JsonSerializationException>();
        binder.BindToType(null, typeof(VenomStatusEffect).FullName).Should().Be(typeof(VenomStatusEffect));
    }

    [Test]
    public void CarryAllPutsEachClassAndAdoptAllTakesItBackAndStartsTimers()
    {
        // An adopter (HoloComService) looks for the players online; there are none.
        using var engine = NoPlayersOnline();
        var store = new Dictionary<string, string>();
        var owners = new Dictionary<Type, object>();
        object Resolve(Type type) => owners.TryGetValue(type, out var owner) ? owner : null;
        foreach (var (type, fields) in ReloadStateCarrier.CarriedClasses(Game))
        {
            var owner = ReloadCarrySamples.Owner(type, fields);
            if (owner != null)
            {
                foreach (var field in fields)
                    SetSample(field, owner, ReloadCarrySamples.EmptyCollection(field.FieldType) ?? ReloadCarrySamples.Create(field.FieldType));
                owners[type] = owner;
            }
        }

        var names = owners[typeof(PlayerNameOverrideService)];
        FieldOf(typeof(PlayerNameOverrideService), "AfkPlayers").SetValue(names,
            new Dictionary<uint, (uint Area, System.Numerics.Vector3 Position)> { [5u] = (6u, new System.Numerics.Vector3(1, 2, 3)) });

        Carrier().CarryAll(Resolve, (key, text) => store[key] = text);
        store.Keys.Should().BeEquivalentTo(ReloadStateCarrier.CarriedClasses(Game).Select(entry => ReloadStateCarrier.KeyPrefix + entry.Type.FullName));

        var fresh = ReloadCarrySamples.Owner(typeof(PlayerNameOverrideService), FieldsOf(typeof(PlayerNameOverrideService)));
        FieldOf(typeof(PlayerNameOverrideService), "AfkPlayers").SetValue(fresh, new Dictionary<uint, (uint Area, System.Numerics.Vector3 Position)>());
        owners[typeof(PlayerNameOverrideService)] = fresh;
        var taken = new List<string>();
        Carrier().Invoking(carrier => carrier.AdoptAll(Resolve, key =>
        {
            taken.Add(key);
            return store.TryGetValue(key, out var text) ? text : null;
        })).Should().NotThrow();
        taken.Should().BeEquivalentTo(store.Keys);

        ((PlayerNameOverrideService)fresh).IsAfk(5u).Should().BeTrue("the AFK players are carried");
        var timer = (IDisposable)FieldOf(typeof(PlayerNameOverrideService), "_afkMovementCheck").GetValue(fresh);
        timer.Should().NotBeNull("the adopter hook starts the movement check the old build's timer ran");
        timer!.Dispose();
    }

    [Test]
    public void AClassThatFailsIsNamedAndTheOthersStillCarry()
    {
        var store = new Dictionary<string, string>();
        object Resolve(Type type) => type == typeof(PartyRosterService) ? null : ReloadCarrySamples.Owner(type, FieldsOf(type));

        Carrier().Invoking(carrier => carrier.CarryAll(Resolve, (key, text) => store[key] = text))
            .Should().Throw<InvalidOperationException>().WithMessage("*PartyRosterService*");
        store.Should().ContainKey(ReloadStateCarrier.KeyPrefix + typeof(MusicService).FullName);
        store.Should().NotContainKey(ReloadStateCarrier.KeyPrefix + typeof(PartyRosterService).FullName);
    }

    [Test]
    public void AClassTheOldBuildLeftNothingForKeepsWhatTheNewBuildMade()
    {
        // An adopter (HoloComService) looks for the players online; there are none.
        using var engine = NoPlayersOnline();
        var store = new Dictionary<string, string>();
        object Resolve(Type type)
        {
            // A service as the container builds it: every carried collection exists and is empty.
            var owner = ReloadCarrySamples.Owner(type, FieldsOf(type));
            foreach (var field in FieldsOf(type).Where(field => !field.IsStatic))
                field.SetValue(owner, ReloadCarrySamples.EmptyCollection(field.FieldType) ?? ReloadCarrySamples.Create(field.FieldType));
            return owner;
        }

        Carrier().CarryAll(Resolve, (key, text) => store[key] = text);
        store.Remove(ReloadStateCarrier.KeyPrefix + typeof(MusicService).FullName);

        var music = ReloadCarrySamples.Owner(typeof(MusicService), FieldsOf(typeof(MusicService)));
        var kept = new Dictionary<uint, DateTime> { [3u] = ReloadCarrySamples.SampleTime };
        SetField(music, "_lastBattleThemeCombat", kept);
        Carrier().Invoking(carrier => carrier.AdoptAll(type => type == typeof(MusicService) ? music : Resolve(type),
            key => store.TryGetValue(key, out var text) ? text : null)).Should().NotThrow();
        kept.Should().ContainKey(3u);
    }

    [Test]
    public void AReloadFromTheParentBuildReadsThePartiesAndAurasFromTheirFormerOwners()
    {
        // The parent build carried the party caches in PartyService and the auras in AbilityService, the same fields by name and type.
        const string formerParty = ReloadStateCarrier.KeyPrefix + "SWLOR.Game.Server.Domain.Social.PartyService";
        const string formerAbility = ReloadStateCarrier.KeyPrefix + "SWLOR.Game.Server.Domain.Abilities.AbilityService";
        var party = Guid.NewGuid();
        var roster = new PartyRosterService();
        roster.Parties[party] = new List<uint> { 11u, 12u };
        roster.CreatureToParty[11u] = party;
        roster.CreatureToParty[12u] = party;
        roster.PartyLeaders[party] = 11u;
        var auraFields = FieldsOf(typeof(AbilityAuraService));
        var auras = ReloadCarrySamples.Owner(typeof(AbilityAuraService), auraFields);
        SetField(auras, "_playerAuras", ReloadCarrySamples.Create(FieldOf(typeof(AbilityAuraService), "_playerAuras").FieldType));
        var hasher = new ReloadDigestHasher(Game);
        var aurasBefore = hasher.Hash(FieldOf(typeof(AbilityAuraService), "_playerAuras").GetValue(auras));
        var store = new Dictionary<string, string>
        {
            [formerParty] = Carrier().Write(FieldsOf(typeof(PartyRosterService)), roster),
            [formerAbility] = Carrier().Write(auraFields, auras),
        };

        var freshRoster = new PartyRosterService();
        var freshAuras = ReloadCarrySamples.Owner(typeof(AbilityAuraService), auraFields);
        SetField(freshAuras, "_playerAuras", ReloadCarrySamples.EmptyCollection(FieldOf(typeof(AbilityAuraService), "_playerAuras").FieldType));
        var taken = new List<string>();
        Carrier().Invoking(carrier => carrier.AdoptAll(
            type => type == typeof(PartyRosterService) ? freshRoster : type == typeof(AbilityAuraService) ? freshAuras : null,
            key =>
            {
                taken.Add(key);
                return store.Remove(key, out var text) ? text : null;
            })).Should().NotThrow("every other class finds nothing and starts empty, as from any build that did not carry it");

        freshRoster.Parties.Should().ContainKey(party).WhoseValue.Should().Equal(11u, 12u);
        freshRoster.CreatureToParty.Should().Equal(new Dictionary<uint, Guid> { [11u] = party, [12u] = party });
        freshRoster.PartyLeaders.Should().Equal(new Dictionary<Guid, uint> { [party] = 11u });
        hasher.Hash(FieldOf(typeof(AbilityAuraService), "_playerAuras").GetValue(freshAuras)).Should().Be(aurasBefore, "the auras are carried as they were");
        taken.Should().OnlyHaveUniqueItems().And.Contain(new[] { formerParty, formerAbility });
        store.Should().BeEmpty("both former texts were read");
    }

    [Test]
    public void AReloadFromTheParentBuildReadsTheWitnessesAndObserversFromTheMimicryServiceAndCarriesThemUnderTheWitnessPart()
    {
        // The parent build carried both tables in MimicryService, the same fields by name and type.
        const string formerMimicry = ReloadStateCarrier.KeyPrefix + "SWLOR.Game.Server.Domain.Abilities.MimicryService";
        var fields = FieldsOf(typeof(MimicryWitnessService));
        fields.Select(field => field.Name).Should().BeEquivalentTo(new[] { "_witnesses", "_analysisObservers" }, "the sweep flag is runtime state");
        var before = ReloadCarrySamples.Owner(typeof(MimicryWitnessService), fields);
        SetField(before, "_witnesses", new Dictionary<uint, Dictionary<string, HashSet<FeatType>>>
        {
            [70u] = new() { ["uuid-1"] = new HashSet<FeatType> { (FeatType)3001, (FeatType)3002 }, ["uuid-2"] = new HashSet<FeatType> { (FeatType)3002 } },
            [71u] = new() { ["uuid-1"] = new HashSet<FeatType> { (FeatType)3003 } },
        });
        SetField(before, "_analysisObservers", new Dictionary<uint, HashSet<string>> { [70u] = new() { "uuid-1", "uuid-2" } });
        var hasher = new ReloadDigestHasher(Game);
        var witnessesBefore = hasher.Hash(FieldOf(typeof(MimicryWitnessService), "_witnesses").GetValue(before));
        var observersBefore = hasher.Hash(FieldOf(typeof(MimicryWitnessService), "_analysisObservers").GetValue(before));
        var store = new Dictionary<string, string> { [formerMimicry] = Carrier().Write(fields, before) };

        var fresh = ReloadCarrySamples.Owner(typeof(MimicryWitnessService), fields);
        SetField(fresh, "_witnesses", ReloadCarrySamples.EmptyCollection(FieldOf(typeof(MimicryWitnessService), "_witnesses").FieldType));
        SetField(fresh, "_analysisObservers", ReloadCarrySamples.EmptyCollection(FieldOf(typeof(MimicryWitnessService), "_analysisObservers").FieldType));
        var taken = new List<string>();
        Carrier().Invoking(carrier => carrier.AdoptAll(
            type => type == typeof(MimicryWitnessService) ? fresh : null,
            key =>
            {
                taken.Add(key);
                return store.Remove(key, out var text) ? text : null;
            })).Should().NotThrow();

        hasher.Hash(FieldOf(typeof(MimicryWitnessService), "_witnesses").GetValue(fresh)).Should().Be(witnessesBefore, "the witnesses are carried as they were");
        hasher.Hash(FieldOf(typeof(MimicryWitnessService), "_analysisObservers").GetValue(fresh)).Should().Be(observersBefore, "the analysis observers are carried as they were");
        taken.Should().Contain(formerMimicry);
        store.Should().BeEmpty("the former text was read");

        // The next reload starts from this build, which writes both tables under the witness part's own name and reads them back from it.
        var ownKey = ReloadStateCarrier.KeyPrefix + typeof(MimicryWitnessService).FullName;
        var next = new Dictionary<string, string> { [ownKey] = Carrier().Write(fields, fresh) };
        var later = ReloadCarrySamples.Owner(typeof(MimicryWitnessService), fields);
        SetField(later, "_witnesses", ReloadCarrySamples.EmptyCollection(FieldOf(typeof(MimicryWitnessService), "_witnesses").FieldType));
        SetField(later, "_analysisObservers", ReloadCarrySamples.EmptyCollection(FieldOf(typeof(MimicryWitnessService), "_analysisObservers").FieldType));
        Carrier().Invoking(carrier => carrier.AdoptAll(
            type => type == typeof(MimicryWitnessService) ? later : null,
            key => next.Remove(key, out var text) ? text : null)).Should().NotThrow();
        hasher.Hash(FieldOf(typeof(MimicryWitnessService), "_witnesses").GetValue(later)).Should().Be(witnessesBefore);
        hasher.Hash(FieldOf(typeof(MimicryWitnessService), "_analysisObservers").GetValue(later)).Should().Be(observersBefore);
        next.Should().BeEmpty("its own text was read");
    }

    [Test]
    public void AFormerOwnersTextFeedsEveryClassItsFieldsMovedToAndIsTakenOnce()
    {
        // The earlier build carried RetiredWholeService (since split into the left and right parts, and _oldRight renamed _right),
        // and CarriedFromKeeper with a _moved field the right part holds now. Take removes a key, as ReloadCarry.Take does.
        const string retired = ReloadStateCarrier.KeyPrefix + "SWLOR.Game.Server.Tests.Core.CarriedFrom.RetiredWholeService";
        var keeperKey = ReloadStateCarrier.KeyPrefix + typeof(CarriedFromKeeper).FullName;
        var store = new Dictionary<string, string>
        {
            [retired] = "{\"_left\":{\"1\":10},\"_oldRight\":{\"2\":20},\"_dropped\":{\"3\":30}}",
            [keeperKey] = "{\"_kept\":{\"4\":40},\"_moved\":{\"5\":50}}",
        };
        var keeper = new CarriedFromKeeper();
        var left = new CarriedFromLeftPart();
        var right = new CarriedFromRightPart();
        var owners = new Dictionary<Type, object> { [typeof(CarriedFromKeeper)] = keeper, [typeof(CarriedFromLeftPart)] = left, [typeof(CarriedFromRightPart)] = right };
        var taken = new List<string>();

        new ReloadStateCarrier(typeof(CarriedFromKeeper).Assembly).Invoking(carrier => carrier.AdoptAll(
            type => owners.TryGetValue(type, out var owner) ? owner : null,
            key =>
            {
                taken.Add(key);
                return store.Remove(key, out var text) ? text : null;
            })).Should().NotThrow();

        keeper.Kept.Should().Equal(new Dictionary<uint, int> { [4u] = 40 }, "the keeper reads its own text and skips the field that moved");
        left.Left.Should().Equal(new Dictionary<uint, int> { [1u] = 10 });
        right.Right.Should().Equal(new Dictionary<uint, int> { [2u] = 20 }, "a renamed field is read under its former name");
        right.Moved.Should().Equal(new Dictionary<uint, int> { [5u] = 50 }, "the keeper's own text also feeds the field that moved from it");
        right.Adoptions.Should().Be(1, "the adopter hook runs once, after both former texts are read");
        taken.Should().OnlyHaveUniqueItems().And.Contain(new[] { retired, keeperKey });
    }

    [Test]
    public void AReloadFromTheParentBuildReadsThePendingLaunchesAndThePilotRegistriesFromTheOneTextTheSpaceServiceWrote()
    {
        // The parent build carried the ship clones, the players in space and the pending launches in SpaceService, one text under its
        // name. The stay part (same name) reads the registries from it and skips the launches; the launch part finds nothing under its
        // own name and reads the launches from the same text, taken once, then restarts the poll of each launch.
        const string former = ReloadStateCarrier.KeyPrefix + "SWLOR.Game.Server.Domain.Space.SpaceService";
        var engine = new SWLOR.NWN.API.Testing.FakeNWScript();
        engine.SetReturn("GetAreaFromLocation", 4001u);
        engine.SetReturn("GetPositionFromLocation", new System.Numerics.Vector3(1.5f, 2.5f, 3.5f));
        engine.SetReturn("GetFacingFromLocation", 90f);
        using var scope = SWLOR.NWN.API.NWScript.NWScriptRuntime.Override(engine);
        var pendingField = FieldOf(typeof(SpaceLaunchService), "_pendingShipLaunches");
        var spaceFields = FieldsOf(typeof(SpaceService));
        spaceFields.Select(field => field.Name).Should().BeEquivalentTo(new[] { "_shipClones", "_playersInSpace" });
        var launchFields = FieldsOf(typeof(SpaceLaunchService));
        launchFields.Should().Equal(pendingField);
        var space = ReloadCarrySamples.Owner(typeof(SpaceService), spaceFields);
        SetField(space, "_shipClones", new Dictionary<string, uint> { ["ship-1"] = 0x7F000000u, ["ship-2"] = 31u });
        SetField(space, "_playersInSpace", new HashSet<uint> { 11u });
        var launch = new LaunchPollRecorder();
        var expires = new DateTime(2026, 12, 8, 0, 0, 30, DateTimeKind.Utc);
        ((Dictionary<uint, PendingShipLaunch>)pendingField.GetValue(launch)!)[12u] = new PendingShipLaunch
        {
            PlayerId = "uuid-12",
            ShipId = "ship-3",
            SpaceArea = 4002u,
            PilotLocation = SWLOR.NWN.API.Testing.EngineStructures.Create<SWLOR.NWN.API.Engine.Location>(0x55),
            ExpiresAt = expires,
            HasDeparted = true,
        };
        var parentText = Newtonsoft.Json.Linq.JObject.Parse(Carrier().Write(spaceFields, space));
        parentText.Merge(Newtonsoft.Json.Linq.JObject.Parse(Carrier().Write(launchFields, launch)));
        var store = new Dictionary<string, string> { [former] = parentText.ToString(Formatting.None) };

        var freshSpace = ReloadCarrySamples.Owner(typeof(SpaceService), spaceFields);
        SetField(freshSpace, "_shipClones", new Dictionary<string, uint>());
        SetField(freshSpace, "_playersInSpace", new HashSet<uint>());
        var freshLaunch = new LaunchPollRecorder();
        var taken = new List<string>();

        Carrier().Invoking(carrier => carrier.AdoptAll(
            type => type == typeof(SpaceService) ? freshSpace : type == typeof(SpaceLaunchService) ? freshLaunch : null,
            key =>
            {
                taken.Add(key);
                return store.TryGetValue(key, out var text) ? text : null;
            })).Should().NotThrow();

        ((Dictionary<string, uint>)FieldOf(typeof(SpaceService), "_shipClones").GetValue(freshSpace)!)
            .Should().Equal(new Dictionary<string, uint> { ["ship-1"] = 0x7F000000u, ["ship-2"] = 31u });
        ((HashSet<uint>)FieldOf(typeof(SpaceService), "_playersInSpace").GetValue(freshSpace)!).Should().Equal(11u);
        var carried = ((Dictionary<uint, PendingShipLaunch>)pendingField.GetValue(freshLaunch)!).Should().ContainSingle().Subject;
        carried.Key.Should().Be(12u);
        (carried.Value.PlayerId, carried.Value.ShipId, carried.Value.SpaceArea, carried.Value.ExpiresAt, carried.Value.HasDeparted)
            .Should().Be(("uuid-12", "ship-3", 4002u, expires, true));
        engine.CallsTo("Location").Should().ContainSingle("the pilot's location comes back as a new one in the same area")
            .Which.Arguments[0].Should().Be(4001u);
        freshLaunch.Checks.Should().Equal(new[] { (12u, carried.Value) }, "the poll the reload dropped starts again");
        taken.Count(key => key == former).Should().Be(1, "each key is taken once");
    }

    /// <summary>The launch part, recording the polls its reload adoption restarts instead of scheduling them.</summary>
    private sealed class LaunchPollRecorder : SpaceLaunchService
    {
        public LaunchPollRecorder()
            : base(area: null!, db: null!, property: null!, space: null!, entry: null!, exit: null!, target: null!)
        {
        }

        public List<(uint Player, PendingShipLaunch Launch)> Checks { get; } = new();

        protected override void ScheduleShipLaunchCheck(uint player, PendingShipLaunch launch) => Checks.Add((player, launch));
    }

    [Test]
    public void TheRangedRollIdsGoOnFromTheOldBuildSoTheCarriedHasteHistoryAcceptsNewHits()
    {
        var type = typeof(CombatAttackWeaponService);
        var counter = type.GetField("_nextRoll", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var fields = ReloadStateCarrier.CarriedClasses(Game).Single(entry => entry.Type == type).Fields;
        fields.Should().ContainSingle().Which.Should().BeSameAs(counter);

        // The old build's service recorded hit 5 in a haste history it carries.
        var configuration = new OrdinaryAttackHasteConfiguration(10, 3, 0, 30);
        var haste = new OrdinaryAttackHasteState();
        var oldService = new CombatAttackWeaponService(null);
        counter.SetValue(oldService, 4L);
        var oldHit = oldService.BeginRoll(1, 11, 100, 0);
        oldHit.Id.Should().Be(5);
        haste.RecordHit(ReloadCarrySamples.SampleTime, configuration, 77u, oldHit.Id).Should().BeTrue();
        var text = Carrier().Write(fields, oldService);

        // The new build's service starts again at 0 until the carry puts the counter back.
        var newService = new CombatAttackWeaponService(null);
        Carrier().Read(fields, newService, text);
        var newHit = newService.BeginRoll(1, 11, 100, 0);

        newHit.Id.Should().BeGreaterThan(oldHit.Id);
        haste.RecordHit(ReloadCarrySamples.SampleTime.AddSeconds(1), configuration, 77u, newHit.Id).Should().BeTrue(
            "a new hit's id never repeats one the carried history holds");
    }

    [Test]
    public void TheRollCounterNamesTheOldBuildsClassAndField()
    {
        var counter = typeof(CombatAttackWeaponService).GetField("_nextRoll", BindingFlags.NonPublic | BindingFlags.Instance)!;
        counter.GetCustomAttributes<ReloadCarriedFromAttribute>(false).Should().ContainSingle()
            .Which.Should().Match<ReloadCarriedFromAttribute>(from =>
                from.FormerOwner == "SWLOR.Game.Server.Native.RangedWeaponAttackContext" && from.FormerField == "_nextRoll");
    }

    [Test]
    public void TheHoloComTokensAndStealthWindowsGoOnFromTheOldBuild()
    {
        ReloadStateCarrier.CarriedClasses(Game).Should().Contain(entry =>
            entry.Type.Name == "HoloComService" && entry.Fields.Any(field => field.Name == "_nextCallToken"),
            "a ringing attempt's token is kept in engine locals, so new tokens must not repeat it");
        ReloadStateCarrier.CarriedClasses(Game).Should().Contain(entry =>
            entry.Type.Name == "StealthService" && entry.Fields.Any(field => field.Name == "_lastTimedExitGeneration"),
            "a stealth window's generation is kept in engine locals, so new windows must not repeat it");
    }

    [Test]
    public void ALocationIsCarriedAsItsAreaPositionAndFacingAndComesBackAsANewOne()
    {
        // A pending ship launch keeps where the pilot stood; the old build's location handle does not survive.
        ReloadStateCarrier.CarriedClasses(Game).Should().Contain(entry =>
            entry.Type.Name == "SpaceLaunchService" && entry.Fields.Any(field => field.Name == "_pendingShipLaunches"));
        var engine = new SWLOR.NWN.API.Testing.FakeNWScript();
        engine.SetReturn("GetAreaFromLocation", 4001u);
        engine.SetReturn("GetPositionFromLocation", new System.Numerics.Vector3(1.5f, 2.5f, 3.5f));
        engine.SetReturn("GetFacingFromLocation", 90f);
        using var scope = SWLOR.NWN.API.NWScript.NWScriptRuntime.Override(engine);
        var converter = new ReloadCarryLocationConverter();

        var text = JsonConvert.SerializeObject(SWLOR.NWN.API.Testing.EngineStructures.Create<SWLOR.NWN.API.Engine.Location>(0x55), converter);
        JsonConvert.DeserializeObject<SWLOR.NWN.API.Engine.Location>(text, converter);

        var made = engine.CallsTo("Location").Should().ContainSingle().Subject;
        made.Arguments[0].Should().Be(4001u);
        made.Arguments[1].Should().Be(new System.Numerics.Vector3(1.5f, 2.5f, 3.5f));
        made.Arguments[2].Should().Be(90f);
    }

    [Test]
    public void TheAbilityConverterWritesTheFeatAndReadsTheNewBuildsDefinition()
    {
        var oldDetail = new AbilityDetail();
        var newDetail = new AbilityDetail();
        var write = new AbilityDetailReloadConverter(() => new Dictionary<FeatType, AbilityDetail> { [FeatType.PowerAttack] = oldDetail });
        var read = new AbilityDetailReloadConverter(() => new Dictionary<FeatType, AbilityDetail> { [FeatType.PowerAttack] = newDetail });

        var text = JsonConvert.SerializeObject(new[] { oldDetail, new AbilityDetail() }, new JsonSerializerSettings { Converters = { write } });
        text.Should().Be("[\"PowerAttack\",null]", "a definition the cache does not hold is written as null");
        JsonConvert.DeserializeObject<AbilityDetail[]>(text, new JsonSerializerSettings { Converters = { read } })
            .Should().Equal(newDetail, null);
    }

    private static PlayerEngine NoPlayersOnline()
    {
        var engine = new PlayerEngine();
        engine.Engine.SetReturn("GetFirstPC", 0x7F000000u);
        engine.Engine.SetReturn("GetNextPC", 0x7F000000u);
        engine.Engine.SetReturnHandler("GetIsObjectValid", args => (uint)args[0]! != 0x7F000000u);
        return engine;
    }

    private static IReadOnlyList<FieldInfo> FieldsOf(Type type)
    {
        return ReloadStateCarrier.CarriedClasses(type.Assembly).SingleOrDefault(entry => entry.Type == type).Fields
               ?? type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly)
                   .Where(field => ReloadDigestHasher.StateOf(field) == ReloadStateKind.Carried).ToArray();
    }

    private static FieldInfo FieldOf(Type type, string name)
    {
        return type.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
    }

    private static void SetField(object owner, string name, object value)
    {
        FieldOf(owner.GetType(), name).SetValue(owner, value);
    }

    /// <summary>Sets a field's value; a static readonly dictionary or list is refilled instead, as the carrier does.</summary>
    private static void SetSample(FieldInfo field, object owner, object value)
    {
        if (field.IsStatic && field.IsInitOnly && field.GetValue(null) is System.Collections.IDictionary current)
        {
            current.Clear();
            if (value is System.Collections.IDictionary entries)
            {
                foreach (System.Collections.DictionaryEntry entry in entries)
                    current[entry.Key] = entry.Value;
            }

            return;
        }

        if (field.IsStatic && field.IsInitOnly && field.GetValue(null) is System.Collections.IList list)
        {
            list.Clear();
            if (value is System.Collections.IEnumerable items)
            {
                foreach (var item in items)
                    list.Add(item);
            }

            return;
        }

        field.SetValue(owner, value);
    }
}
