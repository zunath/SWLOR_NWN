#nullable enable
using System.Reflection;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// Answers for the status effect key lookup and the typed creators on a stand-in of a status service: the real key table and the
/// real factory, so a service that names an effect by key gets the same <see cref="Type"/> and the same instance it got when it named
/// the class. The transcript form silences each answered member, so a transcript shows the calls it showed before the key lookup existed.
/// </summary>
public static class StatusEffectKeyAnswers
{
    private static readonly StatusEffectKeyTable Table = new();
    private static readonly StatusEffectFactory Factory = new();

    private static readonly MethodInfo[] Creators = typeof(IStatusEffectFactory).GetMethods();

    /// <summary>The class the key names.</summary>
    public static Type Resolve(StatusEffectKey key) => Table.GetStatusEffectType(key);

    /// <summary>Answers <c>GetStatusEffectType</c> on a stand-in of one of the three services that look keys up.</summary>
    public static ScriptedProxy ScriptKeys(this ScriptedProxy proxy)
    {
        return proxy.On(nameof(IStatusEffectTypeLookup.GetStatusEffectType), arguments => Table.GetStatusEffectType((StatusEffectKey)arguments[0]!));
    }

    /// <summary>Answers the key lookup, <c>CreateStatusEffect</c> and every typed creator on a stand-in of the application service.</summary>
    public static ScriptedProxy ScriptFactory(this ScriptedProxy proxy)
    {
        proxy.ScriptKeys();
        proxy.On(nameof(IStatusEffectApplicationService.CreateStatusEffect), arguments => CreateByKey((StatusEffectKey)arguments[0]!));
        foreach (var creator in Creators)
            proxy.On(creator.Name, arguments => Invoke(creator, arguments));
        return proxy;
    }

    /// <summary>Answers and silences the key lookup on a transcript stand-in.</summary>
    public static TranscriptLeaf ScriptKeys(this TranscriptLeaf leaf)
    {
        var member = nameof(IStatusEffectTypeLookup.GetStatusEffectType);
        return leaf.Script(member, arguments => Table.GetStatusEffectType((StatusEffectKey)arguments[0]!)).Silence(member);
    }

    /// <summary>Answers and silences the key lookup, <c>CreateStatusEffect</c> and every typed creator on a transcript stand-in.</summary>
    public static TranscriptLeaf ScriptFactory(this TranscriptLeaf leaf)
    {
        leaf.ScriptKeys();
        var create = nameof(IStatusEffectApplicationService.CreateStatusEffect);
        leaf.Script(create, arguments => CreateByKey((StatusEffectKey)arguments[0]!)).Silence(create);
        foreach (var creator in Creators)
            leaf.Script(creator.Name, arguments => Invoke(creator, arguments)).Silence(creator.Name);
        return leaf;
    }

    private static IStatusEffect CreateByKey(StatusEffectKey key)
    {
        return (IStatusEffect)Activator.CreateInstance(Table.GetStatusEffectType(key))!;
    }

    private static object? Invoke(MethodInfo creator, object?[] arguments)
    {
        try
        {
            return creator.Invoke(Factory, arguments);
        }
        catch (TargetInvocationException exception)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException!).Throw();
            throw;
        }
    }
}
