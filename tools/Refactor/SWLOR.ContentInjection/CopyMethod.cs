namespace SWLOR.ContentInjection;

/// <summary>
/// A parameterless virtual method of <paramref name="Owner"/> that copies the object with <c>Activator.CreateInstance(GetType())</c>
/// (<c>StatusEffectBase.Clone</c>): it fails at run time once a derived type takes services, so each made type with services overrides it.
/// </summary>
internal sealed record CopyMethod(string Owner, string Namespace, string Name, string ReturnType, string Access, bool Generic = false);
