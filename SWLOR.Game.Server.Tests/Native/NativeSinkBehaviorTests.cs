using System.Reflection;
using System.Runtime.InteropServices;
using FluentAssertions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.Abilities;
using SWLOR.Game.Server.Domain.Combat;
using SWLOR.Game.Server.Domain.Crafting;
using SWLOR.Game.Server.Domain.Crafting.Minigame;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Domain.Social;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.NativeSinks;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Native;

/// <summary>
/// What a sink does without an engine. A hook must never let a managed failure escape into the engine and must
/// run the engine function exactly as before, so these call the sinks with null pointers (every engine read fails) and a
/// stand-in for the engine function, and check what runs and what comes back.
/// </summary>
[TestFixture]
public unsafe class NativeSinkBehaviorTests
{
    private static int _calls;

    [SetUp]
    public void ResetCalls() => _calls = 0;

    [UnmanagedCallersOnly]
    private static int EngineReturns7(void* a, void* b)
    {
        _calls++;
        return 7;
    }

    [UnmanagedCallersOnly]
    private static int EngineReturns9WithFourPointersAndNumber(void* a, void* b, void* c, void* d, int e)
    {
        _calls++;
        return 9;
    }

    [UnmanagedCallersOnly]
    private static int EngineChatLine(void* message, uint recipient, uint speaker, void* text)
    {
        _calls++;
        return 5;
    }

    [UnmanagedCallersOnly]
    private static uint EngineValidates(void* server, void* client, void* data, uint size)
    {
        _calls++;
        return 1234;
    }

    [UnmanagedCallersOnly]
    private static uint EngineJump(void* creature, void* node)
    {
        _calls++;
        return 3;
    }

    [UnmanagedCallersOnly]
    private static int EngineDrive(void* creature, ushort group, void* start, int bearing, int path, int flags, int generate)
    {
        _calls++;
        return 11;
    }

    [UnmanagedCallersOnly]
    private static short EngineMaximumHitPoints(void* creature, int includeToughness)
    {
        _calls++;
        return 321;
    }

    [UnmanagedCallersOnly]
    private static sbyte EngineModifier(void* stats, byte score)
    {
        _calls++;
        return -2;
    }

    [UnmanagedCallersOnly]
    private static void EngineBaseScore(void* stats, byte score, int recalculate) => _calls++;

    [UnmanagedCallersOnly]
    private static void EngineQuickButtons(void* creature, void* resource, void* structure) => _calls++;

    [UnmanagedCallersOnly]
    private static int EngineSave(void* creature, void* resource, void* structure, int a, int b, int c, int d)
    {
        _calls++;
        return 1;
    }

    [UnmanagedCallersOnly]
    private static uint EngineReadStats(void* stats, void* resource, void* structure, void* appearance, int a, int b, int c, int d)
    {
        _calls++;
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int EngineLoadItem(void* item, void* resource, void* structure, int a, int b)
    {
        _calls++;
        return 1;
    }

    // The engine layout the slot hook reads (PlayerSlotAssignment keeps these internal): the window array, its size, and the fields of one window.
    private const int WindowArrayOffset = 0x68;
    private const int WindowSize = 0x960;
    private const int WindowNetLayerOffset = 0x08;
    private const int WindowInUseOffset = 0x10;
    private const int HeldBack = 2;

    private static byte* _slotNetLayer;

    /// <summary>The engine's lowest-free scan: takes the first window whose flag is 0 and gives its index as the player ID.</summary>
    [UnmanagedCallersOnly]
    private static int EngineSlidingWindow(void* netLayer, uint connectionId, uint* windowId)
    {
        _calls++;
        for (var slot = 0; slot < PlayerSlotAssignment.SlotCount; slot++)
        {
            var flag = (int*)(_slotNetLayer + WindowArrayOffset + slot * WindowSize + WindowInUseOffset);
            if (*flag != 0)
                continue;

            *flag = 1;
            *windowId = (uint)slot;
            return 1;
        }

        return 0;
    }

    [UnmanagedCallersOnly]
    private static int EnginePlayerList(void* message, uint recipient, void* newPlayer)
    {
        _calls++;
        return 1;
    }

    [Test]
    public void Chat_line_runs_the_engine_function_even_when_the_tracker_fails()
    {
        delegate* unmanaged<void*, uint, uint, void*, int> engine = &EngineChatLine;

        new ChatPortraitSpeakersSink(new ChatPortraitSpeakersHook(ScriptedService.Failing<IChatPortraitTellsService>())).Send(null, 1, 2, null, (nint)engine).Should().Be(5);
        _calls.Should().Be(1);
    }

    [Test]
    public void An_engine_rejection_of_a_new_character_is_returned_without_recording_anything()
    {
        delegate* unmanaged<void*, void*, void*, uint, uint> engine = &EngineValidates;

        new PlayerCreationSink(new PlayerCreationHook(ScriptedService.Failing<IDBService>())).Validate(null, null, null, 0, (nint)engine).Should().Be(1234u);
        _calls.Should().Be(1);
    }

    [Test]
    public void A_saved_stack_comparison_is_refused_only_while_a_player_file_loads()
    {
        delegate* unmanaged<void*, void*, int> engine = &EngineReturns7;
        var sink = new SavedPlayerInventorySink();
        sink.CompareItem(null, null, (nint)engine).Should().Be(7, "ordinary gameplay merging is the engine's");
        _calls.Should().Be(1);

        var inventory = typeof(SWLOR.Game.Server.Native.ChatPortraitSpeakers).Assembly.GetType("SWLOR.Game.Server.Native.SavedPlayerInventory")!;
        var scopeType = inventory.GetNestedType("LoadScope", BindingFlags.NonPublic)!;
        var scope = (IDisposable)Activator.CreateInstance(scopeType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, [true], null)!;
        try
        {
            sink.CompareItem(null, null, (nint)engine).Should().Be(0, "a player file keeps each saved stack");
            _calls.Should().Be(1, "the engine function is not called while the file loads");
        }
        finally
        {
            scope.Dispose();
        }

        sink.CompareItem(null, null, (nint)engine).Should().Be(7);
        _calls.Should().Be(2);
    }

    [Test]
    public void A_jump_and_a_drive_path_still_reach_the_engine_when_the_creature_cannot_be_read()
    {
        delegate* unmanaged<void*, void*, uint> jump = &EngineJump;
        delegate* unmanaged<void*, ushort, void*, int, int, int, int, int> drive = &EngineDrive;
        var sink = new StaleDriveAfterJumpSink(new StaleDriveAfterJumpHook());

        sink.JumpToPoint(null, null, (nint)jump).Should().Be(3u);
        sink.AddDriveAction(null, 0, null, 0, 0, 0, 0, (nint)drive).Should().Be(11);
        _calls.Should().Be(2);
    }

    [Test]
    public void The_vitality_hooks_return_the_engine_values_when_the_creature_cannot_be_read()
    {
        delegate* unmanaged<void*, int, short> maximum = &EngineMaximumHitPoints;
        delegate* unmanaged<void*, byte, sbyte> modifier = &EngineModifier;
        delegate* unmanaged<void*, byte, int, void> setBase = &EngineBaseScore;
        var sink = new VitalityHitPointsSink(new VitalityHitPointsHook());

        sink.GetMaximum(null, 1, (nint)maximum).Should().Be(321);
        sink.CalculateModifier(null, 10, (nint)modifier).Should().Be(-2);
        sink.SetBase(null, 10, 1, (nint)setBase);
        _calls.Should().Be(3);
    }

    [Test]
    public void Quickbar_loading_still_runs_the_engine_function_when_restoring_preferences_fails()
    {
        delegate* unmanaged<void*, void*, void*, void> engine = &EngineQuickButtons;

        new QuickbarFeatLoadingSink(new QuickbarFeatLoadingHook(ScriptedService.Failing<IQuickCastService>())).LoadQuickButtons(null, null, null, (nint)engine);
        _calls.Should().Be(1);
    }

    [Test]
    public void A_character_file_that_cannot_be_read_fails_the_checkpoint_hooks_without_throwing()
    {
        delegate* unmanaged<void*, void*, void*, int, int, int, int, int> save = &EngineSave;
        delegate* unmanaged<void*, void*, void*, void*, int, int, int, int, uint> readStats = &EngineReadStats;
        var sink = new PlayerFileCheckpointSink(new PlayerFileCheckpointHook(ScriptedService.Failing<ICraftService>()));

        sink.Save(null, null, null, 0, 0, 0, 0, (nint)save).Should().Be(0, "a failed checkpoint write reports a failed save");
        sink.ReadStats(null, null, null, null, 0, 0, 0, 0, (nint)readStats).Should().Be(0u, "a creature that is not a player has no checkpoint to restore");
        sink.ReadStats(null, null, null, null, 0, 1, 0, 0, (nint)readStats).Should().Be(uint.MaxValue, "a failed restore reports the failure");
        _calls.Should().Be(3);
    }

    [Test]
    public void An_item_file_that_cannot_be_read_fails_the_load_without_calling_the_engine()
    {
        delegate* unmanaged<void*, void*, void*, int, int, int> engine = &EngineLoadItem;

        new LegacyItemPropertiesSink().LoadItem(null, null, null, 0, 0, (nint)engine).Should().Be(0);
        _calls.Should().Be(0);
    }

    [Test]
    public void A_new_connection_takes_the_slot_that_has_been_free_the_longest()
    {
        var size = WindowArrayOffset + PlayerSlotAssignment.SlotCount * WindowSize;
        var layer = (byte*)NativeMemory.AllocZeroed((nuint)size);
        _slotNetLayer = layer;
        try
        {
            for (var slot = 0; slot < PlayerSlotAssignment.SlotCount; slot++)
                *(void**)(layer + WindowArrayOffset + slot * WindowSize + WindowNetLayerOffset) = layer;
            delegate* unmanaged<void*, uint, uint*, int> engine = &EngineSlidingWindow;
            var sink = new PlayerSlotAssignmentSink(new PlayerSlotAssignmentHook());
            uint first, second, third;

            sink.SetSlidingWindow(layer, 1, &first, (nint)engine).Should().Be(1);
            sink.SetSlidingWindow(layer, 2, &second, (nint)engine).Should().Be(1);
            first.Should().Be(0u);
            second.Should().Be(1u);

            // The first connection leaves; the engine alone would give its slot to the next login.
            *(int*)(layer + WindowArrayOffset + WindowInUseOffset) = 0;
            sink.SetSlidingWindow(layer, 3, &third, (nint)engine).Should().Be(1);
            third.Should().Be(2u, "the freed slot waits behind every slot that was never used");
            _calls.Should().Be(3);
            // Slot 0 was freed and held back for the pick, then released; slots 1 and 2 are the two live connections.
            for (var slot = 0; slot < PlayerSlotAssignment.SlotCount; slot++)
                (*(int*)(layer + WindowArrayOffset + slot * WindowSize + WindowInUseOffset))
                    .Should().Be(slot is 1 or 2 ? 1 : 0, $"slot {slot} after the third connection (a held-back flag is {HeldBack})");
        }
        finally
        {
            _slotNetLayer = null;
            NativeMemory.Free(layer);
        }
    }

    [Test]
    public void A_player_list_addition_that_cannot_list_the_players_is_not_broadcast()
    {
        delegate* unmanaged<void*, uint, void*, int> engine = &EnginePlayerList;

        new PlayerListNamePrivacySink().SendPlayerListAdd(null, 0xFFFFFFFF, null, (nint)engine)
            .Should().Be(0, "a failed observer list never falls back to one broadcast with another observer's private name");
        _calls.Should().Be(0);
    }

    /// <summary>Each sink of the six hooks that moved into <c>Native/</c>, and the receiver its forwards go through.</summary>
    private static IEnumerable<TestCaseData> ForwardingSinks() =>
    [
        new TestCaseData("VitalityHitPointsSink", "_hook").SetArgDisplayNames("VitalityHitPointsSink"),
        new TestCaseData("StaleDriveAfterJumpSink", "_hook").SetArgDisplayNames("StaleDriveAfterJumpSink"),
        new TestCaseData("PlayerSlotAssignmentSink", "_hook").SetArgDisplayNames("PlayerSlotAssignmentSink"),
        new TestCaseData("LegacyItemPropertiesSink", "LegacyItemProperties").SetArgDisplayNames("LegacyItemPropertiesSink"),
        new TestCaseData("PlayerListNamePrivacySink", "PlayerListNamePrivacy").SetArgDisplayNames("PlayerListNamePrivacySink"),
        new TestCaseData("SavedPlayerInventorySink", "SavedPlayerInventory").SetArgDisplayNames("SavedPlayerInventorySink"),
    ];

    [TestCaseSource(nameof(ForwardingSinks))]
    public void A_sink_only_forwards_each_hooked_function_to_its_handler(string sinkName, string receiver)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        directory.Should().NotBeNull("the repository holds SWLOR.Game.Server.sln");
        var root = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(
            directory!.FullName, "SWLOR.Game.Server", "NativeSinks", sinkName + ".cs"))).GetRoot();
        var type = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single();

        var methods = type.Members.OfType<MethodDeclarationSyntax>().ToArray();
        methods.Should().NotBeEmpty();
        foreach (var method in methods)
        {
            method.Body.Should().BeNull($"{method.Identifier.ValueText} forwards in one expression");
            var call = method.ExpressionBody!.Expression.Should().BeOfType<InvocationExpressionSyntax>(method.Identifier.ValueText).Subject;
            call.Expression.ToString().Should().Be($"{receiver}.{method.Identifier.ValueText}");
            call.ArgumentList.Arguments.Select(argument => argument.ToString())
                .Should().Equal(method.ParameterList.Parameters.Select(parameter => parameter.Identifier.ValueText),
                    $"{method.Identifier.ValueText} passes its own parameters as written");
        }

        var fields = type.Members.OfType<FieldDeclarationSyntax>().ToArray();
        var constructors = type.Members.OfType<ConstructorDeclarationSyntax>().ToArray();
        if (receiver == "_hook")
        {
            var field = fields.Should().ContainSingle().Subject;
            field.Modifiers.Select(modifier => modifier.ValueText).Should().BeEquivalentTo("private", "readonly");
            var variable = field.Declaration.Variables.Should().ContainSingle().Subject;
            variable.Identifier.ValueText.Should().Be("_hook");
            variable.Initializer.Should().BeNull("the hook class comes in through the constructor, never from a field initializer");
            var constructor = constructors.Should().ContainSingle().Subject;
            constructor.Body!.Statements.Should().ContainSingle().Which.ToString().Should().Be("_hook = hook;");
        }
        else
        {
            fields.Should().BeEmpty("a sink that forwards to a static handler holds nothing");
            constructors.Should().BeEmpty();
        }

        type.Members.Count.Should().Be(methods.Length + fields.Length + constructors.Length, "a sink has no other member");
    }

    [Test]
    public void The_sink_only_forwards_each_hook_with_every_argument_as_it_was_given()
    {
        var hooks = new ForwardedHooks();
        var sink = new CombatRecorderEffectHooksSink(hooks);
        var handler = (void*)1;
        var target = (void*)2;
        var effect = (void*)3;

        sink.ApplyDamage(handler, target, effect, 4, 5).Should().Be(101);
        sink.ApplyHeal(handler, target, effect, 6, 7).Should().Be(102);

        hooks.Forwarded.Should().Equal(
            "damage 1 2 3 4 5",
            "heal 1 2 3 6 7");
    }

    private sealed class ForwardedHooks : ICombatRecordDamageEffectHooksService
    {
        public List<string> Forwarded { get; } = new();

        public int ApplyDamage(void* effectListHandler, void* pObject, void* pEffect, int bLoadingGame, nint original)
        {
            Forwarded.Add($"damage {(nint)effectListHandler} {(nint)pObject} {(nint)pEffect} {bLoadingGame} {original}");
            return 101;
        }

        public int ApplyHeal(void* effectListHandler, void* pObject, void* pEffect, int bLoadingGame, nint original)
        {
            Forwarded.Add($"heal {(nint)effectListHandler} {(nint)pObject} {(nint)pEffect} {bLoadingGame} {original}");
            return 102;
        }
    }
}
