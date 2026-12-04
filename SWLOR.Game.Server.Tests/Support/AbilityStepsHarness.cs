using System.Globalization;
using System.Numerics;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.NWN.API.Engine;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// The ability activation steps part (P5-16u2) over a fake engine and scripted neighbours that write what they are asked into one
/// ordered <see cref="Log"/>, so a test reads the steps' behaviour through the part's public members.
/// </summary>
public sealed class AbilityStepsHarness : IDisposable
{
    public const uint Activator = 601;
    public const uint Target = 602;
    public const uint Other = 603;
    public const uint Invalid = 0x7F000000;

    private readonly IDisposable _engineScope;

    public AbilityStepsHarness()
    {
        Engine = new FakeNWScript();
        _engineScope = NWScriptRuntime.Override(Engine);

        var activity = ScriptedProxy.Create<ICombatActivityService>(out var activityProxy);
        activityProxy
            .On("ClearAbilityActivationIdleBonuses", args => Record($"ClearIdle:{args[0]}"))
            .On("TrackStealthOpeningWindow", args => Record($"TrackStealth:{args[0]}"));

        var queued = ScriptedProxy.Create<ICombatQueuedAbilityBonusService>(out var queuedProxy);
        queuedProxy.On("ClearWeaponAbilityActivationIdleBonuses", args => Record($"ClearWeaponIdle:{args[0]}"));

        var telegraph = ScriptedProxy.Create<ITelegraphService>(out var telegraphProxy);
        telegraphProxy
            .On("CreateSphereTelegraph", args => Telegraph("Sphere", args[1], args[2], args[3], args[4]))
            .On("CreateLineTelegraph", args => Telegraph("Line", args[1], args[2], args[3], args[4], args[5], args[6]))
            .On("CreateConeTelegraph", args => Telegraph("Cone", args[1], args[2], args[3], args[4], args[5], args[6]))
            .On("CancelTelegraph", args => Record($"Cancel:{args[0]}"));

        var companions = ScriptedProxy.Create<ICompanionTargetQuery>(out var companionProxy);
        companionProxy
            .On("IsRegisteredCompanion", args => Companions.Contains((uint)args[0]!))
            .On("PeekAuthorizedTarget", args => CompanionTarget)
            .On("IsHostileAbilityTargetAuthorized", args => HostileAbilityAuthorized);

        var enmity = ScriptedProxy.Create<IEnmityAttackService>(out var enmityProxy);
        enmityProxy.On("GetHighestEnmityAttackTarget", args => EnmityTarget);

        var recordAbility = ScriptedProxy.Create<ICombatRecordAbilityService>(out var recordProxy);
        recordProxy.On("BeginAbilityCost", args =>
        {
            Record("BeginCost");
            return default(CombatRecordAbilityCostScope);
        });

        var melee = ScriptedProxy.Create<IMeleeTechniqueService>(out var meleeProxy);
        meleeProxy.On("BeginPaidActivation", args => Record($"BeginPaid:{args[0]}:{args[1]}"));

        var paired = ScriptedProxy.Create<IPairedRangedTraitsService>(out var pairedProxy);
        pairedProxy.On("CommitWeaponAbility", args => Record($"CommitWeapon:{args[0]}"));

        Steps = new AbilityActivationStepsService(
            activity, queued, ImpactState, telegraph, companions, enmity, recordAbility, melee, paired);
        Steps.RegisterRequirementCheck(RequirementCheck);
        Listener = new RecordingListener(Log);
        Steps.RegisterAttackResumeListener(Listener);
    }

    public FakeNWScript Engine { get; }
    public AbilityImpactStore ImpactState { get; } = new();
    public AbilityActivationStepsService Steps { get; }
    public ScriptedAbilityRequirementCheck RequirementCheck { get; } = new();
    public RecordingListener Listener { get; }
    public List<string> Log { get; } = new();
    public HashSet<uint> Companions { get; } = new();
    public uint CompanionTarget { get; set; } = Invalid;
    public uint EnmityTarget { get; set; } = Invalid;
    public bool HostileAbilityAuthorized { get; set; } = true;
    public string TelegraphId { get; set; } = "t1";

    /// <summary>The engine answers every object in <paramref name="valid"/> as valid and the rest as invalid.</summary>
    public void ValidObjects(params uint[] valid) =>
        Engine.SetReturnHandler("GetIsObjectValid", args => valid.Contains((uint)args[0]!));

    public static Location Place(uint id) => EngineStructures.Create<Location>((nint)id);

    public void Dispose() => _engineScope.Dispose();

    private object? Record(string entry)
    {
        Log.Add(entry);
        return null;
    }

    private object? Telegraph(string shape, params object?[] values)
    {
        Log.Add(Entry(shape, values));
        return TelegraphId;
    }

    /// <summary>The log entry of a telegraph the part asked for: the shape, then its arguments after the creator, in order.</summary>
    public static string Entry(string shape, params object?[] values) =>
        $"{shape}:" + string.Join(":", values.Select(Format));

    private static string Format(object? value) => value switch
    {
        Vector3 vector => string.Create(CultureInfo.InvariantCulture, $"({vector.X},{vector.Y},{vector.Z})"),
        float number => number.ToString("0.###", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
    };

    /// <summary>The Creatures attack resume's stand-in: writes each resume it is told to make.</summary>
    public sealed class RecordingListener : IAbilityAttackResumeListener
    {
        private readonly List<string> _log;

        public RecordingListener(List<string> log)
        {
            _log = log;
        }

        public void ResumeAttack(uint activator, uint target, bool clearActions = true) =>
            _log.Add($"Resume:{activator}:{target}:{clearActions}");
    }
}
