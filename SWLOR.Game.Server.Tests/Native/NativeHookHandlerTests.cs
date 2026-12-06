using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using SWLOR.Game.Contracts;
using SWLOR.Game.Server.Composition;
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Tests.Support;
using SWLOR.NWN.API.NWScript;
using SWLOR.NWN.API.Testing;

namespace SWLOR.Game.Server.Tests.Native;

/// <summary>
/// Each hook file's install moment enables its hooks through the container's <see cref="IHookControl"/> (the
/// process's own table on the native entry, the host's on the host entry) and does nothing else, so the moment a hook is
/// installed is the same on both entries and as before. Every hook file is a class the container builds with that control
/// (D16 of the static helpers map, both waves): sixteen install from a <c>mod_load</c> handler on the singleton, the combat
/// recorder installs at its first recording and the legacy item properties at module preload. No static code reaches the
/// control: the static accessor of the first wave is gone.
/// </summary>
[TestFixture]
public class NativeHookHandlerTests
{
    private static readonly (Type HookFile, string Handler, NativeHookId Hook)[] InstallClassHandlers =
    [
        (typeof(ChatPortraitSpeakers), nameof(ChatPortraitSpeakers.RegisterHooks), NativeHookId.ChatPortraitSpeakers),
        (typeof(ClientJsonUtf8Guard), nameof(ClientJsonUtf8Guard.RegisterHook), NativeHookId.ClientJsonUtf8Guard),
        (typeof(GetDamageRoll), nameof(GetDamageRoll.RegisterHook), NativeHookId.GetDamageRoll),
        (typeof(NeckAppearanceSerialization), nameof(NeckAppearanceSerialization.RegisterHook), NativeHookId.NeckAppearanceSerialization),
        (typeof(OnAIActionAttackObject), nameof(OnAIActionAttackObject.RegisterHook), NativeHookId.OnAIActionAttackObject),
        (typeof(PlayerCreation), nameof(PlayerCreation.RegisterHook), NativeHookId.PlayerCreation),
        (typeof(PlayerFileCheckpoint), nameof(PlayerFileCheckpoint.RegisterHooks), NativeHookId.PlayerFileCheckpoint),
        (typeof(PlayerListNamePrivacy), nameof(PlayerListNamePrivacy.RegisterHook), NativeHookId.PlayerListNamePrivacy),
        (typeof(PlayerSlotAssignment), nameof(PlayerSlotAssignment.RegisterHook), NativeHookId.PlayerSlotAssignment),
        (typeof(ProgFxCoatEffectHooks), nameof(ProgFxCoatEffectHooks.RegisterHooks), NativeHookId.ProgFxCoatEffectHooks),
        (typeof(QuickbarFeatLoading), nameof(QuickbarFeatLoading.RegisterHook), NativeHookId.QuickbarFeatLoading),
        (typeof(ResolveAttackRoll), nameof(ResolveAttackRoll.RegisterHook), NativeHookId.ResolveAttackRoll),
        (typeof(ChatPortraitSpeakers).Assembly.GetType("SWLOR.Game.Server.Native.SavedPlayerInventory")!, "RegisterHook",
            NativeHookId.SavedPlayerInventory),
        (typeof(StaleDriveAfterJump), nameof(StaleDriveAfterJump.RegisterHooks), NativeHookId.StaleDriveAfterJump),
        (typeof(VitalityHitPoints), nameof(VitalityHitPoints.RegisterHooks), NativeHookId.VitalityHitPoints),
        (typeof(WeaponAttackAnimation), nameof(WeaponAttackAnimation.RegisterHooks), NativeHookId.WeaponAttackAnimation),
    ];

    // The two install classes whose install is not a boot handler: the combat recorder's runs at the first recording, the
    // legacy item properties' from EventRegistration.OnModulePreload, before the cache scripts load any item.
    private static readonly (Type HookFile, NativeHookId Hook)[] CalledInstalls =
    [
        (typeof(CombatRecorderEffectHooks), NativeHookId.CombatRecorderEffectHooks),
        (typeof(LegacyItemProperties), NativeHookId.LegacyItemProperties),
    ];

    private static IEnumerable<TestCaseData> InstallClasses() =>
        InstallClassHandlers.Select(entry => new TestCaseData(entry.HookFile, entry.Handler, entry.Hook).SetArgDisplayNames(entry.HookFile.Name));

    private static IEnumerable<TestCaseData> AllInstallClasses() =>
        InstallClassHandlers.Select(entry => entry.HookFile).Concat(CalledInstalls.Select(entry => entry.HookFile))
            .Select(hookFile => new TestCaseData(hookFile).SetArgDisplayNames(hookFile.Name));

    /// <summary>The server's real registrations, built with a recording hook control in place of the host's.</summary>
    private static (RecordingHookControl Hooks, ContainerHost Host) BuildServerContainer()
    {
        var hooks = new RecordingHookControl();
        var host = new ContainerHost();
        CompositionRoot.Build(host, new UnopenedRedisConnectionSource(), hooks);
        return (hooks, host);
    }

    [TestCaseSource(nameof(InstallClasses))]
    public void An_install_class_is_built_by_the_container_with_its_hook_control_and_enables_its_hooks_through_it(Type hookFile, string handler, NativeHookId hook)
    {
        var (hooks, host) = BuildServerContainer();

        var constructor = hookFile.GetConstructors().Should().ContainSingle().Subject;
        constructor.GetParameters().Select(parameter => parameter.ParameterType).Should().Equal(new[] { typeof(IHookControl) },
            "the install class takes the control it enables through, and nothing else");
        hookFile.IsSealed.Should().BeTrue();

        var owner = host.ResolveHandlerOwner(hookFile);
        owner.Should().NotBeNull("the class is registered as itself, so its boot handler runs on the singleton");
        owner.Should().BeOfType(hookFile);
        host.ResolveHandlerOwner(hookFile).Should().BeSameAs(owner);
        hooks.Calls.Should().BeEmpty("a constructor enables nothing");

        var method = hookFile.GetMethod(handler, BindingFlags.Public | BindingFlags.Instance);
        method.Should().NotBeNull();
        method!.GetCustomAttributes<NWNEventHandler>().Select(attribute => attribute.Script)
            .Should().Equal(new[] { ScriptName.OnModuleLoad }, "the hook is enabled at the moment it was always installed");
        method.GetCustomAttribute<BootPhaseAttribute>()!.Reload.Should().Be(BootReload.NativeHook);
        hookFile.GetMethod(handler, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Should().BeNull("the install is the instance method only");

        method.Invoke(owner, null);

        hooks.Calls.Should().Equal("enable " + hook);
        hooks.IsEnabled(hook).Should().BeTrue();
    }

    [TestCaseSource(nameof(AllInstallClasses))]
    public void Every_hook_file_is_a_registered_singleton_that_holds_only_its_hook_control_as_instance_state(Type hookFile)
    {
        var (hooks, host) = BuildServerContainer();

        var instance = host.Provider.GetService(hookFile);
        instance.Should().BeOfType(hookFile, "the class is registered as itself");
        host.Provider.GetService(hookFile).Should().BeSameAs(instance, "one instance per container");
        hookFile.GetField("_hooks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance).Should().BeSameAs(hooks,
            "the singleton holds the container's control");
        hookFile.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Select(field => field.Name).Should().Equal(new[] { "_hooks" }, "every other member kept its static form and text");
        hooks.Calls.Should().BeEmpty("building the container enables nothing");
    }

    [Test]
    public void The_mod_load_handlers_and_the_two_called_installs_cover_every_hook_file()
    {
        InstallClassHandlers.Select(entry => entry.Hook)
            .Concat(CalledInstalls.Select(entry => entry.Hook))
            .Should().BeEquivalentTo(Enum.GetValues<NativeHookId>());
    }

    [Test]
    public void No_static_code_reaches_the_hook_control_and_the_static_accessor_is_gone()
    {
        typeof(CompositionRoot).Assembly.GetType("SWLOR.Game.Server.Composition.NativeHookAccess").Should().BeNull(
            "the last hook file that read the control through it is a singleton now");

        var server = Path.Combine(FindRepositoryRoot(), "SWLOR.Game.Server");
        File.Exists(Path.Combine(server, "Composition", "NativeHookAccess.cs")).Should().BeFalse();
        foreach (var folder in new[] { "Native", "NativeSinks" })
        foreach (var file in Directory.GetFiles(Path.Combine(server, folder), "*.cs"))
        {
            var text = File.ReadAllText(file);
            foreach (var lookup in new[] { "NativeHookAccess", "FacadeAccessor", "GameServices" })
                text.Should().NotContain(lookup, $"{Path.GetFileName(file)} reaches no service or control through a static lookup");
        }
    }

    [Test]
    public void The_combat_recorder_enables_its_hooks_when_it_installs_them()
    {
        var (hooks, host) = BuildServerContainer();
        var install = host.Resolve<CombatRecorderEffectHooks>();

        install.Install();
        install.Install();

        hooks.Calls.Should().Equal("enable CombatRecorderEffectHooks", "enable CombatRecorderEffectHooks");
        hooks.IsEnabled(NativeHookId.CombatRecorderEffectHooks).Should().BeTrue();
        host.Resolve<CombatRecorderEffectHooks>().Should().BeSameAs(install);
    }

    [Test]
    public void The_legacy_item_property_install_fills_its_damage_table_from_the_2da_and_then_enables_its_hook()
    {
        var (hooks, host) = BuildServerContainer();
        var install = host.Resolve<LegacyItemProperties>();
        typeof(LegacyItemProperties).GetMethod(nameof(LegacyItemProperties.RegisterHook))!.GetCustomAttributes<NWNEventHandler>()
            .Should().BeEmpty("EventRegistration.OnModulePreload calls it, before the cache scripts load any item");

        // iprp_damagecost rows: 0 has no dice, 1 is 1d4, 2 is 2d6, 3 is a flat 5 (no dice, a die of 5), 4 is 40d10 (capped at 100).
        var rows = new Dictionary<(string Column, int Row), string>
        {
            [("NumDice", 1)] = "1", [("Die", 1)] = "4",
            [("NumDice", 2)] = "2", [("Die", 2)] = "6",
            [("NumDice", 3)] = "0", [("Die", 3)] = "5",
            [("NumDice", 4)] = "40", [("Die", 4)] = "10",
        };
        var engine = new FakeNWScript();
        engine.SetReturnHandler("Get2DARowCount", arguments => (string)arguments[0]! == "iprp_damagecost" ? 5 : 0);
        engine.SetReturnHandler("Get2DAString", arguments =>
            (string)arguments[0]! == "iprp_damagecost" ? rows.GetValueOrDefault(((string)arguments[1]!, (int)arguments[2]!), "****") : "");
        using (NWScriptRuntime.Override(engine))
        {
            hooks.Calls.Should().BeEmpty();
            install.RegisterHook();
        }

        hooks.Calls.Should().Equal("enable LegacyItemProperties");
        LegacyItemProperties.TryGetLegacyDamageBonus(0, out _).Should().BeFalse("a row without dice is not converted");
        LegacyItemProperties.TryGetLegacyDamageBonus(1, out var oneDie).Should().BeTrue();
        oneDie.Should().Be(3);
        LegacyItemProperties.TryGetLegacyDamageBonus(2, out var twoDice).Should().BeTrue();
        twoDice.Should().Be(7);
        LegacyItemProperties.TryGetLegacyDamageBonus(3, out var flat).Should().BeTrue();
        flat.Should().Be(5);
        LegacyItemProperties.TryGetLegacyDamageBonus(4, out var capped).Should().BeTrue();
        capped.Should().Be(100);
        host.Resolve<LegacyItemProperties>().Should().BeSameAs(install);
    }

    [Test]
    public void The_preload_reaches_the_legacy_item_property_install_through_the_containers_singleton()
    {
        var (_, host) = BuildServerContainer();
        using (CompositionRoot.InstallForTests(host.Provider))
        {
            GameServices.LegacyItemProperties.Should().BeSameAs(host.Resolve<LegacyItemProperties>());
            GameServices.LegacyItemProperties.Should().BeSameAs(GameServices.LegacyItemProperties);
        }
    }

    [Test]
    public void The_slot_rotation_is_active_once_its_hook_is_enabled_and_while_it_has_not_turned_itself_off()
    {
        var (hooks, host) = BuildServerContainer();
        var install = host.Resolve<PlayerSlotAssignment>();
        var hookDisabled = typeof(PlayerSlotAssignment).GetField("HookDisabled", BindingFlags.Static | BindingFlags.NonPublic)!;
        var disabled = hookDisabled.GetValue(null);
        try
        {
            hookDisabled.SetValue(null, false);
            install.IsActive.Should().BeFalse();

            hooks.Enable(NativeHookId.PlayerSlotAssignment);
            install.IsActive.Should().BeTrue("the singleton reads the control it enabled through");

            hookDisabled.SetValue(null, true);
            install.IsActive.Should().BeFalse();
        }
        finally
        {
            hookDisabled.SetValue(null, disabled);
        }
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SWLOR.Game.Server.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
