using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SWLOR.ContentInjection;

/// <summary>
/// Classifies the classes of the converted content files and finds what each reaches (MaintainabilityRefactorContentInjection.md,
/// "What the tool does"): a static class, a class of static members only, or a registered one is a candidate singleton, which
/// becomes one when a member reaches a service; any other class is made content. A member reaches a service when it names one
/// (bare, through the <c>GameServices</c> import, or <c>GameServices.X</c>), calls a member of a singleton that becomes an instance
/// member, or calls one of its own members that reaches one, solved to a fixed point over every class. Then each class gets the
/// services its constructor takes, <c>Content</c> when it creates made content with services, and the refusals that need a person.
/// </summary>
internal static class ContentAnalyzer
{
    /// <summary>The most services a class takes (target 2): constructor service parameters, the factory and singletons counting one each.</summary>
    public const int MaximumServices = 10;

    /// <summary>
    /// Analyzes until no class is newly refused: a refused class stays as it is (a refused singleton keeps its static members, a refused
    /// made type keeps its constructors), so the classes that call or create it must not convert against the shape it would have had.
    /// Each pass runs on a fresh description with the refused classes held as they are. <paramref name="holds"/> are classes the caller
    /// holds from the start (full name to the refusals that say why): singletons a caller elsewhere cannot take.
    /// </summary>
    public static ContentAnalysis Analyze(IReadOnlyList<TreeFile> converted, NameTable names, IReadOnlyDictionary<string, IReadOnlyList<Refusal>>? holds = null,
        Func<DeclarationIndex>? declarations = null)
    {
        var held = new Dictionary<string, IReadOnlyList<Refusal>>(holds ?? new Dictionary<string, IReadOnlyList<Refusal>>(), StringComparer.Ordinal);
        while (true)
        {
            var analysis = AnalyzeOnce(converted, names, held, declarations);
            var newlyRefused = analysis.Classes.Where(type => type.Refusals.Count > 0 && !held.ContainsKey(type.FullName)).ToList();
            if (newlyRefused.Count == 0)
                return analysis;

            foreach (var type in newlyRefused)
                held[type.FullName] = type.Refusals.ToList();
        }
    }

    private static ContentAnalysis AnalyzeOnce(IReadOnlyList<TreeFile> converted, NameTable names, IReadOnlyDictionary<string, IReadOnlyList<Refusal>> held,
        Func<DeclarationIndex>? index)
    {
        // The parts of a partial class (same namespace and name, every declaration partial) are one class.
        var declarations = converted
            .SelectMany(file => file.Root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(SyntaxHelpers.IsTopLevel)
                .Select(syntax => new ContentClassPart(file, syntax)))
            .ToList();
        var classes = new List<ContentClass>();
        foreach (var group in declarations.GroupBy(part => SyntaxHelpers.NamespaceOf(part.Syntax) + "." + part.Syntax.Identifier.ValueText + "`" + (part.Syntax.TypeParameterList?.Parameters.Count ?? 0), StringComparer.Ordinal))
        {
            var parts = group.ToList();
            if (parts.Count > 1 && parts.All(part => part.Syntax.Modifiers.Any(SyntaxKind.PartialKeyword)))
                classes.Add(Describe(OrderParts(parts), names, index));
            else
                classes.AddRange(parts.Select(part => Describe(new[] { part }, names, index)));
        }

        // A partial class converts only with every part: a part the list leaves out would keep calling members that become instance members.
        if (index != null)
        {
            foreach (var type in classes.Where(type => type.Syntax.Modifiers.Any(SyntaxKind.PartialKeyword)))
            {
                var listed = type.Parts.Select(part => part.File.RelativePath).ToHashSet(StringComparer.Ordinal);
                var omitted = index().PartialFiles(DeclarationIndex.PartialKey(type.Syntax)).Where(path => !listed.Contains(path)).OrderBy(path => path, StringComparer.Ordinal).ToList();
                if (omitted.Count > 0)
                    type.Refusals.Add(type.Refuse(type.Syntax, $"{type.Name} is a partial class and {omitted[0]} holds another part that the list leaves out: list every file of its parts in tools/Refactor/ContentInjection.json."));
            }
        }

        foreach (var group in classes.GroupBy(type => type.Name, StringComparer.Ordinal).Where(group => group.Count() > 1))
        {
            foreach (var type in group)
            {
                type.Refusals.Add(type.Refuse(type.Syntax,
                    $"{type.Name} is the name of {group.Count()} converted classes; the tool finds creation sites and callers by simple name, so it converts none of them."));
            }
        }

        foreach (var type in classes)
        {
            if (!held.TryGetValue(type.FullName, out var refusals))
                continue;
            type.IsHeld = true;
            foreach (var refusal in refusals.Where(refusal => !type.Refusals.Contains(refusal)))
                type.Refusals.Add(refusal);
        }

        var byName = classes.GroupBy(type => type.Name, StringComparer.Ordinal).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
        foreach (var type in classes)
            type.Base = type.BaseName != null && byName.TryGetValue(type.BaseName, out var baseClass) ? baseClass : null;

        foreach (var type in classes.Where(type => type.IsSingletonCandidate))
            names.AddSingleton(type.FullName);

        foreach (var type in classes)
            Collect(type, names, index);

        Reach(classes, byName, names);
        foreach (var type in classes)
            Needs(type, byName, names);

        AddContent(classes, byName, names);
        RefuseCycles(classes, byName);
        foreach (var type in classes.Where(type => !type.IsHeld && (type.CtorServices.Count > MaximumServices || type.IsSingleton && type.Needed.Count > MaximumServices)))
            type.Refusals.Add(type.Refuse(type.Syntax, $"{type.Name} would take {Math.Max(type.CtorServices.Count, type.Needed.Count)} services, more than {MaximumServices}: split it first."));

        // A primary constructor would stay beside the constructor with services the tool writes, and both may take the same values
        // (Content.Create<X>() then matches two); the tool does not fold one into the other.
        foreach (var type in classes.Where(type => !type.IsHeld && (type.CtorServices.Count > 0 || type.IsSingleton)))
        {
            if (type.Parts.FirstOrDefault(part => part.Syntax.ParameterList != null) is { } primary)
                type.Refusals.Add(type.Refuse(primary.Syntax.ParameterList!, $"{type.Name} has a primary constructor, which would stay beside the constructor with services the tool writes: make it an ordinary constructor first."));
        }

        if (index != null)
        {
            foreach (var type in classes.Where(type => !type.IsHeld && type.IsMadeWithServices && !type.Parts.Any(part => part.Syntax.Modifiers.Any(SyntaxKind.AbstractKeyword))))
                AddCopies(type, index());
        }

        return new ContentAnalysis(classes, names, Array.Empty<Refusal>());
    }

    private static readonly HashSet<string> MutableCollections = new(StringComparer.Ordinal)
    {
        "Dictionary", "List", "HashSet", "Queue", "Stack", "SortedDictionary", "SortedList", "SortedSet", "LinkedList", "ConcurrentDictionary", "ConcurrentQueue", "ConcurrentStack",
        "ConcurrentBag", "StringBuilder", "Random", "IDictionary", "IList", "ISet", "ICollection"
    };

    /// <summary>
    /// A field type of a collection or other object that can change (<see cref="MutableCollections"/>), however it is written:
    /// bare, qualified (<c>System.Collections.Generic.Dictionary&lt;K, V&gt;</c>, <c>global::</c>), nullable, or through a using alias.
    /// An array of any element type and rank is one too: its elements can be set.
    /// </summary>
    /// <summary>
    /// True when a property keeps a value of its own: an accessor of it has no body (an auto accessor) or reads the <c>field</c>
    /// keyword. A property whose accessors all have bodies and no <c>field</c> computes its value, and any state it reads is a field
    /// the field rules see.
    /// </summary>
    private static bool IsStored(PropertyDeclarationSyntax property) =>
        property.AccessorList is { } accessors && accessors.Accessors.Any(accessor => accessor.Body == null && accessor.ExpressionBody == null) ||
        property.DescendantNodes().OfType<FieldExpressionSyntax>().Any();

    private static bool IsMutableCollection(TypeSyntax type)
    {
        if (type is NullableTypeSyntax nullable)
            type = nullable.ElementType;
        if (type is ArrayTypeSyntax)
            return true;
        var name = SyntaxHelpers.BaseClassName(type);
        if (name != null && !MutableCollections.Contains(name) && type is IdentifierNameSyntax && SyntaxHelpers.AliasTarget(type, name) is { } aliased)
            name = aliased;
        return name != null && MutableCollections.Contains(name);
    }

    /// <summary>
    /// The copy methods of its bases (<see cref="CopyMethod"/>) a made type with services does not override: the conversion writes an
    /// override that passes its services when it has a constructor that takes services only ("Who builds what", <c>StatusEffectBase.Clone</c>),
    /// else the type is refused.
    /// </summary>
    private static void AddCopies(ContentClass type, DeclarationIndex declarations)
    {
        if (declarations.AmbiguousCopyChain(type.Name) is { } ambiguous)
        {
            type.Refusals.Add(type.Refuse(type.Syntax, $"{type.Name} takes services and a base of it copies by type (Activator.CreateInstance(GetType())), but the tree declares more than one type named {ambiguous}, " +
                                                       "and the tool reads bases and overrides by simple name: override the copy by hand."));
            return;
        }

        foreach (var copy in declarations.CopyMethods(type.Name))
        {
            // Only a method of the same name and arity overrides or hides the copy: Clone() leaves Clone<T>() inherited.
            var declared = type.AllMembers.OfType<MethodDeclarationSyntax>()
                .Where(method => method.Identifier.ValueText == copy.Name && method.ParameterList.Parameters.Count == 0 && DeclarationIndex.Arity(method) == copy.Arity).ToList();
            if (declarations.IsOverloadedCopy(type.Name, copy))
            {
                type.Refusals.Add(type.Refuse(type.Syntax, $"{type.Name} takes services, and its bases declare more than one {copy.Name} that copies by type (Activator.CreateInstance(GetType())): override them by hand."));
                continue;
            }

            if (declarations.HidesCopy(type.Name, copy))
            {
                type.Refusals.Add(type.Refuse(type.Syntax, $"{type.Name} takes services, and a type in its bases declares {copy.Name} without override beside {copy.Owner}.{copy.Name}, which copies by type (Activator.CreateInstance(GetType())): override {copy.Name} by hand."));
                continue;
            }

            var overrides = declared.Where(method => method.Modifiers.Any(SyntaxKind.OverrideKeyword)).ToList();
            if (overrides.Any(method => method.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Any(access => access.Expression is BaseExpressionSyntax && access.Name.Identifier.ValueText == copy.Name)))
            {
                type.Refusals.Add(type.Refuse(type.Syntax, $"{type.Name} takes services, and its override of {copy.Name} still calls the base copy by type (Activator.CreateInstance(GetType())): override {copy.Name} by hand."));
                continue;
            }

            if (overrides.Count > 0)
                continue;

            if (declared.Count > 0)
            {
                // A same-named method that does not override leaves the base's copy by type in the virtual slot.
                type.Refusals.Add(type.Refuse(type.Syntax, $"{type.Name} takes services, and declares {copy.Name} without overriding {copy.Owner}.{copy.Name}, which copies it with " +
                                                           "Activator.CreateInstance(GetType()): override it by hand."));
                continue;
            }

            if (declarations.IsChainedBetween(type.Name, copy))
            {
                type.Refusals.Add(type.Refuse(type.Syntax, $"{type.Name} takes services, and a base type overrides {copy.Owner}.{copy.Name} but still calls the base copy by type (Activator.CreateInstance(GetType())): override {copy.Name} by hand."));
                continue;
            }

            if (!copy.Generic && type.Syntax.TypeParameterList == null && !declarations.ReturnTypeResolves(copy))
            {
                type.Refusals.Add(type.Refuse(type.Syntax, $"{type.Name} takes services, and {copy.Owner}.{copy.Name} returns {copy.ReturnType}, a type the generated override cannot import: override {copy.Name} by hand."));
                continue;
            }

            if (type.Syntax.TypeParameterList != null)
            {
                type.Refusals.Add(type.Refuse(type.Syntax, $"{type.Name} is generic and takes services, and {copy.Owner}.{copy.Name} copies it with Activator.CreateInstance(GetType()): override {copy.Name} by hand."));
                continue;
            }

            if (copy.Generic)
            {
                type.Refusals.Add(type.Refuse(type.Syntax, $"{type.Name} takes services, and {copy.Owner}.{copy.Name} is a generic method that copies it with Activator.CreateInstance(GetType()): override {copy.Name} by hand."));
                continue;
            }

            if (type.Base?.CtorServices.Count > 0 || !ContentRewriter.ValueShapes(type).Any(shape => ContentRewriter.Fits(shape, 0)))
            {
                type.Refusals.Add(type.Refuse(type.Syntax, $"{type.Name} takes services, and {copy.Owner}.{copy.Name} copies it with Activator.CreateInstance(GetType()), " +
                                                           $"which needs a constructor without parameters: override {copy.Name} by hand."));
                continue;
            }

            type.Copies.Add(copy);
        }
    }

    /// <summary>The parts of a partial class, the one that gets the added properties and constructor first: a part that already has an injected service or an instance constructor, else the part in the file named like the class, else the first by path.</summary>
    private static IReadOnlyList<ContentClassPart> OrderParts(IReadOnlyList<ContentClassPart> parts)
    {
        var name = parts[0].Syntax.Identifier.ValueText;
        return parts
            .OrderBy(part => part.Syntax.Members.Any(member => member is ConstructorDeclarationSyntax constructor && !constructor.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                                                               member is PropertyDeclarationSyntax property && IsInjectedShape(property)) ? 0 : 1)
            .ThenBy(part => Path.GetFileNameWithoutExtension(part.File.RelativePath) == name ? 0 : 1)
            .ThenBy(part => part.File.RelativePath, StringComparer.Ordinal)
            .ThenBy(part => part.Syntax.SpanStart)
            .ToList();
    }

    private static ContentClass Describe(IReadOnlyList<ContentClassPart> parts, NameTable names, Func<DeclarationIndex>? index)
    {
        var type = new ContentClass(parts, SyntaxHelpers.NamespaceOf(parts[0].Syntax));

        // A declaration may name its base class only first in its base list, so the rest are interfaces; of the parts' first names, one
        // that starts I and a capital or that the tree declares only as an interface is an interface too. Parts that still name two
        // others leave the tool unable to tell which is the base class.
        var candidates = parts.Select(part => part.Syntax.BaseList?.Types.FirstOrDefault()?.Type).OfType<TypeSyntax>()
            .Select(SyntaxHelpers.BaseClassName).OfType<string>()
            .Where(name => !(name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1])) && index?.Invoke().IsInterfaceOnly(name) != true)
            .Distinct(StringComparer.Ordinal).ToList();
        type.BaseName = candidates.FirstOrDefault();
        if (candidates.Count > 1)
        {
            type.Refusals.Add(type.Refuse(type.Syntax, $"The parts of {type.Name} name {string.Join(" and ", candidates)} first in their base lists, and the tool cannot tell which " +
                                                       "is its base class and which an interface: list the interfaces after the base class in the part that names it."));
        }

        var serviceTypes = names.Names.Values.GroupBy(service => service.Type, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        foreach (var member in type.AllMembers)
        {
            foreach (var name in SyntaxHelpers.MemberNames(member))
                type.DeclaredNames.Add(name);

            if (member is PropertyDeclarationSyntax property && IsInjectedShape(property) &&
                SyntaxHelpers.SimpleName(property.Type) is { } typeName && serviceTypes.TryGetValue(typeName, out var service))
            {
                type.Injected[property.Identifier.ValueText] = service;
            }

            switch (member)
            {
                case FieldDeclarationSyntax field:
                    foreach (var variable in field.Declaration.Variables)
                        type.Members.Add(new ContentMember(member, variable.Identifier.ValueText, SyntaxHelpers.IsStatic(member)));
                    break;
                case ConstructorDeclarationSyntax constructor:
                    var isStatic = constructor.Modifiers.Any(SyntaxKind.StaticKeyword);
                    type.Members.Add(new ContentMember(member, isStatic ? ".cctor" : ".ctor", isStatic));
                    break;
                case BaseTypeDeclarationSyntax or DelegateDeclarationSyntax:
                    break;
                default:
                    var memberNames = SyntaxHelpers.MemberNames(member).ToArray();
                    type.Members.Add(new ContentMember(member, memberNames.Length > 0 ? memberNames[0] : member.Kind().ToString(), SyntaxHelpers.IsStatic(member)));
                    break;
            }
        }

        var instanceMembers = type.Members.Where(member => !member.IsStatic && !type.Injected.ContainsKey(member.Name)).ToArray();
        type.IsSingletonCandidate = parts.Any(part => part.Syntax.Modifiers.Any(SyntaxKind.StaticKeyword)) ||
                                    names.RegisteredSingletons.Contains(type.FullName) ||
                                    !parts.Any(part => part.Syntax.Modifiers.Any(SyntaxKind.AbstractKeyword)) && type.BaseName == null && type.Members.Count > 0 &&
                                    instanceMembers.All(member => member.Name == ".ctor");
        return type;
    }

    /// <summary><c>private T Name { get; }</c>: the shape of an injected service.</summary>
    private static bool IsInjectedShape(PropertyDeclarationSyntax property) =>
        property.Modifiers.Count == 1 && property.Modifiers[0].IsKind(SyntaxKind.PrivateKeyword) && property.Initializer == null &&
        property.ExpressionBody == null && property.AccessorList is { Accessors: [{ Body: null, ExpressionBody: null } accessor] } &&
        accessor.IsKind(SyntaxKind.GetAccessorDeclaration);

    /// <summary>
    /// The names each member reaches, its own members it names and the singleton members it calls. A name a base class of the tree gives
    /// the class (<see cref="DeclarationIndex.InheritedNames"/>) binds that member before a service or a singleton, and the injected
    /// property of the name would hide it, so such a reach is refused.
    /// </summary>
    private static void Collect(ContentClass type, NameTable names, Func<DeclarationIndex>? index)
    {
        var inherited = type.BaseName == null || index == null ? new HashSet<string>() : index().InheritedNames(type.Name);
        void RefuseInherited(SyntaxNode site, string name) =>
            type.Refusals.Add(type.Refuse(site, $"{name} here may be the member {name} that a base class of {type.Name} declares, and an injected {name} would hide it: " +
                                                "rename the member first."));

        foreach (var member in type.Members)
        {
            // A local hides a member, service or singleton of its name only where it is in scope (SyntaxHelpers.LocalInScope). Where the
            // tool cannot tell, a bare name or a singleton receiver is read as the member, service or singleton: that adds a property and
            // edits nothing there, so the local keeps binding where it is in scope. A receiver named like the class is rewritten, so there
            // it is refused.
            var locals = SyntaxHelpers.DeclaredLocals(member.Node);
            bool? LocalAt(IdentifierNameSyntax site) =>
                locals.Contains(site.Identifier.ValueText) ? SyntaxHelpers.LocalInScope(member.Node, site, site.Identifier.ValueText) : false;
            bool IsLocal(IdentifierNameSyntax site) => LocalAt(site) == true;

            // The leftmost name of a GameServices receiver (GameServices, an alias of it, or the first part of its namespace) binds a
            // local, parameter or member of that name before any type, namespace or alias: true when the receiver is the accessor, false
            // when a local in scope or a member of the class takes the name, null when the tool cannot tell (a local whose scope it
            // cannot read, or a member an enclosing type, a primary constructor or a base class of the tree may give).
            bool? AccessorAt(ExpressionSyntax receiver)
            {
                if (SyntaxHelpers.LeadingName(receiver) is not { } leading)
                    return true;

                var leadingName = leading.Identifier.ValueText;
                var local = LocalAt(leading);
                if (local != false)
                    return local == true ? false : null;
                if (type.DeclaredNames.Contains(leadingName))
                    return false;

                return inherited.Contains(leadingName) || index?.Invoke().MayBindMember(leading, leadingName) == true ? null : true;
            }

            foreach (var identifier in member.Node.DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                if (SyntaxHelpers.InsideNameof(identifier))
                    continue;

                var name = identifier.Identifier.ValueText;
                if (identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier)
                {
                    var accessor = SyntaxHelpers.IsAccessor(access.Expression) ? AccessorAt(access.Expression) : false;
                    if (accessor == null)
                    {
                        type.Refusals.Add(type.Refuse(access.Expression, $"{SyntaxHelpers.LeadingName(access.Expression)!.Identifier.ValueText} here may be a value of that name " +
                                                                         $"or lead to the services accessor {access.Expression}, which the tool does not tell apart: rename the value first."));
                    }
                    else if (accessor == true)
                    {
                        if (names.TryGet(name, out var explicitService) && !explicitService.IsSingleton)
                        {
                            member.Lookups.Add(name);
                            member.ExplicitAccesses.Add(access);
                        }
                    }
                    else if (access.Expression is IdentifierNameSyntax receiver)
                    {
                        var receiverName = receiver.Identifier.ValueText;
                        if (receiverName == type.Name)
                        {
                            var local = LocalAt(receiver);
                            if (local == null)
                                type.Refusals.Add(type.Refuse(receiver, $"{receiverName} here may be a local of that name or the class {type.Name}, which the tool does not tell apart: " +
                                                                        "rename the local first."));
                            else if (local == false)
                                member.OwnReferences.Add((access, name, SyntaxHelpers.IsInvoked(access), true));
                        }
                        else if (!type.DeclaredNames.Contains(receiverName) && names.TryGet(receiverName, out var singleton) && singleton.IsSingleton && !IsLocal(receiver))
                        {
                            if (inherited.Contains(receiverName))
                                RefuseInherited(receiver, receiverName);
                            else
                                member.SingletonCalls.Add((receiverName, name, access, SyntaxHelpers.IsInvoked(access)));
                        }
                    }

                    continue;
                }

                if (identifier.Parent is QualifiedNameSyntax qualified && qualified.Right == identifier || identifier.Parent is MemberBindingExpressionSyntax)
                    continue;
                if (locals.Contains(name) && (!type.DeclaredNames.Contains(name) && !names.TryGet(name, out _) || IsLocal(identifier)))
                    continue;

                if (type.DeclaredNames.Contains(name))
                {
                    if (type.Injected.TryGetValue(name, out var held))
                        member.Lookups.Add(held.Name);
                    else
                        member.OwnReferences.Add((identifier, name, SyntaxHelpers.IsInvoked(identifier), false));
                    continue;
                }

                if (SyntaxHelpers.IsReceiver(identifier) && name != type.Name && names.TryGet(name, out var service) && !service.IsSingleton && !SyntaxHelpers.IsAliased(identifier))
                {
                    if (inherited.Contains(name))
                        RefuseInherited(identifier, name);
                    else
                        member.Lookups.Add(name);
                }
            }
        }

        foreach (var nested in type.AllMembers.OfType<BaseTypeDeclarationSyntax>())
        {
            if (nested.DescendantNodes().OfType<IdentifierNameSyntax>().Any(identifier =>
                    SyntaxHelpers.IsReceiver(identifier) && names.TryGet(identifier.Identifier.ValueText, out _) && !SyntaxHelpers.IsAliased(identifier) ||
                    identifier.Parent is MemberAccessExpressionSyntax access && SyntaxHelpers.IsAccessor(access.Expression)))
            {
                type.Refusals.Add(type.Refuse(nested, $"{type.Name}.{nested.Identifier.ValueText} is a nested type that reaches a service: move it out, or make it a collaborator the class passes its services to."));
            }
        }
    }

    /// <summary>Which members reach a service, to a fixed point over every class; a candidate singleton's reaching members become instance members.</summary>
    private static void Reach(IReadOnlyList<ContentClass> classes, IReadOnlyDictionary<string, ContentClass> byName, NameTable names)
    {
        foreach (var type in classes.Where(type => type.IsSingletonCandidate))
        {
            foreach (var member in type.Members.Where(member => !member.IsStatic && member.Name != ".ctor" && !type.Injected.ContainsKey(member.Name)))
            {
                member.Reaches = true;
                type.InstanceMembers.Add(member.Name);
            }
        }

        // A held class stays as its text is: its static members stay static, whatever they reach.

        bool changed;
        do
        {
            changed = false;
            foreach (var type in classes.Where(type => !type.IsHeld))
            {
                foreach (var member in type.Members.Where(member => !member.Reaches))
                {
                    var reaches = member.Lookups.Count > 0 ||
                                  member.SingletonCalls.Any(call => BecomesInstance(call.Singleton, call.Member, byName, names)) ||
                                  member.OwnReferences.Any(reference => type.Members.Any(other => other.Name == reference.Member && other.Reaches));
                    if (!reaches)
                        continue;

                    member.Reaches = true;
                    changed = true;
                    if (type.IsSingletonCandidate && member.Name is not ".ctor" and not ".cctor")
                        type.InstanceMembers.Add(member.Name);
                }
            }
        }
        while (changed);
    }

    /// <summary>True when <paramref name="member"/> of the singleton named <paramref name="singleton"/> is (or becomes) an instance member.</summary>
    public static bool BecomesInstance(string singleton, string member, IReadOnlyDictionary<string, ContentClass> byName, NameTable names)
    {
        if (byName.TryGetValue(singleton, out var type))
            return type.IsSingletonCandidate && type.InstanceMembers.Contains(member);

        return names.TryGet(singleton, out var service) && service.IsSingleton && names.RegisteredSingletons.Contains(service.FullType);
    }

    /// <summary>The services a class takes, and what keeps it from converting.</summary>
    private static void Needs(ContentClass type, IReadOnlyDictionary<string, ContentClass> byName, NameTable names)
    {
        foreach (var held in type.Injected.Values)
            type.Needed.Add(held.Name);

        if (type.IsHeld)
            return;

        var builtOnce = BuiltOnce(type);
        if (type.IsSingletonCandidate)
        {
            if (!type.IsSingleton)
                return;

            foreach (var member in type.Members.Where(member => member.Reaches))
                AddReached(type, member, builtOnce, byName, names);

            foreach (var member in type.Members)
            {
                var node = member.Node;
                if (member.Reaches && member.IsStatic && node is FieldDeclarationSyntax)
                    type.Refusals.Add(type.Refuse(node, $"The static field {type.Name}.{member.Name} reads a service in its initializer: move the read to first use."));
                else if (member.Reaches && node is PropertyDeclarationSyntax { Initializer: not null })
                    type.Refusals.Add(type.Refuse(node, $"The static property {type.Name}.{member.Name} reads a service in its initializer: move the read to first use."));
                else if (member.Reaches && member.Name == ".cctor")
                    type.Refusals.Add(type.Refuse(node, $"The static constructor of {type.Name} reaches a service: move that work to first use."));
                else if (member.Reaches && node is MethodDeclarationSyntax method && method.ParameterList.Parameters.FirstOrDefault()?.Modifiers.Any(SyntaxKind.ThisKeyword) == true)
                    type.Refusals.Add(type.Refuse(node, $"The extension method {type.Name}.{member.Name} reaches a service: an extension method cannot be an instance member."));
                else if (member.Name == ".ctor" && !type.Injected.Any() && !names.RegisteredSingletons.Contains(type.FullName))
                    type.Refusals.Add(type.Refuse(node, $"{type.Name} becomes a content singleton but declares a constructor of its own: remove it first."));

                if (node is FieldDeclarationSyntax { } field && member.IsStatic && !field.Modifiers.Any(SyntaxKind.ConstKeyword) && !field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword))
                    type.Refusals.Add(type.Refuse(node, $"{type.Name}.{member.Name} is runtime state of a content singleton: move it to a service first."));
                if (node is FieldDeclarationSyntax readonlyField && member.IsStatic && readonlyField.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) && IsMutableCollection(readonlyField.Declaration.Type))
                    type.Refusals.Add(type.Refuse(node, $"{type.Name}.{member.Name} is a static readonly collection that can change, which stays shared when the class becomes a content singleton: move it to a service first."));
                if (node is PropertyDeclarationSyntax stored && member.IsStatic && IsStored(stored))
                {
                    if (stored.AccessorList?.Accessors.Any(accessor => !accessor.IsKind(SyntaxKind.GetAccessorDeclaration)) == true)
                        type.Refusals.Add(type.Refuse(node, $"{type.Name}.{member.Name} is runtime state of a content singleton: move it to a service first."));
                    else if (IsMutableCollection(stored.Type))
                        type.Refusals.Add(type.Refuse(node, $"{type.Name}.{member.Name} is a static get-only collection property that can change, which stays shared when the class " +
                                                            "becomes a content singleton: move it to a service first."));
                }
            }

            foreach (var staticEvent in type.AllMembers.Where(node => node is EventFieldDeclarationSyntax or EventDeclarationSyntax && node.Modifiers.Any(SyntaxKind.StaticKeyword)))
                type.Refusals.Add(type.Refuse(staticEvent, $"{type.Name} declares a static event, which keeps its subscribers across container lifetimes: move it to a service first."));

            foreach (var member in type.Members)
            {
                foreach (var reference in member.OwnReferences.Where(reference => !reference.Invoked && !IsBuiltOnce(builtOnce, member, reference.Node)))
                {
                    if (type.Members.Any(other => other.Name == reference.Member && other.IsMethod && other.IsStatic && other.Reaches))
                        type.Refusals.Add(type.Refuse(reference.Node, $"{type.Name}.{reference.Member} becomes an instance method and is used as a method group here: write a lambda (a method group of an instance method allocates a delegate on each use)."));
                }
            }
        }
        else
        {
            foreach (var member in type.Members)
            {
                if (member.IsStatic && member.Reaches && IsPrivateHelper(member))
                {
                    // Only the class calls it, and every caller in the class reaches a service too, so it is (or becomes) an instance member.
                    type.StaticToInstance.Add(member.Name);
                    AddReached(type, member, builtOnce, byName, names);
                    continue;
                }

                if (member.IsStatic && member.Reaches)
                {
                    type.Refusals.Add(type.Refuse(member.Node, $"The static member {type.Name}.{member.Name} of made content reaches a service: move it (and its state) to a singleton or service; a handler there is renamed in HandlerRenames.txt."));
                    continue;
                }

                if (!member.IsStatic && member.Reaches && member.Node is FieldDeclarationSyntax or PropertyDeclarationSyntax { Initializer: not null })
                {
                    type.Refusals.Add(type.Refuse(member.Node, $"The field initializer of {type.Name}.{member.Name} reads a service: an initializer runs before the constructor sets the service; move the read into the constructor."));
                    continue;
                }

                if (member.Node is ConstructorDeclarationSyntax { Initializer: { } calls } && calls.ArgumentList.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Any(access =>
                        access.Expression is IdentifierNameSyntax receiver && byName.TryGetValue(receiver.Identifier.ValueText, out var called) && called != type && called.IsSingleton))
                {
                    type.Refusals.Add(type.Refuse(calls, $"The constructor initializer of {type.Name} calls a singleton that becomes an instance: it runs before the constructor sets the property, so read it from the constructor's parameter by hand."));
                    continue;
                }

                if (member.Node is ConstructorDeclarationSyntax { Initializer: { } initializer } constructor && ReadsService(initializer, constructor, names))
                {
                    type.Refusals.Add(type.Refuse(initializer, $"The constructor initializer of {type.Name} reads a service: it runs before the constructor sets the service; read it from the constructor's parameter by hand."));
                    continue;
                }

                if (!member.IsStatic)
                    AddReached(type, member, builtOnce, byName, names);
            }

            foreach (var member in type.Members)
            {
                foreach (var reference in member.OwnReferences.Where(reference => !reference.Invoked && type.StaticToInstance.Contains(reference.Member) && !IsBuiltOnce(builtOnce, member, reference.Node)))
                    type.Refusals.Add(type.Refuse(reference.Node, $"{type.Name}.{reference.Member} becomes an instance method and is used as a method group here: write a lambda (a method group of an instance method allocates a delegate on each use)."));
            }
        }
    }

    /// <summary>True when the arguments of a <c>: this(...)</c> or <c>: base(...)</c> look a service up, by its name or through <c>GameServices</c>.</summary>
    private static bool ReadsService(ConstructorInitializerSyntax initializer, ConstructorDeclarationSyntax constructor, NameTable names)
    {
        var locals = SyntaxHelpers.DeclaredLocals(constructor);
        return initializer.ArgumentList.DescendantNodes().OfType<IdentifierNameSyntax>().Any(identifier =>
            identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier && SyntaxHelpers.IsAccessor(access.Expression) ||
            SyntaxHelpers.IsReceiver(identifier) && names.TryGet(identifier.Identifier.ValueText, out var service) && !service.IsSingleton && !SyntaxHelpers.IsAliased(identifier) &&
            !(locals.Contains(identifier.Identifier.ValueText) && SyntaxHelpers.LocalInScope(constructor, identifier, identifier.Identifier.ValueText) == true));
    }

    /// <summary>A private static method that is no handler and no extension method: only its own class calls it.</summary>
    private static bool IsPrivateHelper(ContentMember member) =>
        member.Node is MethodDeclarationSyntax method &&
        !method.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword) || modifier.IsKind(SyntaxKind.InternalKeyword) || modifier.IsKind(SyntaxKind.ProtectedKeyword)) &&
        method.AttributeLists.Count == 0 &&
        method.ParameterList.Parameters.FirstOrDefault()?.Modifiers.Any(SyntaxKind.ThisKeyword) != true;

    /// <summary>
    /// The methods of a definition (a class whose base list names an <c>I...Definition</c> interface, which discovery builds once at
    /// boot and at each reload) that run only while it is built: its public parameterless <c>Build*</c> methods, and the private
    /// methods only they call, outside a lambda. A delegate made there is made once per build, so a method group over an instance
    /// method costs nothing per use.
    /// </summary>
    private static HashSet<string> BuiltOnce(ContentClass type)
    {
        var built = new HashSet<string>(StringComparer.Ordinal);
        var isDefinition = type.Parts.Any(part => part.Syntax.BaseList?.Types.Any(baseType =>
            SyntaxHelpers.SimpleName(baseType.Type) is { Length: > 1 } name && name[0] == 'I' && char.IsUpper(name[1]) && name.EndsWith("Definition", StringComparison.Ordinal)) == true);
        if (!isDefinition)
            return built;

        // A name with several overloads is tracked by neither: the references are recorded by name, so an overload that runs per use
        // would be taken for the one that runs once.
        var overloaded = type.Members.Where(member => member.Node is MethodDeclarationSyntax).GroupBy(member => member.Name)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var member in type.Members.Where(member => !overloaded.Contains(member.Name)))
        {
            if (member.Node is MethodDeclarationSyntax { ParameterList.Parameters.Count: 0 } method && !member.IsStatic &&
                member.Name.StartsWith("Build", StringComparison.Ordinal) && method.Modifiers.Any(SyntaxKind.PublicKeyword))
                built.Add(member.Name);
        }

        bool changed;
        do
        {
            changed = false;
            foreach (var member in type.Members.Where(member => !built.Contains(member.Name) && !overloaded.Contains(member.Name) && IsPrivateHelper(member)))
            {
                var uses = type.Members.SelectMany(other => other.OwnReferences.Where(reference => reference.Member == member.Name).Select(reference => (Caller: other, reference.Node, reference.Invoked))).ToList();
                if (uses.Count == 0 || !uses.All(use => use.Invoked && IsBuiltOnce(built, use.Caller, use.Node)))
                    continue;

                built.Add(member.Name);
                changed = true;
            }
        }
        while (changed);

        return built;
    }

    /// <summary>True when <paramref name="node"/> in <paramref name="member"/> runs only while the definition is built (outside a lambda or local function).</summary>
    private static bool IsBuiltOnce(HashSet<string> builtOnce, ContentMember member, SyntaxNode node) =>
        builtOnce.Contains(member.Name) &&
        !node.Ancestors().TakeWhile(ancestor => ancestor != member.Node).Any(ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);

    private static void AddReached(ContentClass type, ContentMember member, HashSet<string> builtOnce, IReadOnlyDictionary<string, ContentClass> byName, NameTable names)
    {
        foreach (var lookup in member.Lookups)
            type.Needed.Add(lookup);

        foreach (var call in member.SingletonCalls)
        {
            if (!BecomesInstance(call.Singleton, call.Member, byName, names))
                continue;

            type.Needed.Add(call.Singleton);
            if (!call.Invoked && !IsBuiltOnce(builtOnce, member, call.Node))
                type.Refusals.Add(type.Refuse(call.Node, $"{call.Singleton}.{call.Member} becomes an instance method and is used as a method group here: write a lambda."));
        }
    }

    /// <summary>
    /// The constructor services of every class (the base's, then its own) and <c>Content</c> for each class that creates made content
    /// with services, to a fixed point (taking <c>Content</c> can make a type one that takes services).
    /// </summary>
    private static void AddContent(IReadOnlyList<ContentClass> classes, IReadOnlyDictionary<string, ContentClass> byName, NameTable names)
    {
        bool changed;
        do
        {
            foreach (var type in classes)
                type.CtorServices.Clear();
            foreach (var type in classes)
                CtorServices(type, names, new HashSet<ContentClass>());

            changed = false;
            var made = classes.Where(type => type.IsMadeWithServices).Select(type => type.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var type in classes.Where(type => !type.IsHeld && !type.Needed.Contains(ServiceName.ContentName)))
            {
                // An explicit new X(...) and a target-typed new(...) the syntax types as X both build X. One that already passes the
                // services X takes (ContentRewriter.PassesServices) stays as written and needs no factory.
                var creates = type.Parts.SelectMany(part => part.Syntax.DescendantNodes()).OfType<BaseObjectCreationExpressionSyntax>()
                    .Any(creation => (creation switch
                    {
                        ObjectCreationExpressionSyntax explicitCreation => explicitCreation.Type,
                        ImplicitObjectCreationExpressionSyntax implicitCreation => TargetTyping.TargetType(implicitCreation),
                        _ => null
                    }) is { } createdType && SyntaxHelpers.SimpleName(createdType) is { } created && created != type.Name && made.Contains(created) &&
                    !(createdType is IdentifierNameSyntax && DeclarationIndex.NamesTypeParameter(createdType, created)) &&
                    !(creation.ArgumentList is { } arguments && byName.TryGetValue(created, out var target) && ContentRewriter.PassesServices(target, arguments)));
                if (!creates)
                    continue;

                if (type.IsSingleton || !type.IsSingletonCandidate)
                {
                    type.Needed.Add(ServiceName.ContentName);
                    changed = true;
                }
                else if (type.Refusals.All(refusal => !refusal.Reason.Contains("creates made content", StringComparison.Ordinal)))
                {
                    type.Refusals.Add(type.Refuse(type.Syntax, $"The static class {type.Name} creates made content with services but reaches no other service: convert it by hand (it becomes a singleton that takes IContentFactory)."));
                }
            }
        }
        while (changed);
    }

    private static void CtorServices(ContentClass type, NameTable names, HashSet<ContentClass> visiting)
    {
        if (type.CtorServices.Count > 0 || !visiting.Add(type))
            return;

        if (type.Base != null && !type.IsSingletonCandidate)
        {
            CtorServices(type.Base, names, visiting);
            type.CtorServices.AddRange(type.Base.CtorServices);
        }

        if (type.IsSingletonCandidate && !type.IsSingleton)
            return;

        if (type.IsHeld)
        {
            foreach (var service in type.Injected.Values.Where(service => type.CtorServices.All(existing => existing.Name != service.Name)))
                type.CtorServices.Add(service);
            return;
        }

        foreach (var name in type.Needed)
        {
            if (names.TryGet(name, out var service) && type.CtorServices.All(existing => existing.Name != service.Name))
                type.CtorServices.Add(service);
        }
    }

    /// <summary>
    /// Content singletons that need each other, directly or through others: the container cannot build them, so none converts. A held
    /// class (one registered already keeps its instance members) is no part of a loop the conversion makes.
    /// </summary>
    private static void RefuseCycles(IReadOnlyList<ContentClass> classes, IReadOnlyDictionary<string, ContentClass> byName)
    {
        var singletons = classes.Where(type => type.IsSingleton && !type.IsHeld).ToArray();
        var edges = singletons.ToDictionary(type => type,
            type => type.Needed.Where(name => byName.TryGetValue(name, out var other) && other.IsSingleton && !other.IsHeld).Select(name => byName[name]).ToArray());
        foreach (var cycle in CycleFinder.Find(singletons, type => edges[type]))
        {
            var names = string.Join(", ", cycle.Select(type => type.Name).OrderBy(name => name, StringComparer.Ordinal));
            foreach (var type in cycle)
                type.Refusals.Add(type.Refuse(type.Syntax, $"The content singletons {names} need each other, which the container cannot build: break the loop by hand first."));
        }
    }
}
