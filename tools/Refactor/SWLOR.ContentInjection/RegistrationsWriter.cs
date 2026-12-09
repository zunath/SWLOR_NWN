using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>
/// Writes <c>SWLOR.Game.Server/Composition/ContentRegistrations.cs</c>, which the tool owns: one registration per content singleton,
/// sorted by name, and every <c>Content.Create</c> signature of the server's code (the made type and its value types), which the
/// reload validation checks resolve to exactly one constructor.
/// </summary>
internal static class RegistrationsWriter
{
    private const string RegistrationsNamespace = "SWLOR.Game.Server.Composition";

    public static string Write(IEnumerable<string> singletons, IEnumerable<string> signatures, string eol)
    {
        var text = new StringBuilder();
        text.Append("// Written by tools/Refactor/SWLOR.ContentInjection (Apply-ContentInjection.ps1); do not edit by hand.\n");
        text.Append("using System.Collections.Generic;\n");
        text.Append("using Microsoft.Extensions.DependencyInjection;\n");
        text.Append('\n');
        text.Append("namespace " + RegistrationsNamespace + "\n");
        text.Append("{\n");
        text.Append("    /// <summary>\n");
        text.Append("    /// The content the container knows (MaintainabilityRefactorContentInjection.md): every content singleton (one instance per build,\n");
        text.Append("    /// built like a service), one line each, sorted by name, and every <c>Content.Create</c> signature of the game's code, which the\n");
        text.Append("    /// reload validation checks. Made content is never registered: <see cref=\"ContentFactory\"/> builds it.\n");
        text.Append("    /// </summary>\n");
        text.Append("    internal static class ContentRegistrations\n");
        text.Append("    {\n");
        text.Append("        internal static void Register(IServiceCollection services)\n");
        text.Append("        {\n");
        foreach (var singleton in singletons.Distinct().OrderBy(name => name[(name.LastIndexOf('.') + 1)..], StringComparer.Ordinal).ThenBy(name => name, StringComparer.Ordinal))
            text.Append("            services.AddSingleton<").Append(singleton).Append(">();\n");
        text.Append("        }\n");
        text.Append('\n');
        text.Append("        internal static IEnumerable<ContentSignature> Signatures()\n");
        text.Append("        {\n");
        var lines = signatures.Distinct().OrderBy(line => line, StringComparer.Ordinal).ToList();
        if (lines.Count == 0)
            text.Append("            yield break;\n");
        foreach (var signature in lines)
            text.Append("            yield return new ContentSignature(").Append(signature).Append(");\n");
        text.Append("        }\n");
        text.Append("    }\n");
        text.Append("}\n");
        return eol == "\n" ? text.ToString() : text.ToString().Replace("\n", eol, StringComparison.Ordinal);
    }

    /// <summary>
    /// The members each type of <paramref name="files"/> declares, over all its parts, by <see cref="TypeKey"/>: true for a field or
    /// property typed <c>IContentFactory</c> (the content factory, under any name: <c>Content</c>, or <c>ContentService</c> when the
    /// class already had a member named <c>Content</c>), false for any other member.
    /// </summary>
    public static Dictionary<string, Dictionary<string, bool>> DeclaredMembers(IEnumerable<TreeFile> files)
    {
        var result = new Dictionary<string, Dictionary<string, bool>>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            foreach (var type in file.Root.DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax)
                         .OfType<TypeDeclarationSyntax>())
            {
                var key = TypeKey(type);
                if (!result.TryGetValue(key, out var declared))
                    result[key] = declared = new Dictionary<string, bool>(StringComparer.Ordinal);
                foreach (var member in type.Members)
                {
                    var typed = member switch
                    {
                        PropertyDeclarationSyntax property => property.Type,
                        FieldDeclarationSyntax field => field.Declaration.Type,
                        _ => null
                    };
                    var factory = typed != null && SyntaxHelpers.SimpleName(typed) == ServiceName.ContentType;
                    foreach (var name in SyntaxHelpers.MemberNames(member))
                        declared[name] = factory || declared.GetValueOrDefault(name);
                }
            }
        }

        return result;
    }

    /// <summary>A type by its namespace, the types it is nested in, its name and its arity: <c>A.B.Outer.Inner`1</c>.</summary>
    private static string TypeKey(TypeDeclarationSyntax type)
    {
        var names = type.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Select(declared => declared.Identifier.ValueText + "`" + (declared.TypeParameterList?.Parameters.Count ?? 0)).Reverse();
        return string.Join(".", names.Prepend(SyntaxHelpers.NamespaceOf(type)));
    }

    /// <summary>
    /// True when <paramref name="name"/>, read at <paramref name="site"/>, is the content factory: the nearest enclosing type (only the
    /// innermost one through <c>this.</c>) that declares a member of the name decides; with none, <c>Content</c> (the temporary
    /// <c>GameServices.Content</c>, or a base's) and a service's <c>_content</c> are.
    /// </summary>
    private static bool IsFactory(SyntaxNode site, string name, bool throughThis, IReadOnlyDictionary<string, Dictionary<string, bool>> members)
    {
        foreach (var type in site.Ancestors().OfType<TypeDeclarationSyntax>())
        {
            if (members.TryGetValue(TypeKey(type), out var declared) && declared.TryGetValue(name, out var factory))
                return factory;
            if (throughThis)
                break;
        }

        return name is ServiceName.ContentName or "_content";
    }

    /// <summary>
    /// The arguments of each <c>ContentSignature</c> line for the <c>Create</c> calls on the content factory in <paramref name="file"/>
    /// (a server file, as the run writes it): <c>typeof(Full.Made), typeof(int)</c>. The factory is read under the name its class holds
    /// it by (<see cref="DeclaredMembers"/>), with or without <c>this.</c>. Every invocation of the file is read, however it is spaced
    /// or spelled. A type the tool cannot name in full is refused.
    /// </summary>
    public static IEnumerable<string> Signatures(TreeFile file, ContentAnalysis analysis, IReadOnlyDictionary<string, Dictionary<string, bool>> members,
        Func<TypeDirectory> types, Func<DeclarationIndex> declarations, List<Refusal> refusals)
    {
        foreach (var invocation in file.Root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is not MemberAccessExpressionSyntax { Name: GenericNameSyntax { Identifier.ValueText: "Create" } create } access ||
                invocation.ArgumentList.Arguments.Count != create.TypeArgumentList.Arguments.Count - 1)
            {
                continue;
            }

            var (receiver, throughThis) = access.Expression switch
            {
                IdentifierNameSyntax identifier => (identifier.Identifier.ValueText, false),
                MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax identifier } => (identifier.Identifier.ValueText, true),
                _ => ((string?)null, false)
            };
            if (receiver == null || !IsFactory(invocation, receiver, throughThis, members))
                continue;

            var names = new List<string>();
            foreach (var argument in create.TypeArgumentList.Arguments)
            {
                var full = TypeOfName(argument, invocation, file, analysis, types, declarations);
                if (full == null)
                {
                    refusals.Add(file.Refuse(invocation, $"The tool cannot name {argument} in full to record this Content.Create signature: write its line in ContentRegistrations by hand."));
                    names.Clear();
                    break;
                }

                names.Add("typeof(" + full + ")");
            }

            if (names.Count > 0)
                yield return string.Join(", ", names);
        }
    }

    /// <summary>
    /// <paramref name="type"/>, a type argument written at <paramref name="site"/> in <paramref name="file"/>, as <c>typeof</c> takes it in
    /// full: a predefined type as is, a simple name as made content or as the file sees it, a path as written when it is the full name
    /// of a type the tool knows and binds it in both files (<see cref="TypeDirectory.BindsAsWritten"/>); an array of any rank holds
    /// its element so named. A nullable value type keeps its <c>?</c>, and a nullable reference type drops it (the type is the same,
    /// and <c>typeof</c> refuses the annotation). Null when a name is not known, is a path through an alias or a relative namespace,
    /// holds a generic name (whose type arguments may not be named in full), or is nullable and cannot be told a value or a reference type.
    /// </summary>
    private static string? TypeOfName(TypeSyntax type, SyntaxNode site, TreeFile file, ContentAnalysis analysis, Func<TypeDirectory> types,
        Func<DeclarationIndex> declarations)
    {
        switch (type)
        {
            case PredefinedTypeSyntax predefined:
                return predefined.Keyword.ValueText;
            case IdentifierNameSyntax { Identifier.ValueText: "nint" or "nuint" } native when !TypeDirectory.HasAlias(file, native.Identifier.ValueText) &&
                                                                                           !declarations().MayBindType(site, native.Identifier.ValueText):
                return native.Identifier.ValueText;
            case ArrayTypeSyntax array:
                return TypeOfName(array.ElementType, site, file, analysis, types, declarations) is { } element
                    ? element + string.Concat(array.RankSpecifiers.Select(rank => "[" + new string(',', rank.Rank - 1) + "]"))
                    : null;
            case NullableTypeSyntax nullable:
                if (TypeOfName(nullable.ElementType, site, file, analysis, types, declarations) is not { } held)
                    return null;
                var isValue = nullable.ElementType switch
                {
                    PredefinedTypeSyntax { Keyword.ValueText: "string" or "object" } => false,
                    PredefinedTypeSyntax or IdentifierNameSyntax { Identifier.ValueText: "nint" or "nuint" } => true,
                    ArrayTypeSyntax => false,
                    _ when analysis.ByName.TryGetValue(SyntaxHelpers.SimpleName(nullable.ElementType) ?? string.Empty, out var madeType) &&
                           madeType.FullName == (held.StartsWith("global::", StringComparison.Ordinal) ? held["global::".Length..] : held) => false,
                    _ => types().IsValueType(held)
                };
                return isValue switch
                {
                    true => held + "?",
                    false => held,
                    null => null
                };
            case IdentifierNameSyntax identifier:
            {
                // A simple name binds a using alias, a type parameter or a type nested around the call before any namespace type, so
                // those are refused; a made type nested in another is written bare only where it binds (inside its outer type).
                var simpleName = identifier.Identifier.ValueText;
                if (TypeDirectory.HasAlias(file, simpleName))
                    return null;
                if (analysis.ByName.TryGetValue(simpleName, out var made) && !types().DeclaresTopLevel(made.FullName))
                    return made.FullName;
                if (declarations().MayBindType(site, simpleName))
                    return null;
                var seen = types().FullName(simpleName, file);
                return made == null || seen == made.FullName ? seen : null;
            }
            case QualifiedNameSyntax or AliasQualifiedNameSyntax when !type.DescendantNodesAndSelf().OfType<GenericNameSyntax>().Any():
                // A path is copied as written only when it is the full name of a type the tool knows and binds that type both where
                // it is written and in ContentRegistrations: no using alias, imported type or relative namespace takes its first name.
                var written = type.ToString();
                var path = written.StartsWith("global::", StringComparison.Ordinal) ? written["global::".Length..] : written;
                var known = analysis.ByName.TryGetValue(SyntaxHelpers.SimpleName(type) ?? string.Empty, out var named) && named.FullName == path ||
                            types().IsValueType(path) != null;
                return known && types().BindsAsWritten((NameSyntax)type, file, site, RegistrationsNamespace) ? written : null;
            default:
                return null;
        }
    }
}
