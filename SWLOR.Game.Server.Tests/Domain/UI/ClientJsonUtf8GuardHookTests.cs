using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Server.Domain.UI;
using SWLOR.Game.Server.Tests.Support;

namespace SWLOR.Game.Server.Tests.Domain.UI;

/// <summary>
/// The hooks on the JSON that clients send with NUI events. The engine reads and the pending reports need a running server;
/// what a unit test reaches is the walk over a decoded json (laid out as nlohmann::json, as the hook reads it from native
/// memory) that replaces invalid UTF-8 in string values, and the sender the NUI event hook notes around the engine call.
/// </summary>
[TestFixture]
public unsafe class ClientJsonUtf8GuardHookTests
{
    private const byte JsonObject = 1;
    private const byte JsonArray = 2;
    private const byte JsonString = 3;
    private const byte JsonNumber = 5;

    private static int _engineCalls;
    private readonly List<nint> _allocations = new();

    [SetUp]
    public void Reset() => _engineCalls = 0;

    [TearDown]
    public void Free()
    {
        foreach (var allocation in _allocations)
            Marshal.FreeHGlobal(allocation);
        _allocations.Clear();
    }

    [UnmanagedCallersOnly]
    private static int EngineHandlesNuiEvent(void* message, void* player, byte minor)
    {
        _engineCalls++;
        return 31 + minor;
    }

    private byte* Allocate(int size)
    {
        var memory = Marshal.AllocHGlobal(size);
        _allocations.Add(memory);
        new Span<byte>((void*)memory, size).Clear();
        return (byte*)memory;
    }

    /// <summary>A string json: type byte 3, then a pointer to a std::string (data pointer, length) at +8.</summary>
    private byte* JsonText(byte[] bytes)
    {
        var json = Allocate(16);
        var text = Allocate(16);
        var data = Allocate(bytes.Length + 1);
        bytes.CopyTo(new Span<byte>(data, bytes.Length));
        *(byte**)text = data;
        *(ulong*)(text + 8) = (ulong)bytes.Length;
        json[0] = JsonString;
        *(byte**)(json + 8) = text;
        return json;
    }

    private static string Read(byte* json) => Encoding.Latin1.GetString(new ReadOnlySpan<byte>(*(byte**)(*(byte**)(json + 8)), (int)*(ulong*)(*(byte**)(json + 8) + 8)));

    private static int Replace(byte* root) =>
        (int)typeof(ClientJsonUtf8GuardHook).GetMethod("ReplaceInvalidStringValues", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [Pointer.Box(root, typeof(byte*))])!;

    [Test]
    public void A_string_value_has_each_invalid_byte_replaced_and_keeps_its_length()
    {
        var json = JsonText([(byte)'a', 0xFF, (byte)'b', 0xC3, 0xA9, 0xC0]);

        Replace(json).Should().Be(2);

        Read(json).Should().Be("a?bÃ©?", "the well-formed e-acute (C3 A9) stays and the two invalid bytes become question marks");
    }

    [Test]
    public void Well_formed_text_and_an_empty_string_are_left_alone()
    {
        var text = JsonText(Encoding.UTF8.GetBytes("café"));
        var empty = JsonText([]);

        Replace(text).Should().Be(0);
        Replace(empty).Should().Be(0);
    }

    [Test]
    public void A_json_that_is_not_an_object_an_array_or_a_string_is_not_walked()
    {
        var number = Allocate(16);
        number[0] = JsonNumber;
        *(byte**)(number + 8) = JsonText([0xFF]);

        Replace(number).Should().Be(0);
    }

    [Test]
    public void An_array_is_walked_element_by_element()
    {
        var first = JsonText([0xFE]);
        var second = JsonText([(byte)'o', (byte)'k']);
        var third = JsonText([0xFF, 0xFF]);
        var elements = Allocate(48);
        new Span<byte>(first, 16).CopyTo(new Span<byte>(elements, 16));
        new Span<byte>(second, 16).CopyTo(new Span<byte>(elements + 16, 16));
        new Span<byte>(third, 16).CopyTo(new Span<byte>(elements + 32, 16));
        var vector = Allocate(24);
        *(byte**)vector = elements;
        *(byte**)(vector + 8) = elements + 48;
        var array = Allocate(16);
        array[0] = JsonArray;
        *(byte**)(array + 8) = vector;

        Replace(array).Should().Be(3);

        Read(elements).Should().Be("?");
        Read(elements + 16).Should().Be("ok");
        Read(elements + 32).Should().Be("??");
    }

    [Test]
    public void An_object_is_walked_through_both_branches_of_its_map_and_values_nested_in_arrays()
    {
        // Three map nodes: the root and one child on each side; each node holds its json value at +64.
        var root = Allocate(128);
        var left = Allocate(128);
        var right = Allocate(128);
        *(byte**)(root + 16) = left;
        *(byte**)(root + 24) = right;
        CopyJson(JsonText([0xFF]), root + 64);
        CopyJson(JsonText([(byte)'x', 0xC0]), left + 64);
        var nestedElements = Allocate(16);
        CopyJson(JsonText([0xF8, 0xF8, (byte)'z']), nestedElements);
        var nestedVector = Allocate(24);
        *(byte**)nestedVector = nestedElements;
        *(byte**)(nestedVector + 8) = nestedElements + 16;
        right[64] = JsonArray;
        *(byte**)(right + 64 + 8) = nestedVector;
        var map = Allocate(48);
        *(byte**)(map + 16) = root;
        var json = Allocate(16);
        json[0] = JsonObject;
        *(byte**)(json + 8) = map;

        Replace(json).Should().Be(1 + 1 + 2);

        Read(root + 64).Should().Be("?");
        Read(left + 64).Should().Be("x?");
        Read(nestedElements).Should().Be("??z");
    }

    [Test]
    public void An_empty_object_and_a_null_value_pointer_are_skipped()
    {
        var map = Allocate(48);
        var empty = Allocate(16);
        empty[0] = JsonObject;
        *(byte**)(empty + 8) = map;
        var noValue = Allocate(16);
        noValue[0] = JsonString;

        Replace(empty).Should().Be(0);
        Replace(noValue).Should().Be(0);
    }

    [Test]
    public void The_nui_event_hook_runs_the_engine_function_with_its_own_arguments_and_returns_its_result()
    {
        delegate* unmanaged<void*, void*, byte, int> engine = &EngineHandlesNuiEvent;
        var hook = new ClientJsonUtf8GuardHook(ScriptedService.Create<SWLOR.Game.Server.Domain.Character.IPlayerNameService>(new List<string>()));

        hook.HandleNuiEvent(null, null, 4, (nint)engine).Should().Be(35);

        _engineCalls.Should().Be(1);
        typeof(ClientJsonUtf8GuardHook).GetField("_nuiSender", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(hook)
            .Should().Be(0xFFFFFFFFu, "the sender noted for the call is cleared when the engine function returns");
    }

    private static void CopyJson(byte* from, byte* to) => new Span<byte>(from, 16).CopyTo(new Span<byte>(to, 16));
}
