using System.Runtime.InteropServices;
using System.Text;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.Crafting;

/// <summary>
/// The hooks on the character file's save, load and stats read. The labels the hooks read stay in
/// <c>Native/PlayerFileCheckpoint.cs</c> (a static array in a <c>Domain</c> folder would break the static-state rule); the
/// engine reads need a running server, so a unit test shows what a file that cannot be read does.
/// </summary>
[TestFixture]
public unsafe class PlayerFileCheckpointHookTests
{
    private static int _engineCalls;

    private static PlayerFileCheckpointHook Hook() => new(ScriptedService.Failing<ICraftService>());

    [SetUp]
    public void Reset() => _engineCalls = 0;

    [UnmanagedCallersOnly]
    private static int EngineLoad(void* creature, void* resource, void* structure, int a, int b, int c, int d)
    {
        _engineCalls++;
        return 1;
    }

    [UnmanagedCallersOnly]
    private static uint EngineReadStats(void* stats, void* resource, void* structure, void* appearance, int a, int b, int c, int d)
    {
        _engineCalls++;
        return 0;
    }

    [UnmanagedCallersOnly]
    private static uint EngineReadStatsFails(void* stats, void* resource, void* structure, void* appearance, int a, int b, int c, int d)
    {
        _engineCalls++;
        return 17;
    }

    [Test]
    public void A_character_file_that_cannot_be_read_fails_the_load_without_calling_the_engine()
    {
        delegate* unmanaged<void*, void*, void*, int, int, int, int, int> engine = &EngineLoad;

        Hook().Load(null, null, null, 0, 0, 0, 0, (nint)engine).Should().Be(0);

        _engineCalls.Should().Be(0, "the saved inventory and class layout scopes could not be opened, so the load never started");
    }

    [Test]
    public void A_stats_read_the_engine_fails_is_returned_unchanged_and_no_checkpoint_is_restored()
    {
        delegate* unmanaged<void*, void*, void*, void*, int, int, int, int, uint> engine = &EngineReadStatsFails;

        Hook().ReadStats(null, null, null, null, 0, 1, 0, 0, (nint)engine).Should().Be(17u);

        _engineCalls.Should().Be(1);
    }

    [Test]
    public void A_stats_read_of_a_creature_that_is_not_a_player_restores_no_checkpoint()
    {
        delegate* unmanaged<void*, void*, void*, void*, int, int, int, int, uint> engine = &EngineReadStats;

        Hook().ReadStats(null, null, null, null, 0, 0, 0, 0, (nint)engine).Should().Be(0u);

        _engineCalls.Should().Be(1);
    }

    [Test]
    public void The_container_builds_one_hook_per_generation_that_reads_the_craft_service_of_that_generation()
    {
        using var first = new FacadeContainer();
        using var second = new FacadeContainer();

        var firstHook = first.Get<IPlayerFileCheckpointHook>();
        var secondHook = second.Get<IPlayerFileCheckpointHook>();

        firstHook.Should().BeOfType<PlayerFileCheckpointHook>().And.BeSameAs(first.Get<IPlayerFileCheckpointHook>());
        firstHook.Should().NotBeSameAs(secondHook);
        var craft = typeof(PlayerFileCheckpointHook).GetField("_craft", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        craft.GetValue(firstHook).Should().BeSameAs(first.Get<ICraftService>());
        craft.GetValue(secondHook).Should().BeSameAs(second.Get<ICraftService>()).And.NotBeSameAs(first.Get<ICraftService>());
    }

    [Test]
    public void The_character_id_label_ends_in_the_nul_the_engine_reads_as_the_end_of_a_label()
    {
        var labels = typeof(SWLOR.Game.Server.Native.PlayerFileCheckpoint).GetFields(
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
            .Where(field => field.FieldType == typeof(byte[]))
            .ToDictionary(field => field.Name, field => (byte[])field.GetValue(null)!);

        labels.Keys.Should().BeEquivalentTo("FieldLabel", "CharacterIdLabel", "CraftSequenceLabel");
        Encoding.ASCII.GetString(labels["CharacterIdLabel"]).Should().Be("UUID\0", "the escape the file stores, never a raw NUL byte in the source");
        labels["FieldLabel"].Last().Should().Be(0);
        labels["CraftSequenceLabel"].Last().Should().Be(0);
    }
}
