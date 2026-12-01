#nullable enable
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// A stand-in for a large service interface: every call is written to <see cref="Calls"/> as <c>Member(arguments)</c>, then
/// answered by <see cref="Answer"/> (the default value of the return type when it is null, or an exception when it throws).
/// A test of a hook class gives it one of these for each service the hook reads, and checks which members the hook called.
/// </summary>
public class ScriptedService : DispatchProxy
{
    public List<string> Calls { get; set; } = new();

    /// <summary>Answers a call from its member name and arguments; may throw.</summary>
    public Func<string, object?[], object?>? Answer { get; set; }

    /// <summary>A service of <typeparamref name="T"/> whose calls are recorded in <paramref name="calls"/>.</summary>
    public static T Create<T>(List<string> calls, Func<string, object?[], object?>? answer = null)
        where T : class
    {
        var proxy = Create<T, ScriptedService>();
        var scripted = (ScriptedService)(object)proxy;
        scripted.Calls = calls;
        scripted.Answer = answer;
        return proxy;
    }

    /// <summary>A service of <typeparamref name="T"/> whose every call throws <see cref="InvalidOperationException"/>.</summary>
    public static T Failing<T>(List<string>? calls = null)
        where T : class =>
        Create<T>(calls ?? new List<string>(), (member, _) => throw new InvalidOperationException(member + " failed"));

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var arguments = args ?? Array.Empty<object?>();
        Calls.Add($"{targetMethod!.Name}({string.Join(", ", arguments.Select(argument => argument?.ToString() ?? "null"))})");
        try
        {
            var answer = Answer?.Invoke(targetMethod.Name, arguments);
            if (answer != null)
                return answer;
        }
        catch (TargetInvocationException exception)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException!).Throw();
        }

        var type = targetMethod.ReturnType;
        return type == typeof(void) || !type.IsValueType ? null : Activator.CreateInstance(type);
    }
}
