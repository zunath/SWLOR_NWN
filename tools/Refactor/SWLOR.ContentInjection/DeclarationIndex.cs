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
    private readonly HashSet<string> _interfaces = new(StringComparer.Ordinal);
    private readonly HashSet<string> _otherKinds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _signatureNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _typeLinks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _typeMembers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _inheritable = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _nestedTypes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _outsideServer = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<NewShape>> _newConstrained = new(StringComparer.Ordinal);

    /// <summary>A generic declaration with a type parameter constrained to <c>new()</c>: which ones, and where it is declared.</summary>
    private sealed record NewShape(bool[] NewAt, bool IsType, string? Container, bool OutsideServer);
    private (IReadOnlyDictionary<string, ContentClass>? Types, IReadOnlySet<string> Names) _reaching = (null, new HashSet<string>());

    public DeclarationIndex(IEnumerable<TreeFile> files)
    {
        var copyCandidates = new List<(MethodDeclarationSyntax Method, CopyMethod Copy)>();
        foreach (var file in files)
        {
            // Every type by simple name, with where it is declared (namespace, enclosing types, arity): the parts of a partial type share one.
            foreach (var declared in file.Root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
            {
                var enclosing = declared.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(outer => outer.Identifier.ValueText);
                var arity = declared is TypeDeclarationSyntax { TypeParameterList: { } typeParameters } ? typeParameters.Parameters.Count : 0;
                Add(_typeIdentities, declared.Identifier.ValueText, string.Join(".", enclosing.Prepend(SyntaxHelpers.NamespaceOf(declared))) + "`" + arity);
                (declared is InterfaceDeclarationSyntax ? _interfaces : _otherKinds).Add(declared.Identifier.ValueText);
            }

            // Every generic method, type and delegate by name: which of its type parameters are constrained to new(), the type that
            // declares a method, and whether a project that references the server declares it (which the server cannot see). A local
            // function is read where it is called (NewConstrained).
            foreach (var generic in file.Root.DescendantNodes())
            {
                var (name, list, clauses, isType) = generic switch
                {
                    MethodDeclarationSyntax method => (method.Identifier.ValueText, method.TypeParameterList, method.ConstraintClauses, false),
                    TypeDeclarationSyntax type => (type.Identifier.ValueText, type.TypeParameterList, type.ConstraintClauses, true),
                    DelegateDeclarationSyntax declared => (declared.Identifier.ValueText, declared.TypeParameterList, declared.ConstraintClauses, true),
                    _ => (string.Empty, null, default, false)
                };
                if (list == null || NewAt(list, clauses) is not { } constrained)
                    continue;
                if (!_newConstrained.TryGetValue(name, out var shapes))
                    _newConstrained[name] = shapes = new List<NewShape>();
                var container = isType ? null : generic.Parent is BaseTypeDeclarationSyntax owner ? owner.Identifier.ValueText : null;
                shapes.Add(new NewShape(constrained, isType, container, file.Kind is not ProjectKind.Server and not ProjectKind.Unrelated));
            }

            // A project that references the server (tests, tools) sees its own types beside the server's, which TypeDirectory does not hold.
            if (file.Kind is not ProjectKind.Server and not ProjectKind.Unrelated)
            {
                foreach (var declared in file.Root.DescendantNodes().OfType<MemberDeclarationSyntax>())
                {
                    if (declared is BaseTypeDeclarationSyntax type)
                        _outsideServer.Add(type.Identifier.ValueText);
                    else if (declared is DelegateDeclarationSyntax declaredDelegate)
                        _outsideServer.Add(declaredDelegate.Identifier.ValueText);
                }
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
                AddSignatures(node);
                if (node is TypeDeclarationSyntax declaredType)
                {
                    // The names a simple name inside the type may bind as a value: its members and primary constructor parameters; those a
                    // derived class sees too (any access but private); and its nested types, which a name in a type position binds.
                    var typeName = declaredType.Identifier.ValueText;
                    foreach (var name in declaredType.ParameterList?.Parameters.Select(parameter => parameter.Identifier.ValueText) ?? Enumerable.Empty<string>())
                        Add(_typeMembers, typeName, name);
                    foreach (var member in declaredType.Members)
                    {
                        foreach (var name in SyntaxHelpers.MemberNames(member))
                        {
                            Add(_typeMembers, typeName, name);
                            if (member.Modifiers.Any(modifier => modifier.ValueText is "public" or "protected" or "internal"))
                                Add(_inheritable, typeName, name);
                            if (member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
                                Add(_nestedTypes, typeName, name);
                        }
                    }
                }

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
                            copyCandidates.Add((method, new CopyMethod(owner.Identifier.ValueText, SyntaxHelpers.NamespaceOf(owner), method.Identifier.ValueText, method.ReturnType.ToString(), access, Arity(method))));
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

        // A copy whose Activator may be a value of that name is no copy by type the tool can override; with every member read, the
        // index tells.
        foreach (var (method, copy) in copyCandidates.Where(candidate => !CopyMayCallValue(candidate.Method)))
        {
            if (!_copies.TryGetValue(copy.Owner, out var copies))
                _copies[copy.Owner] = copies = new List<CopyMethod>();
            copies.Add(copy);
        }
    }

    /// <summary>
    /// True when the simple name <paramref name="name"/> at <paramref name="site"/> may bind a value before any type, namespace or using
    /// alias: a local, parameter or other variable of the enclosing member (anywhere in it, so more than are in scope), or a member or
    /// primary constructor parameter of an enclosing type, in any part of it, or of a base type the tree declares (read by simple name,
    /// so more than it must). A base outside the tree is not read.
    /// </summary>
    public bool MayBindValue(SyntaxNode site, string name)
    {
        if (site.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault(member => member is not BaseTypeDeclarationSyntax) is { } member &&
            SyntaxHelpers.DeclaredLocals(member).Contains(name))
        {
            return true;
        }

        return MayBindMember(site, name);
    }

    /// <summary>
    /// True when the simple name <paramref name="name"/> at <paramref name="site"/> may bind a member or primary constructor parameter of
    /// an enclosing type, in any part of it, or of a base type the tree declares (read by simple name, so more than it must).
    /// </summary>
    public bool MayBindMember(SyntaxNode site, string name) =>
        site.Ancestors().OfType<TypeDeclarationSyntax>().Select(type => type.Identifier.ValueText)
            .Any(type => Ancestors(type).Prepend(type).Any(declared => _typeMembers.TryGetValue(declared, out var names) && names.Contains(name)));

    /// <summary>
    /// True when the receiver of an <c>Activator.CreateInstance</c> call may be a value rather than the Activator type: its first name
    /// (<c>Activator</c>, <c>System</c> in <c>System.Activator</c>, or a using alias) may bind a value there (<see cref="MayBindValue"/>).
    /// </summary>
    public bool ActivatorMayBeValue(ExpressionSyntax receiver) =>
        SyntaxHelpers.ActivatorLeadingName(receiver) is { } name && MayBindValue(receiver, name);

    /// <summary>True when a project that references the server (tests, tools) declares a type named <paramref name="name"/>, at any depth.</summary>
    public bool DeclaresOutsideServer(string name) => _outsideServer.Contains(name);

    /// <summary>
    /// The members the base classes of <paramref name="type"/> that the tree declares give it (any access but private), by name: a simple
    /// name in the class binds one of them before a static import or a type. Read by simple name, so it holds more than it must.
    /// </summary>
    public IReadOnlySet<string> InheritedNames(string type) =>
        Ancestors(type).Where(ancestor => !IsInterfaceOnly(ancestor) && _inheritable.ContainsKey(ancestor)).SelectMany(ancestor => _inheritable[ancestor]).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// True when the simple name <paramref name="name"/>, written as a type at <paramref name="site"/>, binds a type parameter of an
    /// enclosing method, local function, type or delegate, which C# looks up before any type of that name.
    /// </summary>
    public static bool NamesTypeParameter(SyntaxNode site, string name) =>
        site.Ancestors().Any(node => (node switch
        {
            MethodDeclarationSyntax method => method.TypeParameterList,
            LocalFunctionStatementSyntax local => local.TypeParameterList,
            TypeDeclarationSyntax type => type.TypeParameterList,
            DelegateDeclarationSyntax declared => declared.TypeParameterList,
            _ => null
        })?.Parameters.Any(parameter => parameter.Identifier.ValueText == name) == true);

    /// <summary>
    /// True when the simple name <paramref name="name"/>, written as a type at <paramref name="site"/>, may bind a type parameter of an
    /// enclosing method, local function, type or delegate, or a type nested in an enclosing type or in a base of one the tree declares,
    /// before the namespace type of that name.
    /// </summary>
    public bool MayBindType(SyntaxNode site, string name)
    {
        if (NamesTypeParameter(site, name))
            return true;

        foreach (var node in site.Ancestors())
        {
            if (node is TypeDeclarationSyntax enclosing &&
                Ancestors(enclosing.Identifier.ValueText).Prepend(enclosing.Identifier.ValueText).Any(declared => _nestedTypes.TryGetValue(declared, out var nested) && nested.Contains(name)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True when <paramref name="generic"/>, written in <paramref name="file"/>, may bind a generic the tree declares with as many type
    /// parameters that constrains the one at <paramref name="position"/> to <c>new()</c>. A server file sees nothing a project that
    /// references the server declares. A call binds a method or a local function of its member; a bare call reaches the methods of
    /// the enclosing types, of the types a static import names, and of their bases, and a call on a type name (no alias, no value of
    /// that name, no static import that may give one) those of that type and its bases. Any other call may bind any method of the
    /// name (an extension method takes a value), and a name that is not called any type, delegate or method.
    /// </summary>
    public bool NewConstrained(GenericNameSyntax generic, TreeFile file, int position)
    {
        var name = generic.Identifier.ValueText;
        var arity = generic.TypeArgumentList.Arguments.Count;
        SyntaxNode called = generic.Parent is MemberAccessExpressionSyntax access && access.Name == generic ? access
            : generic.Parent is MemberBindingExpressionSyntax binding ? binding
            : generic;
        var invoked = called.Parent is InvocationExpressionSyntax invocation && invocation.Expression == called;

        if (invoked && called == generic &&
            generic.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault(member => member is not BaseTypeDeclarationSyntax) is { } enclosing &&
            enclosing.DescendantNodes().OfType<LocalFunctionStatementSyntax>().Any(local => local.Identifier.ValueText == name &&
                local.TypeParameterList?.Parameters.Count == arity && NewAt(local.TypeParameterList, local.ConstraintClauses) is { } at && at[position]))
        {
            return true;
        }

        if (!_newConstrained.TryGetValue(name, out var shapes))
            return false;

        var candidates = shapes.Where(shape => shape.NewAt.Length == arity && shape.NewAt[position] && !(file.Kind == ProjectKind.Server && shape.OutsideServer));
        if (invoked)
        {
            candidates = candidates.Where(shape => !shape.IsType);
            if (Containers(called, file) is { } containers)
                candidates = candidates.Where(shape => shape.Container != null && containers.Contains(shape.Container));
        }

        return candidates.Any();
    }

    /// <summary>The types (with their bases) whose methods the call <paramref name="called"/> may bind, or null when it may bind any (<see cref="NewConstrained"/>).</summary>
    private HashSet<string>? Containers(SyntaxNode called, TreeFile file)
    {
        var statics = file.Root.DescendantNodes().OfType<UsingDirectiveSyntax>().Where(directive => directive.StaticKeyword.ValueText.Length > 0)
            .Concat(SyntaxHelpers.ProjectStaticUsings.TryGetValue(file.Root.SyntaxTree, out var project) ? project : Enumerable.Empty<UsingDirectiveSyntax>())
            .ToList();
        List<string> roots;
        if (called is GenericNameSyntax)
        {
            roots = called.Ancestors().OfType<TypeDeclarationSyntax>().Select(type => type.Identifier.ValueText).ToList();
            foreach (var directive in statics)
            {
                if (directive.Name == null || SyntaxHelpers.BaseClassName(directive.Name) is not { } imported)
                    return null;
                roots.Add(imported);
            }

            if (file.ImportsGameServicesGlobally)
                roots.Add("GameServices");
        }
        else if (called is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax receiver } && _typeIdentities.ContainsKey(receiver.Identifier.ValueText) &&
                 !MayBindValue(called, receiver.Identifier.ValueText) && !SyntaxHelpers.HasAnyAlias(file.Root, receiver.Identifier.ValueText) &&
                 !StaticMayGive(receiver.Identifier.ValueText, statics, file))
        {
            roots = new List<string> { receiver.Identifier.ValueText };
        }
        else
        {
            return null;
        }

        var containers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var root in roots)
        {
            containers.Add(root);
            containers.UnionWith(Ancestors(root));
        }

        return containers;
    }

    /// <summary>
    /// True when a static import of the file may give a member named <paramref name="name"/>: one of a type the tree does not declare,
    /// or of one that, or a base of which, declares a member of that name.
    /// </summary>
    private bool StaticMayGive(string name, IEnumerable<UsingDirectiveSyntax> statics, TreeFile file)
    {
        var imported = statics.Select(directive => directive.Name == null ? null : SyntaxHelpers.BaseClassName(directive.Name)).ToList();
        if (file.ImportsGameServicesGlobally)
            imported.Add("GameServices");
        return imported.Any(type => type == null || !_typeIdentities.ContainsKey(type) ||
                                    Ancestors(type).Prepend(type).Any(declaring => _typeMembers.TryGetValue(declaring, out var members) && members.Contains(name)));
    }

    /// <summary>For each type parameter of <paramref name="list"/>, whether <paramref name="clauses"/> constrain it to <c>new()</c>; null when none is.</summary>
    private static bool[]? NewAt(TypeParameterListSyntax list, SyntaxList<TypeParameterConstraintClauseSyntax> clauses)
    {
        var constrained = list.Parameters.Select(parameter => clauses.Any(clause => clause.Name.Identifier.ValueText == parameter.Identifier.ValueText &&
                                                                                     clause.Constraints.Any(constraint => constraint is ConstructorConstraintSyntax))).ToArray();
        return constrained.Any(isNew => isNew) ? constrained : null;
    }

    /// <summary>True when the receiver of the copy by type that <see cref="IsCopy"/> recognizes in <paramref name="method"/> may be a value.</summary>
    private bool CopyMayCallValue(MethodDeclarationSyntax method) =>
        CopyReceiver(method) is { } receiver && ActivatorMayBeValue(receiver);

    /// <summary>
    /// The names through which code may reach a value of one of <paramref name="types"/> without spelling its type: the types themselves;
    /// the types that derive from one of them, or take or give one through a member C# calls without naming it (an indexer, an operator,
    /// a conversion, <c>Add</c>, <c>Deconstruct</c>, <c>GetEnumerator</c>, <c>Current</c>, <c>GetAwaiter</c>, <c>GetResult</c>), and so on
    /// through those; and every field, property, event, method, local function, delegate, constructor (by its type's name) and primary
    /// constructor parameter whose signature names any of them. Read by simple name, so it holds more than it must.
    /// </summary>
    public IReadOnlySet<string> NamesReaching(IReadOnlyDictionary<string, ContentClass> types)
    {
        if (ReferenceEquals(_reaching.Types, types))
            return _reaching.Names;

        var carriers = new HashSet<string>(types.Keys, StringComparer.Ordinal);
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var (type, links) in _typeLinks)
            {
                if (!carriers.Contains(type) && links.Overlaps(carriers))
                    grew |= carriers.Add(type);
            }
        }

        var names = new HashSet<string>(carriers, StringComparer.Ordinal);
        foreach (var (name, signature) in _signatureNames)
        {
            if (signature.Overlaps(carriers))
                names.Add(name);
        }

        _reaching = (types, names);
        return names;
    }

    // The signatures NamesReaching reads: a member, method or constructor by the type names its signature holds, and a type by its bases
    // and the members C# calls on it without naming them.
    private void AddSignatures(SyntaxNode node)
    {
        switch (node)
        {
            case BaseFieldDeclarationSyntax field:
                foreach (var variable in field.Declaration.Variables)
                    AddSignature(_signatureNames, variable.Identifier.ValueText, field.Declaration.Type);
                break;
            case PropertyDeclarationSyntax property:
                AddSignature(_signatureNames, property.Identifier.ValueText, property.Type);
                if (property.Identifier.ValueText == "Current")
                    AddImplicit(property, property.Type);
                break;
            case EventDeclarationSyntax declaredEvent:
                AddSignature(_signatureNames, declaredEvent.Identifier.ValueText, declaredEvent.Type);
                break;
            case MethodDeclarationSyntax method:
                AddSignature(_signatureNames, method.Identifier.ValueText, method.ReturnType, method.ParameterList, method.ConstraintClauses);
                if (method.Identifier.ValueText is "Add" or "Deconstruct" or "GetEnumerator" or "GetAwaiter" or "GetResult")
                    AddImplicit(method, method.ReturnType, method.ParameterList);
                break;
            case LocalFunctionStatementSyntax local:
                AddSignature(_signatureNames, local.Identifier.ValueText, local.ReturnType, local.ParameterList, local.ConstraintClauses);
                break;
            case DelegateDeclarationSyntax declaredDelegate:
                AddSignature(_signatureNames, declaredDelegate.Identifier.ValueText, declaredDelegate.ReturnType, declaredDelegate.ParameterList, declaredDelegate.ConstraintClauses);
                break;
            case ConstructorDeclarationSyntax constructor:
                AddSignature(_signatureNames, constructor.Identifier.ValueText, null, constructor.ParameterList);
                break;
            case IndexerDeclarationSyntax indexer:
                AddImplicit(indexer, indexer.Type, indexer.ParameterList);
                break;
            case OperatorDeclarationSyntax declaredOperator:
                AddImplicit(declaredOperator, declaredOperator.ReturnType, declaredOperator.ParameterList);
                break;
            case ConversionOperatorDeclarationSyntax conversion:
                AddImplicit(conversion, conversion.Type, conversion.ParameterList);
                break;
            case TypeDeclarationSyntax type:
                foreach (var baseType in type.BaseList?.Types ?? default)
                    AddSignature(_typeLinks, type.Identifier.ValueText, baseType.Type);
                if (type.ParameterList != null)
                {
                    AddSignature(_signatureNames, type.Identifier.ValueText, null, type.ParameterList);
                    foreach (var parameter in type.ParameterList.Parameters)
                        AddSignature(_signatureNames, parameter.Identifier.ValueText, parameter.Type);
                }

                break;
        }
    }

    private void AddImplicit(MemberDeclarationSyntax member, TypeSyntax type, BaseParameterListSyntax? parameters = null)
    {
        if (member.Parent is BaseTypeDeclarationSyntax owner)
            AddSignature(_typeLinks, owner.Identifier.ValueText, type, parameters);
    }

    private static void AddSignature(Dictionary<string, HashSet<string>> map, string name, TypeSyntax? type, BaseParameterListSyntax? parameters = null,
        SyntaxList<TypeParameterConstraintClauseSyntax> constraints = default)
    {
        if (!map.TryGetValue(name, out var names))
            map[name] = names = new HashSet<string>(StringComparer.Ordinal);

        var parts = (parameters?.Parameters.Select(parameter => parameter.Type).OfType<SyntaxNode>() ?? Enumerable.Empty<SyntaxNode>())
            .Concat(constraints.Select(clause => (SyntaxNode)clause)).Prepend(type).OfType<SyntaxNode>();
        foreach (var part in parts)
            names.UnionWith(part.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().Select(simple => simple.Identifier.ValueText));
    }

    /// <summary>True when the tree declares a type named <paramref name="name"/>, and every one of that name is an interface.</summary>
    public bool IsInterfaceOnly(string name) => _interfaces.Contains(name) && !_otherKinds.Contains(name);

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

    /// <summary>
    /// True when <paramref name="invocation"/> is the copy by type of a copy method (<see cref="IsCopy"/>) whose Activator binds no value,
    /// which made content deriving from its type overrides.
    /// </summary>
    internal bool InCopyMethod(SyntaxNode invocation) =>
        invocation.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault() is { Parent: TypeDeclarationSyntax } method && IsCopy(method) && !CopyMayCallValue(method);

    /// <summary>
    /// <c>virtual T M() =&gt; (T)Activator.CreateInstance(GetType());</c>, with an expression or a body of one return; the result may also
    /// be converted with <c>as T</c>, parenthesized or marked <c>!</c>, and the type may be written <c>this.GetType()</c> or <c>base.GetType()</c>.
    /// </summary>
    internal static bool IsCopy(MethodDeclarationSyntax method) => CopyReceiver(method) != null;

    /// <summary>The receiver of the copy by type <paramref name="method"/> returns when it is a copy method (<see cref="IsCopy"/>), else null.</summary>
    private static ExpressionSyntax? CopyReceiver(MethodDeclarationSyntax method)
    {
        if (method.ParameterList.Parameters.Count != 0 || !method.Modifiers.Any(modifier => modifier.ValueText is "virtual" or "override"))
            return null;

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
            ArgumentList.Arguments: [{ Expression: var type }]
        } && SyntaxHelpers.IsOwnGetType(type) && SyntaxHelpers.IsActivatorType(receiver) ? receiver : null;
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
