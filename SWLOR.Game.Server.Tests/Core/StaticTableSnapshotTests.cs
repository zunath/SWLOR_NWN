using System.Collections;
using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;

namespace SWLOR.Game.Server.Tests.Core;

/// <summary>
/// Content and domain tables that are built once at type initialization. Each group's snapshot lists every entry (a
/// table of more than <see cref="ListedEntries"/> entries by its digest and count), so a change of collection type cannot
/// change what a table holds. Sequences, and the maps marked as ordered because their
/// callers enumerate them, keep their enumeration order; the other maps and sets are listed sorted, because callers only
/// look entries up in them.
/// </summary>
[TestFixture]
public class StaticTableSnapshotTests
{
    private const string SnapshotFolder = "SWLOR.Game.Server.Tests/Core/Snapshots/";
    private const string RegenerateCommand =
        "SWLOR_UPDATE_SNAPSHOTS=1 dotnet test SWLOR.Game.Server.Tests --filter \"FullyQualifiedName~StaticTableSnapshotTests\"";

    private const string Domain = "SWLOR.Game.Server.Domain.";
    private const string Feature = "SWLOR.Game.Server.Feature.";
    private const string Gui = Feature + "GuiDefinition.";
    private const string Migration = Feature + "MigrationDefinition.";

    private const string ScalarKind = "scalar";
    private const string MapKind = "map";
    private const string SetKind = "set";
    private const string SequenceKind = "sequence";

    private const int ListedEntries = 400;

    // Maps whose callers enumerate them, so their order is part of what they hold.
    private static readonly FrozenSet<string> OrderedMaps = new[]
    {
        Domain + "Companions.ArmorPartAppearance.ModelParts",
        Migration + "ForceWeaponEnhancementMigration.ReplacementRecipes",
    }.ToFrozenSet(StringComparer.Ordinal);

    // Listed by digest only.
    private static readonly FrozenSet<string> DigestOnly = new[]
    {
        Domain + "Character.OOCMessageScorer.Markers",
        Domain + "Character.RoleplayMessageClassifier.OOCMarkers",
        Domain + "Character.RoleplayMessageClassifier.OOCLabels",
    }.ToFrozenSet(StringComparer.Ordinal);

    [Test]
    public void DomainTables_KeepTheirEntries() => AssertGroup("Domain",
        Domain + "Administration.DMSearchText.Separators",
        Domain + "Character.OOCMessageScorer.Markers",
        Domain + "Character.RoleplayMessageClassifier.OOCMarkers",
        Domain + "Character.RoleplayMessageClassifier.OOCLabels",
        Domain + "Combat.RecastTimestamp.Formats",
        Domain + "Companions.ArmorPartAppearance.ModelParts",
        Domain + "Foundation.ColorToken.KnownColors",
        Domain + "Items.ArmorAppearanceCatalog.RetainedBareStyles");

    [Test]
    public void AbilityTables_KeepTheirEntries() => AssertGroup("Ability",
        Feature + "AbilityDefinition.NPC.InnateAbilityProfile.CreaturePhysical",
        Feature + "AbilityDefinition.NPC.InnateAbilityProfile.Devices",
        Feature + "AbilityDefinition.NPC.InnateAbilityProfile.Force",
        Feature + "AbilityDefinition.NPC.InnateAbilityProfile.Mimicry",
        Feature + "AbilityDefinition.NPC.InnateAbilityProfile.Rifle",
        Feature + "AbilityDefinition.NPC.InnateAbilityProfile.Staff",
        Feature + "AbilityDefinition.NPC.InnateAbilityProfile.Throwing",
        Feature + "AbilityDefinition.NPC.InnateAbilityProfile.Vibroblade");

    [Test]
    public void AppearanceTables_KeepTheirEntries() => AssertGroup("Appearance",
        Feature + "AppearanceDefinition.ItemAppearance.HornFit._playingFits",
        Feature + "AppearanceDefinition.ItemAppearance.PowerGloveHandFitCatalog.HandSizes",
        Feature + "AppearanceDefinition.ItemAppearance.PowerGloveOpenFrameFits.FallbackScales",
        Feature + "AppearanceDefinition.ItemAppearance.PowerGloveOpenFrameFits.HandScales",
        Feature + "AppearanceDefinition.ItemAppearance.TrainingSaberCatalog.Lightsabers",
        Feature + "AppearanceDefinition.ItemAppearance.TrainingSaberCatalog.Saberstaffs",
        Feature + "AppearanceDefinition.ItemAppearance.WeaponHandFit.Axes",
        Feature + "AppearanceDefinition.Preview.AppearancePartNames.LowerWidths",
        Feature + "AppearanceDefinition.Preview.AppearancePartNames.SidedStems",
        Feature + "AppearanceDefinition.Preview.AppearancePartNames.UpperWidths");

    [Test]
    public void FeatureTables_KeepTheirEntries() => AssertGroup("Feature",
        Feature + "BasicVibrobladeCompatibility.Profiles",
        Feature + "EchaniTempleMonks.Tags",
        Feature + "Grip.CombatSuffixes",
        Feature + "Grip.OneHandedAnimationSources",
        Feature + "KatarAnimationRemapPlan.Pairs",
        Feature + "KatarAnimationRemapPlan.PowerGloveCarryPairs",
        Feature + "PistolBaseItemCompatibility.LegacySmallArmsResrefs",
        Feature + "PlayerStatusWindow._statusWindows",
        Feature + "StandardItemConfigurations._validItemTypes");

    [Test]
    public void GuiTables_KeepTheirEntries() => AssertGroup("Gui",
        Gui + "AppearanceEditorDefinition.SlotNames",
        Gui + "ExamineItemText.GlyphAdvances",
        Gui + "ViewModel.DebugNuiGalleryViewModel.ColorCycle",
        Gui + "ViewModel.DebugNuiGalleryViewModel.ImageCycle",
        Gui + "ViewModel.ExtraHotbarViewModel._stacks",
        Gui + "ViewModel.LineViewModel.ActionIds",
        Gui + "ViewModel.LineViewModel.ActionNames",
        Gui + "ViewModel.PerformanceCueViewModelBase.QualityNames",
        Gui + "ViewModel.PerformanceOptionsViewModel.AllRoutines",
        Gui + "ViewModel.PerformanceOptionsViewModel.AllSets",
        Gui + "ViewModel.PerformanceSessionViewModel.Lanes",
        Gui + "ViewModel.PlayerListViewModel.StatusDisplay",
        Gui + "ViewModel.ProspectingViewModel.ActionIds",
        Gui + "ViewModel.ProspectingViewModel.ActionNames",
        Gui + "ViewModel.ReactionViewModel.ActionIds",
        Gui + "ViewModel.RefineryViewModel._ores",
        Gui + "ViewModel.ResearchExperimentViewModel.EvidenceColors",
        Gui + "ViewModel.SearchViewModel.ActionIds",
        Gui + "ViewModel.SearchViewModel.ActionNames");

    [Test]
    public void ItemAndLootTables_KeepTheirEntries() => AssertGroup("ItemLoot",
        Feature + "ItemDefinition.DroidControlItemDefinition._skillsUsedForAverages",
        Feature + "ItemDefinition.SaberUpgradeItemDefinition._lightsaberDamage",
        Feature + "ItemDefinition.SaberUpgradeItemDefinition._requiredSkill",
        Feature + "ItemDefinition.SaberUpgradeItemDefinition._saberstaffDamage",
        Feature + "ItemDefinition.TrapKitItemDefinition._tierLabels",
        Feature + "ItemDefinition.VenomCoatingItemDefinition._tierLabels",
        Feature + "LootTableDefinition.EnzymeLootTableDefinition._primaryWeights",
        Feature + "LootTableDefinition.EnzymeLootTableDefinition._secondaryWeights");

    [Test]
    public void MigrationTables_KeepTheirEntries() => AssertGroup("Migration",
        Migration + "ArkanianArmorStatRevisionCatalog.Changes",
        Migration + "BuildingIconMigration.Models",
        Migration + "DroidWeaponSkillMigration.Groups",
        Migration + "EnzymeBaseItemMigration.Enzymes",
        Migration + "EquipmentTypeMigration.Corrections",
        Migration + "EquipmentTypeStatRevisionCatalog.Changes",
        Migration + "ForceWeaponEnhancementMigration.ReplacementRecipes",
        Migration + "FoundryLootStatRevisionCatalog.Changes",
        Migration + "FurnitureRenameMigration.ByItemResref",
        Migration + "FurnitureRenameMigration.ByStructure",
        Migration + "FurnitureRenameMigration.Renames",
        Migration + "GaderffiiAppearanceMigration.Revisions",
        Migration + "HeadgearSlotMigration.LegacyHeadgear",
        Migration + "ItemAppearanceCatalogMigration.Revisions",
        Migration + "ItemIconMigration.Models",
        Migration + "LootStatRevisionCatalog.Changes",
        Migration + "PelvisAppearanceMigration.MaterialLayers",
        Migration + "PelvisAppearanceMigration.MaterialPrefixes",
        Migration + "RareLootStatRevisionCatalog.Changes",
        Migration + "RetiredAppearanceMigration.DroidParts",
        Migration + "RetiredAppearanceMigration.ModelLetters",
        Migration + "RetiredAppearanceMigration.RaceHeads",
        Migration + "RetiredAppearanceMigration.Slots",
        Migration + "RetiredAppearances.ArmorParts",
        Migration + "RetiredAppearances.Cloaks",
        Migration + "RetiredAppearances.Heads",
        Migration + "RetiredAppearances.Helmets",
        Migration + "RetiredDefenseStatRevisionCatalog.Changes",
        Migration + "ServerMigration.LegacyPerkRefundMigration.Aliases",
        Migration + "ServerMigration.LegacyPerkRefundMigration.LegacyPerks",
        Migration + "ServerMigration.LegacyPerkRefundMigration.ReassignedPerkIds",
        Migration + "StoredObjectMigrations.ArmorPaletteLabels",
        Migration + "StoredObjectMigrations.ArmorPartLabels",
        Migration + "StoredObjectMigrations.RenamedTextFields",
        Migration + "StoredObjectMigrations.RevisedPropertyCostTables",
        Migration + "StoredObjectMigrations.RootIcons",
        Migration + "StoredObjectMigrations.SimpleModelRootIcons");

    private static void AssertGroup(string group, params string[] members)
    {
        var text = new StringBuilder();
        foreach (var member in members)
        {
            var lines = RenderTopLevel(ReadStatic(member), OrderedMaps.Contains(member));
            text.Append("== ").Append(member).Append('\n');
            if (DigestOnly.Contains(member) || lines.Count > ListedEntries + 1)
            {
                var digest = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", lines)));
                text.Append("  sha256 ").Append(Convert.ToHexString(digest)).Append('\n');
                if (!DigestOnly.Contains(member))
                    text.Append("  ").Append(lines[0]).Append(", entries ").Append(lines.Count - 1).Append('\n');
                continue;
            }

            foreach (var line in lines)
                text.Append("  ").Append(line).Append('\n');
        }

        SnapshotComparison.AssertMatches(SnapshotFolder + $"StaticTables.{group}.txt", text.ToString(), RegenerateCommand);
    }

    private static object ReadStatic(string member)
    {
        var split = member.LastIndexOf('.');
        var type = FindType(member[..split]);
        var name = member[(split + 1)..];
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var field = type.GetField(name, flags);
        if (field != null)
            return field.GetValue(null);
        var property = type.GetProperty(name, flags);
        Assert.That(property, Is.Not.Null, $"{member} is neither a static field nor a static property");
        return property!.GetValue(null);
    }

    private static Type FindType(string fullName)
    {
        var assembly = typeof(SWLOR.Game.Server.Feature.Grip).Assembly;
        var type = assembly.GetType(fullName);
        if (type != null)
            return type;

        // A generic base class holds one copy of its statics per derived type; read the first derived type's copy.
        var definition = assembly.GetType(fullName + "`1");
        Assert.That(definition, Is.Not.Null, $"{fullName} is not a type of the server assembly");
        var closed = assembly.GetTypes()
            .Select(candidate => candidate.BaseType)
            .Where(baseType => baseType is { IsGenericType: true } && baseType.GetGenericTypeDefinition() == definition)
            .OrderBy(baseType => baseType!.GetGenericArguments()[0].FullName, StringComparer.Ordinal)
            .FirstOrDefault();
        Assert.That(closed, Is.Not.Null, $"No type derives from {fullName}");
        return closed!;
    }

    private static List<string> RenderTopLevel(object value, bool ordered)
    {
        var kind = Classify(value);
        if (kind == MapKind)
            return RenderMapEntries(value, ordered).Prepend(ComparerLabel(value, "map")).ToList();
        if (kind == SetKind)
            return RenderSetItems(value).Prepend(ComparerLabel(value, "set")).ToList();
        if (kind == SequenceKind)
            return ((IEnumerable)value).Cast<object>().Select(Render).Prepend("sequence").ToList();
        return new List<string> { Render(value) };
    }

    private static string Render(object value)
    {
        switch (value)
        {
            case null:
                return "null";
            case string text:
                return Quote(text, '"');
            case char character:
                return Quote(character.ToString(), '\'');
            case bool flag:
                return flag ? "true" : "false";
            case float number:
                return number.ToString("R", CultureInfo.InvariantCulture);
            case double number:
                return number.ToString("R", CultureInfo.InvariantCulture);
            case Enum enumValue:
                return $"{enumValue}({Convert.ToInt64(enumValue, CultureInfo.InvariantCulture)})";
            case Delegate:
                return "delegate";
            case Type type:
                return type.FullName ?? type.Name;
        }

        if (value.GetType().IsPrimitive || value is decimal)
            return Convert.ToString(value, CultureInfo.InvariantCulture)!;

        switch (Classify(value))
        {
            case MapKind:
                return ComparerLabel(value, "map") + " {" + string.Join(", ", RenderMapEntries(value, false)) + "}";
            case SetKind:
                return ComparerLabel(value, "set") + " {" + string.Join(", ", RenderSetItems(value)) + "}";
            case SequenceKind:
                return "[" + string.Join(", ", ((IEnumerable)value).Cast<object>().Select(Render)) + "]";
        }

        if (value is ITuple tuple)
            return "(" + string.Join(", ", Enumerable.Range(0, tuple.Length).Select(index => Render(tuple[index]))) + ")";

        // Public properties in name order, written by position to keep large catalogs readable.
        var properties = value.GetType()
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.GetIndexParameters().Length == 0)
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .Select(property => Render(property.GetValue(value)));
        return value.GetType().Name + "(" + string.Join(", ", properties) + ")";
    }

    private static IEnumerable<string> RenderMapEntries(object map, bool ordered)
    {
        var entries = ((IEnumerable)map).Cast<object>().Select(entry =>
        {
            var entryType = entry.GetType();
            var key = Render(entryType.GetProperty("Key")!.GetValue(entry));
            var item = Render(entryType.GetProperty("Value")!.GetValue(entry));
            return (Key: key, Text: $"{key} => {item}");
        });
        if (!ordered)
            entries = entries.OrderBy(entry => entry.Key, StringComparer.Ordinal);
        return entries.Select(entry => entry.Text).ToList();
    }

    private static IEnumerable<string> RenderSetItems(object set) =>
        ((IEnumerable)set).Cast<object>().Select(Render).OrderBy(text => text, StringComparer.Ordinal).ToList();

    // Only string keys use a comparer other than the default, so only they are labelled.
    private static string ComparerLabel(object collection, string kind)
    {
        var type = collection.GetType();
        var comparer = (type.GetProperty("Comparer") ?? type.GetProperty("KeyComparer"))?.GetValue(collection);
        return comparer switch
        {
            IEqualityComparer<string> equality => kind + (equality.Equals("Ab", "aB") ? " ignore-case" : " case-sensitive"),
            IComparer<string> order => kind + (order.Compare("Ab", "aB") == 0 ? " ignore-case" : " case-sensitive"),
            _ => kind,
        };
    }

    private static string Classify(object value)
    {
        if (value is null or string)
            return ScalarKind;
        var interfaces = value.GetType().GetInterfaces();
        bool Implements(Type definition) =>
            interfaces.Any(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == definition);
        if (Implements(typeof(IReadOnlyDictionary<,>)) || Implements(typeof(IDictionary<,>)))
            return MapKind;
        if (Implements(typeof(IReadOnlySet<>)) || Implements(typeof(ISet<>)))
            return SetKind;
        return value is IEnumerable ? SequenceKind : ScalarKind;
    }

    private static string Quote(string text, char quote)
    {
        var builder = new StringBuilder().Append(quote);
        foreach (var character in text)
        {
            if (character == quote || character == '\\')
                builder.Append('\\').Append(character);
            else if (character < ' ' || character > '~')
                builder.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
            else
                builder.Append(character);
        }

        return builder.Append(quote).ToString();
    }
}
