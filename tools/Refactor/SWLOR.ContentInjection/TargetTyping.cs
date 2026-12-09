using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>What a target-typed <c>new(...)</c> builds, read from the syntax around it (<see cref="TargetType"/>).</summary>
internal static class TargetTyping
{
    /// <summary>The names of the types the tree declares (set for the run by the runner); a collection named like one of them is not the standard one.</summary>
    [ThreadStatic]
    private static IReadOnlySet<string>? _declaredNames;

    public static IReadOnlySet<string> DeclaredNames
    {
        get => _declaredNames ?? new HashSet<string>();
        set => _declaredNames = value;
    }

    private const string GenericCollections = "System.Collections.Generic";

    /// <summary>
    /// The generic collections whose indexer and element type is their last type argument, with the framework namespace that declares
    /// each; any other generic type may index something else.
    /// </summary>
    private static readonly Dictionary<string, string> KnownCollections = new(StringComparer.Ordinal)
    {
        ["List"] = GenericCollections, ["IList"] = GenericCollections, ["IReadOnlyList"] = GenericCollections, ["Dictionary"] = GenericCollections,
        ["IDictionary"] = GenericCollections, ["IReadOnlyDictionary"] = GenericCollections, ["SortedDictionary"] = GenericCollections,
        ["HashSet"] = GenericCollections, ["ISet"] = GenericCollections, ["Queue"] = GenericCollections, ["Stack"] = GenericCollections,
        ["ICollection"] = GenericCollections, ["IReadOnlyCollection"] = GenericCollections, ["IEnumerable"] = GenericCollections,
        ["ConcurrentDictionary"] = "System.Collections.Concurrent", ["Collection"] = "System.Collections.ObjectModel", ["ObservableCollection"] = "System.Collections.ObjectModel"
    };

    /// <summary>
    /// The type a target-typed <c>new(...)</c> builds, when the syntax names it: the type of the variable, field or property it
    /// initializes or is assigned to (also with <c>??=</c>; the element type when it is stored into a generic collection or an array of
    /// the same file), the return type of the method, property or local function it is returned from, the parameter type of a method of
    /// the same file it is passed to (every overload agreeing), or the element type of the array, collection or dictionary initializer
    /// or collection expression it is an element of. Null when the tool cannot tell; <c>T?</c> is <c>T</c>.
    /// </summary>
    public static TypeSyntax? TargetType(ImplicitObjectCreationExpressionSyntax creation)
    {
        var type = TargetTypeOf(creation);
        return type == null || type.IsVar ? null : type;
    }

    private static TypeSyntax? TargetTypeOf(ExpressionSyntax expression)
    {
        var type = expression.Parent switch
        {
            EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } } => declaration.Type,
            EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Type,
            ArrowExpressionClauseSyntax arrow => ReturnType(arrow.Parent),
            ReturnStatementSyntax statement => ReturnType(statement.Ancestors().FirstOrDefault(IsFunction)),
            ArgumentSyntax argument => ParameterType(argument),
            ParenthesizedExpressionSyntax parenthesized => TargetTypeOf(parenthesized),
            ConditionalExpressionSyntax conditional when conditional.Condition != expression => TargetTypeOf(conditional),
            AssignmentExpressionSyntax { Left: ImplicitElementAccessSyntax, Parent: InitializerExpressionSyntax initializer } assignment when assignment.Right == expression =>
                ElementType(CreatedType(initializer), dictionary: true),
            AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax } => null,
            AssignmentExpressionSyntax assignment when assignment.Right == expression &&
                                                       (assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) || assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression)) =>
                AssignedType(assignment.Left),
            InitializerExpressionSyntax initializer => InitializedElementType(initializer, expression),
            ExpressionElementSyntax { Parent: CollectionExpressionSyntax collection } => ElementType(TargetTypeOf(collection), dictionary: false),
            _ => null
        };

        return type is NullableTypeSyntax nullable ? nullable.ElementType : type;
    }

    /// <summary>The type of an element of <paramref name="initializer"/>: an array or a collection initializer, or one pair of a dictionary's.</summary>
    private static TypeSyntax? InitializedElementType(InitializerExpressionSyntax initializer, ExpressionSyntax element)
    {
        if (initializer.IsKind(SyntaxKind.ComplexElementInitializerExpression))
        {
            // { key, value } in a dictionary's collection initializer: the type argument at the element's position.
            var outer = Standard(initializer.Parent is InitializerExpressionSyntax collection ? CreatedType(collection) : null);
            return outer is GenericNameSyntax pair && KnownCollections.ContainsKey(pair.Identifier.ValueText) && pair.TypeArgumentList.Arguments.Count == initializer.Expressions.Count
                ? pair.TypeArgumentList.Arguments[initializer.Expressions.IndexOf(element)]
                : null;
        }

        if (initializer.IsKind(SyntaxKind.ArrayInitializerExpression) || initializer.IsKind(SyntaxKind.CollectionInitializerExpression))
            return ElementType(CreatedType(initializer), dictionary: false);
        return null;
    }

    /// <summary>The type <paramref name="initializer"/> fills: the array or object it creates, or the variable, field or property an array initializer initializes.</summary>
    private static TypeSyntax? CreatedType(InitializerExpressionSyntax initializer) => initializer.Parent switch
    {
        ArrayCreationExpressionSyntax array => array.Type,
        ObjectCreationExpressionSyntax created => created.Type,
        ImplicitObjectCreationExpressionSyntax implicitCreation => TargetTypeOf(implicitCreation),
        EqualsValueClauseSyntax when initializer.IsKind(SyntaxKind.ArrayInitializerExpression) => TargetTypeOf(initializer),
        _ => null
    };

    /// <summary>
    /// The element type of a one-dimensional array or of a generic collection with one type argument; with
    /// <paramref name="dictionary"/>, the value type of a generic type with two (what <c>[key] = value</c> stores).
    /// </summary>
    private static TypeSyntax? ElementType(TypeSyntax? collection, bool dictionary)
    {
        if (collection is NullableTypeSyntax nullable)
            collection = nullable.ElementType;
        collection = Standard(collection);
        return collection switch
        {
            ArrayTypeSyntax { RankSpecifiers.Count: 1 } array when !dictionary && array.RankSpecifiers[0].Rank == 1 => array.ElementType,
            GenericNameSyntax generic when KnownCollections.ContainsKey(generic.Identifier.ValueText) && generic.TypeArgumentList.Arguments.Count == (dictionary ? 2 : 1) => generic.TypeArgumentList.Arguments[^1],
            _ => null
        };
    }

    /// <summary>
    /// <paramref name="type"/> with its namespace removed when it is a known collection qualified by the framework namespace that declares
    /// it (<c>System.Collections.Generic.List&lt;T&gt;</c>, also after <c>global::</c>); null for a type any other namespace qualifies
    /// (<c>System.Custom.List&lt;T&gt;</c>, or <c>System</c> where a using alias of that name binds another), whose name the tree
    /// declares itself, or written bare where a namespace the file sees may bring in another type of its name (<c>using System.Custom;</c>),
    /// since none is the standard collection the name suggests.
    /// </summary>
    private static TypeSyntax? Standard(TypeSyntax? type)
    {
        if (type is QualifiedNameSyntax qualified)
        {
            var space = qualified.Left.ToString();
            var rooted = space.StartsWith("global::", StringComparison.Ordinal);
            if (rooted)
                space = space["global::".Length..];
            if (qualified.Right is not GenericNameSyntax named || !KnownCollections.TryGetValue(named.Identifier.ValueText, out var home) || space != home ||
                !rooted && SyntaxHelpers.AliasDirective(qualified, "System") != null)
            {
                return null;
            }

            type = qualified.Right;
        }

        if (type is GenericNameSyntax generic)
        {
            var name = generic.Identifier.ValueText;

            // A type of the tree with this name (any file, any namespace) or a type a namespace the file sees brings in may be the type
            // the name means: its indexer returns whatever it declares. A namespace the file imports (its usings, its project's global
            // and implicit usings) brings in none when it is the one that declares the collection, or one the tool knows
            // (ProjectNamespaces: the framework's, a package's it reads, the tree's) without a type of the name and arity; any other
            // (System.Custom, a library's it cannot read) may hold one. The namespaces that enclose the file's code, and the global
            // one, bring in their types without a using, so each must be known to hold none too (in a project that may get types the
            // tool does not read, none is).
            var root = type.SyntaxTree.GetRoot();
            if (DeclaredNames.Contains(name) || root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Any(declaration => declaration.Identifier.ValueText == name))
                return null;

            var metadataName = name + "`" + generic.TypeArgumentList.Arguments.Count;
            var home = KnownCollections.GetValueOrDefault(name);
            var project = ProjectNamespaces.Of(type.SyntaxTree);
            var imported = root.DescendantNodes().OfType<UsingDirectiveSyntax>()
                .Where(directive => directive.Alias == null && directive.StaticKeyword.ValueText.Length == 0 && directive.Name != null)
                .Select(directive => directive.Name!.ToString())
                .Concat(project?.GlobalUsings ?? Array.Empty<string>())
                .Select(space => space.StartsWith("global::", StringComparison.Ordinal) ? space["global::".Length..] : space);
            if (imported.Any(space => space != home && ProjectNamespaces.Holds(project, space, metadataName) != false))
                return null;

            var enclosing = root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>()
                .Select(declaration => string.Join(".", declaration.AncestorsAndSelf().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(space => space.Name.ToString())))
                .SelectMany(space => space.Split('.').Select((_, index) => string.Join(".", space.Split('.').Take(index + 1))))
                .Append(string.Empty);
            if (enclosing.Any(space => space != home && ProjectNamespaces.Holds(project, space, metadataName) != false))
                return null;
        }

        return type;
    }

    private static bool IsFunction(SyntaxNode node) =>
        node is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or AccessorDeclarationSyntax or AnonymousFunctionExpressionSyntax;

    /// <summary>The type <paramref name="function"/> returns; null for a lambda, an async function or anything else the tool cannot tell.</summary>
    private static TypeSyntax? ReturnType(SyntaxNode? function) => function switch
    {
        MethodDeclarationSyntax method when !method.Modifiers.Any(SyntaxKind.AsyncKeyword) => method.ReturnType,
        LocalFunctionStatementSyntax local when !local.Modifiers.Any(SyntaxKind.AsyncKeyword) => local.ReturnType,
        PropertyDeclarationSyntax property => property.Type,
        IndexerDeclarationSyntax indexer => indexer.Type,
        AccessorDeclarationSyntax { Parent.Parent: BasePropertyDeclarationSyntax property } accessor when accessor.IsKind(SyntaxKind.GetAccessorDeclaration) => property.Type,
        OperatorDeclarationSyntax operatorDeclaration => operatorDeclaration.ReturnType,
        ConversionOperatorDeclarationSyntax conversion => conversion.Type,
        _ => null
    };

    /// <summary>The parameter type at a positional argument of a call to a method the same file declares, when every candidate agrees.</summary>
    private static TypeSyntax? ParameterType(ArgumentSyntax argument)
    {
        // Arguments are matched to parameters by position, so a call that names any argument is left untyped.
        if (argument.Parent is not ArgumentListSyntax { Parent: InvocationExpressionSyntax invocation } list || list.Arguments.Any(other => other.NameColon != null))
            return null;

        var name = invocation.Expression switch
        {
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax member } => member.Identifier.ValueText,
            _ => null
        };
        if (name == null)
            return null;

        // Only what can bind at the call: the methods of the enclosing type and, for a simple name, the local functions of the enclosing
        // member (this. reaches no local function). A type that may inherit a method of that name (a partial type, a base class) can
        // bind elsewhere, so it is left untyped.
        var owner = argument.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        if (owner == null || owner.Modifiers.Any(SyntaxKind.PartialKeyword) ||
            owner.BaseList?.Types.Any(baseType => !(SyntaxHelpers.SimpleName(baseType.Type) is { Length: > 1 } baseName && baseName[0] == 'I' && char.IsUpper(baseName[1]))) == true)
        {
            return null;
        }

        var throughThis = invocation.Expression is MemberAccessExpressionSyntax;
        var index = list.Arguments.IndexOf(argument);
        var count = list.Arguments.Count;
        var enclosingMember = argument.Ancestors().OfType<MemberDeclarationSyntax>().LastOrDefault(member => member.Parent == owner);
        var locals = throughThis || enclosingMember == null
            ? Enumerable.Empty<LocalFunctionStatementSyntax>()
            : enclosingMember.DescendantNodes().OfType<LocalFunctionStatementSyntax>().Where(local => local.Identifier.ValueText == name && local.Parent != null && local.Parent.Span.Contains(argument.Span));
        // An explicit interface implementation is never reached by a simple name or through this.
        var shapes = owner.Members.OfType<MethodDeclarationSyntax>().Where(method => method.Identifier.ValueText == name && method.ExplicitInterfaceSpecifier == null)
            .Select(method => (Parameters: method.ParameterList, Generic: method.TypeParameterList != null))
            .Concat(locals.Select(local => (Parameters: local.ParameterList, Generic: local.TypeParameterList != null)))
            .ToList();

        // A params overload may take the call in its normal or its expanded form and win over the others, which the syntax cannot
        // rank, so a call one of them may take is left untyped.
        if (shapes.Any(shape => MayTakeWithParams(shape.Parameters, list, index)))
            return null;

        var candidates = shapes
            .Where(shape => shape.Parameters.Parameters.Count >= count && shape.Parameters.Parameters.Skip(count).All(parameter => parameter.Default != null) &&
                            !shape.Parameters.Parameters.Any(parameter => parameter.Modifiers.Any(SyntaxKind.ParamsKeyword)))
            // The syntax cannot tell whether the type arguments of a generic method infer from the call, and a method whose do not is
            // no candidate, so a generic method never takes a call for certain.
            .Select(shape =>
            {
                var applies = Applies(shape.Parameters, list, index);
                return (shape.Parameters, Applies: shape.Generic && applies == true ? null : applies);
            })
            .Where(shape => shape.Applies != false)
            .ToList();

        // A call none of them takes binds elsewhere (through this., to an extension method), so one of them has to take it for certain,
        // in a simple-name call too: the tool does not lean on these methods hiding one a using static imports.
        if (!candidates.Any(shape => shape.Applies == true))
            return null;

        var types = candidates.Select(shape => shape.Parameters.Parameters[index].Type).ToList();
        if (types.Count == 0 || types.Any(type => type == null) || types.Select(type => type!.ToString()).Distinct(StringComparer.Ordinal).Count() != 1)
            return null;
        return types[0];
    }

    /// <summary>
    /// True when <paramref name="parameters"/> end in a <c>params</c> parameter and may take the arguments of <paramref name="list"/>, in
    /// its normal form (an array for the last) or expanded (any number of elements): the call gives every fixed parameter without a
    /// default, and no argument besides the one at <paramref name="index"/> is one a fixed parameter cannot take.
    /// </summary>
    private static bool MayTakeWithParams(ParameterListSyntax parameters, ArgumentListSyntax list, int index)
    {
        if (parameters.Parameters.LastOrDefault() is not { } last || !last.Modifiers.Any(SyntaxKind.ParamsKeyword))
            return false;

        var fixedCount = parameters.Parameters.Count - 1;
        if (list.Arguments.Count < parameters.Parameters.Take(fixedCount).Count(parameter => parameter.Default == null))
            return false;
        for (var position = 0; position < Math.Min(fixedCount, list.Arguments.Count); position++)
        {
            if (position != index && Accepts(parameters.Parameters[position], list.Arguments[position]) == false)
                return false;
        }

        return true;
    }

    /// <summary>Whether a method with <paramref name="parameters"/> takes the arguments of <paramref name="list"/> other than the one at <paramref name="index"/>: false when one cannot bind, true when each binds for certain, else null.</summary>
    private static bool? Applies(ParameterListSyntax parameters, ArgumentListSyntax list, int index)
    {
        bool? applies = true;
        for (var position = 0; position < list.Arguments.Count; position++)
        {
            if (position == index)
                continue;

            var accepts = Accepts(parameters.Parameters[position], list.Arguments[position]);
            if (accepts == false)
                return false;
            if (accepts == null)
                applies = null;
        }

        return applies;
    }

    /// <summary>
    /// Whether <paramref name="argument"/> binds to <paramref name="parameter"/>. False for another <c>ref</c>, <c>out</c> or <c>in</c>, or
    /// a literal (in parentheses or not) a predefined parameter type cannot take (<c>"x"</c>, <c>1.5</c> or <c>5L</c> for an <c>int</c>,
    /// <c>300</c> for a <c>byte</c>); true for a literal it takes, or <c>default</c>; null whenever the syntax cannot tell, and for a
    /// number given to a <c>char</c>, so a <c>char</c> overload is never dropped on it.
    /// </summary>
    private static bool? Accepts(ParameterSyntax parameter, ArgumentSyntax argument)
    {
        var parameterKind = parameter.Modifiers.FirstOrDefault(modifier => modifier.Kind() is SyntaxKind.RefKeyword or SyntaxKind.OutKeyword or SyntaxKind.InKeyword).Kind();
        var argumentKind = argument.RefKindKeyword.Kind();
        if (parameterKind != argumentKind && !(parameterKind == SyntaxKind.InKeyword && argumentKind == SyntaxKind.None))
            return false;

        var expression = argument.Expression;
        while (expression is ParenthesizedExpressionSyntax parenthesized)
            expression = parenthesized.Expression;
        if (expression is not LiteralExpressionSyntax literal || parameter.Type == null)
            return null;
        if (literal.IsKind(SyntaxKind.DefaultLiteralExpression))
            return true;

        var type = parameter.Type.ToString();
        var nullable = type.EndsWith('?');
        type = type.TrimEnd('?');
        if (type == "object")
            return !literal.IsKind(SyntaxKind.Utf8StringLiteralExpression) && !literal.IsKind(SyntaxKind.ArgListExpression);
        if (!SyntaxHelpers.IsPredefined(type))
            return null;
        if (type.EndsWith(']'))
            return literal.IsKind(SyntaxKind.NullLiteralExpression);

        return literal.Kind() switch
        {
            SyntaxKind.StringLiteralExpression => type == "string",
            SyntaxKind.Utf8StringLiteralExpression => false,
            SyntaxKind.CharacterLiteralExpression => type is "char" or "ushort" or "int" or "uint" or "long" or "ulong" or "float" or "double" or "decimal" or "nint" or "nuint",
            SyntaxKind.TrueLiteralExpression or SyntaxKind.FalseLiteralExpression => type == "bool",
            // The tool does not rule a char overload out for a number: it stays a candidate, so the call is left untyped there.
            SyntaxKind.NumericLiteralExpression when type == "char" => null,
            SyntaxKind.NumericLiteralExpression => NumberConverts(literal.Token.Value, type),
            SyntaxKind.NullLiteralExpression => type == "string" || nullable,
            _ => null
        };
    }

    /// <summary>
    /// True when a numeric literal of <paramref name="value"/> (the type its digits and suffix give it: <c>1</c> is an int, <c>1.5</c>
    /// a double, <c>5u</c> a uint) converts implicitly to the predefined type <paramref name="type"/>: a widening numeric conversion,
    /// or an int constant in range of a smaller or unsigned type (<c>300</c> is no byte), or a non-negative long constant to ulong.
    /// </summary>
    private static bool NumberConverts(object? value, string type) => value switch
    {
        int number => type switch
        {
            "int" or "long" or "float" or "double" or "decimal" or "nint" => true,
            "sbyte" => number is >= sbyte.MinValue and <= sbyte.MaxValue,
            "byte" => number is >= byte.MinValue and <= byte.MaxValue,
            "short" => number is >= short.MinValue and <= short.MaxValue,
            "ushort" => number is >= ushort.MinValue and <= ushort.MaxValue,
            "uint" or "ulong" or "nuint" => number >= 0,
            _ => false
        },
        uint => type is "uint" or "long" or "ulong" or "float" or "double" or "decimal" or "nuint",
        long number => type is "long" or "float" or "double" or "decimal" || type == "ulong" && number >= 0,
        ulong => type is "ulong" or "float" or "double" or "decimal",
        float => type is "float" or "double",
        double => type == "double",
        decimal => type == "decimal",
        _ => true
    };

    /// <summary>The declared type of what <paramref name="left"/> names (a local, parameter, field or property of the file), or its element type when it indexes a generic collection or an array.</summary>
    private static TypeSyntax? AssignedType(ExpressionSyntax left)
    {
        switch (left)
        {
            case IdentifierNameSyntax identifier:
                return DeclaredType(identifier, identifier.Identifier.ValueText);
            case MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax member }:
                return DeclaredType(left, member.Identifier.ValueText, membersOnly: true);
            case ElementAccessExpressionSyntax { Expression: IdentifierNameSyntax collection }:
                var type = DeclaredType(collection, collection.Identifier.ValueText);
                type = Standard(type);
                return type switch
                {
                    GenericNameSyntax generic when KnownCollections.ContainsKey(generic.Identifier.ValueText) => generic.TypeArgumentList.Arguments[^1],
                    ArrayTypeSyntax array => array.ElementType,
                    _ => null
                };
            default:
                return null;
        }
    }

    /// <summary>The declared type of <paramref name="name"/> where <paramref name="site"/> is: a local or parameter of the enclosing member, else a field or property of an enclosing class.</summary>
    private static TypeSyntax? DeclaredType(SyntaxNode site, string name, bool membersOnly = false)
    {
        if (!membersOnly && site.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault() is { } member)
        {
            // Only a declaration whose scope holds the site: a local of a block the site is outside of is another variable.
            var locals = member.DescendantNodes()
                .Select(node => node switch
                {
                    VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } variable
                        when variable.Identifier.ValueText == name && variable.Parent.Parent is not FieldDeclarationSyntax &&
                             (declaration.Parent is LocalDeclarationStatementSyntax local ? local.Parent : declaration.Parent) is { } scope && scope.Span.Contains(site.Span) => declaration.Type,
                    SingleVariableDesignationSyntax designation when designation.Identifier.ValueText == name &&
                        designation.Ancestors().OfType<StatementSyntax>().FirstOrDefault(statement => statement is BlockSyntax)?.Span.Contains(site.Span) == true =>
                        designation.Parent switch
                        {
                            DeclarationPatternSyntax pattern => pattern.Type,
                            DeclarationExpressionSyntax expression => expression.Type,
                            _ => SyntaxFactory.IdentifierName("var")
                        },
                    ForEachStatementSyntax forEach when forEach.Identifier.ValueText == name && forEach.Statement.Span.Contains(site.Span) => forEach.Type,
                    CatchDeclarationSyntax catchDeclaration when catchDeclaration.Identifier.ValueText == name && catchDeclaration.Parent?.Span.Contains(site.Span) == true => catchDeclaration.Type,
                    ParameterSyntax parameter when parameter.Identifier.ValueText == name && parameter.Parent?.Parent is { } owner && owner.Span.Contains(site.Span) =>
                        parameter.Type ?? (TypeSyntax)SyntaxFactory.IdentifierName("var"),
                    _ => null
                })
                .OfType<TypeSyntax>()
                .ToList();
            if (locals.Count > 0)
                return locals.Select(type => type.ToString()).Distinct(StringComparer.Ordinal).Count() == 1 && !locals[0].IsVar ? locals[0] : null;
        }

        foreach (var type in site.Ancestors().OfType<TypeDeclarationSyntax>())
        {
            foreach (var declared in type.Members)
            {
                switch (declared)
                {
                    case FieldDeclarationSyntax field when field.Declaration.Variables.Any(variable => variable.Identifier.ValueText == name):
                        return field.Declaration.Type;
                    case PropertyDeclarationSyntax property when property.Identifier.ValueText == name:
                        return property.Type;
                }
            }
        }

        return null;
    }
}
