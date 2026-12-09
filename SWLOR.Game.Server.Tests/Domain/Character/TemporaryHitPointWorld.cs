using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWNX;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.NWScript.Enum;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// An engine with the effect list, hit points and delayed commands that <see cref="TemporaryHitPointEffectsService"/> reads and writes.
/// Applied effects join a creature's list, removed ones leave it at once but stay in the engine's temporary hit point total until
/// <see cref="EndFrame"/>, as in the game, and the commands handed to AssignCommand and DelayCommand run when <see cref="RunDelayed"/> says.
/// </summary>
internal sealed class TemporaryHitPointWorld : IDisposable
{
    public const uint Target = 11;
    public const uint Source = 12;
    public const uint Bystander = 13;

    private readonly List<IDisposable> _scopes = new();
    private readonly FacadeContainer _facades;
    private readonly Dictionary<nint, PoolEffect> _effects = new();
    private readonly Dictionary<uint, List<PoolEffect>> _creatureEffects = new();
    private readonly Dictionary<uint, int> _cursor = new();
    private readonly Dictionary<uint, int> _engineTotal = new();
    private readonly Dictionary<uint, int> _maxHitPoints = new();
    private readonly Dictionary<uint, int> _nativeHitPoints = new();
    private readonly Dictionary<uint, int> _hitDice = new();
    private readonly HashSet<uint> _valid = new() { Target, Source, Bystander };
    private readonly CreatureStatusEffect _statusEffects = new() { StatGroup = new StatGroup() };
    private readonly HashSet<int> _runCalls = new();
    private nint _nextHandle = 1;
    private int _synced;
    private DateTime _now = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    public TemporaryHitPointWorld()
    {
        Engine = new FakeNWScript();
        Locals = new LocalVariables(Engine);
        var statusService = ScriptedProxy.Create<IStatusEffectService>(out var statusCalls);
        statusCalls.ScriptKeys();
        statusCalls.On("GetCreatureStatusEffects", _ => _statusEffects);
        var recorder = ScriptedProxy.Create<ICombatRecorderService>(out var recorderCalls);
        recorderCalls.On("get_IsRecording", _ => Recording);
        var damage = ScriptedProxy.Create<ICombatRecordDamageService>(out var damageCalls);
        damageCalls.On("RecordTemporaryHitPointPoolRemoving", arguments => Log($"Removing {arguments[0]}"));
        damageCalls.On("RecordTemporaryHitPointsGranted", arguments =>
            Log($"Granted {arguments[0]} {arguments[1]} {arguments[2]} {arguments[3]} {arguments[4]}"));
        damageCalls.On("RecordTemporaryHitPointsTrimmed", arguments =>
            Log($"Trimmed {arguments[0]} {arguments[1]} {arguments[2]} {arguments[3]}"));

        _facades = new FacadeContainer(services =>
        {
            services.Replace(ServiceDescriptor.Singleton(statusService));
            services.Replace(ServiceDescriptor.Singleton(recorder));
            services.Replace(ServiceDescriptor.Singleton(damage));
        });
        _scopes.Add(_facades.Install());
        _scopes.Add(Clock.OverrideForTests(() => _now));
        Script();
        _scopes.Add(NWScriptRuntime.Override(Engine));
        var objects = new FakeObjectPlugin();
        objects.SetReturnHandler("GetCurrentHitPoints", arguments => Get(_nativeHitPoints, (uint)arguments[0]!, 0));
        _scopes.Add(ObjectPluginRuntime.Override(objects));
        SetHitPoints(Target, 1000);
    }

    public FakeNWScript Engine { get; }
    public ITemporaryHitPointEffectsService TemporaryHitPointEffects => _facades.Get<ITemporaryHitPointEffectsService>();
    public LocalVariables Locals { get; }
    public bool Recording { get; set; }
    public List<string> Records { get; } = new();

    public void Advance(TimeSpan time) => _now += time;

    /// <summary>Sets the maximum and native current hit points of a creature, and its hit dice.</summary>
    public void SetHitPoints(uint creature, int maximum, int? current = null, int hitDice = 10)
    {
        _maxHitPoints[creature] = maximum;
        _nativeHitPoints[creature] = current ?? maximum;
        _hitDice[creature] = hitDice;
    }

    /// <summary>The temporary hit points the engine holds, which exceed the effect list until the frame ends.</summary>
    public void SetEngineTotal(uint creature, int amount) => _engineTotal[creature] = amount;

    public void Invalidate(uint creature) => _valid.Remove(creature);

    public void AddStatusEffect(IStatusEffect effect) => _statusEffects.Add(effect);

    /// <summary>The engine releases the temporary hit points of the pools removed this frame.</summary>
    public void EndFrame()
    {
        Sync();
        foreach (var creature in _creatureEffects.Keys.ToList())
            _engineTotal[creature] = _creatureEffects[creature].Where(IsPool).Sum(effect => effect.Integer);
    }

    /// <summary>Puts an effect on a creature the way the game would, without going through the code under test.</summary>
    public void AddEffect(uint creature, EffectTypeScript type, string tag, int integer, float remaining, DurationType durationType = DurationType.Temporary)
    {
        Sync();
        var effect = new PoolEffect(_nextHandle++, type, integer) { Tag = tag, DurationType = (int)durationType, Remaining = remaining };
        _effects[effect.Handle] = effect;
        Of(creature).Add(effect);
        if (IsPool(effect))
            _engineTotal[creature] = Get(_engineTotal, creature, 0) + integer;
    }

    /// <summary>Strips effects the way a dispel would: they leave the list but nothing is said to the code under test.</summary>
    public void StripEffects(uint creature, string tag)
    {
        Sync();
        Of(creature).RemoveAll(effect => effect.Tag == tag);
    }

    public IReadOnlyList<(string Tag, int Amount, float Remaining)> Effects(uint creature)
    {
        Sync();
        return Of(creature).Select(effect => (effect.Tag, effect.Integer, effect.Remaining)).ToList();
    }

    /// <summary>
    /// Runs the commands handed to AssignCommand, then the delayed commands queued so far. A command queued while they run waits
    /// for the next call, so the state in between can be read.
    /// </summary>
    public void RunDelayed()
    {
        FlushAssigned();
        var delayed = Engine.Calls.Select((call, index) => (call, index))
            .Where(entry => entry.call.Member == "DelayCommand" && !_runCalls.Contains(entry.index))
            .ToList();
        foreach (var (call, index) in delayed)
        {
            _runCalls.Add(index);
            ((Action)call.Arguments[1]!).Invoke();
        }
    }

    /// <summary>The commands queued but not yet run, assigned and delayed.</summary>
    public int QueuedCommands => Engine.Calls.Select((call, index) => (call, index))
        .Count(entry => entry.call.Member is "AssignCommand" or "DelayCommand" && !_runCalls.Contains(entry.index));

    public void Dispose()
    {
        for (var index = _scopes.Count - 1; index >= 0; index--)
            _scopes[index].Dispose();
        _facades.Dispose();
    }

    private void FlushAssigned()
    {
        while (true)
        {
            var assigned = Engine.Calls.Select((call, index) => (call, index))
                .Where(entry => entry.call.Member == "AssignCommand" && !_runCalls.Contains(entry.index))
                .ToList();
            if (assigned.Count == 0)
                return;

            foreach (var (call, index) in assigned)
            {
                _runCalls.Add(index);
                ((Action)call.Arguments[1]!).Invoke();
            }
        }
    }

    private object? Log(string record)
    {
        Records.Add(record);
        return null;
    }

    private void Script()
    {
        Engine.SetReturnHandler("GetIsObjectValid", arguments => _valid.Contains((uint)arguments[0]!));
        Engine.SetReturnHandler("GetMaxHitPoints", arguments => Get(_maxHitPoints, (uint)arguments[0]!, 0));
        Engine.SetReturnHandler("GetHitDice", arguments => Get(_hitDice, (uint)arguments[0]!, 1));
        Engine.SetReturnHandler("GetCurrentHitPoints", arguments =>
        {
            Sync();
            var creature = (uint)arguments[0]!;
            var reported = Get(_nativeHitPoints, creature, 0) + Get(_engineTotal, creature, 0);
            return (int)((((long)reported + 32768) % 65536 + 65536) % 65536 - 32768);
        });
        Engine.SetReturnHandler("EffectTemporaryHitpoints", arguments => Create(EffectTypeScript.TemporaryHitpoints, (int)arguments[0]!));
        Engine.SetReturnHandler("EffectRunScript", _ => Create(EffectTypeScript.RunScript, 0));
        Engine.SetReturnHandler("EffectVisualEffect", _ => Create((EffectTypeScript)0, 0));
        Engine.SetReturnHandler("TagEffect", arguments =>
        {
            var effect = (Effect)arguments[0]!;
            _effects[effect.Handle].Tag = (string)arguments[1]!;
            return effect;
        });
        Engine.SetReturnHandler("GetFirstEffect", arguments =>
        {
            Sync();
            var creature = (uint)arguments[0]!;
            _cursor[creature] = 0;
            return Handle(creature);
        });
        Engine.SetReturnHandler("GetNextEffect", arguments =>
        {
            var creature = (uint)arguments[0]!;
            _cursor[creature] = Get(_cursor, creature, 0) + 1;
            return Handle(creature);
        });
        Engine.SetReturnHandler("GetIsEffectValid", arguments => ((Effect)arguments[0]!).Handle != 0);
        Engine.SetReturnHandler("GetEffectTag", arguments => _effects[((Effect)arguments[0]!).Handle].Tag);
        Engine.SetReturnHandler("GetEffectType", arguments => _effects[((Effect)arguments[0]!).Handle].Type);
        Engine.SetReturnHandler("GetEffectInteger", arguments => _effects[((Effect)arguments[0]!).Handle].Integer);
        Engine.SetReturnHandler("GetEffectDurationType", arguments => _effects[((Effect)arguments[0]!).Handle].DurationType);
        Engine.SetReturnHandler("GetEffectDurationRemaining", arguments => (int)_effects[((Effect)arguments[0]!).Handle].Remaining);
    }

    // Applies and removes what the code under test recorded, in order, before anything reads the effect list.
    private void Sync()
    {
        var calls = Engine.Calls;
        for (; _synced < calls.Count; _synced++)
        {
            var call = calls[_synced];
            if (call.Member == "ApplyEffectToObject")
            {
                var template = _effects[((Effect)call.Arguments[1]!).Handle];
                var creature = (uint)call.Arguments[2]!;
                var applied = new PoolEffect(_nextHandle++, template.Type, template.Integer)
                {
                    Tag = template.Tag,
                    DurationType = (int)(DurationType)call.Arguments[0]!,
                    Remaining = (float)call.Arguments[3]!
                };
                _effects[applied.Handle] = applied;
                Of(creature).Add(applied);
                if (IsPool(applied))
                    _engineTotal[creature] = Get(_engineTotal, creature, 0) + applied.Integer;
            }
            else if (call.Member == "RemoveEffectByTag")
            {
                var tags = (string[])call.Arguments[1]!;
                Of((uint)call.Arguments[0]!).RemoveAll(effect => tags.Contains(effect.Tag));
            }
        }
    }

    private Effect Create(EffectTypeScript type, int integer)
    {
        var effect = new PoolEffect(_nextHandle++, type, integer);
        _effects[effect.Handle] = effect;
        return EngineStructures.Create<Effect>(effect.Handle);
    }

    private Effect Handle(uint creature)
    {
        var effects = Of(creature);
        var index = Get(_cursor, creature, 0);
        return EngineStructures.Create<Effect>(index < effects.Count ? effects[index].Handle : 0);
    }

    private List<PoolEffect> Of(uint creature)
    {
        if (!_creatureEffects.TryGetValue(creature, out var effects))
            _creatureEffects[creature] = effects = new List<PoolEffect>();

        return effects;
    }

    private static bool IsPool(PoolEffect effect) => effect.Type == EffectTypeScript.TemporaryHitpoints;

    private static int Get(Dictionary<uint, int> values, uint creature, int fallback) =>
        values.TryGetValue(creature, out var value) ? value : fallback;

    private sealed class PoolEffect
    {
        public PoolEffect(nint handle, EffectTypeScript type, int integer)
        {
            Handle = handle;
            Type = type;
            Integer = integer;
        }

        public nint Handle { get; }
        public EffectTypeScript Type { get; }
        public int Integer { get; }
        public string Tag { get; set; } = string.Empty;
        public int DurationType { get; set; }
        public float Remaining { get; set; }
    }
}
