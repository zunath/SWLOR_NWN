using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>
/// Where the server's types are declared, by simple name, and which namespaces a file sees, so a value type taken from a made type's
/// constructor is written where the creator can name it (<c>Content.Create&lt;X, ItemType&gt;</c> or the full name).
/// </summary>
internal sealed class TypeDirectory
{
    /// <summary>The public, non-generic, top-level types of the base class library assemblies content uses, by simple name: their namespaces.</summary>
    private static readonly Lazy<Dictionary<string, HashSet<string>>> ExternalTypes = new(() =>
    {
        var types = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var assemblies = new[]
        {
            typeof(object).Assembly, typeof(LinkedList<>).Assembly, typeof(Enumerable).Assembly,
            typeof(System.Collections.Concurrent.ConcurrentDictionary<,>).Assembly, typeof(System.Text.Json.JsonSerializer).Assembly
        };
        foreach (var type in assemblies.Distinct().SelectMany(assembly => assembly.GetExportedTypes()))
        {
            if (type.IsNested || type.IsGenericTypeDefinition || type.Namespace == null)
                continue;
            if (!types.TryGetValue(type.Name, out var spaces))
                types[type.Name] = spaces = new HashSet<string>(StringComparer.Ordinal);
            spaces.Add(type.Namespace);
        }

        return types;
    });

    /// <summary>The same types by full name: true for a value type (a struct or an enum).</summary>
    private static readonly Lazy<Dictionary<string, bool>> ExternalKinds = new(() =>
    {
        var kinds = new Dictionary<string, bool>(StringComparer.Ordinal);
        var assemblies = new[]
        {
            typeof(object).Assembly, typeof(LinkedList<>).Assembly, typeof(Enumerable).Assembly,
            typeof(System.Collections.Concurrent.ConcurrentDictionary<,>).Assembly, typeof(System.Text.Json.JsonSerializer).Assembly
        };
        foreach (var type in assemblies.Distinct().SelectMany(assembly => assembly.GetExportedTypes()))
        {
            if (!type.IsNested && !type.IsGenericTypeDefinition && type.FullName != null)
                kinds[type.FullName] = type.IsValueType;
        }

        return kinds;
    });

    private readonly Dictionary<string, HashSet<string>> _namespaces = new(StringComparer.Ordinal);
    private readonly HashSet<string> _nested = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool?> _kinds = new(StringComparer.Ordinal);
    private HashSet<string>? _serverNamespaces;

    public TypeDirectory(IEnumerable<TreeFile> serverFiles)
    {
        foreach (var file in serverFiles)
        {
            foreach (var type in file.Root.DescendantNodes().OfType<MemberDeclarationSyntax>().Where(member => member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax))
            {
                var name = type is BaseTypeDeclarationSyntax declaration ? declaration.Identifier.ValueText : ((DelegateDeclarationSyntax)type).Identifier.ValueText;
                if (type.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax)
                {
                    var space = SyntaxHelpers.NamespaceOf(type);
                    Add(name, space);
                    var full = space.Length == 0 ? name : space + "." + name;
                    var isValue = type is StructDeclarationSyntax or EnumDeclarationSyntax || type.IsKind(SyntaxKind.RecordStructDeclaration);
                    _kinds[full] = _kinds.TryGetValue(full, out var known) && known != isValue ? null : isValue;
                }
                else
                    _nested.Add(name);
            }
        }
    }

    /// <summary>
    /// True when the qualified name <paramref name="name"/>, written at <paramref name="site"/> in <paramref name="file"/>, binds the
    /// path it spells both there and in <paramref name="otherNamespace"/> (a file with no usings of its own the tool writes): it is rooted
    /// at <c>global::</c>, or its first name is no using alias of the file, no type nested anywhere in the server, no server type of a
    /// namespace the file sees, and no namespace or type a namespace enclosing either place declares under that name.
    /// </summary>
    public bool BindsAsWritten(NameSyntax name, TreeFile file, SyntaxNode site, string otherNamespace)
    {
        var leftmost = name;
        while (leftmost is QualifiedNameSyntax qualified)
            leftmost = qualified.Left;
        if (leftmost is AliasQualifiedNameSyntax alias)
            return alias.Alias.Identifier.ValueText == "global";
        if (leftmost is not IdentifierNameSyntax first)
            return false;

        var head = first.Identifier.ValueText;
        if (HasAlias(file, head) || _nested.Contains(head) || _namespaces.TryGetValue(head, out var spaces) && spaces.Any(VisibleNamespaces(file).Contains))
            return false;

        _serverNamespaces ??= _namespaces.Values.SelectMany(declared => declared).ToHashSet(StringComparer.Ordinal);
        foreach (var space in new[] { SyntaxHelpers.NamespaceOf(site), otherNamespace })
        {
            for (var outer = space; outer.Length > 0; outer = outer.Contains('.') ? outer[..outer.LastIndexOf('.')] : string.Empty)
            {
                var relative = outer + "." + head;
                if (_kinds.ContainsKey(relative) || _serverNamespaces.Any(declared => declared == relative || declared.StartsWith(relative + ".", StringComparison.Ordinal)))
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether <paramref name="fullName"/> (with or without <c>global::</c>) is a value type: true for a struct or an enum, false for a
    /// class, interface, record class or delegate, null when no server or framework type has that full name.
    /// </summary>
    public bool? IsValueType(string fullName)
    {
        var name = fullName.StartsWith("global::", StringComparison.Ordinal) ? fullName["global::".Length..] : fullName;
        if (_kinds.TryGetValue(name, out var server))
            return server;
        return ExternalKinds.Value.TryGetValue(name, out var external) ? external : null;
    }

    /// <summary>True when the server declares a type named <paramref name="name"/> other than the top-level one in <paramref name="space"/>: in another namespace, or nested in a type.</summary>
    public bool DeclaresOther(string name, string space) =>
        _nested.Contains(name) || _namespaces.TryGetValue(name, out var spaces) && spaces.Any(declared => declared != space);

    /// <summary>True when the server declares a type nested in another type named <paramref name="name"/>.</summary>
    public bool DeclaresNested(string name) => _nested.Contains(name);

    /// <summary>True when <paramref name="fullName"/> (<c>Vendor.Payload</c>) is the full name of a top-level type the server declares.</summary>
    public bool DeclaresTopLevel(string fullName)
    {
        var dot = fullName.LastIndexOf('.');
        return dot > 0 && _namespaces.TryGetValue(fullName[(dot + 1)..], out var spaces) && spaces.Contains(fullName[..dot]);
    }

    /// <summary>
    /// Where what a type of <paramref name="file"/> sees stops being one set for the whole file, or null when it is one: the tool reads
    /// a file's usings and namespaces as one set (<see cref="VisibleNamespaces"/>), which holds only when its namespace declarations nest
    /// in one chain and every top-level type is declared in the innermost one. A second sibling namespace body, or a type declared
    /// outside the innermost body, sees other usings.
    /// </summary>
    public static SyntaxNode? ScopeBreak(TreeFile file)
    {
        var spaces = file.Root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().ToList();
        for (var index = 1; index < spaces.Count; index++)
        {
            if (spaces[index].Parent != spaces[index - 1])
                return spaces[index];
        }

        SyntaxNode innermost = spaces.Count > 0 ? spaces[^1] : file.Root;
        return file.Root.DescendantNodes().OfType<MemberDeclarationSyntax>()
            .FirstOrDefault(member => member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax &&
                                      member.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax && member.Parent != innermost);
    }

    /// <summary>The namespaces <paramref name="file"/> sees: its usings and the namespaces it is declared in, with their parents.</summary>
    public static HashSet<string> VisibleNamespaces(TreeFile file)
    {
        var visible = new HashSet<string>(StringComparer.Ordinal);
        foreach (var directive in file.Root.DescendantNodes().OfType<UsingDirectiveSyntax>())
        {
            if (directive.Alias == null && directive.StaticKeyword.ValueText.Length == 0 && directive.Name != null)
                visible.Add(directive.Name.ToString());
        }

        foreach (var space in file.Root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>())
        {
            var outer = SyntaxHelpers.NamespaceOf(space);
            var name = outer.Length == 0 ? space.Name.ToString() : outer + "." + space.Name;
            for (; name.Length > 0; name = name.Contains('.') ? name[..name.LastIndexOf('.')] : string.Empty)
                visible.Add(name);
        }

        return visible;
    }

    /// <summary>
    /// <paramref name="typeText"/>, a type written in <paramref name="declaringFile"/>, as <paramref name="creator"/> must write it: as is
    /// for a predefined type, a <c>global::</c> name or a name the creator sees, else with the namespace the declaring file resolves it to.
    /// An array of any rank or a nullable type qualifies the type it holds.
    /// </summary>
    /// <returns>
    /// Null when the type cannot be told apart from another of its name, or is written in a form the tool does not resolve (a name
    /// qualified by a namespace other than <c>global::</c>, which may bind relative to where it is written; a tuple; a pointer).
    /// </returns>
    public string? Qualify(string typeText, TreeFile declaringFile, TreeFile creator) => Qualify(SyntaxFactory.ParseTypeName(typeText), declaringFile, creator);

    private string? Qualify(TypeSyntax type, TreeFile declaringFile, TreeFile creator)
    {
        switch (type)
        {
            case PredefinedTypeSyntax predefined:
                return predefined.ToString();
            case NullableTypeSyntax nullable:
                return Qualify(nullable.ElementType, declaringFile, creator) is { } element ? element + "?" : null;
            case ArrayTypeSyntax array:
                return Qualify(array.ElementType, declaringFile, creator) is { } item ? item + string.Concat(array.RankSpecifiers.Select(rank => rank.ToString())) : null;
            case NameSyntax name when IsGlobalPath(name):
                return name.ToString();
            case IdentifierNameSyntax identifier:
                return QualifyName(identifier.Identifier.ValueText, declaringFile, creator);
            default:
                return null;
        }
    }

    // A name rooted at global:: of plain identifiers only binds the same way wherever it is written.
    private static bool IsGlobalPath(NameSyntax name) => name switch
    {
        QualifiedNameSyntax qualified => qualified.Right is IdentifierNameSyntax && IsGlobalPath(qualified.Left),
        AliasQualifiedNameSyntax alias => alias.Alias.Identifier.ValueText == "global" && alias.Name is IdentifierNameSyntax,
        _ => false,
    };

    private string? QualifyName(string simple, TreeFile declaringFile, TreeFile creator)
    {
        // A using alias with this name stands for another type in either file; the tool does not resolve it. Nor does it read what one
        // namespace body of a file sees apart from another.
        if (HasAlias(declaringFile, simple) || HasAlias(creator, simple) || ScopeBreak(declaringFile) != null || ScopeBreak(creator) != null)
            return null;

        // A server type and a framework type of one name: which one the creator's namespace binds is not resolved here.
        if (_namespaces.ContainsKey(simple) && ExternalTypes.Value.ContainsKey(simple))
            return null;

        var full = FullName(simple, declaringFile);
        if (full == null)
        {
            // A type of a library the server references (SWLOR.NWN.API's enums): the declaring file sees it through a using of a
            // namespace the server does not declare, so it resolves the same in a creator that sees every such namespace too.
            return !_namespaces.ContainsKey(simple) && SeesForeignNamespaces(declaringFile, creator) ? simple : null;
        }

        // The simple name serves where the creator binds it to the same type: it sees the namespace, and no other it sees declares the name.
        var space = full[..Math.Max(0, full.LastIndexOf('.'))];
        return space.Length == 0 || VisibleNamespaces(creator).Contains(space) && FullName(simple, creator) == full ? simple : space + "." + simple;
    }

    public static bool HasAlias(TreeFile file, string name) => SyntaxHelpers.HasAnyAlias(file.Root, name);

    /// <summary>
    /// The full name of the simple type <paramref name="name"/> as <paramref name="file"/> sees it, or null when it is unknown or ambiguous.
    /// A name the server does not declare is looked up among the public types of the base class library the server builds against
    /// (<c>TimeProvider</c> is <c>System.TimeProvider</c>), and must name exactly one there.
    /// </summary>
    public string? FullName(string name, TreeFile file)
    {
        if (!_namespaces.TryGetValue(name, out var spaces))
        {
            // A using of a namespace the tool knows nothing about may declare the same name (using Custom; Stream), so the name is ambiguous.
            _serverNamespaces ??= _namespaces.Values.SelectMany(declared => declared).ToHashSet(StringComparer.Ordinal);
            var unknown = file.Root.DescendantNodes().OfType<UsingDirectiveSyntax>()
                .Where(directive => directive.Alias == null && directive.StaticKeyword.ValueText.Length == 0 && directive.Name != null)
                .Select(directive => directive.Name!.ToString())
                .Any(space => !_serverNamespaces.Contains(space) && space != "System" && !space.StartsWith("System.", StringComparison.Ordinal) &&
                              space != "Microsoft" && !space.StartsWith("Microsoft.", StringComparison.Ordinal) && !space.StartsWith("SWLOR.", StringComparison.Ordinal));
            return !unknown && ExternalTypes.Value.TryGetValue(name, out var external) && external.Count == 1 ? external.Single() + "." + name : null;
        }

        var visible = VisibleNamespaces(file);
        var seen = spaces.Where(visible.Contains).ToArray();
        if (seen.Length == 1)
            return seen[0] + "." + name;
        return seen.Length == 0 && spaces.Count == 1 ? spaces.Single() + "." + name : null;
    }

    /// <summary>True when <paramref name="creator"/> sees every namespace <paramref name="declaringFile"/> imports that no server type is declared in.</summary>
    private bool SeesForeignNamespaces(TreeFile declaringFile, TreeFile creator)
    {
        _serverNamespaces ??= _namespaces.Values.SelectMany(spaces => spaces).ToHashSet(StringComparer.Ordinal);
        var visible = VisibleNamespaces(creator);
        return declaringFile.Root.DescendantNodes().OfType<UsingDirectiveSyntax>()
            .Where(directive => directive.Alias == null && directive.StaticKeyword.ValueText.Length == 0 && directive.Name != null)
            .Select(directive => directive.Name!.ToString())
            .Where(space => !_serverNamespaces.Contains(space))
            .All(visible.Contains);
    }

    private void Add(string name, string space)
    {
        if (!_namespaces.TryGetValue(name, out var spaces))
            _namespaces[name] = spaces = new HashSet<string>(StringComparer.Ordinal);
        spaces.Add(space);
    }
}
