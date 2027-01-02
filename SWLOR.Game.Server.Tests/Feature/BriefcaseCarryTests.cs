using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Feature;
using SWLOR.Game.Server.Service;
using SWLOR.NWN.API.NWScript.Enum.Item;

namespace SWLOR.Game.Server.Tests.Feature;

public class BriefcaseCarryTests
{
    private static readonly Dictionary<string, string> Native = new();
    private static readonly Dictionary<string, string> Carried = BriefcaseCarry.Pairs.ToDictionary(pair => pair.Source, pair => pair.Replacement);
    private static readonly Dictionary<string, string> Singing = new() { ["torchl"] = NamedAnimationPlayback.NoHoldName };
    private static readonly Dictionary<string, string> PowerGloves =
        KatarAnimationRemapPlan.PowerGloveCarryPairs.ToDictionary(pair => pair.Source, pair => pair.Replacement);

    [Test]
    public void HeldBriefcase_KeepsTheArmDownWhateverWasMapped()
    {
        BriefcaseCarry.GetChanges(true, Native).Should().Equal(
            ("torchl", "sw_case_side"), ("walk_swordr", "sw_case_walk"), ("run_swordr", "sw_case_run"));
        BriefcaseCarry.GetChanges(true, Singing).Should().Equal(BriefcaseCarry.Pairs);
        BriefcaseCarry.GetChanges(true, PowerGloves).Should().Equal(BriefcaseCarry.Pairs);
        BriefcaseCarry.GetChanges(true, Carried).Should().BeEmpty("a repeated sync writes nothing");
    }

    [Test]
    public void AnythingElse_RestoresOnlyTheBriefcaseMappings()
    {
        BriefcaseCarry.GetChanges(false, Carried).Should().Equal(("torchl", ""), ("walk_swordr", ""), ("run_swordr", ""));
        BriefcaseCarry.GetChanges(false, Native).Should().BeEmpty();
        BriefcaseCarry.GetChanges(false, Singing).Should().BeEmpty();
        BriefcaseCarry.GetChanges(false, PowerGloves).Should().BeEmpty();
    }

    [Test]
    public void KatarRemapLeavesTheBriefcaseMappingsAlone() =>
        KatarAnimationRemapPlan.GetChanges(false, false, Carried, Array.Empty<string>()).Should().BeEmpty();

    [Test]
    public void TheHoldFollowsEquipmentChangesAndSpawns() =>
        typeof(BriefcaseCarry).GetMethod(nameof(BriefcaseCarry.OnEquipmentChanged))!
            .GetCustomAttributes(typeof(NWNEventHandler), false).Cast<NWNEventHandler>().Select(handler => handler.Script)
            .Should().BeEquivalentTo(ScriptName.OnItemEquipValidateAfter, ScriptName.OnItemUnequipAfter, ScriptName.OnCreatureSpawnAfter);

    [Test]
    public void OnlyTheBriefcaseBlueprintIsABriefcase()
    {
        var torches = new List<string>();
        var briefcases = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "Module", "uti"), "*.uti.json"))
        {
            using var item = JsonDocument.Parse(File.ReadAllText(file, Encoding.Latin1));
            if (item.RootElement.GetProperty("BaseItem").GetProperty("value").GetInt32() != (int)BaseItem.Torch)
                continue;
            var name = Path.GetFileName(file).Replace(".uti.json", "");
            torches.Add(name);
            if (item.RootElement.TryGetProperty("ModelPart1", out var model) &&
                BriefcaseCarry.IsBriefcase(BaseItem.Torch, model.GetProperty("value").GetInt32()))
                briefcases.Add(name);
        }

        torches.Should().HaveCountGreaterThan(30);
        briefcases.Should().Equal("night_briefcase1");
        BriefcaseCarry.IsBriefcase(BaseItem.Longsword, BriefcaseCarry.BriefcaseModel).Should().BeFalse();
    }

    private static string RepositoryRoot([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", ".."));
}
