using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>Syntax questions the analysis and the rewriters share. Syntax only: the tool runs on trees that need not compile.</summary>
internal static class SyntaxHelpers
{
    public const string AccessorClass = "GameServices";

    private static readonly HashSet<string> Predefined = new(StringComparer.Ordinal)
    {
        "bool", "byte", "sbyte", "char", "decimal", "double", "float", "int", "uint", "long", "ulong", "short", "ushort", "object", "string", "nint", "nuint"
    };

    /// <summary>
    /// The global using aliases of the project of each file the tree loaded (<see cref="SourceTree.Load"/>): those written in any of its
    /// files and the <c>Using</c> items with an <c>Alias</c> in its build files. C# reads them in every file's compilation unit.
    /// </summary>
    public static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SyntaxTree, IReadOnlyList<UsingDirectiveSyntax>> ProjectAliases = new();

    /// <summary>The using alias named <paramref name="name"/> of the compilation unit <paramref name="unit"/>: its own, else a global one of its project.</summary>
    private static UsingDirectiveSyntax? UnitAlias(CompilationUnitSyntax unit, string name) =>
        unit.Usings.FirstOrDefault(directive => directive.Alias?.Name.Identifier.ValueText == name) ??
        (ProjectAliases.TryGetValue(unit.SyntaxTree, out var aliases) ? aliases.FirstOrDefault(directive => directive.Alias?.Name.Identifier.ValueText == name) : null);

    /// <summary>True when a using alias named <paramref name="name"/> reaches some part of <paramref name="root"/>: one the file declares, or a global one of its project.</summary>
    public static bool HasAnyAlias(SyntaxNode root, string name) =>
        root.DescendantNodes().OfType<UsingDirectiveSyntax>().Any(directive => directive.Alias?.Name.Identifier.ValueText == name) ||
        ProjectAliases.TryGetValue(root.SyntaxTree, out var aliases) && aliases.Any(directive => directive.Alias?.Name.Identifier.ValueText == name);

    /// <summary>True for <c>GetType()</c>, <c>this.GetType()</c> or <c>base.GetType()</c>: the runtime type of the object the code runs on.</summary>
    public static bool IsOwnGetType(ExpressionSyntax? expression) => expression is InvocationExpressionSyntax
    {
        ArgumentList.Arguments.Count: 0,
        Expression: IdentifierNameSyntax { Identifier.ValueText: "GetType" } or
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax or BaseExpressionSyntax, Name: IdentifierNameSyntax { Identifier.ValueText: "GetType" } }
    };

    /// <summary>A class declared directly in a namespace or the file, not nested in another type.</summary>
    public static bool IsTopLevel(ClassDeclarationSyntax syntax) => syntax.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax;

    /// <summary>The namespace a type is declared in.</summary>
    public static string NamespaceOf(SyntaxNode node)
    {
        var parts = node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Select(space => space.Name.ToString()).Reverse();
        return string.Join(".", parts);
    }

    /// <summary>The rightmost identifier of a type name (<c>Feature.X</c> and <c>X</c> are <c>X</c>), or null for any other type.</summary>
    public static string? SimpleName(TypeSyntax type) => type switch
    {
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        QualifiedNameSyntax qualified => SimpleName(qualified.Right),
        AliasQualifiedNameSyntax alias => SimpleName(alias.Name),
        _ => null
    };

    /// <summary>The name of the class a base list entry names, with or without type arguments (<c>Base&lt;T&gt;</c> is <c>Base</c>).</summary>
    public static string? BaseClassName(TypeSyntax type) => type switch
    {
        GenericNameSyntax generic => generic.Identifier.ValueText,
        QualifiedNameSyntax qualified => BaseClassName(qualified.Right),
        AliasQualifiedNameSyntax alias => BaseClassName(alias.Name),
        _ => SimpleName(type)
    };

    /// <summary>
    /// True when a using alias of the file or an enclosing namespace declares the identifier's name (<c>using Slicing = ...;</c>): the
    /// alias wins over a <c>GameServices</c> member of the name, so the identifier is not a service lookup.
    /// </summary>
    public static bool IsAliased(IdentifierNameSyntax identifier) => AliasDirective(identifier, identifier.Identifier.ValueText, gameServicesBinds: true) != null;

    /// <summary>
    /// The framework <c>GameServices</c>: the bare name (unless a using alias of that name binds another type), a using alias of it
    /// (<c>using Services = SWLOR.Game.Server.Composition.GameServices;</c>), or qualified by <c>SWLOR.Game.Server.Composition</c>, a
    /// trailing part of it (<c>Composition.GameServices</c>), <c>global::</c>, or a using alias of one of those namespaces
    /// (<c>Comp.GameServices</c> or <c>Comp::GameServices</c> with <c>using Comp = SWLOR.Game.Server.Composition;</c>). The leftmost
    /// name is read where it is written (<see cref="LeftmostBinding"/>). Another receiver named GameServices (<c>Vendor.GameServices</c>) is not it.
    /// </summary>
    public static bool IsAccessor(ExpressionSyntax expression) => expression switch
    {
        IdentifierNameSyntax identifier => LeftmostBinding(identifier, identifier.Identifier.ValueText) is { } bound
            ? NamesAccessor(bound)
            : identifier.Identifier.ValueText == AccessorClass,
        MemberAccessExpressionSyntax or AliasQualifiedNameSyntax or QualifiedNameSyntax => NamesAccessor(Resolved(expression)),
        _ => false
    };

    /// <summary>
    /// The leftmost simple name of a dotted receiver (<c>Services</c>, <c>Comp</c> in <c>Comp.GameServices</c>, <c>SWLOR</c> in
    /// <c>SWLOR.Game.Server.Composition.GameServices</c>): a value of that name in scope binds it before any type, namespace or alias. Null
    /// when the receiver starts with <c>X::</c>, whose left is only ever an alias.
    /// </summary>
    public static IdentifierNameSyntax? LeadingName(ExpressionSyntax receiver) => receiver switch
    {
        IdentifierNameSyntax identifier => identifier,
        MemberAccessExpressionSyntax access => LeadingName(access.Expression),
        QualifiedNameSyntax qualified => LeadingName(qualified.Left),
        _ => null
    };

    private const string AccessorNamespace = "SWLOR.Game.Server.Composition";
    private const string AccessorFullName = AccessorNamespace + "." + AccessorClass;

    /// <summary>True when a dotted name, its leftmost name resolved, names the framework <c>GameServices</c>.</summary>
    private static bool NamesAccessor(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot > 0 && name[(dot + 1)..] == AccessorClass && IsAccessorNamespace(name[..dot]);
    }

    /// <summary>
    /// The text of a dotted name with its leftmost name resolved where it is written: <c>Comp.GameServices</c> and
    /// <c>Comp::GameServices</c> are <c>SWLOR.Game.Server.Composition.GameServices</c> with <c>using Comp = SWLOR.Game.Server.Composition;</c>.
    /// The left of <c>::</c> is only ever an alias; an extern alias stays as written, so it names no namespace the tool knows.
    /// </summary>
    private static string Resolved(ExpressionSyntax expression) => expression switch
    {
        IdentifierNameSyntax identifier => LeftmostBinding(identifier, identifier.Identifier.ValueText) ?? identifier.Identifier.ValueText,
        AliasQualifiedNameSyntax qualified when qualified.Alias.Identifier.ValueText != "global" =>
            (AliasDirective(qualified, qualified.Alias.Identifier.ValueText)?.NamespaceOrType.ToString() ?? qualified.Alias.Identifier.ValueText + "::") + "." + qualified.Name.Identifier.ValueText,
        MemberAccessExpressionSyntax access => Resolved(access.Expression) + "." + access.Name.Identifier.ValueText,
        QualifiedNameSyntax qualified => Resolved(qualified.Left) + "." + qualified.Right.Identifier.ValueText,
        _ => expression.ToString()
    };

    /// <summary>
    /// What the leftmost name <paramref name="name"/> of a dotted name binds to at <paramref name="site"/>, as C# looks it up: one namespace
    /// level at a time from the innermost, a namespace member of the level first, then the using aliases of a declaration of that level.
    /// The only namespace members the syntax knows are those on the path to the framework <c>GameServices</c> (<c>Composition</c> inside
    /// namespace <c>SWLOR.Game.Server</c> or deeper), which give their full name; an alias gives its target as written. Null when
    /// neither binds the name.
    /// </summary>
    private static string? LeftmostBinding(SyntaxNode site, string name)
    {
        foreach (var node in site.Ancestors())
        {
            switch (node)
            {
                case BaseNamespaceDeclarationSyntax space:
                    var outer = NamespaceOf(space);
                    var level = outer.Length == 0 ? space.Name.ToString() : outer + "." + space.Name;
                    if (AccessorPath(level, name) is { } member)
                        return member;
                    if (space.Usings.FirstOrDefault(directive => directive.Alias?.Name.Identifier.ValueText == name) is { } alias)
                        return alias.NamespaceOrType.ToString();

                    // A dotted declaration (namespace A.B.C) is a level for each part; only the innermost holds its usings.
                    for (var dot = level.LastIndexOf('.'); dot > outer.Length; dot = level.LastIndexOf('.'))
                    {
                        level = level[..dot];
                        if (AccessorPath(level, name) is { } enclosing)
                            return enclosing;
                    }

                    break;
                case CompilationUnitSyntax unit:
                    if (AccessorPath(string.Empty, name) is { } root)
                        return root;
                    return UnitAlias(unit, name)?.NamespaceOrType.ToString();
            }
        }

        return null;
    }

    /// <summary>The full name of <paramref name="name"/> as a member of the namespace <paramref name="level"/> when it is on the path to the framework <c>GameServices</c>, else null.</summary>
    private static string? AccessorPath(string level, string name)
    {
        var candidate = level.Length == 0 ? name : level + "." + name;
        return candidate == AccessorFullName || AccessorFullName.StartsWith(candidate + ".", StringComparison.Ordinal) ? candidate : null;
    }

    private static bool IsAccessorNamespace(string text) =>
        text == AccessorNamespace || text == "global::" + AccessorNamespace || AccessorNamespace.EndsWith("." + text, StringComparison.Ordinal);

    /// <summary>True when <paramref name="expression"/> is the target of a call.</summary>
    public static bool IsInvoked(ExpressionSyntax expression) => expression.Parent is InvocationExpressionSyntax invocation && invocation.Expression == expression;

    /// <summary>True when <paramref name="identifier"/> is the left side of <c>X.Y</c> or <c>X?.Y</c>.</summary>
    public static bool IsReceiver(IdentifierNameSyntax identifier) =>
        identifier.Parent is MemberAccessExpressionSyntax access && access.Expression == identifier ||
        identifier.Parent is ConditionalAccessExpressionSyntax conditional && conditional.Expression == identifier;

    public static bool InsideNameof(SyntaxNode node) =>
        node.Ancestors().OfType<InvocationExpressionSyntax>().Any(invocation => invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" });

    /// <summary>Names a member declares for itself: parameters, locals, pattern and loop variables, lambda and query parameters.</summary>
    public static HashSet<string> DeclaredLocals(SyntaxNode member)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in member.DescendantNodesAndSelf())
        {
            switch (node)
            {
                case ParameterSyntax parameter:
                    names.Add(parameter.Identifier.ValueText);
                    break;
                case VariableDeclaratorSyntax variable when variable.Parent?.Parent is not FieldDeclarationSyntax and not EventFieldDeclarationSyntax:
                    names.Add(variable.Identifier.ValueText);
                    break;
                case SingleVariableDesignationSyntax designation:
                    names.Add(designation.Identifier.ValueText);
                    break;
                case ForEachStatementSyntax loop:
                    names.Add(loop.Identifier.ValueText);
                    break;
                case CatchDeclarationSyntax { Identifier.ValueText.Length: > 0 } caught:
                    names.Add(caught.Identifier.ValueText);
                    break;
                case FromClauseSyntax from:
                    names.Add(from.Identifier.ValueText);
                    break;
                case LetClauseSyntax let:
                    names.Add(let.Identifier.ValueText);
                    break;
                case JoinClauseSyntax join:
                    names.Add(join.Identifier.ValueText);
                    break;
                case QueryContinuationSyntax continuation:
                    names.Add(continuation.Identifier.ValueText);
                    break;
                case LocalFunctionStatementSyntax function:
                    names.Add(function.Identifier.ValueText);
                    break;
                case TypeParameterSyntax typeParameter:
                    names.Add(typeParameter.Identifier.ValueText);
                    break;
            }
        }

        return names;
    }

    /// <summary>
    /// Whether a local of <paramref name="member"/> (one <see cref="DeclaredLocals"/> reads) named <paramref name="name"/> is in scope at
    /// <paramref name="site"/>: true when one is, false when none is, null when the tool cannot tell. A local of a declaration statement or
    /// a local function is in scope in its whole block (a switch's sections share one); a parameter in its method, local function or
    /// lambda; a type parameter in what declares it; a for, using, fixed or foreach variable in its statement; a catch variable in its
    /// clause. A pattern, out or deconstruction variable or a query variable is in scope in a part of its block the tool does not narrow
    /// down, so only a site outside that block is sure.
    /// </summary>
    public static bool? LocalInScope(SyntaxNode member, SyntaxNode site, string name)
    {
        var unsure = false;
        foreach (var node in member.DescendantNodesAndSelf())
        {
            var (declared, scope, exact) = node switch
            {
                ParameterSyntax parameter => (parameter.Identifier.ValueText, parameter.Parent is BaseParameterListSyntax list ? list.Parent : parameter.Parent, true),
                VariableDeclaratorSyntax { Parent.Parent: LocalDeclarationStatementSyntax } local => (local.Identifier.ValueText, StatementList(local), true),
                VariableDeclaratorSyntax { Parent.Parent: ForStatementSyntax or UsingStatementSyntax or FixedStatementSyntax } variable => (variable.Identifier.ValueText, variable.Parent!.Parent, true),
                VariableDeclaratorSyntax variable when variable.Parent?.Parent is not FieldDeclarationSyntax and not EventFieldDeclarationSyntax => (variable.Identifier.ValueText, StatementList(variable), false),
                SingleVariableDesignationSyntax designation => (designation.Identifier.ValueText, StatementList(designation), false),
                ForEachStatementSyntax loop => (loop.Identifier.ValueText, (SyntaxNode?)loop, true),
                CatchDeclarationSyntax caught => (caught.Identifier.ValueText, caught.Parent, true),
                FromClauseSyntax from => (from.Identifier.ValueText, StatementList(from), false),
                LetClauseSyntax let => (let.Identifier.ValueText, StatementList(let), false),
                JoinClauseSyntax join => (join.Identifier.ValueText, StatementList(join), false),
                QueryContinuationSyntax continuation => (continuation.Identifier.ValueText, StatementList(continuation), false),
                LocalFunctionStatementSyntax function => (function.Identifier.ValueText, StatementList(function), true),
                TypeParameterSyntax typeParameter => (typeParameter.Identifier.ValueText, typeParameter.Parent?.Parent, true),
                _ => ((string?)null, (SyntaxNode?)null, false)
            };
            if (declared != name || scope == null || !site.AncestorsAndSelf().Contains(scope))
                continue;
            if (exact)
                return true;
            unsure = true;
        }

        return unsure ? null : false;
    }

    /// <summary>The block (or switch, lambda, expression body or member) whose statements a declaration inside <paramref name="node"/> belongs to.</summary>
    private static SyntaxNode? StatementList(SyntaxNode node) =>
        node.Ancestors().FirstOrDefault(ancestor => ancestor is BlockSyntax or SwitchStatementSyntax or AnonymousFunctionExpressionSyntax or ArrowExpressionClauseSyntax or
            AccessorDeclarationSyntax or MemberDeclarationSyntax or GlobalStatementSyntax);

    /// <summary>The names a member declares on its class.</summary>
    public static IEnumerable<string> MemberNames(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax method => new[] { method.Identifier.ValueText },
        PropertyDeclarationSyntax property => new[] { property.Identifier.ValueText },
        FieldDeclarationSyntax field => field.Declaration.Variables.Select(variable => variable.Identifier.ValueText),
        EventFieldDeclarationSyntax field => field.Declaration.Variables.Select(variable => variable.Identifier.ValueText),
        EventDeclarationSyntax e => new[] { e.Identifier.ValueText },
        BaseTypeDeclarationSyntax type => new[] { type.Identifier.ValueText },
        DelegateDeclarationSyntax d => new[] { d.Identifier.ValueText },
        _ => Array.Empty<string>()
    };

    public static bool IsStatic(MemberDeclarationSyntax member) =>
        member.Modifiers.Any(SyntaxKind.StaticKeyword) || member.Modifiers.Any(SyntaxKind.ConstKeyword);

    /// <summary>The parameter name for a property: <c>Stat</c> is <c>stat</c>, <c>AI</c> is <c>ai</c>, <c>DMPresence</c> is <c>dmPresence</c>.</summary>
    public static string ParameterName(string property)
    {
        var upper = 0;
        while (upper < property.Length && char.IsUpper(property[upper]))
            upper++;

        string name;
        if (upper == 0)
            name = property;
        else if (upper == property.Length)
            name = property.ToLowerInvariant();
        else if (upper == 1)
            name = char.ToLowerInvariant(property[0]) + property[1..];
        else
            name = property[..(upper - 1)].ToLowerInvariant() + property[(upper - 1)..];

        return Microsoft.CodeAnalysis.CSharp.SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;
    }

    /// <summary>
    /// <c>Activator</c> (unless a using alias of that name binds another type), <c>System.Activator</c> (unless a using alias named
    /// <c>System</c> binds another namespace), <c>global::System.Activator</c>, or <c>Sys.Activator</c> where <c>Sys</c> is a using alias
    /// of <c>System</c>. The runner refuses a tree that declares a type named Activator itself, so a bare name binds the framework type.
    /// </summary>
    public static bool IsActivatorType(ExpressionSyntax expression) =>
        expression is IdentifierNameSyntax { Identifier.ValueText: "Activator" } identifier &&
        (AliasDirective(identifier, "Activator") == null || IsActivatorAlias(identifier, "Activator")) ||
        expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Activator" } access &&
        (access.Expression.ToString() == "global::System" ||
         access.Expression is IdentifierNameSyntax name && (AliasDirective(name, name.Identifier.ValueText) is { } alias ? NamesSystem(alias) : name.Identifier.ValueText == "System"));

    /// <summary>
    /// The names of <paramref name="type"/> that lookup binds where it is written: a simple or generic name, the first name of a qualified
    /// one, and the same inside its type arguments and element types (<c>Domain.Cell[]</c> gives <c>Domain</c>, <c>List&lt;Cell&gt;</c>
    /// gives <c>List</c> and <c>Cell</c>). A name after <c>global::</c> binds nothing but the global namespace.
    /// </summary>
    public static IEnumerable<string> LeadingNames(TypeSyntax type)
    {
        switch (type)
        {
            case IdentifierNameSyntax identifier:
                yield return identifier.Identifier.ValueText;
                break;
            case GenericNameSyntax generic:
                yield return generic.Identifier.ValueText;
                foreach (var name in generic.TypeArgumentList.Arguments.SelectMany(LeadingNames))
                    yield return name;
                break;
            case QualifiedNameSyntax qualified:
                foreach (var name in LeadingNames(qualified.Left))
                    yield return name;
                if (qualified.Right is GenericNameSyntax right)
                {
                    foreach (var name in right.TypeArgumentList.Arguments.SelectMany(LeadingNames))
                        yield return name;
                }

                break;
            case AliasQualifiedNameSyntax { Name: GenericNameSyntax rooted }:
                foreach (var name in rooted.TypeArgumentList.Arguments.SelectMany(LeadingNames))
                    yield return name;
                break;
            case NullableTypeSyntax nullable:
                foreach (var name in LeadingNames(nullable.ElementType))
                    yield return name;
                break;
            case ArrayTypeSyntax array:
                foreach (var name in LeadingNames(array.ElementType))
                    yield return name;
                break;
            case PointerTypeSyntax pointer:
                foreach (var name in LeadingNames(pointer.ElementType))
                    yield return name;
                break;
            case TupleTypeSyntax tuple:
                foreach (var name in tuple.Elements.SelectMany(element => LeadingNames(element.Type)))
                    yield return name;
                break;
        }
    }

    /// <summary>
    /// The first name of an Activator receiver, which a local, parameter or member of that name would bind as a value before the type:
    /// <c>Activator</c> or a using alias for a bare name, <c>System</c> (or an alias of it) in <c>System.Activator</c>; null for a receiver
    /// rooted at <c>global::</c>, which no value binds.
    /// </summary>
    public static string? ActivatorLeadingName(ExpressionSyntax receiver) => receiver switch
    {
        IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
        MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax first } => first.Identifier.ValueText,
        _ => null
    };

    /// <summary>
    /// True when the using alias <paramref name="directive"/> stands for the framework <c>System</c> namespace: <c>global::System</c>, or
    /// <c>System</c> where no alias of that name binds further out (the aliases of its own body do not reach it).
    /// </summary>
    private static bool NamesSystem(UsingDirectiveSyntax directive) =>
        directive.NamespaceOrType.ToString() == "global::System" ||
        directive.NamespaceOrType.ToString() == "System" && SystemUnaliased(directive);

    /// <summary>True when the name <c>System</c> in the target of <paramref name="directive"/> binds the framework namespace.</summary>
    private static bool SystemUnaliased(UsingDirectiveSyntax directive) =>
        directive.Parent == null || AliasDirective(directive.Parent, "System") is not { } outer || NamesSystem(outer);

    /// <summary>
    /// The using alias named <paramref name="name"/> that binds where <paramref name="site"/> is. Lookup goes outward one namespace body
    /// at a time, then the file: at each, an alias of the name binds first. With <paramref name="gameServicesBinds"/> (the name is a
    /// <c>GameServices</c> member), a <c>using static GameServices</c> of a body binds the name there, before any alias further out.
    /// An alias of a sibling namespace never reaches the site. The file's level holds the global aliases of its project too. Null when
    /// no alias binds.
    /// </summary>
    public static UsingDirectiveSyntax? AliasDirective(SyntaxNode site, string name, bool gameServicesBinds = false)
    {
        foreach (var node in site.Ancestors())
        {
            var usings = node switch
            {
                BaseNamespaceDeclarationSyntax space => space.Usings,
                CompilationUnitSyntax unit => unit.Usings,
                _ => default
            };
            if ((node is CompilationUnitSyntax file ? UnitAlias(file, name) : usings.FirstOrDefault(directive => directive.Alias?.Name.Identifier.ValueText == name)) is { } directive)
                return directive;
            if (gameServicesBinds && usings.Any(directive => directive.StaticKeyword.ValueText.Length > 0 && SimpleName(directive.NamespaceOrType) == AccessorClass))
                return null;
        }

        return null;
    }

    /// <summary>The global <c>using static</c> directives of each file's project: in any of its files, or as a static Using item of its build files.</summary>
    public static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SyntaxTree, IReadOnlyList<UsingDirectiveSyntax>> ProjectStaticUsings = new();

    /// <summary>
    /// True when a <c>using static</c> of the framework Activator type reaches <paramref name="site"/>, so a bare <c>CreateInstance</c>
    /// there may call it: one of its file or an enclosing namespace body, or a global one of its project. The type is
    /// <c>global::System.Activator</c>, or <c>System.Activator</c> where no alias named <c>System</c> binds further out.
    /// </summary>
    public static bool ImportsActivator(SyntaxNode site)
    {
        foreach (var node in site.Ancestors())
        {
            var usings = node switch
            {
                BaseNamespaceDeclarationSyntax space => space.Usings,
                CompilationUnitSyntax unit => unit.Usings,
                _ => default
            };
            if (usings.Any(IsActivatorImport))
                return true;
        }

        return ProjectStaticUsings.TryGetValue(site.SyntaxTree, out var statics) && statics.Any(IsActivatorImport);
    }

    private static bool IsActivatorImport(UsingDirectiveSyntax directive) =>
        directive.StaticKeyword.ValueText.Length > 0 &&
        (directive.NamespaceOrType.ToString() == "global::System.Activator" || directive.NamespaceOrType.ToString() == "System.Activator" && SystemUnaliased(directive));

    /// <summary>
    /// The <c>CreateInstance</c> name of a call of the framework Activator type, else null, with how the call reaches the type: null
    /// through its name (<c>Activator.CreateInstance</c>, <see cref="IsActivatorType"/>), the alias through a using alias of it
    /// (<c>the using alias A</c>, <see cref="IsActivatorAlias"/>), or <c>using static System.Activator</c> for a bare call
    /// (<see cref="ImportsActivator"/>; a member of the class named <c>CreateInstance</c> would bind first, which the tool does not check).
    /// </summary>
    public static SimpleNameSyntax? ActivatorCreateInstance(InvocationExpressionSyntax invocation, out string? through)
    {
        through = null;
        switch (invocation.Expression)
        {
            case MemberAccessExpressionSyntax { Name: { Identifier.ValueText: "CreateInstance" } name, Expression: IdentifierNameSyntax receiver } when IsActivatorAlias(receiver, receiver.Identifier.ValueText):
                through = $"the using alias {receiver.Identifier.ValueText}";
                return name;
            case MemberAccessExpressionSyntax { Name: { Identifier.ValueText: "CreateInstance" } name } access when IsActivatorType(access.Expression):
                return name;
            case SimpleNameSyntax { Identifier.ValueText: "CreateInstance" } bare when ImportsActivator(bare):
                through = "using static System.Activator";
                return bare;
            default:
                return null;
        }
    }

    /// <summary>
    /// True when the using alias <paramref name="name"/> that binds at <paramref name="site"/> names the framework Activator type
    /// (<c>using A = System.Activator;</c> where no alias named <c>System</c> binds further out, or with <c>global::</c>); an alias of another
    /// type named Activator (<c>Vendor.Activator</c>) is not it.
    /// </summary>
    public static bool IsActivatorAlias(SyntaxNode site, string name) =>
        AliasDirective(site, name) is { } directive &&
        (directive.NamespaceOrType.ToString() == "global::System.Activator" || directive.NamespaceOrType.ToString() == "System.Activator" && SystemUnaliased(directive));

    /// <summary>The name of the type the using alias <paramref name="name"/> that binds at <paramref name="site"/> stands for (<c>using P = Feature.Payload;</c> gives <c>Payload</c>), or null when no alias of the name binds there.</summary>
    public static string? AliasTarget(SyntaxNode site, string name) =>
        AliasDirective(site, name) is { } directive ? BaseClassName(directive.NamespaceOrType) : null;

    /// <summary>True for a type the creator can always name (<c>int</c>, <c>string?</c>, <c>uint[]</c>).</summary>
    public static bool IsPredefined(string type) => Predefined.Contains(type.TrimEnd('?', '[', ']'));

    /// <summary>The leading whitespace of the line that holds <paramref name="position"/>.</summary>
    public static string IndentAt(string text, int position)
    {
        var start = LineStart(text, position);
        var end = start;
        while (end < text.Length && (text[end] == ' ' || text[end] == '\t'))
            end++;
        return text[start..end];
    }

    public static int LineStart(string text, int position)
    {
        var start = position;
        while (start > 0 && text[start - 1] != '\n')
            start--;
        return start;
    }

    /// <summary>The position just after the end of the line that holds <paramref name="position"/>.</summary>
    public static int NextLineStart(string text, int position)
    {
        var end = text.IndexOf('\n', position);
        return end < 0 ? text.Length : end + 1;
    }
}
