namespace SWLOR.ContentInjection;

/// <summary>
/// A parameterless virtual method of <paramref name="Owner"/> that copies the object with <c>Activator.CreateInstance(GetType())</c>
/// (<c>StatusEffectBase.Clone</c>): it fails at run time once a derived type takes services, so each made type with services overrides it.
/// <paramref name="Arity"/> is its number of type parameters: only a method of the same name and arity overrides it.
/// </summary>
internal sealed record CopyMethod(string Owner, string Namespace, string Name, string ReturnType, string Access, int Arity = 0)
{
    public bool Generic => Arity > 0;

    /// <summary>The name and arity (<c>Clone`1</c>) that the overrides and hiders of the index are recorded by.</summary>
    public string Key => DeclarationIndex.MethodKey(Name, Arity);
}
