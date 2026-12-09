using FluentAssertions;
using NUnit.Framework;
using SWLOR.ContentInjection;

namespace SWLOR.Game.Server.Tests.Tools;

/// <summary>
/// The cases the dry runs of the remaining waves found (MaintainabilityRefactorContentInjection.md, "Wave readiness"): partial classes,
/// two classes with one name, callers of a singleton that stays static, method groups built once in a definition, copies by type, expression-bodied
/// constructors, library value types, imports for forwarded services, internal singletons, discovery by type, static test members,
/// target-typed creations the syntax types, generic bases, GameServices members typed as other interfaces, using aliases with a service's
/// name, made content creating itself in a static member, static local functions, constructor initializers that read a service and holds that
/// name what keeps a caller from converting.
/// </summary>
[TestFixture]
public class ContentInjectionWaveRewriterTests : ContentInjectionTestRepository
{
    private const string Payload = "namespace SWLOR.Game.Server.Feature\n{\n    public class ExamineItemPayload\n    {\n" +
                                   "        private readonly uint _target;\n\n        public ExamineItemPayload(uint target)\n        {\n            _target = target;\n        }\n\n" +
                                   "        public string Name() => Item.GetName(_target);\n    }\n}\n";

    private const string PayloadPath = "SWLOR.Game.Server/Feature/ExamineItemPayload.cs";

    [Test]
    public void A_partial_class_converts_across_its_files_and_two_classes_with_one_name_are_refused_and_left_alone()
    {
        const string first = "namespace SWLOR.Game.Server.Feature\n{\n    public static partial class Split\n    {\n        public static void A() { Bank.IsFull(1); }\n    }\n}\n";
        const string second = "namespace SWLOR.Game.Server.Feature\n{\n    public static partial class Split\n    {\n        public static void B() { Item.GetName(1); }\n    }\n}\n";
        const string one = "namespace SWLOR.Game.Server.Feature.One\n{\n    public static class Twin\n    {\n        public static void Do() { Bank.IsFull(1); }\n    }\n}\n";
        const string two = "namespace SWLOR.Game.Server.Feature.Two\n{\n    public static class Twin\n    {\n        public static void Do() { Bank.IsFull(2); }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Split.A.cs", first);
        Write("SWLOR.Game.Server/Feature/Split.B.cs", second);
        Write("SWLOR.Game.Server/Feature/One/Twin.cs", one);
        Write("SWLOR.Game.Server/Feature/Two/Twin.cs", two);
        Converted("SWLOR.Game.Server/Feature/One/Twin.cs", "SWLOR.Game.Server/Feature/Split.A.cs", "SWLOR.Game.Server/Feature/Split.B.cs", "SWLOR.Game.Server/Feature/Two/Twin.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Twin is the name of 2 converted classes");
        Text("SWLOR.Game.Server/Feature/One/Twin.cs").Should().Be(one);
        Text("SWLOR.Game.Server/Feature/Two/Twin.cs").Should().Be(two);
        Text("SWLOR.Game.Server/Feature/Split.A.cs").Should().Be(Lf("""
            using SWLOR.Game.Server.Domain.Economy;
            using SWLOR.Game.Server.Domain.Items;

            namespace SWLOR.Game.Server.Feature
            {
                public partial class Split
                {
                    private IBankService Bank { get; }
                    private IItemService Item { get; }

                    public Split(IBankService bank, IItemService item)
                    {
                        Bank = bank;
                        Item = item;
                    }

                    public void A() { Bank.IsFull(1); }
                }
            }

            """), "the first part holds the services and the constructor for every part");
        Text("SWLOR.Game.Server/Feature/Split.B.cs").Should().Be(
            "namespace SWLOR.Game.Server.Feature\n{\n    public partial class Split\n    {\n        public void B() { Item.GetName(1); }\n    }\n}\n");
        Text(NameTable.RegistrationsPath).Should().Contain("services.AddSingleton<SWLOR.Game.Server.Feature.Split>();");
        var after = Snapshot();
        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Refused, "the classes named Twin stay refused");
        Snapshot().Should().BeEquivalentTo(after, "a second run changes nothing");
    }

    [Test]
    public void A_singleton_that_stays_static_keeps_the_static_calls_of_its_converted_callers()
    {
        const string stateful = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Stateful\n    {\n        private static int _count;\n        public static void Count() { _count++; Bank.IsFull(1); }\n    }\n}\n";
        const string scripts = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Scripts\n    {\n        public static void Buy(uint player) { Currency.TakeCurrency(player, 1); }\n    }\n}\n";
        const string caller = "namespace SWLOR.Game.Server.Domain\n{\n    public static class Caller\n    {\n        public static void Call() { SWLOR.Game.Server.Feature.Scripts.Buy(1); Scripts.Buy(1); }\n    }\n}\n";
        const string user = "namespace SWLOR.Game.Server.Feature\n{\n    public static class User\n    {\n        public static void Use() { Stateful.Count(); Scripts.Buy(1); Stat.Refresh(1); }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Stateful.cs", stateful);
        Write("SWLOR.Game.Server/Feature/Scripts.cs", scripts);
        Write("SWLOR.Game.Server/Domain/Caller.cs", caller);
        Write("SWLOR.Game.Server/Feature/User.cs", user);
        Converted("SWLOR.Game.Server/Feature/Scripts.cs", "SWLOR.Game.Server/Feature/Stateful.cs", "SWLOR.Game.Server/Feature/User.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        var output = log.ToString();
        output.Should().Contain("Stateful._count is runtime state of a content singleton");
        output.Should().Contain("Scripts would become a content singleton, but 1 call(s) cannot take it (SWLOR.Game.Server/Domain/Caller.cs:5)");
        output.Should().NotContain("this caller cannot take", "a singleton that stays static leaves its callers nothing to take");
        Text("SWLOR.Game.Server/Feature/Stateful.cs").Should().Be(stateful);
        Text("SWLOR.Game.Server/Feature/Scripts.cs").Should().Be(scripts);
        Text("SWLOR.Game.Server/Domain/Caller.cs").Should().Be(caller);
        Text("SWLOR.Game.Server/Feature/User.cs").Should().Be(Lf("""
            using SWLOR.Game.Server.Domain.Character;

            namespace SWLOR.Game.Server.Feature
            {
                public class User
                {
                    private IStatService Stat { get; }

                    public User(IStatService stat)
                    {
                        Stat = stat;
                    }

                    public void Use() { Stateful.Count(); Scripts.Buy(1); Stat.Refresh(1); }
                }
            }

            """), "a caller converts with the services it reaches and keeps calling the singletons that stay static");
        Text(NameTable.RegistrationsPath).Should().Contain("AddSingleton<SWLOR.Game.Server.Feature.User>()").And.NotContain("Feature.Scripts>").And.NotContain("Feature.Stateful>");
    }

    [Test]
    public void A_singleton_held_for_a_refused_caller_names_what_keeps_that_caller_from_converting()
    {
        const string catalog = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Catalog\n    {\n        public static bool Convert(uint item) => Bank.IsFull(item);\n    }\n}\n";
        const string icons = "using System;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public static class Icons\n    {\n" +
                             "        public static bool Migrate(uint item) => Catalog.Convert(item);\n\n" +
                             "        public static void Sweep(Func<uint, bool> visit) { }\n\n" +
                             "        public static void All() { Sweep(Migrate); }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Catalog.cs", catalog);
        Write("SWLOR.Game.Server/Feature/Icons.cs", icons);
        Converted("SWLOR.Game.Server/Feature/Catalog.cs", "SWLOR.Game.Server/Feature/Icons.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        // Once Catalog is held, Icons reaches nothing and has no refusal of its own, so the hold carries the reason.
        log.ToString().Should().Contain("Catalog would become a content singleton, but 1 call(s) cannot take it (SWLOR.Game.Server/Feature/Icons.cs:7): it stays static until " +
                                        "those callers convert. Icons does not convert: SWLOR.Game.Server/Feature/Icons.cs:11: Icons.Migrate becomes an instance method and is used as a method group here");
        Text("SWLOR.Game.Server/Feature/Catalog.cs").Should().Be(catalog);
        Text("SWLOR.Game.Server/Feature/Icons.cs").Should().Be(icons);
    }

    [Test]
    public void A_class_whose_generic_base_takes_services_passes_them_to_the_base()
    {
        Write("SWLOR.Game.Server/Feature/Minigame.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public abstract class Minigame<TDerived>\n    {\n        public bool Full() => Bank.IsFull(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Circuit.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public sealed class Circuit : Minigame<Circuit>\n    {\n        public int Size() => 3;\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Minigame.cs", "SWLOR.Game.Server/Feature/Circuit.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Circuit.cs").Should().Contain("        public Circuit(IBankService bank)\n            : base(bank)\n");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void A_partial_class_whose_first_part_names_an_interface_takes_its_base_from_the_part_that_names_it(bool interfaceDeclared)
    {
        if (interfaceDeclared)
            Write("SWLOR.Game.Server/Feature/Disposable.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public interface Disposable\n    {\n        void Release();\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Minigame.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public abstract class Minigame\n    {\n        public bool Full() => Bank.IsFull(1);\n    }\n}\n");
        const string first = "namespace SWLOR.Game.Server.Feature\n{\n    public partial class Circuit : Disposable\n    {\n        public void Release()\n        {\n        }\n    }\n}\n";
        const string second = "namespace SWLOR.Game.Server.Feature\n{\n    public partial class Circuit : Minigame\n    {\n        public int Size() => 3;\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Circuit.A.cs", first);
        Write("SWLOR.Game.Server/Feature/Circuit.B.cs", second);
        Converted("SWLOR.Game.Server/Feature/Minigame.cs", "SWLOR.Game.Server/Feature/Circuit.A.cs", "SWLOR.Game.Server/Feature/Circuit.B.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(interfaceDeclared ? ContentInjectionRunner.Ok : ContentInjectionRunner.Refused, log.ToString());

        if (interfaceDeclared)
        {
            (Text("SWLOR.Game.Server/Feature/Circuit.A.cs") + Text("SWLOR.Game.Server/Feature/Circuit.B.cs")).Should().Contain("        public Circuit(IBankService bank)\n            : base(bank)\n",
                "the interface the tree declares is no base class, so the base comes from the other part");
            RunTwiceChangesNothing();
        }
        else
        {
            log.ToString().Should().Contain("The parts of Circuit name Disposable and Minigame first in their base lists, and the tool cannot tell which is its base class");
            Text("SWLOR.Game.Server/Feature/Circuit.A.cs").Should().Be(first);
            Text("SWLOR.Game.Server/Feature/Circuit.B.cs").Should().Be(second);
        }
    }

    [Test]
    public void A_GameServices_member_typed_as_an_interface_the_services_list_cannot_name_is_injected_like_a_service()
    {
        Write("SWLOR.Game.Server/Composition/GameServices.Combat.cs", "namespace SWLOR.Game.Server.Composition\n{\n    public static partial class GameServices\n    {\n" +
                                                                       "        public static IAbilityImpactState AbilityImpactState => FacadeAccessor.Resolve<IAbilityImpactState>();\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/Combat/IAbilityImpactState.cs", "namespace SWLOR.Game.Server.Domain.Combat\n{\n    public interface IAbilityImpactState\n    {\n" +
                                                                        "        int Sequence(uint creature);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Shout.cs", "using static SWLOR.Game.Server.Composition.GameServices;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Shout\n    {\n" +
                                                    "        public int Sequence(uint activator) => AbilityImpactState.Sequence(activator) + Item.GetName(activator).Length;\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Shout.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Shout.cs").Should().Contain("using SWLOR.Game.Server.Domain.Combat;\n")
            .And.Contain("        private IAbilityImpactState AbilityImpactState { get; }\n")
            .And.Contain("        public Shout(IAbilityImpactState abilityImpactState, IItemService item)\n")
            .And.NotContain("GameServices", "every lookup the file makes is served, so the accessor import goes");
    }

    [Test]
    public void A_static_local_function_that_reaches_a_service_loses_static()
    {
        Write("SWLOR.Game.Server/Feature/Audit.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public static class Audit\n    {\n        public static string Log()\n        {\n" +
                                                    "            static string Build() => Item.GetName(1);\n            static int Plain() => 2;\n            return Build() + Plain();\n        }\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Audit.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Audit.cs").Should().Contain("            string Build() => Item.GetName(1);\n")
            .And.Contain("            static int Plain() => 2;\n", "a local function that reaches no instance member keeps static");
    }

    [Test]
    public void A_constructor_initializer_that_reads_a_service_is_refused()
    {
        const string guard = "namespace SWLOR.Game.Server.Feature\n{\n    public sealed class Guard\n    {\n        private readonly int _kind;\n\n" +
                             "        public Guard()\n            : this(Stat.Kind(1))\n        {\n        }\n\n" +
                             "        public Guard(int kind)\n        {\n            _kind = kind;\n        }\n\n" +
                             "        public int Kind() => _kind + Item.GetName(1).Length;\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Guard.cs", guard);
        Converted("SWLOR.Game.Server/Feature/Guard.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Guard.cs:8: The constructor initializer of Guard reads a service");
        Text("SWLOR.Game.Server/Feature/Guard.cs").Should().Be(guard);
    }

    [Test]
    public void A_listed_class_refused_for_its_copy_is_not_told_to_join_the_wave()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Bond.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public abstract class Bond : EffectBase\n    {\n" +
                                                   "        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Guarding.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public sealed class Guarding : Bond\n    {\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Bond.cs", "SWLOR.Game.Server/Feature/Guarding.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Guarding takes services, and EffectBase.Clone copies it with Activator.CreateInstance(GetType())")
            .And.NotContain("Guarding derives from Bond", "the class is in the list already");
    }

    [Test]
    public void A_registered_singleton_that_is_held_is_no_part_of_a_loop_and_its_callers_still_take_it()
    {
        Write(NameTable.RegistrationsPath, "namespace SWLOR.Game.Server.Composition\n{\n    internal static class ContentRegistrations\n    {\n" +
                                           "        public static void Add(IServiceCollection services)\n        {\n" +
                                           "            services.AddSingleton<SWLOR.Game.Server.Feature.Held>();\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Held.cs", "using SWLOR.Game.Server.Domain.Economy;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Held\n    {\n" +
                                                   "        private IBankService Bank { get; }\n\n        public Held(IBankService bank)\n        {\n            Bank = bank;\n        }\n\n" +
                                                   "        public bool Run() => Bank.IsFull(1);\n\n        public static bool Check(uint id) => Item.GetName(id).Length > 0;\n\n" +
                                                   "        public void Visit(System.Func<uint, bool> visit) { }\n\n        public void All() { Visit(Check); }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/User.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public static class User\n    {\n" +
                                                   "        public static bool Use() => Held.Run() && Stat.Has(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Held.cs", "SWLOR.Game.Server/Feature/User.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Held.Check becomes an instance method and is used as a method group here");
        Text("SWLOR.Game.Server/Feature/User.cs").Should().Contain("        public User(Held held, IStatService stat)\n");
        Text(NameTable.RegistrationsPath).Should().Contain("AddSingleton<SWLOR.Game.Server.Feature.Held>()").And.Contain("AddSingleton<SWLOR.Game.Server.Feature.User>()");
    }

    [Test]
    public void A_using_alias_that_shares_the_name_of_a_service_is_no_lookup_of_it()
    {
        Write("SWLOR.Game.Server/Feature/Teller.cs", "using Bank = SWLOR.Game.Server.Domain.BankRules;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Teller\n    {\n" +
                                                     "        public bool Full() => Bank.IsFull(1);\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Teller.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Teller.cs").Should().Contain("        public Teller(IItemService item)\n").And.NotContain("IBankService");
    }

    [Test]
    public void Made_content_that_creates_itself_in_a_static_member_is_refused_there()
    {
        Write("SWLOR.Game.Server/Feature/Converter.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public sealed class Converter\n    {\n" +
                                                        "        public static readonly Converter Instance = new();\n\n        public string Name(uint item) => Item.GetName(item);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Converter.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Converter.cs:5: Converter creates itself in a static member, which holds no services to pass");
        Text("SWLOR.Game.Server/Feature/Converter.cs").Should().Contain("public static readonly Converter Instance = new();");
    }

    [Test]
    public void A_method_group_a_definition_builds_once_is_kept_and_one_in_a_lambda_is_refused()
    {
        const string effects = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Effects\n    {\n        public static void Apply(uint target) { Bank.IsFull(target); }\n    }\n}\n";
        const string definition = "using System;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class ThingDefinition : IThingListDefinition\n    {\n" +
                                  "        public void BuildThings()\n        {\n            Register(Impact);\n            Add();\n        }\n\n" +
                                  "        private static void Add()\n        {\n            Register(Impact);\n            Register(Effects.Apply);\n        }\n\n" +
                                  "        private static void Register(Action<uint> action)\n        {\n        }\n\n" +
                                  "        private static void Impact(uint target)\n        {\n            Item.GetName(target);\n        }\n    }\n}\n";
        const string perUse = "using System;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class PerUseDefinition : IThingListDefinition\n    {\n" +
                              "        public void BuildThings()\n        {\n            Register(target => Register(Impact));\n        }\n\n" +
                              "        private static void Register(Action<uint> action)\n        {\n        }\n\n" +
                              "        private static void Impact(uint target)\n        {\n            Item.GetName(target);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Effects.cs", effects);
        Write("SWLOR.Game.Server/Feature/ThingDefinition.cs", definition);
        Write("SWLOR.Game.Server/Feature/PerUseDefinition.cs", perUse);
        Converted("SWLOR.Game.Server/Feature/Effects.cs", "SWLOR.Game.Server/Feature/PerUseDefinition.cs", "SWLOR.Game.Server/Feature/ThingDefinition.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("SWLOR.Game.Server/Feature/PerUseDefinition.cs:9: PerUseDefinition.Impact becomes an instance method and is used as a method group here")
            .And.NotContain("REFUSED SWLOR.Game.Server/Feature/ThingDefinition.cs", "a delegate made while the definition is built is made once per build");
        Text("SWLOR.Game.Server/Feature/PerUseDefinition.cs").Should().Be(perUse);
        Text("SWLOR.Game.Server/Feature/ThingDefinition.cs").Should().Be(Lf("""
            using System;
            using SWLOR.Game.Server.Domain.Items;

            namespace SWLOR.Game.Server.Feature
            {
                public class ThingDefinition : IThingListDefinition
                {
                    private Effects Effects { get; }
                    private IItemService Item { get; }

                    public ThingDefinition(Effects effects, IItemService item)
                    {
                        Effects = effects;
                        Item = item;
                    }

                    public void BuildThings()
                    {
                        Register(Impact);
                        Add();
                    }

                    private void Add()
                    {
                        Register(Impact);
                        Register(Effects.Apply);
                    }

                    private static void Register(Action<uint> action)
                    {
                    }

                    private void Impact(uint target)
                    {
                        Item.GetName(target);
                    }
                }
            }

            """));
    }

    [Test]
    public void An_expression_bodied_constructor_gets_a_block_body_that_sets_the_services_first()
    {
        Write("SWLOR.Game.Server/Feature/Bodied.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Bodied\n    {\n        private readonly uint _target;\n\n" +
                                                     "        public Bodied(uint target) => _target = target;\n\n        public string Name() => Item.GetName(_target);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Bodied.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Bodied.cs").Should().Contain(
            "        public Bodied(IItemService item, uint target)\n        {\n            Item = item;\n            _target = target;\n        }\n");
        RunTwiceChangesNothing();
    }

    [Test]
    public void A_library_value_type_is_spelled_as_the_creator_sees_it_and_a_forwarded_service_is_imported()
    {
        Write("SWLOR.Game.Server/Feature/Timed.cs", "using System;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Timed\n    {\n" +
                                                    "        private readonly TimeProvider _clock;\n\n        public Timed(TimeProvider clock)\n        {\n            _clock = clock;\n        }\n\n" +
                                                    "        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Late/LateTimed.cs", "using System;\n\nnamespace SWLOR.Game.Server.Feature.Late\n{\n    public class LateTimed : Timed\n    {\n" +
                                                             "        public LateTimed(TimeProvider clock) : base(clock)\n        {\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/GuiDefinition/ViewModel/TimedViewModel.cs", "namespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel\n{\n" +
                                                                                     "    public class TimedViewModel\n    {\n        public object Make() => new Timed(System.TimeProvider.System);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Late/LateTimed.cs", "SWLOR.Game.Server/Feature/Timed.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/GuiDefinition/ViewModel/TimedViewModel.cs").Should().Contain("Content.Create<Timed, System.TimeProvider>(System.TimeProvider.System)",
            "a library type the creator does not import is spelled with its namespace");
        var late = Text("SWLOR.Game.Server/Feature/Late/LateTimed.cs");
        late.Should().StartWith("using System;\nusing SWLOR.Game.Server.Domain.Items;\n", "the derived class names the service it forwards");
        late.Should().Contain("public LateTimed(IItemService item, TimeProvider clock) : base(item, clock)");
        RunTwiceChangesNothing();
    }

    [Test]
    public void Made_content_whose_base_copies_it_by_type_overrides_the_copy_and_one_with_values_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Burning.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Burning : EffectBase\n    {\n" +
                                                      "        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Copied.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Copied : EffectBase\n    {\n" +
                                                     "        public override EffectBase Clone()\n        {\n            return new Copied();\n        }\n\n        public string Name() => Item.GetName(2);\n    }\n}\n");
        const string valued = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Valued : EffectBase\n    {\n" +
                              "        private readonly uint _target;\n\n        public Valued(uint target)\n        {\n            _target = target;\n        }\n\n" +
                              "        public string Name() => Item.GetName(_target);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Valued.cs", valued);
        Converted("SWLOR.Game.Server/Feature/Burning.cs", "SWLOR.Game.Server/Feature/Copied.cs", "SWLOR.Game.Server/Feature/Valued.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Valued takes services, and EffectBase.Clone copies it with Activator.CreateInstance(GetType()), which needs a constructor without parameters");
        Text("SWLOR.Game.Server/Feature/Valued.cs").Should().Be(valued);
        Text("SWLOR.Game.Server/Feature/Copied.cs").Should().Contain("            return new Copied(Item);\n");
        Text("SWLOR.Game.Server/Feature/Burning.cs").Should().Be(Lf("""
            using SWLOR.Game.Server.Domain;
            using SWLOR.Game.Server.Domain.Items;

            namespace SWLOR.Game.Server.Feature
            {
                public sealed class Burning : EffectBase
                {
                    private IItemService Item { get; }

                    public Burning(IItemService item)
                    {
                        Item = item;
                    }

                    public override EffectBase Clone()
                    {
                        return new Burning(Item);
                    }

                    public string Name() => Item.GetName(1);
                }
            }

            """), "the base's copy by type would fail once the type takes services");
    }

    [TestCase("this.GetType()")]
    [TestCase("base.GetType()")]
    public void A_base_copy_by_the_type_of_this_object_written_qualified_is_overridden_in_made_content(string getType)
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual object Copy() => Activator.CreateInstance(" + getType + ")!;\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Burning.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Burning : EffectBase\n    {\n" +
                                                      "        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Burning.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Burning.cs").Should().Contain("        public override object Copy()\n        {\n            return new Burning(Item);\n        }\n",
            "the base copy builds whatever the object is, which has no constructor without parameters once it takes services");
        RunTwiceChangesNothing();
    }

    [Test]
    public void A_value_type_of_a_referenced_library_is_refused_where_the_creator_does_not_import_its_namespace_and_the_type_stays_as_written()
    {
        Write("SWLOR.Game.Server/Feature/Iconic.cs", "using SWLOR.NWN.API.NWScript.Enum;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Iconic\n    {\n" +
                                                     "        public Iconic(EffectIconType icon)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Seeing.cs", "using SWLOR.NWN.API.NWScript.Enum;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Seeing\n    {\n" +
                                                     "        public object Make() => new Iconic(EffectIconType.Haste);\n    }\n}\n");
        const string blind = "namespace SWLOR.Game.Server.Feature\n{\n    public class Blind\n    {\n        public object Make(object icon) => new Iconic(Pick(icon));\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Blind.cs", blind);
        Converted("SWLOR.Game.Server/Feature/Iconic.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("SWLOR.Game.Server/Feature/Blind.cs:5: new Iconic(...): the tool cannot tell which type EffectIconType is");
        Text("SWLOR.Game.Server/Feature/Seeing.cs").Should().Contain("new Iconic(EffectIconType.Haste)", "a creator that does not convert keeps the type as written, so every creator stays as written");
        Text("SWLOR.Game.Server/Feature/Blind.cs").Should().Be(blind);
    }

    [Test]
    public void An_internal_singleton_a_public_class_takes_becomes_public()
    {
        Write("SWLOR.Game.Server/Feature/Inner.cs", "namespace SWLOR.Game.Server.Feature\n{\n    internal static class Inner\n    {\n        public static void Do() { Bank.IsFull(1); }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Outer.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public static class Outer\n    {\n        public static void Run() { Inner.Do(); Item.GetName(1); }\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Inner.cs", "SWLOR.Game.Server/Feature/Outer.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Inner.cs").Should().Contain("    public class Inner\n", "a public constructor cannot take an internal type");
        Text("SWLOR.Game.Server/Feature/Outer.cs").Should().Contain("public Outer(Inner inner, IItemService item)");
        RunTwiceChangesNothing();
    }

    [Test]
    public void Discovery_that_builds_made_content_by_type_is_listed_and_a_copy_of_its_own_type_is_not()
    {
        Write("SWLOR.Game.Server/Feature/ThingDefinition.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class ThingDefinition : IThingListDefinition\n    {\n" +
                                                              "        public void BuildThings() { Item.GetName(1); }\n    }\n}\n");
        const string catalog = "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class ThingCatalog\n    {\n" +
                               "        public object Load(Type type) => (IThingListDefinition)Activator.CreateInstance(type);\n\n" +
                               "        public object Copy() => Activator.CreateInstance(GetType());\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/ThingCatalog.cs", catalog);
        Converted("SWLOR.Game.Server/Feature/ThingDefinition.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("SWLOR.Game.Server/Domain/ThingCatalog.cs:7: Activator.CreateInstance builds a IThingListDefinition by type, and made content with services is one (ThingDefinition)")
            .And.NotContain("ThingCatalog.cs:9");
        Text("SWLOR.Game.Server/Domain/ThingCatalog.cs").Should().Be(catalog);
    }

    [Test]
    public void A_static_member_of_a_test_without_a_container_uses_the_factory_without_services_and_the_reverse_restores_it()
    {
        Write(PayloadPath, Payload);
        const string fixture = "using SWLOR.Game.Server.Feature;\nusing SWLOR.Game.Server.Tests.Support;\n\nnamespace SWLOR.Game.Server.Tests.Feature\n{\n" +
                               "    public class StaticPayloadTests\n    {\n        private static ExamineItemPayload Make() => new ExamineItemPayload(5u);\n    }\n}\n";
        Write("SWLOR.Game.Server.Tests/Feature/StaticPayloadTests.cs", fixture);
        Converted(PayloadPath);

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server.Tests/Feature/StaticPayloadTests.cs").Should().Be(
            fixture.Replace("new ExamineItemPayload(5u)", "TestContent.WithoutServices.Create<ExamineItemPayload, uint>(5u)"));
        File.Delete(Path.Combine(Root, ContentInjectionRunner.MarkerPath));
        ContentInjectionRunner.Run(new RunOptions(RunMode.Reverse, Path.Combine(Root, "SWLOR.Game.Server.Tests"), string.Empty), TextWriter.Null)
            .Should().Be(ContentInjectionRunner.Ok);
        Text("SWLOR.Game.Server.Tests/Feature/StaticPayloadTests.cs").Should().Be(fixture);
    }

    [Test]
    public void A_target_typed_new_the_syntax_types_through_an_initializer_or_a_coalescing_assignment_is_converted()
    {
        Write(PayloadPath, Payload);
        const string typed = "using System.Collections.Generic;\n\nnamespace SWLOR.Game.Server.Feature.GuiDefinition.ViewModel\n{\n    public class CachedViewModel\n    {\n" +
                             "        private ExamineItemPayload? _cached;\n\n        public object Get(uint target)\n        {\n            _cached ??= new(target);\n" +
                             "            var list = new List<ExamineItemPayload> { new(target) };\n            ExamineItemPayload[] array = { new(target) };\n" +
                             "            var map = new Dictionary<int, ExamineItemPayload> { [1] = new(target), { 2, new(target) } };\n            return map;\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/GuiDefinition/ViewModel/CachedViewModel.cs", typed);
        Converted(PayloadPath);

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        var text = Text("SWLOR.Game.Server/Feature/GuiDefinition/ViewModel/CachedViewModel.cs");
        text.Should().Contain("_cached ??= Content.Create<ExamineItemPayload, uint>(target);")
            .And.Contain("new List<ExamineItemPayload> { Content.Create<ExamineItemPayload, uint>(target) }")
            .And.Contain("ExamineItemPayload[] array = { Content.Create<ExamineItemPayload, uint>(target) };")
            .And.Contain("{ [1] = Content.Create<ExamineItemPayload, uint>(target), { 2, Content.Create<ExamineItemPayload, uint>(target) } }");
        RunTwiceChangesNothing();
    }

    [TestCase("using static SWLOR.Game.Server.Feature.Helpers;\n\n", "Use(new(5u))")]
    [TestCase("using SWLOR.Game.Server.Feature;\n\n", "Helpers.Use(new(5u))")]
    [TestCase("using SWLOR.Game.Server.Feature;\n\n", "new Holder { Items = new() { new(5u) } }")]
    public void An_untyped_new_in_a_file_that_never_names_the_made_type_is_refused_when_its_target_may_take_it(string usings, string call)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Helpers.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public static class Helpers\n    {\n" +
                                                      "        public static string Use(ExamineItemPayload payload) => payload.Name();\n    }\n\n" +
                                                      "    public class Holder\n    {\n        public List<ExamineItemPayload> Items { get; set; }\n    }\n}\n");
        var caller = usings + "namespace SWLOR.Game.Server.Domain\n{\n    public class Caller\n    {\n        public object Go() => " + call + ";\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/Caller.cs", caller);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain("SWLOR.Game.Server/Domain/Caller.cs:7: A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Domain/Caller.cs").Should().Be(caller);
        Text(PayloadPath).Should().Be(Payload, "the refused file keeps building the made type without services, so the type is held");
    }

    [Test]
    public void An_untyped_new_handed_to_a_declared_member_that_never_holds_made_content_is_no_refusal_and_a_collaborator_creation_stays()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Options.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Options\n    {\n        public Options(uint value)\n        {\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Sink.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Sink\n    {\n        public Options Current { get; set; }\n\n" +
                                                   "        public static void Take(Options options)\n        {\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Picker.cs", "using SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Picker\n    {\n" +
                                                     "        private IItemService Item { get; }\n\n        public Picker(IItemService item, uint owner)\n        {\n            Item = item;\n        }\n\n" +
                                                     "        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string user = "namespace SWLOR.Game.Server.Feature\n{\n    public class Handing\n    {\n        public ExamineItemPayload? Last { get; set; }\n\n" +
                            "        public void Hand(Sink sink, IItemService item)\n        {\n            Sink.Take(new(5u));\n            sink.Current = new(6u);\n" +
                            "            Unknown.Swallow(new(7u));\n            var picker = new Picker(item, 8u);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Handing.cs", user);
        Converted(PayloadPath, "SWLOR.Game.Server/Feature/Picker.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("SWLOR.Game.Server/Feature/Handing.cs:11: A target-typed new() whose type the tool cannot tell")
            .And.NotContain("Handing.cs:9:").And.NotContain("Handing.cs:10:").And.NotContain("Handing.cs:12:");
        Text("SWLOR.Game.Server/Feature/Handing.cs").Should().Be(user, "the refused file is left alone, and a creation passing the services it holds stays as written");
    }

    [Test]
    public void A_literal_activator_call_with_extra_arguments_is_refused_and_left_alone()
    {
        Write(PayloadPath, Payload);
        const string creator = "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n" +
                               "        public object Make() => Activator.CreateInstance(typeof(ExamineItemPayload), true);\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("PayloadMaker.cs:7: Activator.CreateInstance of ExamineItemPayload with extra arguments");
        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    [Test]
    public void A_local_of_an_inner_block_does_not_type_an_assignment_to_a_field_of_the_same_name_outside_it()
    {
        Write(PayloadPath, Payload);
        const string holder = "namespace SWLOR.Game.Server.Feature\n{\n    public class Cache\n    {\n        private ExamineItemPayload _cached;\n\n        public void Fill(uint target)\n        {\n" +
                              "            {\n                object _cached = null;\n            }\n\n            _cached ??= new(target);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Cache.cs", holder);
        Converted(PayloadPath);

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Cache.cs").Should().Contain("_cached ??= Content.Create<ExamineItemPayload, uint>(target);");
    }

    [Test]
    public void Two_partial_classes_that_differ_only_in_their_type_parameters_are_two_classes_and_refused_as_one_name()
    {
        const string one = "namespace SWLOR.Game.Server.Feature\n{\n    public partial class Pair<T>\n    {\n        public void A() { Bank.IsFull(1); }\n    }\n}\n";
        const string two = "namespace SWLOR.Game.Server.Feature\n{\n    public partial class Pair<T, U>\n    {\n        public void B() { Item.GetName(1); }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Pair.One.cs", one);
        Write("SWLOR.Game.Server/Feature/Pair.Two.cs", two);
        Converted("SWLOR.Game.Server/Feature/Pair.One.cs", "SWLOR.Game.Server/Feature/Pair.Two.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Pair is the name of 2 converted classes");
        Text("SWLOR.Game.Server/Feature/Pair.One.cs").Should().Be(one);
        Text("SWLOR.Game.Server/Feature/Pair.Two.cs").Should().Be(two);
    }

    [Test]
    public void A_class_that_builds_made_content_through_a_target_typed_new_takes_the_content_factory()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Cache.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Cache\n    {\n        private ExamineItemPayload _cached;\n\n" +
                                                    "        public void Fill(uint target)\n        {\n            _cached ??= new(target);\n        }\n    }\n}\n");
        Converted(PayloadPath, "SWLOR.Game.Server/Feature/Cache.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Cache.cs").Should().Contain("_cached ??= Content.Create<ExamineItemPayload, uint>(target);")
            .And.Contain("public Cache(IContentFactory content)");
    }

    [Test]
    public void A_made_type_whose_same_named_method_hides_the_base_copy_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        const string hiding = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Hiding : EffectBase\n    {\n" +
                              "        public new EffectBase Clone() => null;\n\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Hiding.cs", hiding);
        Converted("SWLOR.Game.Server/Feature/Hiding.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Hiding takes services, and declares Clone without overriding EffectBase.Clone");
        Text("SWLOR.Game.Server/Feature/Hiding.cs").Should().Be(hiding);
    }

    [Test]
    public void A_get_type_activation_inside_made_content_outside_a_copy_method_is_refused()
    {
        const string cloning = "using System;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Cloning\n    {\n" +
                               "        public object Spawn() => Activator.CreateInstance(GetType());\n\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Cloning.cs", cloning);
        Converted("SWLOR.Game.Server/Feature/Cloning.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Cloning.cs:7: Activator.CreateInstance(GetType()) in Cloning, which takes services, builds it without them");
        Text("SWLOR.Game.Server/Feature/Cloning.cs").Should().Be(cloning);
    }

    [Test]
    public void A_creation_that_only_a_non_public_constructor_fits_is_refused()
    {
        Write("SWLOR.Game.Server/Feature/Sealed.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Sealed\n    {\n        internal Sealed(uint target)\n        {\n        }\n\n" +
                                                     "        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string user = "namespace SWLOR.Game.Server.Feature\n{\n    public class Builder\n    {\n        public Sealed Make(uint target) => new Sealed(target);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Builder.cs", user);
        Converted("SWLOR.Game.Server/Feature/Sealed.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Builder.cs:5: new Sealed(...): a non-public constructor of Sealed also takes 1 value(s)");
        Text("SWLOR.Game.Server/Feature/Builder.cs").Should().Be(user);
    }

    // The content factory matches a value by its type, and a by-reference parameter's type is uint&; a params value is no one type.
    [TestCase("in uint target", "_target", "in (in uint target)")]
    [TestCase("ref uint target", "ref _target", "ref (ref uint target)")]
    [TestCase("params uint[] targets", "_target", "params (params uint[] targets)")]
    [TestCase("uint target, in int count = 0", "_target", "in (in int count = 0)")]
    public void A_creation_whose_constructor_takes_a_value_by_reference_or_as_params_is_refused(string parameters, string arguments, string declared)
    {
        Write("SWLOR.Game.Server/Feature/Valued.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Valued\n    {\n        public Valued(" + parameters + ")\n        {\n        }\n\n" +
                                                     "        public string Name() => Item.GetName(1);\n    }\n}\n");
        var user = "namespace SWLOR.Game.Server.Feature\n{\n    public class Builder\n    {\n        private uint _target;\n\n        public Valued Make() => new Valued(" + arguments + ");\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Builder.cs", user);
        Converted("SWLOR.Game.Server/Feature/Valued.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Builder.cs:7: new Valued(...): a constructor value of Valued is declared " + declared);
        Text("SWLOR.Game.Server/Feature/Builder.cs").Should().Be(user);
    }

    // The call site fills caller information in; the content factory would pass the declared default.
    [TestCase("[CallerMemberName] string caller = \"\"")]
    [TestCase("[System.Runtime.CompilerServices.CallerLineNumber] int line = 0")]
    public void A_creation_that_omits_a_constructor_value_with_an_attribute_is_refused(string optional)
    {
        Write("SWLOR.Game.Server/Feature/Valued.cs", "using System.Runtime.CompilerServices;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Valued\n    {\n" +
                                                     "        public Valued(uint target, " + optional + ")\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string user = "namespace SWLOR.Game.Server.Feature\n{\n    public class Builder\n    {\n        private uint _target;\n\n        public Valued Make() => new Valued(_target);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Builder.cs", user);
        Converted("SWLOR.Game.Server/Feature/Valued.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Builder.cs:7: new Valued(...): an omitted constructor value of Valued carries an attribute (" + optional + ")");
        Text("SWLOR.Game.Server/Feature/Builder.cs").Should().Be(user);
    }

    [Test]
    public void A_creation_that_passes_a_constructor_value_with_an_attribute_is_rewritten()
    {
        Write("SWLOR.Game.Server/Feature/Valued.cs", "using System.Runtime.CompilerServices;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Valued\n    {\n" +
                                                     "        public Valued(uint target, [CallerMemberName] string caller = \"\")\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Builder.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Builder\n    {\n        private uint _target;\n\n" +
                                                      "        public Valued Make() => new Valued(_target, \"here\");\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Valued.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Builder.cs").Should().Contain("Content.Create<Valued, uint, string>(_target, \"here\")");
    }

    // With the services the conversion adds, both constructors take every service ahead of the same values.
    [TestCase("IItemService item, uint target", "public Twin(uint target)\n        {\n        }", "(uint)")]
    [TestCase("IItemService item, uint target", "internal Twin(uint target)\n            : this(null, target)\n        {\n        }", "(uint)")]
    [TestCase("IItemService item", "public Twin()\n        {\n        }", "(none)")]
    public void Constructors_that_take_the_same_values_after_different_services_are_refused(string services, string other, string values)
    {
        var twin = "using SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Twin\n    {\n        private IItemService Item { get; }\n\n" +
                   "        public Twin(" + services + ")\n        {\n            Item = item;\n        }\n\n        " + other + "\n\n" +
                   "        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Twin.cs", twin);
        Converted("SWLOR.Game.Server/Feature/Twin.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Twin.cs:9: Constructors of Twin take the same values " + values + " after different services");
        Text("SWLOR.Game.Server/Feature/Twin.cs").Should().Be(twin);
    }

    [Test]
    public void A_creation_two_public_constructors_take_with_as_many_parameters_is_refused()
    {
        Write("SWLOR.Game.Server/Feature/Twin.cs", "using SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Twin\n    {\n" +
                                                   "        private IItemService Item { get; }\n\n        public Twin(IItemService item, uint target)\n        {\n            Item = item;\n        }\n\n" +
                                                   "        public Twin(uint target)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string user = "namespace SWLOR.Game.Server.Feature\n{\n    public class Builder\n    {\n        private uint _target;\n\n        public Twin Make() => new Twin(_target);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Builder.cs", user);
        Converted("SWLOR.Game.Server/Feature/Twin.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Builder.cs:7: new Twin(...): more than one public constructor of Twin takes these values after its services with as many parameters");
        Text("SWLOR.Game.Server/Feature/Builder.cs").Should().Be(user);
    }

    [Test]
    public void A_target_typed_creation_of_made_content_in_a_static_member_of_a_converted_class_is_refused()
    {
        Write(PayloadPath, Payload);
        const string holder = "namespace SWLOR.Game.Server.Feature\n{\n    public class Cache\n    {\n        private int _count;\n        private static ExamineItemPayload _cached;\n\n" +
                              "        public static void Fill(uint target)\n        {\n            _cached ??= new(target);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Cache.cs", holder);
        Converted(PayloadPath, "SWLOR.Game.Server/Feature/Cache.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Cache.cs:10: Made content is created in a static member of Cache");
        Text("SWLOR.Game.Server/Feature/Cache.cs").Should().Be(holder);
    }

    [Test]
    public void A_get_type_copy_method_declared_in_made_content_itself_is_refused()
    {
        const string cloning = "using System;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Cloning\n    {\n" +
                               "        public virtual Cloning Clone()\n        {\n            return (Cloning)Activator.CreateInstance(GetType());\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Cloning.cs", cloning);
        Converted("SWLOR.Game.Server/Feature/Cloning.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Activator.CreateInstance(GetType()) in Cloning, which takes services");
        Text("SWLOR.Game.Server/Feature/Cloning.cs").Should().Be(cloning);
    }

    [Test]
    [TestCase("        public void Go(uint target)\n        {\n            {\n                void Use(ExamineItemPayload payload)\n                {\n                }\n            }\n\n            Use(new(target));\n        }\n",
        TestName = "local_function_of_a_disjoint_block")]
    [TestCase("        private Box<ExamineItemPayload> _box;\n\n        public void Go(uint target)\n        {\n            _box[0] ??= new(target);\n        }\n",
        TestName = "indexer_of_a_generic_type_that_is_no_known_collection")]
    public void A_target_typed_new_whose_type_only_a_guess_would_give_is_refused(string members)
    {
        Write(PayloadPath, Payload);
        var holder = "namespace SWLOR.Game.Server.Feature\n{\n    public class Box<T>\n    {\n        public object this[int index]\n        {\n            get => null;\n            set { }\n        }\n    }\n\n" +
                     "    public class Holder\n    {\n" + members + "    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Be(holder);
    }

    [Test]
    public void A_pattern_variable_that_shadows_a_field_types_the_assignment_not_the_field()
    {
        Write(PayloadPath, Payload);
        const string holder = "namespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n        private ExamineItemPayload value;\n\n" +
                              "        public void Go(object source, uint target)\n        {\n            if (source is object value)\n            {\n                value ??= new(target);\n            }\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted(PayloadPath);

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Be(holder);
    }

    [Test]
    public void Made_content_created_in_a_static_local_function_of_an_instance_member_is_refused()
    {
        Write(PayloadPath, Payload);
        const string holder = "namespace SWLOR.Game.Server.Feature\n{\n    public class Cache\n    {\n        private int _count;\n\n" +
                              "        public void Fill(uint target)\n        {\n            static ExamineItemPayload Make(uint value) => new(value);\n            Make(target);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Cache.cs", holder);
        Converted(PayloadPath, "SWLOR.Game.Server/Feature/Cache.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Made content is created in a static member of Cache");
        Text("SWLOR.Game.Server/Feature/Cache.cs").Should().Be(holder);
    }

    [Test]
    public void A_constructor_parameter_of_a_service_that_the_conversion_gives_a_new_property_is_refused()
    {
        const string thing = "using SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Thing\n    {\n" +
                             "        public Thing(IItemService item)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Thing.cs", thing);
        Converted("SWLOR.Game.Server/Feature/Thing.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("takes IItemService but never assigns it to a property");
        Text("SWLOR.Game.Server/Feature/Thing.cs").Should().Be(thing);
    }

    [Test]
    public void A_copy_by_type_of_an_object_with_extra_arguments_is_refused_and_left_alone()
    {
        Write("SWLOR.Game.Server/Feature/Burning.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public sealed class Burning\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string copier = "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class Copier\n    {\n" +
                              "        public object Copy() => Activator.CreateInstance(GetType(), true);\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/Copier.cs", copier);
        Converted("SWLOR.Game.Server/Feature/Burning.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Copier.cs:7: Activator.CreateInstance(GetType(), ...) with extra arguments");
        Text("SWLOR.Game.Server/Domain/Copier.cs").Should().Be(copier);
    }

    [Test]
    public void A_constructor_value_type_of_a_later_part_is_resolved_in_the_file_that_declares_it()
    {
        Write("SWLOR.Game.Server/Alpha/Node.cs", "namespace SWLOR.Game.Server.Alpha\n{\n    public class Node\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Beta/Node.cs", "namespace SWLOR.Game.Server.Beta\n{\n    public class Node\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Joined.A.cs", "using SWLOR.Game.Server.Beta;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public partial class Joined\n    {\n" +
                                                       "        public Joined(Node node, int extra)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Joined.B.cs", "using SWLOR.Game.Server.Alpha;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public partial class Joined\n    {\n" +
                                                       "        public Joined(Node node)\n        {\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Joiner.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Joiner\n    {\n" +
                                                     "        public Joined Make(SWLOR.Game.Server.Alpha.Node node) => new Joined(node);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Joined.A.cs", "SWLOR.Game.Server/Feature/Joined.B.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Joiner.cs").Should().Contain("Content.Create<Joined, SWLOR.Game.Server.Alpha.Node>(node)");
    }

    [TestCase("Cell[,]", "SWLOR.Game.Server.Domain.Cells.Cell[,]")]
    [TestCase("Cell[][,]", "SWLOR.Game.Server.Domain.Cells.Cell[][,]")]
    [TestCase("Cell?", "SWLOR.Game.Server.Domain.Cells.Cell?")]
    [TestCase("Cell?[,]", "SWLOR.Game.Server.Domain.Cells.Cell?[,]")]
    [TestCase("global::SWLOR.Game.Server.Domain.Cells.Cell", "global::SWLOR.Game.Server.Domain.Cells.Cell")]
    public void A_constructor_value_type_is_qualified_inside_arrays_and_nullables(string parameter, string written)
    {
        Write("SWLOR.Game.Server/Domain/Cells/Cell.cs", "namespace SWLOR.Game.Server.Domain.Cells\n{\n    public struct Cell\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Grid.cs", "using SWLOR.Game.Server.Domain.Cells;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Grid\n    {\n" +
                                                   "        public Grid(" + parameter + " cells)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/GridMaker.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class GridMaker\n    {\n" +
                                                        "        public Grid Make() => new Grid(default);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Grid.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/GridMaker.cs").Should().Contain("Content.Create<Grid, " + written + ">(default)");
    }

    [TestCase("Cells.Cell")]
    [TestCase("(Cells.Cell, int)")]
    [TestCase("int*")]
    public void A_constructor_value_type_written_relative_to_its_file_as_a_tuple_or_as_a_pointer_is_refused(string parameter)
    {
        Write("SWLOR.Game.Server/Domain/Cells/Cell.cs", "namespace SWLOR.Game.Server.Domain.Cells\n{\n    public struct Cell\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Grid.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Grid\n    {\n" +
                                                   "        public Grid(" + parameter + " cells)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string maker = "namespace SWLOR.Game.Server.Feature\n{\n    public class GridMaker\n    {\n        public Grid Make() => new Grid(default);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/GridMaker.cs", maker);
        Converted("SWLOR.Game.Server/Feature/Grid.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("the tool cannot tell which type " + parameter + " is");
        Text("SWLOR.Game.Server/Feature/GridMaker.cs").Should().Be(maker);
    }

    [Test]
    public void A_copy_an_intermediate_base_overrides_with_its_own_logic_is_not_overridden_again_on_the_leaf()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/StatefulEffect.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public abstract class StatefulEffect : EffectBase\n    {\n" +
                                                            "        public int Stacks { get; set; }\n\n        public override EffectBase Clone()\n        {\n            return null;\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Leaf.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : StatefulEffect\n    {\n" +
                                                   "        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Leaf.cs").Should().NotContain("Clone()");
    }

    [Test]
    public void An_untyped_new_handed_to_a_call_a_same_named_method_of_another_class_declares_is_not_typed_from_it()
    {
        Write(PayloadPath, Payload);
        const string user = "namespace SWLOR.Game.Server.Feature\n{\n    public class Other\n    {\n        public void Use(ExamineItemPayload payload)\n        {\n        }\n    }\n\n" +
                            "    public class Holder : Base\n    {\n        public void Go(uint target)\n        {\n            Use(new(target));\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", user);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Holder.cs:14: A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Be(user);
    }

    // A collection is the standard one only qualified by the framework namespace that declares it.
    [TestCase("", "Custom.List")]
    [TestCase("", "System.Custom.List")]
    [TestCase("", "global::System.Custom.List")]
    [TestCase("", "System.Collections.Concurrent.List")]
    [TestCase("using System = Vendor;\n\n", "System.Collections.Generic.List")]
    public void A_collection_another_namespace_qualifies_does_not_type_an_indexer_assignment_like_a_standard_one(string usings, string collection)
    {
        Write(PayloadPath, Payload);
        var holder = usings + "namespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n        private " + collection + "<ExamineItemPayload> _box;\n\n" +
                     "        public void Go(uint target)\n        {\n            _box[0] ??= new(target);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Be(holder);
    }

    [TestCase("System.Collections.Generic.List")]
    [TestCase("global::System.Collections.Generic.List")]
    public void A_collection_its_framework_namespace_qualifies_types_an_indexer_assignment(string collection)
    {
        Write(PayloadPath, Payload);
        var holder = "namespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n        private " + collection + "<ExamineItemPayload> _box;\n\n" +
                     "        public void Go(uint target)\n        {\n            _box[0] ??= new(target);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Contain("_box[0] ??= Content.Create<ExamineItemPayload, uint>(target);");
    }

    // A bare collection name is the standard one only when no using of the file may bring in another type of that name.
    [TestCase("using System.Custom;\n")]
    [TestCase("using global::System.Custom;\n")]
    [TestCase("using Microsoft.Custom;\n")]
    [TestCase("using NUnit.Framework;\n")]
    public void A_bare_collection_a_using_may_bring_in_from_elsewhere_does_not_type_an_indexer_assignment(string usings)
    {
        Write(PayloadPath, Payload);
        var holder = "using System.Collections.Generic;\n" + usings + "\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n" +
                     "        private List<ExamineItemPayload> _box;\n\n        public void Go(uint target)\n        {\n            _box[0] ??= new(target);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Be(holder);
    }

    [TestCase("using System;\nusing System.Collections.Generic;\nusing System.Linq;\n")]
    [TestCase("using System.Collections.Concurrent;\nusing System.Collections.Generic;\nusing System.Threading.Tasks;\n")]
    [TestCase("using global::System.Collections.Generic;\nusing SWLOR.Game.Server.Domain;\n")]
    public void A_bare_collection_beside_framework_and_tree_usings_types_an_indexer_assignment(string usings)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Domain/Thing.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public class Thing\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Holder.cs", BareListHolder(usings));
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Contain("_box[0] ??= Content.Create<ExamineItemPayload, uint>(target);");
    }

    // The namespaces every file of the project imports count too: a global using in another file or a build file, and implicit usings.
    [TestCase("SWLOR.Game.Server/GlobalUsings.cs", "global using System.Custom;\n")]
    [TestCase("Directory.Build.props", "<Project>\n  <ItemGroup>\n    <Using Include=\"System.Custom\" />\n  </ItemGroup>\n</Project>\n")]
    [TestCase("Directory.Build.props", "<Project>\n  <ItemGroup Condition=\"'$(Configuration)' == 'Debug'\">\n    <Using Include=\"System.Custom\" />\n  </ItemGroup>\n</Project>\n")]
    [TestCase("SWLOR.Game.Server/SWLOR.Game.Server.csproj", "<Project Sdk=\"Microsoft.NET.Sdk.Web\">\n  <PropertyGroup>\n    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n</Project>\n")]
    public void A_bare_collection_where_the_project_imports_a_namespace_the_tool_does_not_know_does_not_type_an_indexer_assignment(string path, string text)
    {
        Write(PayloadPath, Payload);
        Write(path, text);
        var holder = BareListHolder("using System.Collections.Generic;\n");
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Be(holder);
    }

    [TestCase("Directory.Build.props", "<Project>\n  <ItemGroup Condition=\"'$(MSBuildProjectName)' == 'Other'\">\n    <Using Include=\"System.Custom\" />\n  </ItemGroup>\n</Project>\n")]
    [TestCase("SWLOR.Game.Server/SWLOR.Game.Server.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n</Project>\n")]
    public void A_bare_collection_where_the_project_imports_only_namespaces_the_tool_knows_types_an_indexer_assignment(string path, string text)
    {
        Write(PayloadPath, Payload);
        Write(path, text);
        Write("SWLOR.Game.Server/Feature/Holder.cs", BareListHolder("using System.Collections.Generic;\n"));
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Contain("_box[0] ??= Content.Create<ExamineItemPayload, uint>(target);");
    }

    // A library namespace is known from the compile assemblies the project's restore lists, when the tool can read them all.
    [TestCase(true, ContentInjectionRunner.Ok)]
    [TestCase(false, ContentInjectionRunner.Refused)]
    public void A_bare_collection_beside_a_library_using_types_an_indexer_assignment_only_when_the_tool_reads_the_library(bool readable, int expected)
    {
        var assembly = typeof(TestAttribute).Assembly.Location;
        var compile = readable ? Path.GetFileName(assembly) : "missing.dll";
        var assets = new Dictionary<string, object>
        {
            ["targets"] = new Dictionary<string, object>
            {
                ["net10.0"] = new Dictionary<string, object>
                {
                    ["NUnit/4.6.1"] = new Dictionary<string, object> { ["type"] = "package", ["compile"] = new Dictionary<string, object> { [compile] = new Dictionary<string, object>() } }
                }
            },
            ["libraries"] = new Dictionary<string, object> { ["NUnit/4.6.1"] = new Dictionary<string, object> { ["type"] = "package", ["path"] = "." } },
            ["packageFolders"] = new Dictionary<string, object> { [Path.GetDirectoryName(assembly)!] = new Dictionary<string, object>() }
        };
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/obj/project.assets.json", System.Text.Json.JsonSerializer.Serialize(assets));
        Write("SWLOR.Game.Server/Feature/Holder.cs", BareListHolder("using System.Collections.Generic;\nusing NUnit.Framework;\n"));
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(expected, log.ToString());

        Text("SWLOR.Game.Server/Feature/Holder.cs").Contains("_box[0] ??= Content.Create<ExamineItemPayload, uint>(target);").Should().Be(readable);
    }

    // A namespace the tree declares is known only while the project gets no types the tool does not read, which may add any type to it.
    [TestCase("", ContentInjectionRunner.Ok)]
    [TestCase("<ItemGroup>\n    <Reference Include=\"Vendor.Collections\">\n      <HintPath>lib\\Vendor.Collections.dll</HintPath>\n    </Reference>\n  </ItemGroup>", ContentInjectionRunner.Refused)]
    [TestCase("<ItemGroup>\n    <FrameworkReference Include=\"Microsoft.AspNetCore.App\" />\n  </ItemGroup>", ContentInjectionRunner.Refused)]
    [TestCase("<ItemGroup>\n    <ProjectReference Include=\"..\\..\\Outside\\Outside.csproj\" />\n  </ItemGroup>", ContentInjectionRunner.Refused)]
    [TestCase("<ItemGroup>\n    <Compile Include=\"$(SharedRoot)\\Shared.cs\" />\n  </ItemGroup>", ContentInjectionRunner.Failed)]
    [TestCase("<ItemGroup>\n    <PackageReference Include=\"Vendor.Collections\" Version=\"1.0.0\" />\n  </ItemGroup>", ContentInjectionRunner.Refused)]
    public void A_bare_collection_beside_a_namespace_the_tree_declares_types_an_indexer_assignment_only_when_the_project_reads_every_reference(string items, int expected)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/SWLOR.Game.Server.csproj", "<Project>\n  " + items + "\n</Project>\n");
        Write("SWLOR.Game.Server/Custom/Thing.cs", "namespace System.Custom\n{\n    public class Thing\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Holder.cs", BareListHolder("using System.Collections.Generic;\nusing System.Custom;\n"));
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(expected, log.ToString());

        Text("SWLOR.Game.Server/Feature/Holder.cs").Contains("_box[0] ??= Content.Create<ExamineItemPayload, uint>(target);").Should().Be(expected == ContentInjectionRunner.Ok);
    }

    // The namespaces that enclose the file bring in their types without a using: where a reference the tool does not read may add one
    // to them, a bare collection is untyped even beside its own namespace's using alone.
    [TestCase(false, ContentInjectionRunner.Ok)]
    [TestCase(true, ContentInjectionRunner.Refused)]
    public void A_bare_collection_with_only_its_own_using_types_an_indexer_assignment_only_when_the_enclosing_namespaces_are_known(bool reference, int expected)
    {
        Write(PayloadPath, Payload);
        if (reference)
            Write("SWLOR.Game.Server/SWLOR.Game.Server.csproj", "<Project>\n  <ItemGroup>\n    <Reference Include=\"Vendor.Collections\" />\n  </ItemGroup>\n</Project>\n");
        Write("SWLOR.Game.Server/Feature/Holder.cs", BareListHolder("using System.Collections.Generic;\n"));
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(expected, log.ToString());

        Text("SWLOR.Game.Server/Feature/Holder.cs").Contains("_box[0] ??= Content.Create<ExamineItemPayload, uint>(target);").Should().Be(!reference);
    }

    private static string BareListHolder(string usings) =>
        usings + "\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n" +
        "        private List<ExamineItemPayload> _box;\n\n        public void Go(uint target)\n        {\n            _box[0] ??= new(target);\n        }\n    }\n}\n";

    [Test]
    public void An_intermediate_base_that_hides_the_copy_with_new_virtual_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/StatefulEffect.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public abstract class StatefulEffect : EffectBase\n    {\n" +
                                                            "        public int Stacks { get; set; }\n\n        public new virtual EffectBase Clone()\n        {\n            return null;\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Leaf.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : StatefulEffect\n    {\n" +
                                                   "        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("declares Clone without override");
    }

    [Test]
    public void A_creation_whose_type_name_a_nested_type_of_the_file_shares_is_refused()
    {
        Write(PayloadPath, Payload.Replace("public class ExamineItemPayload", "public partial class ExamineItemPayload"));
        const string holder = "namespace SWLOR.Game.Server.Feature\n{\n    public partial class ExamineItemPayload\n    {\n    }\n\n    public class Holder\n    {\n        public class ExamineItemPayload\n        {\n" +
                              "            public ExamineItemPayload(object target)\n            {\n            }\n        }\n\n" +
                              "        public object Make(string target) => new ExamineItemPayload(target);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted(PayloadPath, "SWLOR.Game.Server/Feature/Holder.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("is also the name of a type declared in this file");
        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Be(holder);
    }

    [Test]
    public void A_namespace_qualified_call_of_a_singleton_in_a_converted_caller_is_refused()
    {
        const string singleton = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Buy\n    {\n        public static void Activate() { Currency.TakeCurrency(1, 1); }\n    }\n}\n";
        const string caller = "namespace SWLOR.Game.Server.Domain\n{\n    public class Shopper\n    {\n        public void Go() { Item.GetName(1); SWLOR.Game.Server.Feature.Buy.Activate(); }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Buy.cs", singleton);
        Write("SWLOR.Game.Server/Domain/Shopper.cs", caller);
        Converted("SWLOR.Game.Server/Feature/Buy.cs", "SWLOR.Game.Server/Domain/Shopper.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Buy.Activate becomes an instance member");
    }

    [TestCase("", "public class Shopper", "", "global::SWLOR.Game.Server.Feature.Buy.Activate();")]
    [TestCase("using F = SWLOR.Game.Server.Feature;\n\n", "public class Shopper", "", "F.Buy.Activate();")]
    [TestCase("", "public class Shopper", "        private readonly object Buy = new object();\n\n", "SWLOR.Game.Server.Feature.Buy.Activate();")]
    [TestCase("", "public struct Shopper", "", "SWLOR.Game.Server.Feature.Buy.Activate();")]
    [TestCase("using SWLOR.Game.Server.Feature;\n\n", "public struct Shopper", "", "Buy.Activate();")]
    public void A_caller_that_names_a_singleton_rooted_through_an_alias_beside_a_member_of_its_name_or_outside_a_class_is_refused(
        string usings, string declaration, string members, string call)
    {
        const string singleton = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Buy\n    {\n        public static void Activate() { Currency.TakeCurrency(1, 1); }\n    }\n}\n";
        var caller = usings + "namespace SWLOR.Game.Server.Domain\n{\n    " + declaration + "\n    {\n" + members + "        public void Go() { " + call + " }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Buy.cs", singleton);
        Write("SWLOR.Game.Server/Domain/Shopper.cs", caller);
        Converted("SWLOR.Game.Server/Feature/Buy.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        var line = caller.Split('\n').ToList().FindIndex(text => text.Contains(call)) + 1;
        Text("SWLOR.Game.Server/Domain/Shopper.cs").Should().Be(caller);
        Text("SWLOR.Game.Server/Feature/Buy.cs").Should().Be(singleton);
    }

    [Test]
    public void A_generic_made_class_that_inherits_an_activator_copy_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        const string leaf = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Boxed<T> : EffectBase\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Boxed.cs", leaf);
        Converted("SWLOR.Game.Server/Feature/Boxed.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("is generic and takes services");
        Text("SWLOR.Game.Server/Feature/Boxed.cs").Should().Be(leaf);
    }

    [Test]
    public void A_constructor_that_already_holds_the_services_passes_them_down_a_this_chain()
    {
        Write("SWLOR.Game.Server/Feature/Chained.cs", "using SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public partial class Chained\n    {\n" +
                                                      "        private IItemService Item { get; }\n\n        public Chained(IItemService item, string text, int count) : this(text)\n        {\n            Item = item;\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Chained.More.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public partial class Chained\n    {\n        public Chained(string text)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Chained.cs", "SWLOR.Game.Server/Feature/Chained.More.cs");

        Run(RunMode.Apply);

        Text("SWLOR.Game.Server/Feature/Chained.cs").Should().Contain(": this(item, text)");
    }

    [Test]
    public void A_dictionary_initializer_of_a_collection_the_tree_declares_does_not_type_the_value_like_a_standard_one()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Box.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Box<TKey, TValue> : System.Collections.IEnumerable\n    {\n" +
                                                  "        public void Add(TKey key, object value)\n        {\n        }\n\n        public System.Collections.IEnumerator GetEnumerator() => null;\n    }\n}\n");
        const string holder = "namespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n        public Box<int, ExamineItemPayload> Make() => new Box<int, ExamineItemPayload> { { 1, new(5) } };\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Be(holder);
    }

    [Test]
    public void A_generic_activation_of_a_type_parameter_constrained_to_made_content_is_refused()
    {
        Write(PayloadPath, Payload);
        const string holder = "using System;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n        public T Build<T>() where T : ExamineItemPayload, new()\n        {\n            return Activator.CreateInstance<T>();\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Activator.CreateInstance<T>() builds a T by type");
        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Be(holder);
    }

    [Test]
    public void A_generic_activation_constrained_to_a_distant_base_of_made_content_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/Root.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public class Root\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/Mid.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public class Mid : Root\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Leafy.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Leafy : Mid\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string holder = "using System;\nusing SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n        public T Build<T>() where T : Root, new()\n        {\n            return Activator.CreateInstance<T>();\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted("SWLOR.Game.Server/Feature/Leafy.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Activator.CreateInstance<T>() builds a T by type");
    }

    [TestCase("public virtual T Clone<T>() => Activator.CreateInstance<T>();", "Activator.CreateInstance<T>() builds a T by type")]
    [TestCase("public virtual T Clone<T>() where T : class => Activator.CreateInstance<T>();", "Activator.CreateInstance<T>() builds a T by type")]
    [TestCase("public virtual T Clone<T>() where T : notnull, new() => (T)Activator.CreateInstance(typeof(T));", "Activator.CreateInstance(typeof(T)) builds a T by type")]
    [TestCase("public virtual T Clone<T, TBase>() where T : TBase => (T)Activator.CreateInstance(typeof(T), 1);", "Activator.CreateInstance(typeof(T)) builds a T by type")]
    public void An_activation_of_a_type_parameter_nothing_rules_made_content_out_of_is_refused(string member, string reason)
    {
        var copyable = "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class Copyable\n    {\n        " + member + "\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/Copyable.cs", copyable);
        Write("SWLOR.Game.Server/Feature/Leaf.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : Copyable\n    {\n" +
                                                   "        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Copyable.cs:7: " + reason + ", and T may be made content with services (nothing it is constrained to rules out Leaf)");
        Text("SWLOR.Game.Server/Domain/Copyable.cs").Should().Be(copyable);
    }

    [TestCase("public T Make<T>() where T : struct => Activator.CreateInstance<T>();")]
    [TestCase("public T Make<T>() where T : unmanaged => Activator.CreateInstance<T>();")]
    [TestCase("public T Make<T>() where T : Exception, new() => (T)Activator.CreateInstance(typeof(T));")]
    public void An_activation_of_a_type_parameter_whose_constraints_rule_made_content_out_is_no_refusal(string member)
    {
        var maker = "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class Maker\n    {\n        " + member + "\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/Maker.cs", maker);
        Write("SWLOR.Game.Server/Feature/Leaf.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Domain/Maker.cs").Should().Be(maker);
    }

    [TestCase("public T Make<T>() where T : Root => (T)Activator.CreateInstance(typeof(T));")]
    [TestCase("public T Make<T>() where T : Root => Activator.CreateInstance<T>();")]
    public void Made_content_a_refused_activation_of_a_type_parameter_may_build_through_a_base_stays_as_written(string member)
    {
        Write("SWLOR.Game.Server/Domain/Root.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public abstract class Root\n    {\n    }\n}\n");
        const string leaf = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : Root\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Leaf.cs", leaf);
        var maker = "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class Maker\n    {\n        " + member + "\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/Maker.cs", maker);
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Leaf takes services, but SWLOR.Game.Server/Domain/Maker.cs creates it and does not convert");
        Text("SWLOR.Game.Server/Feature/Leaf.cs").Should().Be(leaf);
        Text("SWLOR.Game.Server/Domain/Maker.cs").Should().Be(maker);
    }

    [Test]
    public void Made_content_created_in_a_type_nested_in_a_converted_class_is_refused()
    {
        Write(PayloadPath, Payload);
        const string holder = "namespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n        private int _count;\n\n        public int Count() => _count + Item.GetName(1).Length;\n\n" +
                              "        public class Inner\n        {\n            public ExamineItemPayload Make(uint target) => new ExamineItemPayload(target);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted(PayloadPath, "SWLOR.Game.Server/Feature/Holder.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Made content is created in a type nested in Holder");
        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Be(holder);
    }

    [Test]
    public void An_intermediate_base_that_hides_the_copy_with_a_plain_virtual_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/StatefulEffect.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public abstract class StatefulEffect : EffectBase\n    {\n" +
                                                            "        public int Stacks { get; set; }\n\n        public virtual EffectBase Clone()\n        {\n            return null;\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Leaf.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : StatefulEffect\n    {\n" +
                                                   "        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("declares Clone without override");
    }

    [Test]
    public void A_foreach_variable_is_not_in_scope_in_its_own_collection_expression()
    {
        Write(PayloadPath, Payload);
        const string holder = "namespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n        private ExamineItemPayload items;\n\n" +
                              "        public void Go(uint target)\n        {\n            foreach (object items in Wrap(items ??= new(target)))\n            {\n            }\n        }\n\n" +
                              "        private static object[] Wrap(object value) => new[] { value };\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted(PayloadPath);

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Contain("items ??= Content.Create<ExamineItemPayload");
    }

    [Test]
    public void The_reverse_run_leaves_a_hand_written_factory_call_that_is_not_a_creation_and_reports_it()
    {
        const string fixture = "using SWLOR.Game.Server.Tests.Support;\n\nnamespace SWLOR.Game.Server.Tests.Feature\n{\n    public class HandTests\n    {\n" +
                               "        private object Make() => TestContent.WithoutServices.Create<object, int>();\n    }\n}\n";
        Write("SWLOR.Game.Server.Tests/Feature/HandTests.cs", fixture + "// Content\n");
        var log = new StringWriter();

        ContentInjectionRunner.Run(new RunOptions(RunMode.Reverse, Path.Combine(Root, "SWLOR.Game.Server.Tests"), string.Empty), log)
            .Should().Be(ContentInjectionRunner.Ok);

        log.ToString().Should().Contain("LEFT Feature/HandTests.cs:7");
        Text("SWLOR.Game.Server.Tests/Feature/HandTests.cs").Should().Be(fixture + "// Content\n");
    }

    // The forward run reuses a Content property the fixture already has, so the reverse keeps one the class still reads otherwise.
    [TestCase("        private IContentFactory Factory() => Content;\n")]
    [TestCase("        private object Other() => this.Content.Create<object, int>();\n")]
    public void The_reverse_run_keeps_a_Content_property_the_fixture_still_reads_and_reports_it(string reader)
    {
        string Fixture(string creation) =>
            "using SWLOR.Game.Server.Core;\n\nnamespace SWLOR.Game.Server.Tests.Feature\n{\n    public class HandTests\n    {\n" +
            "        private readonly ServiceContainer _container = new();\n        private IContentFactory Content => _container.Content;\n\n" +
            "        private object Make() => " + creation + ";\n\n" + reader + "    }\n}\n";
        Write("SWLOR.Game.Server.Tests/Feature/HandTests.cs", Fixture("Content.Create<ExamineItemPayload, uint>(5u)"));
        var log = new StringWriter();

        ContentInjectionRunner.Run(new RunOptions(RunMode.Reverse, Path.Combine(Root, "SWLOR.Game.Server.Tests"), string.Empty), log)
            .Should().Be(ContentInjectionRunner.Ok);

        log.ToString().Should().Contain("LEFT Feature/HandTests.cs:8: a Content property the class still reads");
        Text("SWLOR.Game.Server.Tests/Feature/HandTests.cs").Should().Be(Fixture("new ExamineItemPayload(5u)"));
    }

    [TestCase("        private object Other(Holder holder) => holder.Content;\n")]
    [TestCase("        private object Other() => new Holder { Content = 1 };\n")]
    public void The_reverse_run_removes_a_Content_property_the_fixture_reads_only_through_restored_creations(string other)
    {
        const string start = "using SWLOR.Game.Server.Core;\n\nnamespace SWLOR.Game.Server.Tests.Feature\n{\n    public class HandTests\n    {\n" +
                             "        private readonly ServiceContainer _container = new();\n";
        Write("SWLOR.Game.Server.Tests/Feature/HandTests.cs", start + "        private IContentFactory Content => _container.Content;\n\n" +
                                                              "        private object Make() => Content.Create<ExamineItemPayload, uint>(5u);\n\n" + other + "    }\n}\n");

        ContentInjectionRunner.Run(new RunOptions(RunMode.Reverse, Path.Combine(Root, "SWLOR.Game.Server.Tests"), string.Empty), TextWriter.Null)
            .Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server.Tests/Feature/HandTests.cs").Should().Be(start + "        private object Make() => new ExamineItemPayload(5u);\n\n" + other + "    }\n}\n");
    }

    [Test]
    public void The_reverse_run_reads_a_fixture_property_with_trivia_before_its_Get_call()
    {
        const string start = "namespace SWLOR.Game.Server.Tests.Feature\n{\n    public class BuyTests\n    {\n        private readonly ServiceContainer _container = new();\n";
        const string rest = "        public void Run() => Buy.Activate();\n    }\n}\n";
        Write("SWLOR.Game.Server.Tests/Feature/BuyTests.cs", start + "        private Buy Buy => _container. Get<Buy>();\n\n" + rest);

        ContentInjectionRunner.Run(new RunOptions(RunMode.Reverse, Path.Combine(Root, "SWLOR.Game.Server.Tests"), string.Empty), TextWriter.Null)
            .Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server.Tests/Feature/BuyTests.cs").Should().Be(start + rest);
    }

    private static string Maker(string space, string creation = "new ExamineItemPayload(5u)") =>
        "using SWLOR.Game.Server.Feature;\n\nnamespace " + space + "\n{\n    public class Maker\n    {\n        public object Make() => " + creation + ";\n    }\n}\n";

    // Which projects reference the server is read from the project XML: an item's attributes in any order, under any condition, each
    // path of a list, and the Directory.Build files of the project.
    [TestCase("SWLOR.Sim/SWLOR.Sim.csproj", "<ProjectReference Include=\"..\\SWLOR.Game.Server\\SWLOR.Game.Server.csproj\" />")]
    [TestCase("SWLOR.Sim/SWLOR.Sim.csproj", "<ProjectReference Condition=\"'$(Configuration)' != 'Lean'\" Include=\"..\\SWLOR.Game.Server\\SWLOR.Game.Server.csproj\" />")]
    [TestCase("SWLOR.Sim/SWLOR.Sim.csproj", "<ProjectReference\n      Include=\"..\\Vendor\\Vendor.csproj; ..\\SWLOR.Game.Server\\SWLOR.Game.Server.csproj\" />")]
    [TestCase("SWLOR.Sim/Directory.Build.props", "<ProjectReference Include=\"..\\SWLOR.Game.Server\\SWLOR.Game.Server.csproj\" />")]
    public void A_project_whose_build_files_reference_the_server_in_any_form_is_converted(string buildFile, string item)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Sim/SWLOR.Sim.csproj", "<Project />\n");
        Write(buildFile, "<Project>\n  <ItemGroup>\n    " + item + "\n  </ItemGroup>\n</Project>\n");
        Write("SWLOR.Sim/Make.cs", Maker("SWLOR.Sim"));
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain("SWLOR.Sim/Make.cs:7: A tool creates made content with services");
    }

    // A reference the tool cannot resolve is taken to a project outside the tree unless its file name is the server's or that of a
    // project of the tree that references it; one that removes references, and a build file that imports another, stop the run.
    [TestCase("<ItemGroup>\n    <ProjectReference Include=\"$(ServerRoot)\\SWLOR.Game.Server.csproj\" />\n  </ItemGroup>", ContentInjectionRunner.Failed,
              "references the project $(ServerRoot)\\SWLOR.Game.Server.csproj, which the tool cannot resolve")]
    [TestCase("<ItemGroup>\n    <ProjectReference Include=\"$(SimRoot)\\SWLOR.Sim.csproj\" />\n  </ItemGroup>", ContentInjectionRunner.Failed, "which the tool cannot resolve")]
    [TestCase("<ItemGroup>\n    <ProjectReference Include=\"..\\*\\$(Name).csproj\" />\n  </ItemGroup>", ContentInjectionRunner.Failed, "which the tool cannot resolve")]
    [TestCase("<ItemGroup>\n    <ProjectReference Include=\"$(VendorRoot)\\Vendor.csproj\" />\n  </ItemGroup>", ContentInjectionRunner.Ok, "Changed 2 file(s)")]
    [TestCase("<ItemGroup>\n    <ProjectReference Remove=\"..\\SWLOR.Game.Server\\SWLOR.Game.Server.csproj\" />\n  </ItemGroup>", ContentInjectionRunner.Failed,
              "removes the project reference")]
    [TestCase("<Import Project=\"..\\Shared.props\" />", ContentInjectionRunner.Failed, "SWLOR.Other/SWLOR.Other.csproj imports ..\\Shared.props, and the tool does not read what an import adds")]
    public void A_reference_the_tool_cannot_resolve_stops_the_run_only_when_it_may_name_the_server(string body, int expected, string message)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Sim/SWLOR.Sim.csproj", "<Project>\n  <ItemGroup>\n    <ProjectReference Include=\"..\\SWLOR.Game.Server\\SWLOR.Game.Server.csproj\" />\n  </ItemGroup>\n</Project>\n");
        Write("SWLOR.Other/SWLOR.Other.csproj", "<Project>\n  " + body + "\n</Project>\n");
        Write("SWLOR.Other/Make.cs", Maker("SWLOR.Other"));
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(expected, log.ToString());

        log.ToString().Should().Contain(message);
        Text("SWLOR.Other/Make.cs").Should().Be(Maker("SWLOR.Other"));
    }

    // A converted project that compiles a file the tool does not read (outside the tree, in a folder it skips) or cannot resolve stops
    // the run; a project the run leaves alone may compile a file outside the tree.
    [TestCase("SWLOR.Game.Server/SWLOR.Game.Server.csproj", "<Compile Include=\"..\\..\\Outside\\Shared.cs\" />", ContentInjectionRunner.Failed,
              "compiles ..\\..\\Outside\\Shared.cs into SWLOR.Game.Server/SWLOR.Game.Server.csproj, a file the tool does not read")]
    [TestCase("SWLOR.Game.Server/SWLOR.Game.Server.csproj", "<Compile Include=\"..\\Module\\Shared.cs\" />", ContentInjectionRunner.Failed, "a file the tool does not read")]
    [TestCase("SWLOR.Game.Server/SWLOR.Game.Server.csproj", "<Compile Include=\"..\\Shared\\*.cs\" />", ContentInjectionRunner.Failed, "the tool cannot tell which files that names")]
    [TestCase("Vendor/Vendor.csproj", "<Compile Include=\"..\\..\\Outside\\Shared.cs\" />", ContentInjectionRunner.Ok, "Changed 2 file(s)")]
    public void A_converted_project_that_compiles_a_file_the_tool_does_not_read_stops_the_run(string project, string item, int expected, string message)
    {
        Write(PayloadPath, Payload);
        Write(project, "<Project>\n  <ItemGroup>\n    " + item + "\n  </ItemGroup>\n</Project>\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(expected, log.ToString());

        log.ToString().Should().Contain(message);
        if (expected != ContentInjectionRunner.Ok)
            Text(PayloadPath).Should().Be(Payload, "nothing is written when the run stops");
    }

    [Test]
    public void A_file_a_Compile_item_links_into_the_server_from_a_folder_without_a_project_is_converted_with_it()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/SWLOR.Game.Server.csproj",
            "<Project>\n  <ItemGroup>\n    <Compile Include=\"..\\Shared\\Make.cs\" Link=\"Shared\\Make.cs\" />\n  </ItemGroup>\n</Project>\n");
        Write("Shared/Make.cs", Maker("SWLOR.Game.Server.Shared"));
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("Shared/Make.cs").Should().Contain("public object Make() => Content.Create<ExamineItemPayload, uint>(5u);");
    }

    [Test]
    public void A_file_another_project_compiles_too_is_refused_when_the_run_would_change_it()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Make.cs", Maker("SWLOR.Game.Server.Feature"));
        Write("Vendor/Vendor.csproj", "<Project>\n  <ItemGroup>\n    <Compile Include=\"..\\SWLOR.Game.Server\\Feature\\Make.cs\" />\n  </ItemGroup>\n</Project>\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain("SWLOR.Game.Server/Feature/Make.cs:1: Vendor/Vendor.csproj compile(s) this file too");
        Text("SWLOR.Game.Server/Feature/Make.cs").Should().Be(Maker("SWLOR.Game.Server.Feature"));
    }

    [Test]
    public void A_creation_through_a_global_alias_of_another_file_of_the_project_is_refused()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/GlobalUsings.cs", "global using Pay = SWLOR.Game.Server.Feature.ExamineItemPayload;\n");
        Write("SWLOR.Game.Server/Feature/Make.cs", Maker("SWLOR.Game.Server.Feature", "new Pay(5u)"));
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain("SWLOR.Game.Server/Feature/Make.cs:7: Pay is a using alias of");
        Text("SWLOR.Game.Server/Feature/Make.cs").Should().Be(Maker("SWLOR.Game.Server.Feature", "new Pay(5u)"));
    }

    // The other converted project reads the file with its own global usings: there the alias names made content, so the file is refused
    // although the server's reading would leave it as written.
    [Test]
    public void A_file_another_converted_project_compiles_is_refused_when_that_project_reads_a_creation_in_it()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Make.cs", Maker("SWLOR.Game.Server.Feature", "new Pay(5u)"));
        Write("SWLOR.Game.Server.Tests/SWLOR.Game.Server.Tests.csproj",
            "<Project>\n  <ItemGroup>\n    <ProjectReference Include=\"..\\SWLOR.Game.Server\\SWLOR.Game.Server.csproj\" />\n" +
            "    <Compile Include=\"..\\SWLOR.Game.Server\\Feature\\Make.cs\" />\n  </ItemGroup>\n</Project>\n");
        Write("SWLOR.Game.Server.Tests/GlobalUsings.cs", "global using Pay = SWLOR.Game.Server.Feature.ExamineItemPayload;\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain("REFUSED SWLOR.Game.Server/Feature/Make.cs:");
        Text("SWLOR.Game.Server/Feature/Make.cs").Should().Be(Maker("SWLOR.Game.Server.Feature", "new Pay(5u)"));
    }

    // A using static of a converting singleton, in the file or as a global using of its project, brings its members in by simple name.
    [TestCase(false, 7)]
    [TestCase(true, 5)]
    public void A_bare_call_through_a_using_static_of_a_singleton_holds_the_singleton(bool global, int line)
    {
        const string singleton = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Buy\n    {\n        public static void Activate() { Currency.TakeCurrency(1, 1); }\n\n" +
                                 "        public static void Activate(object value) { }\n    }\n}\n";
        var caller = (global ? string.Empty : "using static SWLOR.Game.Server.Feature.Buy;\n\n") +
                     "namespace SWLOR.Game.Server.Feature.Other\n{\n    public class Caller\n    {\n        public void Run() => Activate();\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Buy.cs", singleton);
        Write("SWLOR.Game.Server/Feature/Other/Caller.cs", caller);
        if (global)
            Write("SWLOR.Game.Server/GlobalUsings.cs", "global using static SWLOR.Game.Server.Feature.Buy;\n");
        Converted("SWLOR.Game.Server/Feature/Buy.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain($"Buy.cs:3: Buy would become a content singleton, but 1 call(s) cannot take it (SWLOR.Game.Server/Feature/Other/Caller.cs:{line})");
        Text("SWLOR.Game.Server/Feature/Buy.cs").Should().Be(singleton, "the singleton stays static until its caller converts");
        Text("SWLOR.Game.Server/Feature/Other/Caller.cs").Should().Be(caller);
    }

    [Test]
    public void Made_content_with_a_primary_constructor_is_refused()
    {
        const string made = "namespace SWLOR.Game.Server.Feature\n{\n    public class Tagged(uint target = 0)\n    {\n        public string Name() => Item.GetName(target);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Tagged.cs", made);
        Converted("SWLOR.Game.Server/Feature/Tagged.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain("Tagged.cs:3: Tagged has a primary constructor");
        Text("SWLOR.Game.Server/Feature/Tagged.cs").Should().Be(made);
    }

    // A self copy passes the services first, in the order the constructor takes them, bare or through this; one that names a service
    // elsewhere could be a value, so the copy is refused rather than shifted.
    [TestCase("this.Item, _target", "this.Item, _target")]
    [TestCase("Item, _target", "Item, _target")]
    [TestCase("_target", "Item, _target")]
    [TestCase("_target, this.Item", null)]
    public void A_self_copy_keeps_the_services_it_passes_and_is_refused_where_a_service_name_stands_elsewhere(string arguments, string? expected)
    {
        var payload = Payload.Replace("        public string Name()", "        public ExamineItemPayload Copy() => new ExamineItemPayload(" + arguments + ");\n\n        public string Name()");
        Write(PayloadPath, payload);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(expected == null ? ContentInjectionRunner.Refused : ContentInjectionRunner.Ok, log.ToString());

        if (expected == null)
        {
            log.ToString().Should().Contain("ExamineItemPayload copies itself passing this.Item where the tool does not take it for the service it writes there");
            Text(PayloadPath).Should().Be(payload);
        }
        else
        {
            Text(PayloadPath).Should().Contain("public ExamineItemPayload Copy() => new ExamineItemPayload(" + expected + ");");
        }
    }

    [Test]
    public void A_simple_singleton_reference_inside_nameof_is_not_a_caller()
    {
        const string singleton = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Buy\n    {\n        public static void Activate() { Currency.TakeCurrency(1, 1); }\n    }\n}\n";
        const string user = "namespace SWLOR.Game.Server.Domain\n{\n    public static class Namer\n    {\n        public static string Go() => nameof(SWLOR.Game.Server.Feature.Buy.Activate) + nameof(Buy.Activate);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Buy.cs", singleton);
        Write("SWLOR.Game.Server/Domain/Namer.cs", user);
        Converted("SWLOR.Game.Server/Feature/Buy.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Domain/Namer.cs").Should().Be(user);
    }

    [Test]
    public void An_override_that_still_calls_the_base_copy_by_type_is_refused_on_the_leaf()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/StatefulEffect.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public abstract class StatefulEffect : EffectBase\n    {\n" +
                                                            "        public override EffectBase Clone()\n        {\n            var copy = base.Clone();\n            return copy;\n        }\n    }\n}\n");
        const string leaf = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : StatefulEffect\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Leaf.cs", leaf);
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("still calls the base copy by type");
        Text("SWLOR.Game.Server/Feature/Leaf.cs").Should().Be(leaf);
    }

    [Test]
    public void A_constructor_initializer_that_calls_a_singleton_is_refused()
    {
        const string singleton = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Prices\n    {\n        public static int Base() { return Currency.TakeCurrency(1, 1); }\n    }\n}\n";
        const string made = "namespace SWLOR.Game.Server.Feature\n{\n    public class Shop : ShopBase\n    {\n        public Shop() : base(Prices.Base())\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n\n" +
                            "    public class ShopBase\n    {\n        public ShopBase(int price)\n        {\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Prices.cs", singleton);
        Write("SWLOR.Game.Server/Feature/Shop.cs", made);
        Converted("SWLOR.Game.Server/Feature/Prices.cs", "SWLOR.Game.Server/Feature/Shop.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("The constructor initializer of Shop calls a singleton that becomes an instance");
    }

    [Test]
    public void A_constructor_type_spelled_through_a_using_alias_is_not_resolved()
    {
        Write("SWLOR.Game.Server/Alpha/Node.cs", "namespace SWLOR.Game.Server.Alpha\n{\n    public class Node\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Reader.cs", "using EntityNode = SWLOR.Game.Server.Alpha.Node;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Reader\n    {\n" +
                                                     "        public Reader(EntityNode node)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string opener = "namespace SWLOR.Game.Server.Feature\n{\n    public class Opener\n    {\n        public Reader Open(SWLOR.Game.Server.Alpha.Node node) => new Reader(node);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Opener.cs", opener);
        Converted("SWLOR.Game.Server/Feature/Reader.cs");

        Run(RunMode.Apply);

        Text("SWLOR.Game.Server/Feature/Opener.cs").Should().NotContain("Content.Create<Reader, EntityNode>");
    }

    [Test]
    public void A_partial_class_with_a_part_the_list_leaves_out_is_refused()
    {
        const string first = "namespace SWLOR.Game.Server.Feature\n{\n    public partial class Halves\n    {\n        public string A() => Item.GetName(1);\n    }\n}\n";
        const string second = "namespace SWLOR.Game.Server.Feature\n{\n    public partial class Halves\n    {\n        public string B() => A();\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Halves.A.cs", first);
        Write("SWLOR.Game.Server/Feature/Halves.B.cs", second);
        Converted("SWLOR.Game.Server/Feature/Halves.A.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Halves is a partial class and SWLOR.Game.Server/Feature/Halves.B.cs holds another part that the list leaves out");
        Text("SWLOR.Game.Server/Feature/Halves.A.cs").Should().Be(first);
    }

    [Test]
    public void A_method_group_in_an_overload_of_a_build_method_is_refused_as_per_use()
    {
        const string definition = "using System;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class OverloadDefinition : IThingListDefinition\n    {\n" +
                                  "        public void BuildThings()\n        {\n        }\n\n" +
                                  "        public void BuildThings(int count)\n        {\n            Register(Impact);\n        }\n\n" +
                                  "        private static void Register(Action<uint> action)\n        {\n        }\n\n" +
                                  "        private static void Impact(uint target)\n        {\n            Item.GetName(target);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/OverloadDefinition.cs", definition);
        Converted("SWLOR.Game.Server/Feature/OverloadDefinition.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("OverloadDefinition.Impact becomes an instance method and is used as a method group here");
    }

    [Test]
    public void A_creation_of_a_partial_class_from_a_type_nested_in_one_of_its_parts_is_refused()
    {
        Write(PayloadPath, Payload.Replace("public class ExamineItemPayload", "public partial class ExamineItemPayload"));
        const string more = "namespace SWLOR.Game.Server.Feature\n{\n    public partial class ExamineItemPayload\n    {\n        public class Maker\n        {\n" +
                            "            public ExamineItemPayload Make(uint target) => new ExamineItemPayload(target);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/ExamineItemPayload.More.cs", more);
        Converted(PayloadPath, "SWLOR.Game.Server/Feature/ExamineItemPayload.More.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("is created from a type nested in ExamineItemPayload");
    }

    [Test]
    public void A_collection_the_tree_declares_under_a_standard_name_does_not_type_an_indexer_assignment_like_a_standard_one()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/List.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class List<T>\n    {\n        public object this[int index] { get => null; set { } }\n    }\n}\n");
        const string holder = "namespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n        private List<ExamineItemPayload> _box;\n\n" +
                              "        public void Go(uint target)\n        {\n            _box[0] ??= new(target);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Holder.cs", holder);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Be(holder);
    }

    [Test]
    public void A_constructor_type_a_foreign_namespace_may_declare_is_not_taken_for_the_library_type_of_that_name()
    {
        Write("SWLOR.Game.Server/Feature/Reader.cs", "using Custom;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Reader\n    {\n" +
                                                     "        public Reader(Stream stream)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Opener.cs", "using Custom;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Opener\n    {\n" +
                                                     "        public Reader Open(Stream stream) => new Reader(stream);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Reader.cs");

        Run(RunMode.Apply);

        Text("SWLOR.Game.Server/Feature/Opener.cs").Should().NotContain("System.IO.Stream");
    }

    [Test]
    public void A_singleton_declared_in_a_file_that_a_refused_creation_keeps_unchanged_is_held_with_it()
    {
        Write(PayloadPath, Payload);
        const string mixed = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Mixed\n    {\n        public static void Go() { Bank.IsFull(1); }\n    }\n\n" +
                             "    public class Other\n    {\n        public void Use(ExamineItemPayload payload)\n        {\n        }\n    }\n\n" +
                             "    public class Maker : Other\n    {\n        public void Make(uint target)\n        {\n            Use(new(target));\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Mixed.cs", mixed);
        Converted(PayloadPath, "SWLOR.Game.Server/Feature/Mixed.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("A target-typed new() whose type the tool cannot tell");
        log.ToString().Should().NotContain("AddSingleton<SWLOR.Game.Server.Feature.Mixed>");
        Text("SWLOR.Game.Server/Feature/Mixed.cs").Should().Be(mixed);
    }

    [Test]
    public void A_partial_class_whose_other_part_sits_in_a_refused_file_is_left_as_written_in_every_part()
    {
        const string first = "namespace SWLOR.Game.Server.Feature\n{\n    public static partial class Split\n    {\n        public static void A() { Bank.IsFull(1); }\n    }\n}\n";
        const string second = "namespace SWLOR.Game.Server.Feature\n{\n    public static partial class Split\n    {\n        public static void B() { }\n    }\n\n" +
                              "    public static class Twin\n    {\n        public static void Do() { Bank.IsFull(1); }\n    }\n}\n";
        const string other = "namespace SWLOR.Game.Server.Feature.Two\n{\n    public static class Twin\n    {\n        public static void Do() { Bank.IsFull(2); }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Split.A.cs", first);
        Write("SWLOR.Game.Server/Feature/Split.B.cs", second);
        Write("SWLOR.Game.Server/Feature/Two/Twin.cs", other);
        Converted("SWLOR.Game.Server/Feature/Split.A.cs", "SWLOR.Game.Server/Feature/Split.B.cs", "SWLOR.Game.Server/Feature/Two/Twin.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Twin is the name of 2 converted classes");
        Text("SWLOR.Game.Server/Feature/Split.A.cs").Should().Be(first);
        Text("SWLOR.Game.Server/Feature/Split.B.cs").Should().Be(second);
    }

    [Test]
    public void A_generic_copy_by_type_of_a_class_that_takes_services_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/GenericBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class GenericBase\n    {\n" +
                                                        "        public virtual T Clone<T>() where T : GenericBase\n        {\n            return (T)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        const string leaf = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class GenericLeaf : GenericBase\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/GenericLeaf.cs", leaf);
        Converted("SWLOR.Game.Server/Feature/GenericLeaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("is a generic method that copies it");
        Text("SWLOR.Game.Server/Feature/GenericLeaf.cs").Should().Be(leaf);
    }

    [Test]
    public void A_creation_a_non_public_constructor_could_also_bind_is_refused()
    {
        Write(PayloadPath, Payload.Replace("    }\n}\n", "\n        private ExamineItemPayload(int hidden)\n        {\n        }\n    }\n}\n"));
        const string user = "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n        public ExamineItemPayload Make() => new ExamineItemPayload(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", user);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("a non-public constructor of ExamineItemPayload also takes 1 value(s)");
        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(user);
    }

    [Test]
    public void A_static_local_function_that_calls_a_local_function_losing_static_loses_it_too()
    {
        const string holder = "namespace SWLOR.Game.Server.Feature\n{\n    public class Walker\n    {\n        public string Go()\n        {\n" +
                              "            static string Inner() => Item.GetName(1);\n            static string Outer() => Inner();\n            return Outer();\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Walker.cs", holder);
        Converted("SWLOR.Game.Server/Feature/Walker.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Walker.cs").Should().NotContain("static string Outer").And.NotContain("static string Inner");
    }

    [Test]
    public void An_override_declared_on_the_made_type_that_calls_the_base_copy_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        const string leaf = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : EffectBase\n    {\n" +
                            "        public override EffectBase Clone()\n        {\n            return base.Clone();\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Leaf.cs", leaf);
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("its override of Clone still calls the base copy by type");
        Text("SWLOR.Game.Server/Feature/Leaf.cs").Should().Be(leaf);
    }

    [Test]
    public void A_generic_constructor_value_with_a_type_argument_the_tool_cannot_bind_is_refused()
    {
        const string partOne = "using System.Collections.Generic;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public partial class Made\n    {\n        public Made(IReadOnlyList<Node> values)\n        {\n        }\n    }\n}\n";
        const string partTwo = "namespace SWLOR.Game.Server.Feature\n{\n    public partial class Made\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        const string creator = "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n        public object Go() => new Made(null);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Made.cs", partOne);
        Write("SWLOR.Game.Server/Feature/Made.Name.cs", partTwo);
        Write("SWLOR.Game.Server/Feature/Maker.cs", creator);
        Converted("SWLOR.Game.Server/Feature/Made.cs", "SWLOR.Game.Server/Feature/Made.Name.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("has the generic type IReadOnlyList<Node>");
        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(creator);
    }

    [Test]
    public void A_service_taking_base_stays_as_written_while_a_class_derived_from_it_is_refused()
    {
        const string bond = "namespace SWLOR.Game.Server.Feature\n{\n    public abstract class Bond\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Bond.cs", bond);
        Write("SWLOR.Game.Server/Feature/Guarding.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public sealed class Guarding : Bond\n    {\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Bond.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        Text("SWLOR.Game.Server/Feature/Bond.cs").Should().Be(bond);
    }

    [Test]
    public void A_static_local_function_that_declares_a_local_named_like_a_service_is_refused()
    {
        const string made = "namespace SWLOR.Game.Server.Feature\n{\n    public class Shop\n    {\n        public string Name() => Item.GetName(1);\n\n" +
                            "        public int Go()\n        {\n            static int Local(bool flag)\n            {\n                if (flag)\n                {\n                    var Item = 1;\n                    return Item;\n                }\n\n                return GameServices.Item.Count();\n            }\n\n            return Local(true);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Shop.cs", made);
        Converted("SWLOR.Game.Server/Feature/Shop.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("declares a local named like a service");
        Text("SWLOR.Game.Server/Feature/Shop.cs").Should().Be(made);
    }

    [Test]
    public void An_activation_constrained_to_a_constructed_generic_base_of_made_content_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/Root.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public abstract class Root<T>\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Leaf.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : Root<int>\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string helper = "using System;\nusing SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Helper\n    {\n        public T Make<T>() where T : Root<int>, new() => Activator.CreateInstance<T>();\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Helper.cs", helper);
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        Text("SWLOR.Game.Server/Feature/Helper.cs").Should().Be(helper);
    }

    [Test]
    public void A_copy_method_that_returns_a_type_the_override_cannot_import_is_refused()
    {
        Write("SWLOR.Game.Server/Contracts/IFoo.cs", "namespace SWLOR.Game.Server.Contracts\n{\n    public interface IFoo\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\nusing SWLOR.Game.Server.Contracts;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual IFoo Clone()\n        {\n            return (IFoo)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        const string leaf = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : EffectBase\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Leaf.cs", leaf);
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("returns IFoo, a type the generated override cannot import");
        Text("SWLOR.Game.Server/Feature/Leaf.cs").Should().Be(leaf);
    }

    [Test]
    public void A_private_protected_copy_method_keeps_both_modifiers_on_the_generated_override()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        private protected virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Leaf.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : EffectBase\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Leaf.cs").Should().Contain("private protected override EffectBase Clone()");
    }

    [Test]
    public void A_made_type_that_overrides_a_hiding_copy_method_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/Hider.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public abstract class Hider : EffectBase\n    {\n        public new virtual EffectBase Clone()\n        {\n            return null;\n        }\n    }\n}\n");
        const string leaf = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : Hider\n    {\n" +
                            "        public override EffectBase Clone()\n        {\n            return null;\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Leaf.cs", leaf);
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("declares Clone without override");
        Text("SWLOR.Game.Server/Feature/Leaf.cs").Should().Be(leaf);
    }

    [Test]
    public void A_copy_method_spelled_with_System_Activator_is_a_copy_like_the_short_form()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)System.Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Leaf.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : EffectBase\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Feature/Leaf.cs").Should().Contain("public override EffectBase Clone()");
    }

    [Test]
    public void A_singleton_call_through_a_using_alias_is_refused()
    {
        const string singleton = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Buy\n    {\n        public static void Activate() { Currency.TakeCurrency(1, 1); }\n    }\n}\n";
        const string user = "using B = SWLOR.Game.Server.Feature.Buy;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public static class Caller\n    {\n        public static void Go() { B.Activate(); }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Buy.cs", singleton);
        Write("SWLOR.Game.Server/Domain/Caller.cs", user);
        Converted("SWLOR.Game.Server/Feature/Buy.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Caller.cs:7");
        Text("SWLOR.Game.Server/Domain/Caller.cs").Should().Be(user);
        Text("SWLOR.Game.Server/Feature/Buy.cs").Should().Be(singleton);
    }

    [Test]
    public void A_copy_method_with_a_generic_overload_in_the_bases_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n\n" +
                                                        "        public virtual T Clone<T>() where T : EffectBase\n        {\n            return (T)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        const string leaf = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : EffectBase\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Leaf.cs", leaf);
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("more than one Clone that copies by type");
        Text("SWLOR.Game.Server/Feature/Leaf.cs").Should().Be(leaf);
    }

    [Test]
    public void A_server_type_named_like_a_framework_type_is_not_told_apart_in_a_constructor_value()
    {
        Write("SWLOR.Game.Server/Feature/Stream.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Stream\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/Made.cs", "using System.IO;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class Made\n    {\n        public Made(Stream input)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string maker = "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n        public object Go() => new Made(null);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted("SWLOR.Game.Server/Domain/Made.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    [Test]
    public void A_using_of_a_namespace_that_only_starts_with_System_is_an_unknown_namespace()
    {
        Write("SWLOR.Game.Server/Domain/Made.cs", "using SystemExtra;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class Made\n    {\n        public Made(Stream input)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string maker = "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n        public object Go() => new Made(null);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted("SWLOR.Game.Server/Domain/Made.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    [TestCase("", "public Guarding(IItemService item) : base()", "")]
    [TestCase("        protected Bond(uint id)\n        {\n        }\n\n", "public Guarding(IItemService item, uint id) : base(id)", "")]
    [TestCase("        protected Bond(uint id)\n        {\n        }\n\n", "public Guarding(IItemService item, uint id) : base(id)", " + Stat.GetName(3)")]
    [TestCase("        protected Bond(uint id)\n        {\n        }\n\n", "public Guarding(IItemService item, uint id) : base(id + 1u, item)", "")]
    public void A_constructor_that_already_takes_a_service_its_base_gains_and_does_not_pass_it_first_is_refused(string bondConstructor, string guardingConstructor, string otherUse)
    {
        var bond = "namespace SWLOR.Game.Server.Feature\n{\n    public abstract class Bond\n    {\n" + bondConstructor + "        public string Name() => Item.GetName(1);\n    }\n}\n";
        var guarding = "using SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Guarding : Bond\n    {\n        private IItemService Item { get; }\n\n        " +
                       guardingConstructor + "\n        {\n            Item = item;\n        }\n\n        public string Other() => Item.GetName(2)" + otherUse + ";\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Bond.cs", bond);
        Write("SWLOR.Game.Server/Feature/Guarding.cs", guarding);
        Converted("SWLOR.Game.Server/Feature/Bond.cs", "SWLOR.Game.Server/Feature/Guarding.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("A constructor of Guarding does not pass IItemService among the first arguments of base(...)");
        Text("SWLOR.Game.Server/Feature/Guarding.cs").Should().Be(guarding);
    }

    [Test]
    public void A_constructor_that_passes_its_bases_services_first_keeps_its_base_call()
    {
        const string bond = "using SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public abstract class Bond\n    {\n        private IItemService Item { get; }\n\n" +
                            "        protected Bond(IItemService item, uint id)\n        {\n            Item = item;\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        const string guarding = "using SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Guarding : Bond\n    {\n" +
                                "        private IItemService Item { get; }\n\n        public Guarding(IItemService item, uint id) : base(item, id)\n        {\n            Item = item;\n        }\n\n" +
                                "        public string Other() => Item.GetName(2);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Bond.cs", bond);
        Write("SWLOR.Game.Server/Feature/Guarding.cs", guarding);
        Converted("SWLOR.Game.Server/Feature/Bond.cs", "SWLOR.Game.Server/Feature/Guarding.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Bond.cs").Should().Be(bond);
        Text("SWLOR.Game.Server/Feature/Guarding.cs").Should().Be(guarding);
    }

    [Test]
    public void An_activation_of_made_content_through_a_using_alias_is_refused()
    {
        Write(PayloadPath, Payload);
        const string creator = "using System;\nusing PayloadAlias = SWLOR.Game.Server.Feature.ExamineItemPayload;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n" +
                               "        public object Make() => Activator.CreateInstance(typeof(PayloadAlias));\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("a using alias of ExamineItemPayload");
        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    [Test]
    public void A_cast_activation_with_a_null_forgiving_operator_is_refused()
    {
        Write("SWLOR.Game.Server/Feature/ThingDefinition.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class ThingDefinition : IThingListDefinition\n    {\n" +
                                                              "        public void BuildThings() { Item.GetName(1); }\n    }\n}\n");
        const string catalog = "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class ThingCatalog\n    {\n" +
                               "        public object Load(Type type) => (IThingListDefinition)Activator.CreateInstance(type)!;\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/ThingCatalog.cs", catalog);
        Converted("SWLOR.Game.Server/Feature/ThingDefinition.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("ThingCatalog.cs:7: Activator.CreateInstance builds a IThingListDefinition by type");
        Text("SWLOR.Game.Server/Domain/ThingCatalog.cs").Should().Be(catalog);
    }

    [Test]
    public void A_singleton_with_a_static_event_is_refused()
    {
        const string singleton = "using System;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public static class Buy\n    {\n        public static event Action Bought;\n\n        public static void Activate() { Currency.TakeCurrency(1, 1); }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Buy.cs", singleton);
        Converted("SWLOR.Game.Server/Feature/Buy.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("declares a static event");
        Text("SWLOR.Game.Server/Feature/Buy.cs").Should().Be(singleton);
    }

    [Test]
    public void An_activation_of_a_constructed_generic_made_class_is_refused()
    {
        const string generic = "namespace SWLOR.Game.Server.Feature\n{\n    public class Wrapped<T>\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Wrapped.cs", generic);
        const string creator = "using System;\nusing SWLOR.Game.Server.Feature;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class Maker\n    {\n        public object Make() => Activator.CreateInstance<Wrapped<int>>();\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/Maker.cs", creator);
        Converted("SWLOR.Game.Server/Feature/Wrapped.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Maker.cs:8: Activator.CreateInstance of the generic type Wrapped<int>");
        Text("SWLOR.Game.Server/Domain/Maker.cs").Should().Be(creator);
    }

    [Test]
    public void A_globally_qualified_activator_call_is_treated_like_the_short_form()
    {
        Write(PayloadPath, Payload);
        const string creator = "namespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n" +
                               "        public object Make() => global::System.Activator.CreateInstance(typeof(ExamineItemPayload), true);\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("PayloadMaker.cs:5: Activator.CreateInstance of ExamineItemPayload with extra arguments");
        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    [Test]
    public void A_made_type_created_in_a_refused_file_stays_as_written()
    {
        Write(PayloadPath, Payload);
        const string creator = "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n" +
                               "        public object Make(uint target) => new ExamineItemPayload(target);\n\n" +
                               "        public object Other() => Activator.CreateInstance(typeof(ExamineItemPayload), true);\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("creates it and does not convert");
        Text(PayloadPath).Should().Be(Payload);
        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    [TestCase("", "public ExamineItemPayload Make(uint target) => new(target);")]
    [TestCase("", "public object Make() => Activator.CreateInstance<ExamineItemPayload>();")]
    [TestCase("", "public object Make() => Activator.CreateInstance(typeof(ExamineItemPayload));")]
    [TestCase("using Pay = SWLOR.Game.Server.Feature.ExamineItemPayload;\n", "public object Make(uint target) => new Pay(target);")]
    [TestCase("using A = System.Activator;\n", "public object Make() => A.CreateInstance<ExamineItemPayload>();")]
    [TestCase("", "public T Make<T>() where T : ExamineItemPayload => Activator.CreateInstance<T>();")]
    [TestCase("", "public T Make<T>() where T : ExamineItemPayload => (T)Activator.CreateInstance(typeof(T));")]
    [TestCase("", "public T Make<T>() => Activator.CreateInstance<T>();")]
    [TestCase("", "public object Make(Type type) => (ExamineItemPayload)Activator.CreateInstance(type);")]
    [TestCase("", "public void Make(uint target) => Keep(new(target));")]
    public void A_made_type_a_refused_file_creates_in_any_form_stays_as_written(string usings, string member)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Badge.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Badge\n    {\n        public Badge(uint id)\n        {\n        }\n\n" +
                                                    "        public string Name() => Item.GetName(1);\n    }\n}\n");
        // The named argument refuses the file whatever the member under test does.
        var creator = "using System;\n" + usings + "\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n" +
                      "        public object Named() => new Badge(id: 1u);\n\n        " + member + "\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath, "SWLOR.Game.Server/Feature/Badge.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("ExamineItemPayload takes services, but SWLOR.Game.Server/Domain/PayloadMaker.cs creates it and does not convert");
        Text(PayloadPath).Should().Be(Payload);
        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    [Test]
    public void Made_content_a_refused_copy_by_type_with_arguments_may_build_stays_as_written()
    {
        const string copier = "using System;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Copier\n    {\n" +
                              "        public object Copy(uint target) => Activator.CreateInstance(GetType(), target);\n    }\n}\n";
        const string copied = "namespace SWLOR.Game.Server.Feature\n{\n    public class Copied : Copier\n    {\n        public Copied(uint target)\n        {\n        }\n\n" +
                              "        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Copier.cs", copier);
        Write("SWLOR.Game.Server/Feature/Copied.cs", copied);
        Converted("SWLOR.Game.Server/Feature/Copied.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Copier.cs:7: Activator.CreateInstance(GetType(), ...) with extra arguments")
            .And.Contain("Copied takes services, but SWLOR.Game.Server/Feature/Copier.cs creates it and does not convert");
        Text("SWLOR.Game.Server/Feature/Copied.cs").Should().Be(copied);
        Text("SWLOR.Game.Server/Feature/Copier.cs").Should().Be(copier);
    }

    [Test]
    public void A_creation_through_a_using_alias_of_made_content_is_refused()
    {
        Write(PayloadPath, Payload);
        const string creator = "using Pay = SWLOR.Game.Server.Feature.ExamineItemPayload;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n" +
                               "        public object Make(uint target) => new Pay(target);\n\n        public Pay Typed(uint target) => new(target);\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("PayloadMaker.cs:7: Pay is a using alias of ExamineItemPayload").And.Contain("PayloadMaker.cs:9: Pay is a using alias of ExamineItemPayload");
        Text(PayloadPath).Should().Be(Payload);
        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    [Test]
    public void A_generic_constructor_value_declared_in_the_tree_is_refused()
    {
        const string node = "namespace SWLOR.Game.Server.Feature\n{\n    public class Node<T>\n    {\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Node.cs", node);
        Write("SWLOR.Game.Server/Domain/Made.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public class Made\n    {\n        public Made(Node<int> input)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string maker = "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n        public object Go() => new Made(null);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted("SWLOR.Game.Server/Domain/Made.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    [Test]
    public void An_activator_call_through_a_namespace_alias_is_treated_like_the_short_form()
    {
        Write(PayloadPath, Payload);
        const string creator = "using Sys = System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n" +
                               "        public object Make() => Sys.Activator.CreateInstance(typeof(ExamineItemPayload), true);\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("PayloadMaker.cs:7: Activator.CreateInstance of ExamineItemPayload with extra arguments");
        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    [Test]
    public void A_fixture_that_derives_from_a_class_is_not_given_the_no_services_factory()
    {
        Write(PayloadPath, Payload);
        const string fixture = "using SWLOR.Game.Server.Feature;\n\nnamespace SWLOR.Game.Server.Tests.Feature\n{\n" +
                               "    public class DerivedPayloadTests : SkillFacadeFixture\n    {\n        private ExamineItemPayload Make() => new ExamineItemPayload(5u);\n    }\n}\n";
        Write("SWLOR.Game.Server.Tests/Feature/DerivedPayloadTests.cs", fixture);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("derives from a class that may hold its container");
        Text("SWLOR.Game.Server.Tests/Feature/DerivedPayloadTests.cs").Should().Be(fixture);
    }

    [TestCase("using System.Collections.Generic;\n", "Dictionary<int, int>")]
    [TestCase("", "System.Collections.Generic.Dictionary<int, int>")]
    [TestCase("", "global::System.Collections.Generic.Dictionary<int, int>")]
    [TestCase("using System.Collections.Generic;\n", "Dictionary<int, int>?")]
    [TestCase("using Map = System.Collections.Generic.Dictionary<int, int>;\n", "Map")]
    public void A_singleton_with_a_static_readonly_collection_is_refused(string usings, string type)
    {
        var singleton = usings + "\nnamespace SWLOR.Game.Server.Feature\n{\n    public static class Buy\n    {\n        private static readonly " + type + " Seen = new();\n\n" +
                        "        public static void Activate() { Currency.TakeCurrency(1, 1); Seen[1] = 2; }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Buy.cs", singleton);
        Converted("SWLOR.Game.Server/Feature/Buy.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("is a static readonly collection that can change");
        Text("SWLOR.Game.Server/Feature/Buy.cs").Should().Be(singleton);
    }

    // The elements of an array can be set whatever its element type or rank.
    [TestCase("int[]", "new int[4]", "Seen[1] = 2;")]
    [TestCase("int[]?", "new int[4]", "Seen![1] = 2;")]
    [TestCase("int[,]", "new int[2, 2]", "Seen[1, 1] = 2;")]
    [TestCase("string[][]", "new string[2][]", "Seen[1] = null;")]
    public void A_singleton_with_a_static_readonly_array_is_refused(string type, string initializer, string write)
    {
        var singleton = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Buy\n    {\n        private static readonly " + type + " Seen = " + initializer + ";\n\n" +
                        "        public static void Activate() { Currency.TakeCurrency(1, 1); " + write + " }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Buy.cs", singleton);
        Converted("SWLOR.Game.Server/Feature/Buy.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Buy.Seen is a static readonly collection that can change");
        Text("SWLOR.Game.Server/Feature/Buy.cs").Should().Be(singleton);
    }

    // A get-only auto property, or one that keeps its value in the field keyword, holds one collection for every container.
    [TestCase("using System.Collections.Generic;\n", "List<int> Seen { get; } = new();", "is a static get-only collection property that can change")]
    [TestCase("", "int[] Seen { get; } = new int[4];", "is a static get-only collection property that can change")]
    [TestCase("using System.Collections.Generic;\n", "List<int> Seen { get => field ??= new(); }", "is a static get-only collection property that can change")]
    [TestCase("", "int Seen { get; set => field = value; }", "is runtime state of a content singleton")]
    public void A_singleton_with_a_static_property_that_keeps_changing_state_is_refused(string usings, string property, string reason)
    {
        var singleton = usings + "\nnamespace SWLOR.Game.Server.Feature\n{\n    public static class Buy\n    {\n        private static " + property + "\n\n" +
                        "        public static void Activate() { Currency.TakeCurrency(1, 1); }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Buy.cs", singleton);
        Converted("SWLOR.Game.Server/Feature/Buy.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Buy.Seen " + reason);
        Text("SWLOR.Game.Server/Feature/Buy.cs").Should().Be(singleton);
    }

    // A property that computes its value keeps nothing of its own, so the singleton converts.
    [Test]
    public void A_singleton_with_a_static_computed_collection_property_converts()
    {
        Write("SWLOR.Game.Server/Feature/Buy.cs", "using System.Collections.Generic;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public static class Buy\n    {\n" +
                                                  "        private static List<int> Fresh => new();\n\n" +
                                                  "        public static void Activate() { Currency.TakeCurrency(1, Fresh.Count); }\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Buy.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Buy.cs").Should().Contain("public class Buy").And.Contain("private static List<int> Fresh => new();");
    }

    // A local hides a service only where it is in scope: in its block, its lambda, its loop.
    [TestCase("if (flag)\n            {\n                var Item = 1;\n                return Item;\n            }\n\n            return Item.GetName(1).Length;")]
    [TestCase("if (flag)\n            {\n                int.TryParse(\"1\", out var Item);\n                return Item;\n            }\n\n            return Item.GetName(1).Length;")]
    [TestCase("System.Func<int, int> next = Item => Item + 1;\n            return next(Item.GetName(1).Length);")]
    [TestCase("foreach (var Item in new[] { 1 })\n            {\n                flag = Item > 0;\n            }\n\n            return Item.GetName(1).Length;")]
    [TestCase("switch (flag)\n            {\n                case true:\n                    var Item = 1;\n                    return Item;\n            }\n\n            return Item.GetName(1).Length;")]
    public void A_service_read_outside_the_scope_of_a_local_named_like_it_is_injected(string body)
    {
        Write("SWLOR.Game.Server/Feature/Shop.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Shop\n    {\n        public int Go(bool flag)\n        {\n            " + body +
                                                   "\n        }\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Shop.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Shop.cs").Should().Contain("private IItemService Item { get; }").And.Contain("public Shop(IItemService item)").And.Contain(body);
    }

    // Item inside the block is the local: the class reads no service.
    [Test]
    public void A_service_name_read_only_where_a_local_of_that_name_is_in_scope_is_the_local()
    {
        const string shop = "namespace SWLOR.Game.Server.Feature\n{\n    public class Shop\n    {\n        public int Go(bool flag)\n        {\n            if (flag)\n            {\n" +
                            "                var Item = \"x\";\n                return Item.Length;\n            }\n\n            return 0;\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Shop.cs", shop);
        Converted("SWLOR.Game.Server/Feature/Shop.cs");

        Run(RunMode.Apply);

        Text("SWLOR.Game.Server/Feature/Shop.cs").Should().Be(shop);
    }

    // A pattern variable is in scope in part of its block the tool does not narrow down; a receiver named like the class is rewritten.
    [Test]
    public void A_receiver_named_like_its_class_that_may_be_a_pattern_variable_is_refused()
    {
        const string shop = "namespace SWLOR.Game.Server.Feature\n{\n    public static class Shop\n    {\n        public static int Count() => Item.GetName(1).Length;\n\n" +
                            "        public static int Go(object o)\n        {\n            var ok = o is string Shop;\n            return ok ? Shop.Length : 0;\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Shop.cs", shop);
        Converted("SWLOR.Game.Server/Feature/Shop.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Shop here may be a local of that name or the class Shop");
        Text("SWLOR.Game.Server/Feature/Shop.cs").Should().Be(shop);
    }

    // The signature names the element type in full and keeps every rank; a nullable reference type loses its ?, which typeof refuses.
    [TestCase("int[,]", "int[,]")]
    [TestCase("int[][,]", "int[][,]")]
    [TestCase("int?[]", "int?[]")]
    [TestCase("string?", "string")]
    [TestCase("nint", "nint")]
    [TestCase("Point?", "SWLOR.Game.Server.Domain.Point?")]
    [TestCase("Point[,]", "SWLOR.Game.Server.Domain.Point[,]")]
    [TestCase("Shelf?", "SWLOR.Game.Server.Domain.Shelf")]
    [TestCase("System.Guid?", "System.Guid?")]
    [TestCase("SWLOR.Game.Server.Domain.Point[,]", "SWLOR.Game.Server.Domain.Point[,]")]
    [TestCase("global::SWLOR.Game.Server.Domain.Point?", "global::SWLOR.Game.Server.Domain.Point?")]
    public void A_creation_with_a_composite_value_type_records_its_signature(string value, string recorded)
    {
        Write("SWLOR.Game.Server/Domain/Point.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public struct Point\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/Shelf.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public class Shelf\n    {\n    }\n}\n");
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Stall.cs", "using SWLOR.Game.Server.Core;\nusing SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Stall\n    {\n" +
                                                    "        public Stall(IContentFactory factory)\n        {\n            Factory = factory;\n        }\n\n" +
                                                    "        private IContentFactory Factory { get; }\n\n" +
                                                    "        public ExamineItemPayload Make(" + value + " held) => Factory.Create<ExamineItemPayload, " + value + ">(held);\n    }\n}\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text(NameTable.RegistrationsPath).Should().Contain("yield return new ContentSignature(typeof(SWLOR.Game.Server.Feature.ExamineItemPayload), typeof(" + recorded + "));");
    }

    // A nullable name no server or framework type has may be a value or a reference type, which the typeof differs on; the type
    // arguments of a generic name may not be named in full; a path through a using alias or a namespace relative to the file (or one
    // a namespace around it declares under its first name) binds another type, or none, in ContentRegistrations; a simple name binds
    // a using alias, a type parameter or a nested type before the server's type of that name.
    [TestCase("", "", "", "Vendor.Thing?")]
    [TestCase("", "", "", "System.Collections.Generic.List<int>")]
    [TestCase("using D = SWLOR.Game.Server.Domain;\n", "", "", "D.Point")]
    [TestCase("using D = SWLOR.Game.Server.Domain;\n", "", "", "D.Point[,]")]
    [TestCase("", "", "", "Domain.Point")]
    [TestCase("", "", "", "System.Guid")]
    [TestCase("using SWLOR.Game.Server.Domain;\nusing Point = Vendor.Point;\n", "", "", "Point")]
    [TestCase("using SWLOR.Game.Server.Domain;\nusing Point = Vendor.Point;\n", "", "", "Point?")]
    [TestCase("using SWLOR.Game.Server.Domain;\n", "<Point>", "", "Point")]
    [TestCase("using SWLOR.Game.Server.Domain;\n", "", "        public struct Point\n        {\n        }\n\n", "Point[]")]
    public void A_creation_with_a_value_type_the_signature_cannot_name_is_refused(string usings, string typeParameters, string nested, string value)
    {
        Write("SWLOR.Game.Server/Domain/Point.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public struct Point\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/System/Guid.cs", "namespace SWLOR.Game.Server.Feature.System\n{\n    public struct Guid\n    {\n    }\n}\n");
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Stall.cs", usings + "using SWLOR.Game.Server.Core;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Stall\n    {\n" + nested +
                                                    "        public Stall(IContentFactory factory)\n        {\n            Factory = factory;\n        }\n\n" +
                                                    "        private IContentFactory Factory { get; }\n\n" +
                                                    "        public ExamineItemPayload Make" + typeParameters + "(" + value + " held) => Factory.Create<ExamineItemPayload, " + value + ">(held);\n    }\n}\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("The tool cannot name " + value + " in full to record this Content.Create signature");
    }

    // The run rewrites Stall (its new becomes a Content.Create), and the project's global alias still names Point in the file it writes.
    [Test]
    public void A_simple_name_a_global_using_alias_takes_in_a_file_the_run_rewrites_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/Point.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public struct Point\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Aliases.cs", "global using Point = Vendor.Point;\n");
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Stall.cs", "using SWLOR.Game.Server.Core;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Stall\n    {\n" +
                                                    "        public Stall(IContentFactory factory)\n        {\n            Factory = factory;\n        }\n\n" +
                                                    "        private IContentFactory Factory { get; }\n\n" +
                                                    "        public ExamineItemPayload Make(Point held) => Factory.Create<ExamineItemPayload, Point>(held);\n\n" +
                                                    "        public ExamineItemPayload Plain() => new ExamineItemPayload(5u);\n    }\n}\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("The tool cannot name Point in full to record this Content.Create signature");
        Text(NameTable.RegistrationsPath).Should().NotContain("Domain.Point");
    }

    // The call is read from the syntax, however it is spaced.
    [Test]
    public void A_creation_spaced_after_the_dot_records_its_signature()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Stall.cs", "using SWLOR.Game.Server.Core;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Stall\n    {\n" +
                                                    "        public Stall(IContentFactory factory)\n        {\n            Factory = factory;\n        }\n\n" +
                                                    "        private IContentFactory Factory { get; }\n\n" +
                                                    "        public ExamineItemPayload Make() => Factory. Create <ExamineItemPayload, int>(5);\n    }\n}\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text(NameTable.RegistrationsPath).Should().Contain("yield return new ContentSignature(typeof(SWLOR.Game.Server.Feature.ExamineItemPayload), typeof(int));");
    }

    [Test]
    public void A_generic_constructor_value_through_a_namespace_alias_named_like_System_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/Made.cs", "using SystemExtra;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class Made\n    {\n        public Made(SystemExtra.Node<int> input)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string maker = "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n        public object Go() => new Made(null);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted("SWLOR.Game.Server/Domain/Made.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    [Test]
    public void A_generic_constructor_value_whose_name_an_unknown_import_could_bind_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/Made.cs", "using System.Collections.Generic;\nusing Custom.Collections;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class Made\n    {\n        public Made(List<int> input)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string maker = "using System.Collections.Generic;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n        public object Go() => new Made(null);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted("SWLOR.Game.Server/Domain/Made.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    [TestCase("", "A.CreateInstance(typeof(ExamineItemPayload))", "Activator.CreateInstance through the using alias A builds ExamineItemPayload")]
    [TestCase("", "A.CreateInstance<ExamineItemPayload>()", "Activator.CreateInstance through the using alias A builds ExamineItemPayload")]
    [TestCase("using Pay = SWLOR.Game.Server.Feature.ExamineItemPayload;\n", "A.CreateInstance(typeof(Pay))", "Activator.CreateInstance through the using alias A builds Pay")]
    [TestCase("", "(ExamineItemPayload)A.CreateInstance(_type)", "Activator.CreateInstance builds a ExamineItemPayload by type")]
    public void An_activation_of_made_content_through_an_alias_of_the_Activator_type_is_refused(string usings, string call, string reason)
    {
        Write(PayloadPath, Payload);
        var creator = "using A = System.Activator;\n" + usings + "\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n" +
                      "        public object Make() => " + call + ";\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain(reason);
        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    // The value type Kind is imported only in a sibling namespace body; the creator's body declares another Kind.
    [TestCase("namespace Elsewhere\n{\n    using SWLOR.Game.Server.Domain.Kinds;\n\n    public class Unused\n    {\n    }\n}\n\n" +
              "namespace SWLOR.Game.Server.Domain\n{\n    public class Kind\n    {\n    }\n\n    public class Maker\n    {\n        public object Go() => new Badge(null);\n    }\n}\n", 10)]
    [TestCase("namespace SWLOR.Game.Server\n{\n    public class Outer\n    {\n    }\n\n    namespace Domain\n    {\n        public class Maker\n        {\n" +
              "            public object Go() => new ExamineItemPayload(5u);\n        }\n    }\n}\n", 3)]
    public void A_file_whose_namespace_bodies_see_different_usings_is_not_written(string creator, int line)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Domain/Kinds/Kind.cs", "namespace SWLOR.Game.Server.Domain.Kinds\n{\n    public class Kind\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Badge.cs", "using SWLOR.Game.Server.Domain.Kinds;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Badge\n    {\n" +
                                                    "        public Badge(Kind kind)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/Maker.cs", "using SWLOR.Game.Server.Feature;\n\n" + creator);
        Converted(PayloadPath, "SWLOR.Game.Server/Feature/Badge.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain($"Maker.cs:{line + 2}: The file declares types in more than one namespace body");
        Text("SWLOR.Game.Server/Domain/Maker.cs").Should().Be("using SWLOR.Game.Server.Feature;\n\n" + creator);
    }

    [Test]
    public void An_activation_of_another_type_through_an_alias_of_the_Activator_type_is_no_refusal()
    {
        Write(PayloadPath, Payload);
        const string creator = "using A = System.Activator;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class GuidMaker\n    {\n" +
                               "        public object Make() => A.CreateInstance(typeof(System.Guid));\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/GuidMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Domain/GuidMaker.cs").Should().Be(creator);
    }

    [Test]
    public void A_custom_type_named_Activator_is_not_the_framework_one()
    {
        Write(PayloadPath, Payload);
        const string creator = "namespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n" +
                               "        public object Make() => Vendor.Activator.CreateInstance(typeof(ExamineItemPayload), true);\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        Run(RunMode.Apply).Should().Be(ContentInjectionRunner.Ok);

        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    private const string VendorPayload = "namespace Vendor\n{\n    public class ExamineItemPayload\n    {\n        public ExamineItemPayload(string text)\n        {\n        }\n    }\n}\n";

    // Another type of the tree has the made type's name, and the creation names it in full or is in a file that sees only it.
    [TestCase("", "new Vendor.ExamineItemPayload(\"x\")")]
    [TestCase("", "new global::Vendor.ExamineItemPayload(\"x\")")]
    [TestCase("using Vendor;\n", "new ExamineItemPayload(\"x\")")]
    [TestCase("", "System.Activator.CreateInstance(typeof(Vendor.ExamineItemPayload))")]
    public void A_creation_of_another_type_named_like_made_content_is_left_alone(string usings, string creation)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Other/VendorPayload.cs", VendorPayload);
        var creator = usings + "\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n        public object Make() => " + creation + ";\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    [TestCase("", "new SWLOR.Game.Server.Feature.ExamineItemPayload(5u)", "Content.Create<SWLOR.Game.Server.Feature.ExamineItemPayload, uint>(5u)")]
    [TestCase("", "new global::SWLOR.Game.Server.Feature.ExamineItemPayload(5u)", "Content.Create<global::SWLOR.Game.Server.Feature.ExamineItemPayload, uint>(5u)")]
    [TestCase("using SWLOR.Game.Server.Feature;\n", "new ExamineItemPayload(5u)", "Content.Create<ExamineItemPayload, uint>(5u)")]
    public void A_creation_that_names_made_content_beside_another_type_of_its_name_is_rewritten(string usings, string creation, string expected)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Other/VendorPayload.cs", VendorPayload);
        // Outside Domain/, so the creator is no class the container builds.
        Write("SWLOR.Game.Server/Feature/PayloadMaker.cs", usings + "\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n        public object Make() => " + creation + ";\n    }\n}\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/PayloadMaker.cs").Should().Contain(expected);
    }

    // Feature. binds relative to the file's namespaces; the type nested in the base binds before the namespace's.
    [TestCase("", "", "new Feature.ExamineItemPayload(5u)", "new Feature.ExamineItemPayload(...): the tool cannot tell whether Feature.ExamineItemPayload is SWLOR.Game.Server.Feature.ExamineItemPayload")]
    [TestCase("", "", "System.Activator.CreateInstance(typeof(Feature.ExamineItemPayload))", "Activator.CreateInstance of Feature.ExamineItemPayload: the tool cannot tell")]
    [TestCase("using SWLOR.Game.Server.Feature;\n", " : SWLOR.Game.Server.Other.Outer", "new ExamineItemPayload(5u)", "new ExamineItemPayload(...): the tool cannot tell")]
    public void A_creation_the_tool_cannot_tell_is_made_content_is_refused(string usings, string baseList, string creation, string expected)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Other/Outer.cs", "namespace SWLOR.Game.Server.Other\n{\n    public class Outer\n    {\n        public class ExamineItemPayload\n        {\n" +
                                                  "            public ExamineItemPayload(uint target)\n            {\n            }\n        }\n    }\n}\n");
        var creator = usings + "\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker" + baseList + "\n    {\n        public object Make() => " + creation + ";\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain(expected);
        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    // A using alias named System binds before the framework namespace, in its own body and in those inside it.
    [TestCase("namespace SWLOR.Game.Server.Domain\n{\n    using System = Vendor;\n\n    public class PayloadMaker\n    {\n" +
              "        public object Make() => System.Activator.CreateInstance(typeof(ExamineItemPayload));\n    }\n}\n")]
    [TestCase("namespace SWLOR.Game.Server\n{\n    using System = Vendor;\n\n    namespace Domain\n    {\n        using A = System.Activator;\n\n        public class PayloadMaker\n        {\n" +
              "            public object Make() => A.CreateInstance(typeof(ExamineItemPayload));\n        }\n    }\n}\n")]
    [TestCase("namespace SWLOR.Game.Server\n{\n    using System = Vendor;\n\n    namespace Domain\n    {\n        using Sys = System;\n\n        public class PayloadMaker\n        {\n" +
              "            public object Make() => Sys.Activator.CreateInstance(typeof(ExamineItemPayload));\n        }\n    }\n}\n")]
    public void An_Activator_reached_through_a_using_alias_named_System_of_another_namespace_is_not_the_framework_one(string creator)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    // A global using alias binds in every file of its project: written in another file, or a Using item of the project's build files.
    [TestCase("SWLOR.Game.Server/GlobalAliases.cs", "global using Activator = Vendor.Activator;\n")]
    [TestCase("SWLOR.Game.Server/SWLOR.Game.Server.csproj", "<Project>\n  <ItemGroup>\n    <Using Include=\"Vendor.Activator\" Alias=\"Activator\" />\n  </ItemGroup>\n</Project>\n")]
    [TestCase("Directory.Build.props", "<Project>\n  <ItemGroup Condition=\"'$(MSBuildProjectName)' == 'SWLOR.Toolset' Or '$(MSBuildProjectName)' == 'SWLOR.Game.Server'\">\n" +
                                       "    <Using Include=\"Vendor.Activator\" Alias=\"Activator\" />\n  </ItemGroup>\n</Project>\n")]
    [TestCase("Directory.Build.props", "<Project>\n  <Choose>\n    <When Condition=\"'$(MSBuildProjectName)' == 'SWLOR.Toolset'\" />\n" +
                                       "    <When Condition=\"'$(MSBuildProjectName)' == 'SWLOR.Game.Server'\">\n      <ItemGroup>\n" +
                                       "        <Using Include=\"Vendor.Activator\" Alias=\"Activator\" />\n      </ItemGroup>\n    </When>\n  </Choose>\n</Project>\n")]
    [TestCase("Directory.Build.props", "<Project>\n  <Choose>\n    <When Condition=\"'$(MSBuildProjectName)' == 'SWLOR.Toolset'\" />\n    <Otherwise>\n      <ItemGroup>\n" +
                                       "        <Using Include=\"Vendor.Activator\" Alias=\"Activator\" />\n      </ItemGroup>\n    </Otherwise>\n  </Choose>\n</Project>\n")]
    public void A_bare_Activator_that_a_global_alias_of_the_project_binds_to_another_type_is_not_the_framework_one(string path, string text)
    {
        Write(PayloadPath, Payload);
        Write(path, text);
        const string creator = "namespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n        public object Make() => Activator.CreateInstance(typeof(ExamineItemPayload));\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    // A bare CreateInstance calls the framework Activator under a using static of it: in the file, or a global one of the project.
    [TestCase("", "using static System.Activator;\n\n", "CreateInstance(typeof(ExamineItemPayload))")]
    [TestCase("", "using static global::System.Activator;\n\n", "CreateInstance<ExamineItemPayload>()")]
    [TestCase("SWLOR.Game.Server/StaticImports.cs", "global using static System.Activator;\n", "CreateInstance(typeof(ExamineItemPayload))")]
    [TestCase("SWLOR.Game.Server/SWLOR.Game.Server.csproj", "<Project>\n  <ItemGroup>\n    <Using Include=\"System.Activator\" Static=\"true\" />\n  </ItemGroup>\n</Project>\n", "CreateInstance<ExamineItemPayload>()")]
    public void A_bare_CreateInstance_under_a_static_import_of_the_Activator_type_that_builds_made_content_is_refused(string importPath, string import, string call)
    {
        Write(PayloadPath, Payload);
        if (importPath.Length > 0)
            Write(importPath, import);
        var creator = (importPath.Length > 0 ? string.Empty : import) +
                      "namespace SWLOR.Game.Server.Feature\n{\n    public class PayloadMaker\n    {\n        public object Make() => " + call + ";\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain($"PayloadMaker.cs:{(importPath.Length > 0 ? 5 : 7)}: Activator.CreateInstance through using static System.Activator builds ExamineItemPayload, which takes services");
        Text("SWLOR.Game.Server/Feature/PayloadMaker.cs").Should().Be(creator);
        Text(PayloadPath).Should().Be(Payload, "the refused file keeps building the made type by type, so the type is held");
    }

    [Test]
    public void A_base_copy_by_type_through_a_static_import_of_the_Activator_type_is_refused_for_the_made_content_deriving_from_it()
    {
        const string effectBase = "using static System.Activator;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                  "        public virtual object Copy() => CreateInstance(GetType())!;\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", effectBase);
        const string burning = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Burning : EffectBase\n    {\n" +
                               "        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Burning.cs", burning);
        Converted("SWLOR.Game.Server/Feature/Burning.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain("EffectBase.cs:7: Activator.CreateInstance(GetType()) in EffectBase copies by type outside a copy method the tool overrides");
        Text("SWLOR.Game.Server/Domain/EffectBase.cs").Should().Be(effectBase);
        Text("SWLOR.Game.Server/Feature/Burning.cs").Should().Be(burning, "the copy would build Burning without its services");
    }

    // A Choose takes its first When whose condition holds, or its Otherwise when none does.
    [TestCase("<Project>\n  <ItemGroup Condition=\"'$(MSBuildProjectName)' == 'SWLOR.Toolset'\">\n    <Using Include=\"Vendor.Activator\" Alias=\"Activator\" />\n  </ItemGroup>\n</Project>\n")]
    [TestCase("<Project>\n  <Choose>\n    <When Condition=\"'$(MSBuildProjectName)' == 'SWLOR.Toolset'\">\n      <ItemGroup>\n" +
              "        <Using Include=\"Vendor.Activator\" Alias=\"Activator\" />\n      </ItemGroup>\n    </When>\n  </Choose>\n</Project>\n")]
    [TestCase("<Project>\n  <Choose>\n    <When Condition=\"'$(MSBuildProjectName)' == 'SWLOR.Game.Server'\" />\n" +
              "    <When Condition=\"'$(MSBuildProjectName)' == 'SWLOR.Game.Server'\">\n      <ItemGroup>\n" +
              "        <Using Include=\"Vendor.Activator\" Alias=\"Activator\" />\n      </ItemGroup>\n    </When>\n  </Choose>\n</Project>\n")]
    [TestCase("<Project>\n  <Choose>\n    <When Condition=\"'$(MSBuildProjectName)' == 'SWLOR.Game.Server'\" />\n    <Otherwise>\n      <ItemGroup>\n" +
              "        <Using Include=\"Vendor.Activator\" Alias=\"Activator\" />\n      </ItemGroup>\n    </Otherwise>\n  </Choose>\n</Project>\n")]
    public void A_global_alias_of_another_project_does_not_bind_in_the_server(string props)
    {
        Write(PayloadPath, Payload);
        Write("Directory.Build.props", props);
        Write("SWLOR.Game.Server.Tests/GlobalAliases.cs", "global using Activator = Vendor.Activator;\n");
        const string creator = "namespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n        public object Make() => Activator.CreateInstance(typeof(ExamineItemPayload), true);\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("PayloadMaker.cs:5: Activator.CreateInstance of ExamineItemPayload with extra arguments");
    }

    [TestCase("<Project>\n  <ItemGroup Condition=\"'$(Configuration)' == 'Debug'\">\n    <Using Include=\"Vendor.Activator\" Alias=\"Activator\" />\n  </ItemGroup>\n</Project>\n",
              "Directory.Build.props adds the global using alias Activator under the condition '$(Configuration)' == 'Debug'")]
    [TestCase("<Project>\n  <Choose>\n    <When Condition=\"'$(Configuration)' == 'Debug'\">\n      <ItemGroup>\n" +
              "        <Using Include=\"Vendor.Activator\" Alias=\"Activator\" />\n      </ItemGroup>\n    </When>\n  </Choose>\n</Project>\n",
              "Directory.Build.props adds the global using alias Activator under the condition '$(Configuration)' == 'Debug'")]
    [TestCase("<Project>\n  <Choose>\n    <When Condition=\"'$(Configuration)' == 'Debug'\" />\n    <Otherwise>\n      <ItemGroup>\n" +
              "        <Using Include=\"Vendor.Activator\" Alias=\"Activator\" />\n      </ItemGroup>\n    </Otherwise>\n  </Choose>\n</Project>\n",
              "Directory.Build.props adds the global using alias Activator under the condition '$(Configuration)' == 'Debug'")]
    [TestCase("<Project>\n  <Target Name=\"AddAlias\" BeforeTargets=\"CoreCompile\">\n    <ItemGroup>\n      <Using Include=\"Vendor.Activator\" Alias=\"Activator\" />\n" +
              "    </ItemGroup>\n  </Target>\n</Project>\n",
              "Directory.Build.props adds the global using alias Activator in a target")]
    [TestCase("<Project>\n  <ItemGroup>\n    <Using Remove=\"Vendor.Activator\" />\n  </ItemGroup>\n</Project>\n",
              "Directory.Build.props removes or updates the global using Vendor.Activator")]
    public void A_global_alias_the_tool_cannot_tell_applies_stops_the_run(string props, string message)
    {
        Write(PayloadPath, Payload);
        Write("Directory.Build.props", props);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Failed);

        log.ToString().Should().Contain(message);
        Text(PayloadPath).Should().Be(Payload);
    }

    [Test]
    public void An_alias_of_System_Activator_beside_an_alias_named_System_is_the_framework_one()
    {
        // The target of a using alias sees no alias of its own body, so System there is the framework namespace.
        Write(PayloadPath, Payload);
        const string creator = "namespace SWLOR.Game.Server.Domain\n{\n    using System = Vendor;\n    using A = System.Activator;\n\n    public class PayloadMaker\n    {\n" +
                               "        public object Make() => A.CreateInstance(typeof(ExamineItemPayload));\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Activator.CreateInstance through the using alias A builds ExamineItemPayload");
        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    [Test]
    public void A_service_parameter_that_the_constructor_does_not_assign_to_its_property_is_refused()
    {
        const string held = "using SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Held\n    {\n        private IItemService Item { get; }\n\n" +
                            "        public Held(IItemService item)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Held.cs", held);
        Converted("SWLOR.Game.Server/Feature/Held.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("does not assign it to its property");
        Text("SWLOR.Game.Server/Feature/Held.cs").Should().Be(held);
    }

    [TestCase("_other = item;")]
    [TestCase("if (item != null)\n            {\n                Item = item;\n            }")]
    [TestCase("System.Action set = () => Item = item;\n            set();")]
    public void A_service_parameter_the_constructor_puts_anywhere_but_its_property_is_refused(string body)
    {
        var held = "using SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Held\n    {\n        private object _other;\n\n" +
                   "        private IItemService Item { get; }\n\n        public Held(IItemService item)\n        {\n            " + body + "\n        }\n\n" +
                   "        public string Name() => Item.GetName(1) + _other;\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Held.cs", held);
        Converted("SWLOR.Game.Server/Feature/Held.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("does not assign it to its property");
        Text("SWLOR.Game.Server/Feature/Held.cs").Should().Be(held);
    }

    [Test]
    public void A_service_parameter_assigned_through_this_to_its_property_is_taken()
    {
        Write("SWLOR.Game.Server/Feature/Held.cs", "using SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Held\n    {\n" +
                                                   "        private IItemService Item { get; }\n\n        public Held(IItemService item)\n        {\n            this.Item = item;\n        }\n\n" +
                                                   "        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Held.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());
    }

    [Test]
    public void An_alias_of_a_custom_type_named_Activator_is_not_the_framework_one()
    {
        Write(PayloadPath, Payload);
        const string creator = "using A = Vendor.Activator;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n" +
                               "        public object Make() => A.CreateInstance(typeof(ExamineItemPayload), true);\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
        Text(PayloadPath).Should().NotBe(Payload, "the custom call builds nothing the tool converts");
    }

    [TestCase("return (EffectBase)Activator.CreateInstance(GetType())!;")]
    [TestCase("return Activator.CreateInstance(GetType()) as EffectBase;")]
    [TestCase("return (EffectBase)(Activator.CreateInstance(GetType())!);")]
    public void A_copy_method_whose_result_is_marked_or_converted_is_overridden(string body)
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            " + body + "\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Burning.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Burning : EffectBase\n    {\n" +
                                                      "        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Burning.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Burning.cs").Should().Contain("        public override EffectBase Clone()\n        {\n            return new Burning(Item);\n        }\n");
    }

    [Test]
    public void A_copy_by_type_of_another_shape_is_refused_and_the_made_content_it_copies_stays_as_written()
    {
        const string effectBase = "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                  "        public virtual EffectBase Clone()\n        {\n            var copy = (EffectBase)Activator.CreateInstance(GetType());\n            return copy;\n        }\n    }\n}\n";
        const string burning = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Burning : EffectBase\n    {\n" +
                               "        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", effectBase);
        Write("SWLOR.Game.Server/Feature/Burning.cs", burning);
        Converted("SWLOR.Game.Server/Feature/Burning.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("EffectBase.cs:9: Activator.CreateInstance(GetType()) in EffectBase copies by type outside a copy method the tool overrides")
            .And.Contain("Burning takes services, but SWLOR.Game.Server/Domain/EffectBase.cs creates it and does not convert");
        Text("SWLOR.Game.Server/Domain/EffectBase.cs").Should().Be(effectBase);
        Text("SWLOR.Game.Server/Feature/Burning.cs").Should().Be(burning);
    }

    [Test]
    public void A_using_alias_named_Activator_that_binds_another_type_is_not_the_framework_one()
    {
        Write(PayloadPath, Payload);
        const string creator = "using Activator = Vendor.Activator;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n" +
                               "        public object Make() => Activator.CreateInstance(typeof(ExamineItemPayload));\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    // A local, parameter or member named Activator (or System, before .Activator) binds before the type, so the call may be the value's.
    [TestCase("PayloadMaker", "private readonly Maker Activator = new Maker();\n\n        public object Make() => Activator.CreateInstance(typeof(ExamineItemPayload));", "Activator")]
    [TestCase("PayloadMaker", "public object Make()\n        {\n            var Activator = new Maker();\n            return Activator.CreateInstance(typeof(ExamineItemPayload));\n        }", "Activator")]
    [TestCase("PayloadMaker", "public object Make(Maker Activator) => Activator.CreateInstance<ExamineItemPayload>();", "Activator")]
    [TestCase("PayloadMaker(Maker Activator)", "public object Make() => Activator.CreateInstance(typeof(ExamineItemPayload));", "Activator")]
    [TestCase("PayloadMaker : MakerBase", "public object Make() => Activator.CreateInstance(typeof(ExamineItemPayload));", "Activator")]
    [TestCase("PayloadMaker", "private Holder System { get; } = new Holder();\n\n        public object Make() => System.Activator.CreateInstance(typeof(ExamineItemPayload));", "System")]
    public void An_activation_whose_receiver_may_be_a_value_of_its_name_is_refused(string header, string body, string name)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/MakerBase.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public abstract class MakerBase\n    {\n" +
                                                        "        protected Maker Activator { get; } = new Maker();\n    }\n}\n");
        var creator = "namespace SWLOR.Game.Server.Feature\n{\n    public class " + header + "\n    {\n        " + body + "\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain($"PayloadMaker.cs:{creator.Split('\n').ToList().FindIndex(line => line.Contains("CreateInstance")) + 1}: Activator.CreateInstance of ExamineItemPayload: " +
                                        $"{name} here may be a local, parameter or member of that name rather than the framework type");
        Text("SWLOR.Game.Server/Feature/PayloadMaker.cs").Should().Be(creator);
    }

    // A using alias named like made content binds where it is written (or a type of an enclosing namespace hides it), so the creation may build either.
    [TestCase("public object Make() => new ExamineItemPayload(5u);", "ExamineItemPayload is also a using alias of Vendor.Payload here")]
    [TestCase("public object Make() => Activator.CreateInstance(typeof(ExamineItemPayload));", "Activator.CreateInstance of ExamineItemPayload, which is also a using alias of Vendor.Payload here")]
    public void A_creation_through_a_using_alias_named_like_made_content_is_refused(string member, string message)
    {
        Write(PayloadPath, Payload);
        var creator = "using SWLOR.Game.Server.Feature;\nusing ExamineItemPayload = Vendor.Payload;\n\nnamespace SWLOR.Game.Server.Market\n{\n    public class PayloadMaker\n    {\n        " + member + "\n    }\n}\n";
        Write("SWLOR.Game.Server/Market/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain("PayloadMaker.cs:8: " + message);
        Text("SWLOR.Game.Server/Market/PayloadMaker.cs").Should().Be(creator);
    }

    private const string CellHolder = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n        public Holder(Cell cell)\n        {\n        }\n\n" +
                                      "        public string Name() => Item.GetName(1);\n    }\n}\n";

    // A value type written by its simple name would bind a type parameter or a nested type of that name where the creation is.
    [TestCase("Maker", "public Holder Make<Cell>() => new Holder(default);")]
    [TestCase("Maker<Cell>", "public Holder Make() => new Holder(default);")]
    [TestCase("Maker", "public class Cell\n        {\n        }\n\n        public Holder Make() => new Holder(default);")]
    public void A_creation_whose_value_type_a_type_parameter_or_nested_type_of_its_name_would_hide_is_refused(string header, string body)
    {
        Write("SWLOR.Game.Server/Domain/Cell.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public struct Cell\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Holder.cs", CellHolder);
        var creator = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class " + header + "\n    {\n        " + body + "\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", creator);
        Converted("SWLOR.Game.Server/Feature/Holder.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain("new Holder(...): its value type Cell may name another type Cell here");
        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(creator);
    }

    // A test project sees its own types beside the server's: one named like the made type, or like a value type, may be what a name binds.
    [TestCase("SWLOR.Game.Server.Tests/Feature/ExamineItemPayload.cs", "namespace SWLOR.Game.Server.Tests.Feature\n{\n    public class ExamineItemPayload\n    {\n        public ExamineItemPayload(uint id)\n        {\n        }\n    }\n}\n",
              "var payload = new ExamineItemPayload(5u);", "new ExamineItemPayload(...): the tool cannot tell whether ExamineItemPayload is SWLOR.Game.Server.Feature.ExamineItemPayload")]
    [TestCase("SWLOR.Game.Server.Tests/Feature/Cell.cs", "namespace SWLOR.Game.Server.Tests.Feature\n{\n    public struct Cell\n    {\n    }\n}\n",
              "var holder = new Holder(default);", "new Holder(...): its value type Cell may name another type Cell here")]
    public void A_creation_in_a_test_whose_project_declares_a_type_of_a_name_it_writes_is_refused(string declaredPath, string declared, string statement, string message)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Domain/Cell.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public struct Cell\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Holder.cs", CellHolder);
        Write(declaredPath, declared);
        var fixture = "using SWLOR.Game.Server.Domain;\nusing SWLOR.Game.Server.Feature;\n\nnamespace SWLOR.Game.Server.Tests.Feature\n{\n    public class PayloadTests\n    {\n" +
                      "        public void Builds()\n        {\n            " + statement + "\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server.Tests/Feature/PayloadTests.cs", fixture);
        Converted(PayloadPath, "SWLOR.Game.Server/Feature/Holder.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain("PayloadTests.cs:10: " + message);
        Text("SWLOR.Game.Server.Tests/Feature/PayloadTests.cs").Should().Be(fixture);
    }

    [Test]
    public void A_value_type_another_namespace_of_the_creator_also_declares_is_written_in_full()
    {
        // Market declares its own Cell, which binds before the imported Domain one where the creation is.
        Write("SWLOR.Game.Server/Domain/Cell.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public struct Cell\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Market/Cell.cs", "namespace SWLOR.Game.Server.Market\n{\n    public struct Cell\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Holder.cs", CellHolder);
        Write("SWLOR.Game.Server/Market/Maker.cs", "using SWLOR.Game.Server.Domain;\nusing SWLOR.Game.Server.Feature;\n\nnamespace SWLOR.Game.Server.Market\n{\n    public class Maker\n    {\n" +
                                                   "        public Holder Make() => new Holder(default);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Holder.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Market/Maker.cs").Should().Contain("Content.Create<Holder, SWLOR.Game.Server.Domain.Cell>(default)");
    }

    // A name a base class gives the class binds that member before GameServices or a singleton, and an injected property would hide it.
    [TestCase("Item", "public string Name() => Item.GetName(1);")]
    [TestCase("Buy", "public void Go() => Buy.Activate();")]
    public void A_service_or_singleton_name_a_base_class_declares_as_a_member_is_refused(string name, string member)
    {
        Write("SWLOR.Game.Server/Feature/Buy.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public static class Buy\n    {\n        public static void Activate() { Currency.TakeCurrency(1, 1); }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/ShopBase.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public abstract class ShopBase\n    {\n        protected Bag " + name + " { get; } = new Bag();\n    }\n}\n");
        var shop = "namespace SWLOR.Game.Server.Feature\n{\n    public class Shop : ShopBase\n    {\n        " + member + "\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Shop.cs", shop);
        Converted("SWLOR.Game.Server/Feature/Buy.cs", "SWLOR.Game.Server/Feature/Shop.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain($"Shop.cs:5: {name} here may be the member {name} that a base class of Shop declares, and an injected {name} would hide it");
        Text("SWLOR.Game.Server/Feature/Shop.cs").Should().Be(shop);
    }

    // The receiver read is the one of the copy's own call, not of another CreateInstance the method names (in an attribute).
    [TestCase("", 7)]
    [TestCase("[System.Obsolete(nameof(System.Activator.CreateInstance))]\n        ", 8)]
    public void A_base_copy_whose_Activator_may_be_a_member_of_the_base_is_refused_for_the_made_content_deriving_from_it(string attribute, int line)
    {
        var effectBase = "namespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n        protected Cloner Activator { get; } = new Cloner();\n\n        " + attribute +
                         "public virtual EffectBase Clone() => (EffectBase)Activator.CreateInstance(GetType());\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", effectBase);
        const string leaf = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : EffectBase\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Leaf.cs", leaf);
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain($"EffectBase.cs:{line}: Activator.CreateInstance(GetType()) in EffectBase copies by type outside a copy method the tool overrides");
        Text("SWLOR.Game.Server/Domain/EffectBase.cs").Should().Be(effectBase);
        Text("SWLOR.Game.Server/Feature/Leaf.cs").Should().Be(leaf, "no override replaces a copy that may call the member's CreateInstance");
    }

    [Test]
    public void A_tree_that_declares_a_type_named_Activator_is_not_converted()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Activator.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public static class Activator\n    {\n    }\n}\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Failed);

        log.ToString().Should().Contain("SWLOR.Game.Server/Feature/Activator.cs declares a type named Activator");
        Text(PayloadPath).Should().Be(Payload);
    }

    [Test]
    public void A_factory_call_of_the_characterization_project_that_names_another_type_of_the_value_types_name_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/Cell.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public class Cell\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Other/Cell.cs", "namespace SWLOR.Game.Server.Feature.Other\n{\n    public class Cell\n    {\n    }\n}\n");
        Write(PayloadPath, "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class ExamineItemPayload\n    {\n" +
                           "        private readonly Cell _cell;\n\n        public ExamineItemPayload(Cell cell)\n        {\n            _cell = cell;\n        }\n\n" +
                           "        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server.CharacterizationTests/SWLOR.Game.Server.CharacterizationTests.csproj",
            "<Project>\n  <ItemGroup>\n    <ProjectReference Include=\"..\\SWLOR.Game.Server\\SWLOR.Game.Server.csproj\" />\n  </ItemGroup>\n</Project>\n");
        var test = "using SWLOR.Game.Server.Domain;\nusing SWLOR.Game.Server.Feature;\n\nnamespace SWLOR.Game.Server.CharacterizationTests\n{\n    public class PayloadTests\n    {\n" +
                   "        private object Make() => Content.Create<ExamineItemPayload, Feature.Other.Cell>(null);\n\n" +
                   "        private object Made() => Content.Create<ExamineItemPayload, Cell>(null);\n    }\n}\n";
        Write("SWLOR.Game.Server.CharacterizationTests/PayloadTests.cs", test);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused, log.ToString());

        log.ToString().Should().Contain("PayloadTests.cs:8: Content.Create<ExamineItemPayload, Feature.Other.Cell> is not the form the tool writes for ExamineItemPayload (value types Cell)")
            .And.NotContain("PayloadTests.cs:10", "the call that spells the value type as the tool writes it reverses to the same constructor");
        Text("SWLOR.Game.Server.CharacterizationTests/PayloadTests.cs").Should().Be(test);
    }

    // Every factory call of the syntax is checked, however it is spaced, as the reverse turns each one back into a creation.
    [TestCase("object", true, "Content.Create")]
    [TestCase("uint", false, "Content.Create")]
    [TestCase("object", true, "Content. Create")]
    [TestCase("object", true, "Content\n            .Create")]
    [TestCase("object", true, "Content./* factory */Create")]
    public void A_factory_call_of_the_characterization_project_with_other_value_types_than_the_tool_writes_is_refused(string valueType, bool refused, string call)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server.CharacterizationTests/SWLOR.Game.Server.CharacterizationTests.csproj",
            "<Project>\n  <ItemGroup>\n    <ProjectReference Include=\"..\\SWLOR.Game.Server\\SWLOR.Game.Server.csproj\" />\n  </ItemGroup>\n</Project>\n");
        var test = "using SWLOR.Game.Server.Feature;\n\nnamespace SWLOR.Game.Server.CharacterizationTests\n{\n    public class PayloadTests\n    {\n" +
                   "        private object Make(uint target) => " + call + "<ExamineItemPayload, " + valueType + ">(target);\n    }\n}\n";
        Write("SWLOR.Game.Server.CharacterizationTests/PayloadTests.cs", test);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(refused ? ContentInjectionRunner.Refused : ContentInjectionRunner.Ok, log.ToString());

        if (refused)
            log.ToString().Should().Contain("PayloadTests.cs:7: Content.Create<ExamineItemPayload, object> is not the form the tool writes for ExamineItemPayload (value types uint)");
        Text("SWLOR.Game.Server.CharacterizationTests/PayloadTests.cs").Should().Be(test);
    }

    [Test]
    public void A_plain_override_beside_a_generic_copy_by_type_does_not_override_it()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone() => null;\n\n" +
                                                        "        public virtual T Clone<T>() where T : EffectBase => (T)Activator.CreateInstance(GetType());\n    }\n}\n");
        const string leaf = "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public sealed class Leaf : EffectBase\n    {\n" +
                            "        public override EffectBase Clone() => new Leaf();\n\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Leaf.cs", leaf);
        Converted("SWLOR.Game.Server/Feature/Leaf.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Leaf takes services, and EffectBase.Clone is a generic method that copies it with Activator.CreateInstance(GetType())");
        Text("SWLOR.Game.Server/Feature/Leaf.cs").Should().Be(leaf);
    }

    [Test]
    public void An_Activator_alias_of_a_sibling_namespace_does_not_reach_the_call()
    {
        Write(PayloadPath, Payload);
        const string creator = "namespace Vendor.Tools\n{\n    using Activator = Vendor.Activator;\n}\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class PayloadMaker\n    {\n" +
                               "        public object Make() => Activator.CreateInstance(typeof(ExamineItemPayload), 5u);\n    }\n}\n";
        Write("SWLOR.Game.Server/Domain/PayloadMaker.cs", creator);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("PayloadMaker.cs:10: Activator.CreateInstance of ExamineItemPayload with extra arguments");
        Text("SWLOR.Game.Server/Domain/PayloadMaker.cs").Should().Be(creator);
    }

    [Test]
    public void A_registered_type_before_the_values_that_the_class_does_not_take_as_a_service_is_refused()
    {
        const string strayed = "using SWLOR.Game.Server.Domain.Economy;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Strayed\n    {\n        private readonly string _id;\n\n" +
                               "        public Strayed(IBankService bank, string id)\n        {\n            _id = id;\n        }\n\n        public string Name() => Item.GetName(1) + _id;\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Strayed.cs", strayed);
        Converted("SWLOR.Game.Server/Feature/Strayed.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Strayed.cs:9: A constructor of Strayed takes IBankService bank before its values");
        Text("SWLOR.Game.Server/Feature/Strayed.cs").Should().Be(strayed);
    }

    // The content factory passes a registered type after a value as a value, and the content check refuses it at startup.
    [TestCase("string id, IBankService bank", "IBankService bank after its values")]
    [TestCase("string id, IBankService? bank", "IBankService? bank after its values")]
    // Item is the service the conversion adds, so the constructor would take it twice.
    [TestCase("string id, IItemService item", "IItemService item after its values")]
    [TestCase("IItemService item, string id, IBankService bank", "IBankService bank after its values")]
    // Injected, but the tool does not read it as the service it holds.
    [TestCase("IBankService? bank, string id", "IBankService? bank, a registered type written nullable")]
    public void A_constructor_that_takes_a_registered_type_after_its_values_or_written_nullable_is_refused(string parameters, string expected)
    {
        var trailing = "using SWLOR.Game.Server.Domain.Economy;\nusing SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Trailing\n    {\n" +
                       "        private readonly string _id;\n\n        public Trailing(" + parameters + ")\n        {\n            _id = id;\n        }\n\n" +
                       "        public string Name() => Item.GetName(1) + _id;\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Trailing.cs", trailing);
        Converted("SWLOR.Game.Server/Feature/Trailing.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Trailing.cs:10: A constructor of Trailing takes " + expected);
        Text("SWLOR.Game.Server/Feature/Trailing.cs").Should().Be(trailing);
    }

    [Test]
    public void Made_content_whose_copy_chain_names_a_type_the_tree_declares_twice_is_refused()
    {
        Write("SWLOR.Game.Server/Domain/EffectBase.cs", "using System;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public abstract class EffectBase\n    {\n" +
                                                        "        public virtual EffectBase Clone()\n        {\n            return (EffectBase)Activator.CreateInstance(GetType());\n        }\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Middle.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public abstract class Middle : EffectBase\n    {\n    }\n}\n");
        Write("SWLOR.Game.Server/Other/Middle.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Other\n{\n    public class Middle : EffectBase\n    {\n" +
                                                   "        public override EffectBase Clone() => null;\n    }\n}\n");
        const string burning = "namespace SWLOR.Game.Server.Feature\n{\n    public sealed class Burning : Middle\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Burning.cs", burning);
        Converted("SWLOR.Game.Server/Feature/Burning.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Burning takes services and a base of it copies by type (Activator.CreateInstance(GetType())), but the tree declares more than one type named Middle");
        Text("SWLOR.Game.Server/Feature/Burning.cs").Should().Be(burning);
    }

    [Test]
    public void A_using_static_GameServices_of_an_inner_namespace_binds_before_an_alias_further_out()
    {
        const string named = "namespace SWLOR.Game.Server\n{\n    using Item = System.Object;\n\n    namespace Feature\n    {\n        using static SWLOR.Game.Server.Composition.GameServices;\n\n" +
                             "        public class Named\n        {\n            public string Name() => Item.GetName(1);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Named.cs", named);
        Converted("SWLOR.Game.Server/Feature/Named.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Named.cs").Should().Contain("IItemService item", "Item binds to the GameServices member the inner namespace imports");
    }

    [TestCase("\"x\"", "int count", "string text")]
    [TestCase("1.5", "int count", "double amount")]
    [TestCase("5L", "int count", "long amount")]
    [TestCase("300", "byte count", "int amount")]
    [TestCase("1.5f", "decimal count", "float amount")]
    [TestCase("'c'", "short count", "char letter")]
    [TestCase("(1.5)", "int count", "double amount")]
    // Through this., an argument the syntax cannot type may leave the in-class method inapplicable, so it types nothing.
    [TestCase("_amount", "double count", "double amount")]
    // A named argument binds by name, and the in-class method has no parameter x.
    [TestCase("x: 1", "int count", "int x")]
    public void A_target_typed_new_passed_to_an_in_class_method_that_cannot_take_the_other_arguments_is_not_typed_from_it(string other, string inClass, string extension)
    {
        Write(PayloadPath, Payload);
        var maker = "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n" +
                    "        public void Go() => this.Use(new(5u), " + other + ");\n\n        private void Use(ExamineItemPayload payload, " + inClass + ")\n        {\n        }\n    }\n\n" +
                    "    public static class MakerExtensions\n    {\n        public static void Use(this Maker maker, object value, " + extension + ")\n        {\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Maker.cs:5: A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    [Test]
    public void A_target_typed_new_passed_through_this_is_not_typed_from_a_local_function_of_that_name()
    {
        Write(PayloadPath, Payload);
        const string maker = "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n        public void Go()\n        {\n" +
                             "            this.Use(new(5u), \"x\");\n\n            void Use(ExamineItemPayload payload, string text)\n            {\n            }\n        }\n    }\n\n" +
                             "    public static class MakerExtensions\n    {\n        public static void Use(this Maker maker, object value, string text)\n        {\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Maker.cs:7: A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    // The syntax cannot type the other argument, so the tool cannot be sure the in-class method takes the call rather than the one
    // the using static imports.
    [TestCase("_amount")]
    [TestCase("Amount()")]
    public void A_target_typed_new_passed_by_simple_name_to_an_in_class_method_that_may_not_take_the_other_arguments_is_not_typed_from_it(string other)
    {
        Write(PayloadPath, Payload);
        var maker = "using static SWLOR.Game.Server.Feature.MakerHelpers;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n" +
                    "        public void Go() => Use(new(5u), " + other + ");\n\n        private void Use(ExamineItemPayload payload, string text)\n        {\n        }\n    }\n\n" +
                    "    public static class MakerHelpers\n    {\n        public static void Use(object value, double amount)\n        {\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Maker.cs:7: A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    [Test]
    public void A_target_typed_new_passed_by_simple_name_is_not_typed_from_an_explicit_interface_implementation()
    {
        // A simple name never reaches IUser.Use, so the call binds to the method the using static imports.
        Write(PayloadPath, Payload);
        const string maker = "using static SWLOR.Game.Server.Feature.MakerHelpers;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public interface IUser\n    {\n        void Use(ExamineItemPayload payload);\n    }\n\n" +
                             "    public class Maker : IUser\n    {\n        public void Go() => Use(new(5u));\n\n        void IUser.Use(ExamineItemPayload payload)\n        {\n        }\n    }\n\n" +
                             "    public static class MakerHelpers\n    {\n        public static void Use(object value)\n        {\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Maker.cs:12: A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    [Test]
    public void A_creation_in_a_partial_test_fixture_is_refused()
    {
        // The container is in the other part, which the tool does not read with this one.
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server.Tests/Feature/PayloadTests.Container.cs", "using SWLOR.Game.Server.Tests.Support;\n\nnamespace SWLOR.Game.Server.Tests.Feature\n{\n    public partial class PayloadTests\n    {\n" +
                                                                         "        private FacadeContainer _container = null!;\n    }\n}\n");
        const string fixture = "using SWLOR.Game.Server.Feature;\n\nnamespace SWLOR.Game.Server.Tests.Feature\n{\n    public partial class PayloadTests\n    {\n        public void Builds()\n        {\n" +
                               "            var payload = new ExamineItemPayload(5u);\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server.Tests/Feature/PayloadTests.cs", fixture);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("PayloadTests.cs:9: Made content is created in the partial class PayloadTests, whose other parts may hold its container");
        Text("SWLOR.Game.Server.Tests/Feature/PayloadTests.cs").Should().Be(fixture);
    }

    [Test]
    public void A_converted_class_with_a_member_named_Content_creates_through_the_factory_under_its_own_name()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Shop.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Shop\n    {\n        public string Content => \"x\";\n\n" +
                                                   "        public ExamineItemPayload Make() => new ExamineItemPayload(5u);\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Converted(PayloadPath, "SWLOR.Game.Server/Feature/Shop.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        var shop = Text("SWLOR.Game.Server/Feature/Shop.cs");
        shop.Should().Contain("IContentFactory ContentService { get; }");
        shop.Should().Contain("public ExamineItemPayload Make() => ContentService.Create<ExamineItemPayload, uint>(5u);");
        Text(NameTable.RegistrationsPath).Should().Contain("yield return new ContentSignature(typeof(SWLOR.Game.Server.Feature.ExamineItemPayload), typeof(uint));",
            "reload validation checks the creation the class makes through its ContentService");
    }

    [Test]
    public void A_creation_is_recorded_under_the_name_its_class_holds_the_factory_by_and_not_through_another_member_named_Content()
    {
        // Converted in an earlier wave, so not in this run's list: one holds the factory as ContentService beside a member named Content,
        // one under a name of its own read through this., and one has a member named Content that is no factory.
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Shop.cs", "using SWLOR.Game.Server.Core;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public partial class Shop\n    {\n" +
                                                   "        public Shop(IContentFactory contentService)\n        {\n            ContentService = contentService;\n        }\n\n" +
                                                   "        private IContentFactory ContentService { get; }\n\n        public string Content => \"x\";\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Shop.Make.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public partial class Shop\n    {\n" +
                                                        "        public ExamineItemPayload Make() => ContentService.Create<ExamineItemPayload, uint>(5u);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Stall.cs", "using SWLOR.Game.Server.Core;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Stall\n    {\n" +
                                                    "        public Stall(IContentFactory factory)\n        {\n            Factory = factory;\n        }\n\n" +
                                                    "        private IContentFactory Factory { get; }\n\n" +
                                                    "        public ExamineItemPayload Make() => this.Factory.Create<ExamineItemPayload, int>(5);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Crate.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Crate\n    {\n        public Bag Content { get; } = new Bag();\n\n" +
                                                    "        public object Make() => Content.Create<ExamineItemPayload, long>(5L);\n    }\n}\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text(NameTable.RegistrationsPath).Should().Contain("yield return new ContentSignature(typeof(SWLOR.Game.Server.Feature.ExamineItemPayload), typeof(uint));")
            .And.Contain("yield return new ContentSignature(typeof(SWLOR.Game.Server.Feature.ExamineItemPayload), typeof(int));")
            .And.NotContain("typeof(long)", "Crate's Content is a bag, not the content factory");
    }

    [Test]
    public void A_creation_in_a_class_with_a_member_named_Content_that_is_no_content_factory_is_refused()
    {
        Write(PayloadPath, Payload);
        const string builder = "namespace SWLOR.Game.Server.Feature\n{\n    public class Builder\n    {\n        public string Content => \"x\";\n\n" +
                               "        public ExamineItemPayload Make() => new ExamineItemPayload(5u);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Builder.cs", builder);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Builder.cs:7: Builder has a member named Content that is no IContentFactory");
        Text("SWLOR.Game.Server/Feature/Builder.cs").Should().Be(builder);
    }

    // T is in no parameter, so it does not infer, the in-class method is no candidate, and the call goes on to the extension.
    [TestCase("", "", "")]
    [TestCase(", 1", ", int count", ", int count")]
    public void A_target_typed_new_passed_through_this_is_not_typed_from_a_generic_method_whose_type_arguments_may_not_infer(string other, string inClass, string extension)
    {
        Write(PayloadPath, Payload);
        var maker = "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n" +
                    "        public void Go() => this.Use(new(5u)" + other + ");\n\n        private void Use<T>(ExamineItemPayload payload" + inClass + ")\n        {\n        }\n    }\n\n" +
                    "    public static class MakerExtensions\n    {\n        public static void Use(this Maker maker, object value" + extension + ")\n        {\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Maker.cs:5: A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    [Test]
    public void A_target_typed_new_passed_through_this_is_typed_from_a_plain_overload_beside_a_generic_one()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Maker.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n        public void Go() => this.Use(new(5u));\n\n" +
                                                    "        private void Use<T>(ExamineItemPayload payload)\n        {\n        }\n\n        private void Use(ExamineItemPayload payload)\n        {\n        }\n    }\n}\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Contain("this.Use(Content.Create<ExamineItemPayload, uint>(5u))");
    }

    // Use(Shelf, params string[]) takes (new(5u), default) in its normal form and wins over Use(ExamineItemPayload, object), which the
    // syntax cannot rank.
    [TestCase("private void Use(Shelf shelf, params string[] rest)")]
    [TestCase("private void Use(Shelf shelf, int count = 0, params string[] rest)")]
    public void A_target_typed_new_beside_a_params_overload_that_may_take_the_call_is_not_typed(string paramsOverload)
    {
        Write(PayloadPath, Payload);
        var maker = "namespace SWLOR.Game.Server.Feature\n{\n    public class Shelf\n    {\n        public Shelf(uint size)\n        {\n        }\n    }\n\n    public class Maker\n    {\n" +
                    "        public void Go() => Use(new(5u), default);\n\n        private void Use(ExamineItemPayload payload, object other)\n        {\n        }\n\n" +
                    "        " + paramsOverload + "\n        {\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    // A params overload that needs more fixed arguments than the call gives cannot take it.
    [Test]
    public void A_target_typed_new_beside_a_params_overload_that_cannot_take_the_call_is_typed()
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Maker.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Shelf\n    {\n        public Shelf(uint size)\n        {\n        }\n    }\n\n" +
                                                    "    public class Maker\n    {\n        public void Go() => Use(new(5u), default);\n\n" +
                                                    "        private void Use(ExamineItemPayload payload, object other)\n        {\n        }\n\n" +
                                                    "        private void Use(Shelf shelf, int count, int more, params string[] rest)\n        {\n        }\n    }\n}\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Contain("Use(Content.Create<ExamineItemPayload, uint>(5u), default)");
    }

    // A made type no longer meets new() once it takes services: written as a type argument where new() is required, or given through
    // an argument to a type parameter whose constraints let made content in.
    [TestCase("", "public static int Score<T>(int level) where T : new() => level;", "Scorer.Score<Buff>(1)", "Buff is the type argument of Score<...> where it must meet new()")]
    [TestCase("using B = SWLOR.Game.Server.Feature.Buff;\n", "public static int Score<T>(int level) where T : new() => level;", "Scorer.Score<B>(1)",
              "B is the type argument of Score<...> where it must meet new(), and Buff takes services")]
    [TestCase("", "public sealed class Holder<T> where T : class, new()\n        {\n        }\n\n        public static int Score<T>(int level) => level;",
              "new Scorer.Holder<Buff>().GetHashCode()", "Buff is the type argument of Holder<...> where it must meet new()")]
    [TestCase("", "public static int Score<T>(T value) where T : new() => 1;", "Scorer.Score(new Buff())",
              "T must meet new() and a caller may give it through an argument, and nothing it is constrained to rules out made content with services (Buff)")]
    public void A_made_type_where_new_is_required_is_refused(string usings, string scorer, string call, string reason)
    {
        Write("SWLOR.Game.Server/Feature/Buff.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Buff\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/Scorer.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public static class Scorer\n    {\n        " + scorer + "\n    }\n}\n");
        var user = usings + "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class User\n    {\n        public int Go() => " + call + ";\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/User.cs", user);
        Converted("SWLOR.Game.Server/Feature/Buff.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain(reason);
    }

    // Without new(), or with a constraint no made type meets, the made type is free to take services; a Score<T> with new() that the
    // call cannot bind (in a test project the server cannot see, or in another type than the one the call names) does not count.
    [TestCase("public static int Score<T>(int level) => level;", "Scorer.Score<Buff>(1)", "", "")]
    [TestCase("public static int Score<T>(T value) where T : System.Exception, new() => 1;", "Scorer.Score(new System.Exception())", "", "")]
    [TestCase("public static int Score<T>(int level) => level;", "Scorer.Score<Buff>(1)", "SWLOR.Game.Server.Tests/Probes.cs",
              "namespace SWLOR.Game.Server.Tests\n{\n    public static class Probes\n    {\n        public static int Score<T>(int level) where T : new() => level;\n    }\n}\n")]
    [TestCase("public static int Score<T>(int level) => level;", "Scorer.Score<Buff>(1)", "SWLOR.Game.Server/Domain/Other.cs",
              "namespace SWLOR.Game.Server.Domain\n{\n    public static class Other\n    {\n        public static int Score<T>(int level) where T : new() => level;\n    }\n}\n")]
    public void A_made_type_where_new_is_not_required_converts(string scorer, string call, string otherPath, string other)
    {
        Write("SWLOR.Game.Server/Feature/Buff.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Buff\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Domain/Scorer.cs", "namespace SWLOR.Game.Server.Domain\n{\n    public static class Scorer\n    {\n        " + scorer + "\n    }\n}\n");
        if (otherPath.Length > 0)
            Write(otherPath, other);
        Write("SWLOR.Game.Server/Feature/User.cs", "using SWLOR.Game.Server.Domain;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class User\n    {\n        public int Go() => " + call + ";\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Buff.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Buff.cs").Should().Contain("public Buff(IItemService item)");
    }

    // new Picker(Item, 8u) hands Picker the service Holder holds, so it stays and Holder needs no content factory for it.
    [Test]
    public void A_converted_class_that_creates_made_content_by_passing_its_own_services_takes_no_content_factory()
    {
        Write("SWLOR.Game.Server/Feature/Picker.cs", "using SWLOR.Game.Server.Domain.Items;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Picker\n    {\n" +
                                                     "        private IItemService Item { get; }\n\n        public Picker(IItemService item, uint owner)\n        {\n            Item = item;\n        }\n\n" +
                                                     "        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server/Feature/Holder.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Holder\n    {\n        public string Name() => Item.GetName(1);\n\n" +
                                                     "        public Picker Pick() => new Picker(Item, 8u);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Holder.cs", "SWLOR.Game.Server/Feature/Picker.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Holder.cs").Should().Contain("private IItemService Item { get; }").And.Contain("public Picker Pick() => new Picker(Item, 8u);")
            .And.NotContain("IContentFactory").And.NotContain("Content.Create");
    }

    // A test project sees its own declarations beside the server's, so there the same call binds the new() one.
    [Test]
    public void A_made_type_passed_where_a_test_project_generic_requires_new_is_refused_in_that_project()
    {
        Write("SWLOR.Game.Server/Feature/Buff.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Buff\n    {\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        Write("SWLOR.Game.Server.Tests/Probes.cs", "namespace SWLOR.Game.Server.Tests\n{\n    public static class Probes\n    {\n        public static int Score<T>(int level) where T : new() => level;\n    }\n}\n");
        Write("SWLOR.Game.Server.Tests/BuffTests.cs", "using SWLOR.Game.Server.Feature;\n\nnamespace SWLOR.Game.Server.Tests\n{\n    public class BuffTests\n    {\n" +
                                                     "        public int Go() => Probes.Score<Buff>(1);\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Buff.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("BuffTests.cs:7: Buff is the type argument of Score<...> where it must meet new()");
    }

    // A type parameter named like made content binds the name first, so the creation builds whatever type the caller gives it.
    [TestCase("        public ExamineItemPayload Make<ExamineItemPayload>() where ExamineItemPayload : new() => new ExamineItemPayload();\n")]
    [TestCase("        public ExamineItemPayload Make<ExamineItemPayload>() where ExamineItemPayload : new()\n        {\n            ExamineItemPayload made = new();\n            return made;\n        }\n")]
    [TestCase("        public object Make<ExamineItemPayload>() => System.Activator.CreateInstance<ExamineItemPayload>();\n")]
    public void A_creation_of_a_type_parameter_named_like_made_content_is_left_as_written(string member)
    {
        Write(PayloadPath, Payload);
        var maker = "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n" + member + "    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    [Test]
    public void A_creation_in_a_class_whose_type_parameter_is_named_like_made_content_is_left_as_written()
    {
        Write(PayloadPath, Payload);
        const string maker = "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker<ExamineItemPayload> where ExamineItemPayload : new()\n    {\n" +
                             "        public ExamineItemPayload Make() => new ExamineItemPayload();\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    // C# gives an int no implicit conversion to char, but the tool does not drop a char overload on a number: the call stays untyped.
    [Test]
    public void A_target_typed_new_beside_a_char_overload_given_a_number_is_not_typed()
    {
        Write(PayloadPath, Payload);
        const string maker = "namespace SWLOR.Game.Server.Feature\n{\n    public class Shelf\n    {\n        public Shelf(uint size)\n        {\n        }\n    }\n\n    public class Maker\n    {\n" +
                             "        public void Go() => Use(new(5u), 65);\n\n        private void Use(ExamineItemPayload payload, object other)\n        {\n        }\n\n" +
                             "        private void Use(Shelf shelf, char letter)\n        {\n        }\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("A target-typed new() whose type the tool cannot tell");
        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }

    [TestCase("this.Use", "1", "double amount")]
    [TestCase("this.Use", "200", "byte count")]
    [TestCase("this.Use", "5L", "ulong count")]
    [TestCase("this.Use", "(1.5f)", "double amount")]
    [TestCase("this.Use", "'c'", "int count")]
    [TestCase("Use", "1", "double amount")]
    public void A_target_typed_new_passed_to_an_in_class_method_that_takes_the_other_arguments_is_typed_from_it(string call, string other, string inClass)
    {
        Write(PayloadPath, Payload);
        Write("SWLOR.Game.Server/Feature/Maker.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n" +
                                                    "        public void Go() => " + call + "(new(5u), " + other + ");\n\n        private void Use(ExamineItemPayload payload, " + inClass + ")\n        {\n        }\n    }\n}\n");
        Converted(PayloadPath);

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Contain(call + "(Content.Create<ExamineItemPayload, uint>(5u), " + other + ")");
    }

    [TestCase("using Vendor.Tools;\n", "Vendor.GameServices.Item.GetName(1)")]
    [TestCase("using GameServices = Vendor.GameServices;\n", "GameServices.Item.GetName(1)")]
    [TestCase("using Comp = Vendor.Composition;\n", "Comp.GameServices.Item.GetName(1)")]
    [TestCase("using Comp = Vendor.Composition;\n", "Comp::GameServices.Item.GetName(1)")]
    [TestCase("using Services = Vendor.GameServices;\n", "Services.Item.GetName(1)")]
    public void A_receiver_named_GameServices_that_is_not_the_framework_one_is_no_lookup(string usings, string call)
    {
        var custom = usings + "\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Custom\n    {\n        public string Name() => " + call + ";\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Custom.cs", custom);
        Converted("SWLOR.Game.Server/Feature/Custom.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Custom.cs").Should().Be(custom);
    }

    [TestCase("using Comp = SWLOR.Game.Server.Composition;\n", "Comp.GameServices.Item.GetName(1)")]
    [TestCase("using Comp = global::SWLOR.Game.Server.Composition;\n", "Comp::GameServices.Item.GetName(1)")]
    [TestCase("using Server = SWLOR.Game.Server;\n", "Server.Composition.GameServices.Item.GetName(1)")]
    [TestCase("using Services = SWLOR.Game.Server.Composition.GameServices;\n", "Services.Item.GetName(1)")]
    // Namespace SWLOR.Game.Server holds Composition, so the name binds there before the file's alias.
    [TestCase("using Composition = Vendor.Composition;\n", "Composition.GameServices.Item.GetName(1)")]
    public void A_framework_GameServices_reached_through_a_using_alias_or_an_enclosing_namespace_is_a_lookup(string usings, string call)
    {
        var custom = usings + "\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Custom\n    {\n        public string Name() => " + call + ";\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Custom.cs", custom);
        Converted("SWLOR.Game.Server/Feature/Custom.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        var converted = Text("SWLOR.Game.Server/Feature/Custom.cs");
        converted.Should().Contain("private IItemService Item { get; }").And.Contain("public string Name() => Item.GetName(1);").And.NotContain("GameServices.Item");
    }

    // A local, parameter or member named like the leftmost name of the accessor binds before any type, namespace or alias.
    [TestCase("using Services = SWLOR.Game.Server.Composition.GameServices;\n", "public string Name(Vendor.Fake Services) => Services.Item.GetName(1);")]
    [TestCase("", "public string Name(Vendor.Fake GameServices) => GameServices.Item.GetName(1);")]
    [TestCase("using Comp = SWLOR.Game.Server.Composition;\n", "public string Name(Vendor.Fake Comp) => Comp.GameServices.Item.GetName(1);")]
    [TestCase("using Services = SWLOR.Game.Server.Composition.GameServices;\n", "public string Name() => Read(Services => Services.Item.GetName(1));")]
    [TestCase("using Services = SWLOR.Game.Server.Composition.GameServices;\n", "private Vendor.Fake Services;\n\n        public string Name() => Services.Item.GetName(1);")]
    public void A_GameServices_receiver_whose_leading_name_a_value_takes_is_no_lookup(string usings, string members)
    {
        var custom = usings + "\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Custom\n    {\n        " + members + "\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Custom.cs", custom);
        Converted("SWLOR.Game.Server/Feature/Custom.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Custom.cs").Should().Be(custom);
    }

    [TestCase("public class Custom\n    {\n        public string Name(object value) => value is Vendor.Fake Services ? Services.Item.GetName(1) : string.Empty;")]
    [TestCase("public class Custom(Vendor.Fake Services)\n    {\n        public string Name() => Services.Item.GetName(1);")]
    [TestCase("public class Custom : CustomBase\n    {\n        public string Name() => Services.Item.GetName(1);")]
    public void A_GameServices_receiver_whose_leading_name_may_be_a_value_is_refused(string head)
    {
        Write("SWLOR.Game.Server/Feature/CustomBase.cs", "namespace SWLOR.Game.Server.Feature\n{\n    public class CustomBase\n    {\n        protected Vendor.Fake Services;\n    }\n}\n");
        var custom = "using Services = SWLOR.Game.Server.Composition.GameServices;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    " + head + "\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Custom.cs", custom);
        Converted("SWLOR.Game.Server/Feature/Custom.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("Services here may be a value of that name or lead to the services accessor Services");
        Text("SWLOR.Game.Server/Feature/Custom.cs").Should().Be(custom);
    }

    [Test]
    public void A_GameServices_alias_read_outside_the_scope_of_a_local_of_its_name_is_a_lookup()
    {
        Write("SWLOR.Game.Server/Feature/Custom.cs", "using Services = SWLOR.Game.Server.Composition.GameServices;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Custom\n    {\n" +
                                                     "        public string Name(bool flag)\n        {\n            if (flag)\n            {\n                var Services = 1;\n            }\n\n" +
                                                     "            return Services.Item.GetName(1);\n        }\n    }\n}\n");
        Converted("SWLOR.Game.Server/Feature/Custom.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Ok, log.ToString());

        Text("SWLOR.Game.Server/Feature/Custom.cs").Should().Contain("private IItemService Item { get; }").And.Contain("return Item.GetName(1);");
    }

    [Test]
    public void A_standard_generic_constructor_value_is_refused_because_no_signature_can_name_it()
    {
        Write("SWLOR.Game.Server/Domain/Made.cs", "using System.Collections.Generic;\n\nnamespace SWLOR.Game.Server.Domain\n{\n    public class Made\n    {\n        public Made(List<int> input)\n        {\n        }\n\n        public string Name() => Item.GetName(1);\n    }\n}\n");
        const string maker = "using System.Collections.Generic;\n\nnamespace SWLOR.Game.Server.Feature\n{\n    public class Maker\n    {\n        public object Go() => new Made(null);\n    }\n}\n";
        Write("SWLOR.Game.Server/Feature/Maker.cs", maker);
        Converted("SWLOR.Game.Server/Domain/Made.cs");

        var log = new StringWriter();
        Run(RunMode.Apply, log).Should().Be(ContentInjectionRunner.Refused);

        log.ToString().Should().Contain("has the generic type List<int>");
        Text("SWLOR.Game.Server/Feature/Maker.cs").Should().Be(maker);
    }
}
