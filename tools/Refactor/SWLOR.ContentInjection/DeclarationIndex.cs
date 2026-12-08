using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>
/// What the files the tool reads declare, by simple name, for the questions a site's own syntax cannot answer: the types the fields
/// and properties of a name are declared with, the parameter types of the methods and constructors of a name, and the base types and
/// interfaces each type names. Syntax only, so a name two declarations share answers for both. Built once per run, on first use.
/// </summary>
internal sealed class DeclarationIndex
{
    private readonly Dictionary<string, HashSet<string>> _memberTypes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<IReadOnlyList<ParameterSyntax>>> _parameters = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _bases = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<CopyMethod>> _copies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _otherOverrides = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _chainedOverrides = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _partialFiles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _hiders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _typeNamespaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _typeIdentities = new(StringComparer.Ordinal);

    public DeclarationIndex(IEnumerable<TreeFile> files)
    {
        foreach (var file in files)
        {
            // Every type by simple name, with where it is declared (namespace, enclosing types, arity): the parts of a partial type share one.
            foreach (var declared in file.Root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
            {
                var enclosing = declared.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(outer => outer.Identifier.ValueText);
                var arity = declared is TypeDeclarationSyntax { TypeParameterList: { } typeParameters } ? typeParameters.Parameters.Count : 0;
                Add(_typeIdentities, declared.Identifier.ValueText, string.Join(".", enclosing.Prepend(SyntaxHelpers.NamespaceOf(declared))) + "`" + arity);
            }

            foreach (var part in file.Root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(type => SyntaxHelpers.IsTopLevel(type) && type.Modifiers.Any(modifier => modifier.ValueText == "partial")))
            {
                var key = PartialKey(part);
                if (!_partialFiles.TryGetValue(key, out var paths))
                    _partialFiles[key] = paths = new HashSet<string>(StringComparer.Ordinal);
                paths.Add(file.RelativePath);
            }

            foreach (var declared in file.Root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Where(declared => declared.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax))
            {
                if (!_typeNamespaces.TryGetValue(declared.Identifier.ValueText, out var namespaces))
                    _typeNamespaces[declared.Identifier.ValueText] = namespaces = new HashSet<string>(StringComparer.Ordinal);
                namespaces.Add(SyntaxHelpers.NamespaceOf(declared));
            }

            foreach (var node in file.Root.DescendantNodes())
            {
                switch (node)
                {
                    case FieldDeclarationSyntax field:
                        foreach (var variable in field.Declaration.Variables)
                            AddMember(variable.Identifier.ValueText, field.Declaration.Type);
                        break;
                    case PropertyDeclarationSyntax property:
                        AddMember(property.Identifier.ValueText, property.Type);
                        break;
                    case MethodDeclarationSyntax method:
                        AddParameters(method.Identifier.ValueText, method.ParameterList);
                        // Overrides and hiders are recorded by name and arity: Clone() neither overrides nor hides Clone<T>().
                        if (method.ParameterList.Parameters.Count == 0 && !method.Modifiers.Any(modifier => modifier.ValueText == "override") && method.Parent is TypeDeclarationSyntax hider)
                            Add(_hiders, hider.Identifier.ValueText, MethodKey(method));

                        if (IsCopy(method) && method.Parent is TypeDeclarationSyntax owner)
                        {
                            var access = string.Join(" ", method.Modifiers.Where(modifier => modifier.ValueText is "public" or "protected" or "internal" || modifier.ValueText == "private" && method.Modifiers.Any(other => other.ValueText == "protected")).Select(modifier => modifier.ValueText));
                            if (!_copies.TryGetValue(owner.Identifier.ValueText, out var copies))
                                _copies[owner.Identifier.ValueText] = copies = new List<CopyMethod>();
                            copies.Add(new CopyMethod(owner.Identifier.ValueText, SyntaxHelpers.NamespaceOf(owner), method.Identifier.ValueText, method.ReturnType.ToString(), access, Arity(method)));
                        }
                        else if (method.ParameterList.Parameters.Count == 0 && method.Modifiers.Any(modifier => modifier.ValueText == "override") &&
                                 method.Parent is TypeDeclarationSyntax overrider)
                        {
                            // An override that calls base.Name() still reaches the inherited copy.
                            var chains = method.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                                .Any(access => access.Expression is BaseExpressionSyntax && access.Name.Identifier.ValueText == method.Identifier.ValueText);
                            Add(chains ? _chainedOverrides : _otherOverrides, overrider.Identifier.ValueText, MethodKey(method));
                        }

                        break;
                    case ConstructorDeclarationSyntax constructor:
                        AddParameters(constructor.Identifier.ValueText, constructor.ParameterList);
                        break;
                    case LocalFunctionStatementSyntax local:
                        AddParameters(local.Identifier.ValueText, local.ParameterList);
                        break;
                    case TypeDeclarationSyntax { BaseList: { } bases } type:
                        foreach (var baseType in bases.Types)
                        {
                            if ((baseType.Type is GenericNameSyntax generic ? generic.Identifier.ValueText : SyntaxHelpers.SimpleName(baseType.Type)) is { } name)
                                Add(_bases, type.Identifier.ValueText, name);
                        }

                        break;
                }
            }
        }
    }

    /// <summary>True when the tree declares a field or property named <paramref name="member"/>.</summary>
    public bool DeclaresMember(string member) => _memberTypes.ContainsKey(member);

    /// <summary>True when a field or property named <paramref name="member"/> is declared with one of <paramref name="types"/> (simple names).</summary>
    public bool MemberMayHold(string member, IReadOnlyDictionary<string, ContentClass> types) =>
        _memberTypes.TryGetValue(member, out var declared) && declared.Any(types.ContainsKey);

    /// <summary>True when the tree declares a method, local function or constructor named <paramref name="name"/>.</summary>
    public bool DeclaresMethod(string name) => _parameters.ContainsKey(name);

    /// <summary>
    /// True when a method, local function or constructor named <paramref name="name"/> that takes <paramref name="count"/> arguments
    /// declares one of <paramref name="types"/> at <paramref name="index"/> (or as a <c>params</c> element there).
    /// </summary>
    public bool ParameterMayTake(string name, int index, int count, IReadOnlyDictionary<string, ContentClass> types)
    {
        if (!_parameters.TryGetValue(name, out var lists))
            return false;

        foreach (var parameters in lists)
        {
            var hasParams = parameters.Count > 0 && parameters[^1].Modifiers.Any(modifier => modifier.ValueText == "params");
            if (count > parameters.Count && !hasParams || count < parameters.Count(parameter => parameter.Default == null && !parameter.Modifiers.Any(modifier => modifier.ValueText == "params")))
                continue;

            var parameter = index < parameters.Count ? parameters[index] : hasParams ? parameters[^1] : null;
            var type = parameter?.Type;
            if (type is ArrayTypeSyntax array && parameter!.Modifiers.Any(modifier => modifier.ValueText == "params"))
                type = array.ElementType;
            if (type != null && TypeName(type) is { } typeName && types.ContainsKey(typeName))
                return true;
        }

        return false;
    }

    /// <summary>The key a partial class's parts share: namespace, name and type parameter count.</summary>
    public static string PartialKey(ClassDeclarationSyntax type) =>
        SyntaxHelpers.NamespaceOf(type) + "." + type.Identifier.ValueText + "`" + (type.TypeParameterList?.Parameters.Count ?? 0);

    /// <summary>The files that declare a part of the partial class with <paramref name="key"/> (<see cref="PartialKey"/>).</summary>
    public IReadOnlySet<string> PartialFiles(string key) => _partialFiles.TryGetValue(key, out var paths) ? paths : new HashSet<string>();

    /// <summary>Every base type and interface <paramref name="type"/> names, directly or through the types it names (by simple name).</summary>
    public IReadOnlySet<string> Ancestors(string type)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push(type);
        while (pending.Count > 0)
        {
            if (!_bases.TryGetValue(pending.Pop(), out var bases))
                continue;
            foreach (var name in bases.Where(found.Add))
                pending.Push(name);
        }

        return found;
    }

    /// <summary>The copy methods the base types of <paramref name="type"/> declare (<see cref="CopyMethod"/>), one per name.</summary>
    public IReadOnlyList<CopyMethod> CopyMethods(string type) =>
        Ancestors(type).Where(_copies.ContainsKey).SelectMany(ancestor => _copies[ancestor])
            .Where(copy => !IsOverriddenBetween(type, copy))
            .GroupBy(copy => copy.Name, StringComparer.Ordinal).Select(group => group.First()).ToList();

    /// <summary>
    /// When a base of <paramref name="type"/> declares a copy method, the first of <paramref name="type"/> and its bases whose simple name
    /// the tree declares more than once (another namespace, a nested type, another arity): the index reads bases, copies and overrides by
    /// simple name, so it cannot tell which declaration the chain goes through. Null when the chain is unambiguous or copies nothing.
    /// </summary>
    public string? AmbiguousCopyChain(string type)
    {
        var chain = Ancestors(type).Prepend(type).ToList();
        if (!chain.Any(_copies.ContainsKey))
            return null;
        return chain.Where(name => _typeIdentities.TryGetValue(name, out var identities) && identities.Count > 1).OrderBy(name => name, StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>True when the return type of <paramref name="copy"/> is predefined or a type declared in the namespace the generated override imports.</summary>
    public bool ReturnTypeResolves(CopyMethod copy) =>
        SyntaxHelpers.IsPredefined(copy.ReturnType) ||
        _typeNamespaces.TryGetValue(copy.ReturnType, out var namespaces) && namespaces.Contains(copy.Namespace);

    /// <summary>The name and arity a method is recorded by: <c>Clone`0</c>, <c>Clone`1</c>.</summary>
    public static string MethodKey(string name, int arity) => name + "`" + arity;

    public static string MethodKey(MethodDeclarationSyntax method) => MethodKey(method.Identifier.ValueText, Arity(method));

    public static int Arity(MethodDeclarationSyntax method) => method.TypeParameterList?.Parameters.Count ?? 0;

    /// <summary>True when a base type of <paramref name="type"/> declares a method of the name and arity of <paramref name="copy"/> without <c>override</c> (a <c>new</c> or a plain <c>virtual</c>), which opens a second slot beside it.</summary>
    public bool HidesCopy(string type, CopyMethod copy) =>
        Ancestors(type).Any(candidate => candidate != copy.Owner && _hiders.TryGetValue(candidate, out var names) && names.Contains(copy.Key));

    /// <summary>True when the base types of <paramref name="type"/> declare more than one copy method of the name of <paramref name="copy"/> (a generic and a plain overload).</summary>
    public bool IsOverloadedCopy(string type, CopyMethod copy) =>
        Ancestors(type).Where(_copies.ContainsKey).SelectMany(ancestor => _copies[ancestor]).Count(other => other.Name == copy.Name) > 1;

    /// <summary>True when a base type of <paramref name="type"/> overrides <paramref name="copy"/> and still calls the base copy.</summary>
    public bool IsChainedBetween(string type, CopyMethod copy) =>
        Ancestors(type).Any(ancestor => ancestor != copy.Owner && _chainedOverrides.TryGetValue(ancestor, out var names) && names.Contains(copy.Key) &&
                                        Ancestors(ancestor).Contains(copy.Owner));

    /// <summary>True when a base type of <paramref name="type"/> that derives from the owner of <paramref name="copy"/> overrides it with its own logic.</summary>
    private bool IsOverriddenBetween(string type, CopyMethod copy) =>
        Ancestors(type).Any(ancestor => ancestor != copy.Owner && _otherOverrides.TryGetValue(ancestor, out var names) && names.Contains(copy.Key) &&
                                        Ancestors(ancestor).Contains(copy.Owner));

    /// <summary>True when <paramref name="invocation"/> is the copy by type of a copy method (<see cref="IsCopy"/>), which made content deriving from its type overrides.</summary>
    internal static bool InCopyMethod(SyntaxNode invocation) =>
        invocation.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault() is { Parent: TypeDeclarationSyntax } method && IsCopy(method);

    /// <summary>
    /// <c>virtual T M() =&gt; (T)Activator.CreateInstance(GetType());</c>, with an expression or a body of one return; the result may also
    /// be converted with <c>as T</c>, parenthesized or marked <c>!</c>.
    /// </summary>
    internal static bool IsCopy(MethodDeclarationSyntax method)
    {
        if (method.ParameterList.Parameters.Count != 0 || !method.Modifiers.Any(modifier => modifier.ValueText is "virtual" or "override"))
            return false;

        var returned = method.ExpressionBody?.Expression ?? (method.Body?.Statements is [ReturnStatementSyntax { Expression: { } expression }] ? expression : null);
        while (true)
        {
            var inner = returned switch
            {
                CastExpressionSyntax cast => cast.Expression,
                ParenthesizedExpressionSyntax parenthesized => parenthesized.Expression,
                PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression) => postfix.Operand,
                BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AsExpression) => binary.Left,
                _ => null
            };
            if (inner == null)
                break;
            returned = inner;
        }

        return returned is InvocationExpressionSyntax
        {
            Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "CreateInstance", Expression: { } receiver },
            ArgumentList.Arguments: [{ Expression: InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "GetType" }, ArgumentList.Arguments.Count: 0 } }]
        } && SyntaxHelpers.IsActivatorType(receiver);
    }

    /// <summary>The simple name a member or parameter type names, <c>T?</c> as <c>T</c>; null for generic, array, tuple and predefined types.</summary>
    private static string? TypeName(TypeSyntax type) => SyntaxHelpers.SimpleName(type is NullableTypeSyntax nullable ? nullable.ElementType : type);

    private void AddMember(string name, TypeSyntax type)
    {
        if (!_memberTypes.TryGetValue(name, out var types))
            _memberTypes[name] = types = new HashSet<string>(StringComparer.Ordinal);
        if (TypeName(type) is { } typeName)
            types.Add(typeName);
    }

    private void AddParameters(string name, ParameterListSyntax list)
    {
        if (!_parameters.TryGetValue(name, out var lists))
            _parameters[name] = lists = new List<IReadOnlyList<ParameterSyntax>>();
        lists.Add(list.Parameters.ToList());
    }

    private static void Add(Dictionary<string, HashSet<string>> map, string key, string value)
    {
        if (!map.TryGetValue(key, out var values))
            map[key] = values = new HashSet<string>(StringComparer.Ordinal);
        values.Add(value);
    }
}
