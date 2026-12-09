namespace SWLOR.FacadeRemoval;

/// <summary>
/// A public constant of a removed facade and the class that now holds it (the class the facade's initializer named,
/// such as <c>SWLOR.Game.Server.Domain.Combat.CombatRules</c>). Callers read <c>Owner.Name</c> instead of <c>Facade.Name</c>.
/// </summary>
/// <param name="Name">The constant's name, the same on the facade and on the owner.</param>
/// <param name="Owner">The full name of the owner type.</param>
/// <param name="Arguments">
/// Null when every use of the name moved. A count when only the static overload with that many arguments moved and the
/// service also has the name as an instance member (<c>TemporaryHitPointEffects.GetCapacity</c>): a call with that many
/// arguments reads <c>Owner.Name</c>, and any other use keeps its text and reads the <c>GameServices</c> property.
/// </param>
internal sealed record RemovedConstant(string Name, string Owner, int? Arguments = null)
{
    /// <summary>The owner's simple name, which the rewritten caller writes.</summary>
    public string OwnerName => Owner[(Owner.LastIndexOf('.') + 1)..];

    /// <summary>The owner's namespace, which the rewritten caller imports.</summary>
    public string OwnerNamespace => Owner.LastIndexOf('.') < 0 ? string.Empty : Owner[..Owner.LastIndexOf('.')];

    /// <summary>
    /// True when a use of the name with <paramref name="argumentCount"/> arguments (null for a use that is no call) is this
    /// constant's: always for a constant without <see cref="Arguments"/>, otherwise only a call with that many arguments.
    /// </summary>
    public bool Matches(int? argumentCount) => Arguments == null || Arguments == argumentCount;
}
