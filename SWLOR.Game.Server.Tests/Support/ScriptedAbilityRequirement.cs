using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Character;

namespace SWLOR.Game.Server.Tests.Support;

/// <summary>
/// An activation requirement that answers a scripted message: the rule types keep only their values, so a test that wants a
/// requirement with its own answer scripts it here and reads it through <see cref="ScriptedAbilityRequirementCheck"/>, the fake of
/// the checker's interface.
/// </summary>
public sealed class ScriptedAbilityRequirement : IAbilityActivationRequirement
{
    /// <summary>The message the check answers; empty when the requirement is met.</summary>
    public string Error { get; set; } = string.Empty;

    /// <summary>Called when the requirement is checked.</summary>
    public Action<uint, AbilityDetail?> Checked { get; set; } = (_, _) => { };

    /// <summary>Called when the requirement is paid.</summary>
    public Action<uint, AbilityDetail?> Paid { get; set; } = (_, _) => { };
}

/// <summary>The fake of <see cref="IAbilityRequirementCheckService"/> that reads <see cref="ScriptedAbilityRequirement"/>.</summary>
public sealed class ScriptedAbilityRequirementCheck : IAbilityRequirementCheckService
{
    public string CheckRequirements(IAbilityActivationRequirement requirement, uint player, AbilityDetail ability = null!)
    {
        var scripted = (ScriptedAbilityRequirement)requirement;
        scripted.Checked(player, ability);
        return scripted.Error;
    }

    public void AfterActivationAction(IAbilityActivationRequirement requirement, uint player, AbilityDetail ability = null!)
    {
        ((ScriptedAbilityRequirement)requirement).Paid(player, ability);
    }
}
