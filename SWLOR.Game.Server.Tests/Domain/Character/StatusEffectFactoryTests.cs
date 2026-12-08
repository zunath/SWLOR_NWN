using System.Collections;
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Character;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Feature.StatusEffectDefinition;
using SWLOR.NWN.API.NWScript.Enum;

namespace SWLOR.Game.Server.Tests.Domain.Character;

/// <summary>
/// The typed creators: each builds the class its name says, with the same field values and stat group as <c>new</c> with the same
/// arguments. The comparison reads every public property of the two effects by reflection.
/// </summary>
[TestFixture]
public class StatusEffectFactoryTests : StatusEffectServiceTestBase
{
    private static readonly StatusEffectFactory Factory = new();

    public static IEnumerable<MethodInfo> Creators() =>
        typeof(IStatusEffectFactory).GetMethods().OrderBy(method => method.Name, StringComparer.Ordinal);

    private static string CreatorName(MethodInfo method) => method.Name;

    [Test]
    public void TheFactoryHasFortyOneCreatorsIncludingCreateInspired()
    {
        Creators().Should().HaveCount(41);
        Creators().Select(CreatorName).Should().Contain("CreateInspired");
        Creators().Select(CreatorName).Should().OnlyHaveUniqueItems();
    }

    [TestCaseSource(nameof(Creators))]
    public void EveryCreatorReturnsTheClassItNamesWithTheValuesOfNew(MethodInfo creator)
    {
        var type = FindClass(creator);
        var constructor = FindConstructor(type, creator);
        var arguments = SampleArguments(creator);

        var built = (IStatusEffect)creator.Invoke(Factory, arguments)!;
        var direct = (IStatusEffect)constructor.Invoke(arguments);

        built.Should().BeOfType(type);
        AssertSameValues(built, direct);
    }

    [TestCaseSource(nameof(Creators))]
    public void TheApplicationServiceForwardsEveryCreatorToTheFactory(MethodInfo creator)
    {
        var type = FindClass(creator);
        var arguments = SampleArguments(creator);

        var built = (IStatusEffect)creator.Invoke(Application, arguments)!;
        var direct = (IStatusEffect)FindConstructor(type, creator).Invoke(arguments);

        built.Should().BeOfType(type);
        AssertSameValues(built, direct);
    }

    [TestCaseSource(nameof(Creators))]
    public void EveryCreatorBuildsANewInstanceEachTime(MethodInfo creator)
    {
        var arguments = SampleArguments(creator);

        var first = creator.Invoke(Factory, arguments);
        var second = creator.Invoke(Factory, arguments);

        first.Should().NotBeSameAs(second);
    }

    [Test]
    public void TheVenomDefaultTickDamageIsTheEffectsOwnDefault()
    {
        var parameter = typeof(IStatusEffectFactory).GetMethod(nameof(IStatusEffectFactory.CreateVenom))!.GetParameters()[1];

        parameter.HasDefaultValue.Should().BeTrue();
        parameter.DefaultValue.Should().Be(VenomStatusEffect.DefaultDamagePerTick);
    }

    [Test]
    public void CreateVenomWithOneValueMatchesTheConstructorWithOneValue()
    {
        var built = Factory.CreateVenom(25);

        AssertSameValues(built, new VenomStatusEffect(25));
    }

    private static Type FindClass(MethodInfo creator)
    {
        var name = $"{creator.Name.Substring("Create".Length)}StatusEffect";
        var type = typeof(StatusEffectFactory).Assembly.GetType($"{typeof(StatusEffectFactory).Namespace}.{name}");
        type.Should().NotBeNull($"{creator.Name} names {name}");
        return type!;
    }

    private static ConstructorInfo FindConstructor(Type type, MethodInfo creator)
    {
        var types = creator.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
        var constructor = type.GetConstructor(types);
        constructor.Should().NotBeNull($"{type.Name} has the constructor {creator.Name} copies");
        return constructor!;
    }

    private static object?[] SampleArguments(MethodInfo creator)
    {
        var parameters = creator.GetParameters();
        var arguments = new object?[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
            arguments[i] = SampleValue(parameters[i], i);
        return arguments;
    }

    // Distinct small values, so a swapped or dropped argument shows. Fields the constructors clamp keep the sample inside the clamp.
    private static object? SampleValue(ParameterInfo parameter, int index)
    {
        var type = parameter.ParameterType;
        if (type == typeof(int))
            return 2 + index;
        if (type == typeof(float))
            return 3.5f + index;
        if (type == typeof(string))
            return "probe name";
        if (type == typeof(EffectIconType))
            return EffectIconType.Stunned;
        if (type == typeof(StatusEffectCleanseType))
            return StatusEffectCleanseType.Purify;
        if (type == typeof(ResistanceType))
            return ResistanceType.Mind;
        if (type == typeof(SkillType))
            return SkillType.Armor;
        if (type == typeof(StatType))
            return StatType.PhysicalDefensePercentAdjustment;
        if (type == typeof(AbilityImpactSummary))
            return null;
        if (type == typeof(InspiredEffectData))
            return new InspiredEffectData { XPBonusPercent = 7, Might = 2, Requiem = true };

        throw new InvalidOperationException($"No sample for {type.Name}.");
    }

    private static void AssertSameValues(IStatusEffect built, IStatusEffect direct)
    {
        built.GetType().Should().Be(direct.GetType());

        foreach (var property in built.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || property.Name == nameof(IStatusEffect.Id))
                continue;

            var (builtValue, builtError) = Read(property, built);
            var (directValue, directError) = Read(property, direct);

            builtError.Should().Be(directError, property.Name);
            if (property.Name == nameof(IStatusEffect.StatGroup))
                AssertSameStatGroup((StatGroup)builtValue!, (StatGroup)directValue!);
            else if (builtValue is IList builtList && directValue is IList directList)
                builtList.Should().BeEquivalentTo(directList, property.Name);
            else if (builtValue == null || directValue == null || builtValue.GetType().IsValueType || builtValue is string)
                builtValue.Should().Be(directValue, property.Name);
        }
    }

    private static (object?, string?) Read(PropertyInfo property, object instance)
    {
        try
        {
            return (property.GetValue(instance), null);
        }
        catch (TargetInvocationException exception)
        {
            return (null, exception.InnerException!.GetType().Name);
        }
    }

    private static void AssertSameStatGroup(StatGroup built, StatGroup direct)
    {
        built.Stats.Where(pair => pair.Value != 0).Should().BeEquivalentTo(direct.Stats.Where(pair => pair.Value != 0));
        built.Resists.Where(pair => pair.Value != 0).Should().BeEquivalentTo(direct.Resists.Where(pair => pair.Value != 0));
    }
}
