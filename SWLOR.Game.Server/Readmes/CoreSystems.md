# SWLOR.Game.Server Core Systems Documentation

This document provides an overview of the Core systems in SWLOR.Game.Server, which provide fundamental functionality and abstractions used throughout the game.

## Overview

The Core layer contains fundamental systems, abstractions, and utilities that provide the foundation for the entire game. These systems handle low-level operations, provide abstractions over the NWN engine, and offer common functionality used by services and features.

## Directory Structure

```text
Core/
├── Async/
│   ├── Awaiters/
│   ├── MainThreadSynchronizationContext.cs
│   └── NwTask.cs
├── Beamdog/
│   ├── Nui.cs
│   ├── NuiAspect.cs
│   ├── NuiChartType.cs
│   └── [GUI Components]
├── Bioware/
│   ├── BiowarePosition.cs
│   ├── BiowareVector.cs
│   └── BiowareXP2.cs
├── Extensions/
│   ├── CollectionExtensions.cs
│   ├── DestroyObjectExtension.cs
│   ├── EffectExtension.cs
│   └── [Other Extensions]
├── NWNX/
│   ├── AdministrationPlugin.cs
│   ├── AreaPlugin.cs
│   ├── ChatPlugin.cs
│   ├── Enum/
│   └── [Plugin Interfaces]
├── NWScript/
│   ├── Alignment.cs
│   ├── Area.cs
│   ├── Associate.cs
│   ├── Enum/
│   └── [Script Functions]
├── Basetypes.cs
├── CoreGameManager.cs
├── ICoreEventHandler.cs
└── GlobalUsings.cs
```

## Core Systems

### 1. NWScript System

**Purpose**: Provides abstractions and wrappers for NWN script functions.

**Key Components**:
- `Area.cs` - Area-related functions
- `Alignment.cs` - Alignment system
- `Associate.cs` - Companion/follower system
- Various enum definitions

**Usage**:
```csharp
// Get area by object
var area = GetArea(player);

// Get first object in area
var firstObject = GetFirstObjectInArea(area);

// Get next object
var nextObject = GetNextObjectInArea(area);
```

**Engine seam.** Every static wrapper in `SWLOR.NWN.API/NWScript` and `NWScriptCustom` forwards to `NWScriptRuntime.Current`, an `INWScript`. By default that is `NwnCoreNWScript`, which holds the original wrapper bodies and calls the engine, so game code and call sites are unchanged. A unit test swaps the engine for `FakeNWScript` (project `SWLOR.NWN.API.Testing`), which records every call and returns configured or default values (zero, empty string, `OBJECT_INVALID` for every `uint` return, empty engine structures):

```csharp
var engine = new FakeNWScript();
engine.SetReturn("GetEnteringObject", player);          // also SetReturnSequence and SetReturnHandler
using var scope = NWScriptRuntime.Override(engine);     // per async flow; parallel tests do not see each other

Activity.WipeStatusOnEntry();

engine.Calls.Select(call => call.ToString()).Should().Contain("DeleteLocalBool(1001, \"IS_BUSY\")");
```

- Wrappers that contain logic (for example `GetLocalBool`, `ClearAllActions` resolving `OBJECT_SELF`, `RemoveEffectByTag`) are faked at their own level: the fake records the call and does not run the wrapper's body, so configure the wrapper's own return value.
- Write a new or changed wrapper as before (a static method whose body calls `global::NWN.Core.NWScript`), then run `tools/Refactor/Apply-EngineSeam.ps1`. It moves the body into `NwnCoreNWScript`, extends `INWScript` and `FakeNWScript`, and rewrites the wrapper to forward. Never edit `SWLOR.NWN.API/Generated/` or `SWLOR.NWN.API.Testing/Generated/` by hand. `-Check` writes nothing and fails when the checked-in output is out of date; `SWLOR.NWN.API.Tests` runs the same check.
- Public constants stay static (an interface cannot hold them). The generator rejects any other member shape (generics, `ref`/`out` parameters, attributes, fields, nested types), so nothing slips past the seam.

### 2. NWNX Plugin System

**Purpose**: Provides access to NWNX plugin functionality.

**Key Components**:
- `AdministrationPlugin.cs` - Admin functions
- `AreaPlugin.cs` - Area management
- `ChatPlugin.cs` - Chat system
- Various plugin interfaces

**Engine seam.** Every static wrapper in `SWLOR.NWN.API/NWNX/*Plugin.cs` forwards to its plugin's runtime, the same way the NWScript wrappers do: `ChatPlugin.SendMessage` calls `ChatPluginRuntime.Current`, an `IChatPlugin`. By default that is `NwnCoreChatPlugin`, which holds the original wrapper bodies and calls NWNX, so game code and call sites are unchanged. Each plugin has its own interface (`IChatPlugin`), pass-through (`NwnCoreChatPlugin`), runtime (`ChatPluginRuntime`) and fake (`FakeChatPlugin`, project `SWLOR.NWN.API.Testing`). A test replaces one plugin without touching the others:

```csharp
var plugin = new FakeCreaturePlugin();
plugin.SetReturn("GetKnowsFeat", true);                      // also SetReturnSequence and SetReturnHandler
using var scope = CreaturePluginRuntime.Override(plugin);    // per async flow; parallel tests do not see each other

QuickCast.KnowsFeat(player, feat).Should().BeTrue();

plugin.Calls.Select(call => call.ToString()).Should().Equal("GetKnowsFeat(1001, Alertness)");
```

- The same rules as the NWScript seam apply: wrappers with logic (an enum cast, a `bool` to `int` conversion, a result struct) are faked at their own level, and a new or changed wrapper is written as before and then moved by `tools/Refactor/Apply-EngineSeam.ps1`, which regenerates the NWScript and plugin seams together. A plugin file added to `SWLOR.NWN.API/NWNX` as `<Name>Plugin.cs` gets its own seam on the next run.
- A plugin's data-only nested types (`ObjectPlugin.LocalVariable`, `UtilPlugin.WorldTime`, `UtilPlugin.HighResTimestamp`, `WeaponPlugin.DevastatingCriticalData`) stay in the static class and are used by the interface and fake through `using static`. The generator rejects a nested type that holds code.
- A fake returns a new empty instance for a plain data class with a public parameterless constructor (`JournalEntry`, `QuickBarSlot`, `ItemPropertyUnpacked`), so game code that reads a field of the result does not fail on a null.

**Usage**:
```csharp
// Send chat message
ChatPlugin.SendMessage(0, "Hello World", ChatChannelType.PlayerTalk);

// Get area info
var areaInfo = AreaPlugin.GetAreaInfo(area);
```

### 2a. Native hooks and sinks

Each engine function the server hooks (`NWNXAPI.RequestFunctionHook`) belongs to a hook file in `Native/` (18 files, 41 hooks). NWNX calls an installed hook for the life of the process, so the hook entry points do not live in the game build: each file's `[UnmanagedCallersOnly]` **trampolines** are `SWLOR.Game.NativeHooks/<Name>Trampolines.cs`, with the symbols, the hook orders, the install guard and the original-function pointers. That assembly references nothing of the game (only `SWLOR.Game.Contracts` and `NWNX.NET`) and loads into the default context on both entries: the native entry's `SWLOR.Game.Server` references it, and the host references it and shares it with every generation by name (`HostOptions.SharedAssemblyNames`). A hook's entry into the game build is a **sink**: `NativeSinks/<Name>Sink.cs`, a class that implements `I<Name>Sink` of `SWLOR.Game.Contracts` and only forwards each call to the managed body. A sink does no work of its own: every member is one call that passes its own parameters, or a field or constructor that holds what the container injected (`NativeHookRulesTests.Every_native_sink_only_forwards` fails on anything else). The body lives in the owning domain: a Combat part for the combat hooks (`Domain/Combat/Combat<Part>Service`, built by the container and taken by the sink's constructor), a hook class beside the service it calls (`Domain/<Domain>/<Name>Hook`), or, for the hooks that run before any domain exists, an install class in `Native/` (an instance hook class such as `VitalityHitPointsHook`, or a static member of the hook file itself, such as `LegacyItemProperties.LoadItem`). The hook file in `Native/` keeps the install call and the state other code reads.

- **Installing.** `IHookControl.Enable(NativeHookId)` installs a file's hooks once for the process; a second call does nothing. The hook file's handler calls it at the moment the hook was always installed: the `RegisterHook(s)` handlers of `mod_load`, `LegacyItemProperties.RegisterHook` from `EventRegistration.OnModulePreload`, and `CombatRecorderEffectHooks.Install` at the first recording. All 18 hook files are classes the container builds once (`Composition/NativeSinkRegistrations.cs`, `RegisterInstallClasses`), each taking `IHookControl` through its constructor, so the install is an instance method that enables through that control and no static code reaches the control: a `mod_load` handler runs on the generation's singleton (`ContainerHost.ResolveHandlerOwner`), `CombatRecorderService` takes `CombatRecorderEffectHooks` through its constructor, the preload reaches `LegacyItemProperties` through `GameServices.LegacyItemProperties`, and `PlayerSlotAssignment.IsActive` reads the singleton's own control. The container's `IHookControl` is the process's own `NativeHookTable` on the native entry and the host's on the host entry (`CompositionRoot.RegisterHostedServices` replaces it), so the hooks one generation enabled stay installed for the next (a reload does not rerun the installs, `BootReload.NativeHook`). On the host entry the 17 host extensions (`SWLOR.Game.Host/Hooks/NativeHookExtension`) only resolve the symbols when the host starts.
- **Binding.** A trampoline reads its sink from a `volatile` static field: bound, it forwards the call and the engine function's trampoline (`nint original`, last argument) to the sink, which calls the engine function where the engine's own work belongs; unbound, it calls the engine function itself. The hooks that replace an engine function (`GetDamageRoll`, `ResolveAttackRoll`, `OnAIActionAttackObject`) pass no `original`. `INativeSinkBinding` binds a build's `NativeSinkSet`, which the container builds (`Composition/NativeSinkRegistrations.cs` registers each sink by its contract interface and the set from them, so every container has a set of its own). Both entries bind it in the shared boot step `BindNativeSinks`, right after `BuildServiceContainer` and before `RegisterEventHandlers`, so every hook is bound before any handler can run and enable it: the native entry through `new NativeHookTable()`, the host entry through the `INativeSinkBinding` that `HostedBoot` carries. `IGenerationBoot.Activate` hands the bound set back and `GameGeneration.DisposeAsync` unbinds it, so no trampoline references a retired build; a host boot that fails after the binding unbinds in `ServerBootstrapper.BootstrapHosted`. A reload builds a new container, so it binds a new set and unbinds the old one. The thread-static state two hooks share across calls lives beside the trampolines too (`PlayerFileLoadDepth`, `VitalityRecalculation.Current`), because the engine thread outlives every build.
- **Managed entry depth.** `Core/ManagedEntryDepth` counts the managed entry points (the native entry's NWNX callbacks in `NativeInteropManager`, the host entry's script, closure, frame and signal handlers) that run while a combat recording does, so `CombatRecordDamageEffectHooksService` can tell an engine-applied hit (depth 0) from a script's. The unmanaged callbacks exist before the container, so it takes no constructor: `BindNativeSinks` also binds the container's `ICombatRecordingState` into it (`ManagedEntryDepth.Bind`, both entries), `Enter()` reads that bound state, and `GameGeneration.DisposeAsync` unbinds it (`Unbind`) with the sinks. The engine calls back only after `Bootstrap` returns, so no entry runs before the binding; an entry that runs unbound counts nothing. The field dies with its build (`HotReload.md` rule 7).
- **Add or change a hook.** Add the trampoline (symbol, order, guard, the sink-or-original body) to its `<Name>Trampolines` class and the id to `NativeHookId` for a new file, the method to the sink interface, a one-line forward to the sink class, the body to the owning domain's part or hook class (or the `Native/` install class), and enable it from the hook file's handler. State that other code reads (a public counter, a table a test calls) stays on the hook file; state only the body uses lives on the hook class, never in a static field.
- **Hot paths.** `ComputeUpdate`, `WriteUpdate`, `GetMaximum` and `CalculateModifier` run per object per frame: a trampoline takes no lock, lease or allocation, only a volatile read and one interface call (`SWLOR.Game.NativeHooks.Tests` pins every trampoline at 0 bytes, bound and unbound, and checks each one's symbol, order and fallback).
- **Rules.** `SWLOR.Architecture.Tests` (`NativeHookRulesTests`) fails when a trampoline calls anything but its sink and the engine function's pointer or reads no volatile field, when the game holds an `[UnmanagedCallersOnly]` method outside `Core` (the native entry's NWNX callbacks), when a sink implementation is outside `NativeSinks`, when a sink member does anything but forward (a call passing its own parameters, a field or constructor that only holds what was injected), when `SWLOR.Game.Contracts` references anything but the framework, `Nwn.Hosting.Contracts` and `StackExchange.Redis`, or when `SWLOR.Game.NativeHooks` references anything but the framework, `NWNX.NET` and the contracts.
- **Other contracts.** `IRedisConnectionSource` (the default `Domain.Foundation.RedisConnectionSource` opens Redis as before), `IHostLifecycle` (the host's `HostLifecycle`: module loaded, environment, reload on) and `IScriptContext` (declared, not used yet) live in the same project. The host entry boots the game as a reloadable generation: `HotReload.md`.

### 3. Async System

**Purpose**: Provides asynchronous programming support for NWN.

**Key Components**:
- `NwTask.cs` - Task-like functionality
- `MainThreadSynchronizationContext.cs` - Thread synchronization
- Various awaiters for NWN operations

**Usage**:
```csharp
// Async delay
await NwTask.Delay(1000); // 1 second delay

// Async area transition
await NwTask.Run(() => {
    AssignCommand(player, () => {
        ActionJumpToLocation(location);
    });
});
```

### 4. Beamdog GUI System

**Purpose**: Provides GUI components and functionality.

**Key Components**:
- `Nui.cs` - NUI system
- `NuiAspect.cs` - Aspect ratios
- `NuiChartType.cs` - Chart types
- Various GUI components

**Usage**: Windows are NOT built against this low-level layer directly. Author them
with the MVVM wrapper: an `IGuiWindowDefinition` using `GuiWindowBuilder<TViewModel>`
plus a `GuiViewModelBase` ViewModel:

```csharp
var window = _builder.CreateWindow(GuiWindowType.Example)
    .SetInitialGeometry(0, 0, 900f, 560f)
    .SetTitle("Example");

window.AddStandardLayout(layout =>
{
    layout.SetContentPartialElement(ExampleViewModel.TabContentElement);
});

return _builder.Build();
```

See `Readmes/GuiWindowAuthoring.md` for the full authoring guide and
`Readmes/NuiLayoutRules.md` for the layout rules.

### 5. Bioware Extensions

**Purpose**: Provides extensions for Bioware-specific functionality.

**Key Components**:
- `BiowarePosition.cs` - Position handling
- `BiowareVector.cs` - Vector operations
- `BiowareXP2.cs` - XP2 format support

**Usage**:
```csharp
// Create position
var position = new BiowarePosition(x, y, z, facing);

// Create vector
var vector = new BiowareVector(x, y, z);
```

### 6. Extension Methods

**Purpose**: Provides extension methods for common operations.

**Key Components**:
- `CollectionExtensions.cs` - Collection utilities
- `DestroyObjectExtension.cs` - Object destruction
- `EffectExtension.cs` - Effect utilities

**Usage**:
```csharp
// Destroy object safely
object.Destroy();

// Apply effect with duration
target.ApplyEffect(DurationType.Temporary, effect, 10.0f);
```

## Core Game Manager

### 1. CoreGameManager

**Purpose**: Central management class for core game systems.

**Key Responsibilities**:
- Initialize core systems
- Manage game state
- Handle core events
- Coordinate between systems

**Usage**:
```csharp
// Initialize core systems
CoreGameManager.Initialize();

// Handle core events
CoreGameManager.OnPlayerLogin += (player) => {
    // Handle player login
};

// Shutdown core systems
CoreGameManager.Shutdown();
```

### 2. ICoreEventHandler

**Purpose**: Interface for core event handlers.

**Key Events**:
- Player login/logout
- Area transitions
- Combat events
- System events

**Usage**:
```csharp
public class MyEventHandler : ICoreEventHandler
{
    public void OnPlayerLogin(uint player)
    {
        // Handle player login
    }

    public void OnPlayerLogout(uint player)
    {
        // Handle player logout
    }
}
```

## Core Patterns

### 1. Plugin Pattern

```csharp
// Plugin interface
public interface IPlugin
{
    void Initialize();
    void Shutdown();
}

// Plugin implementation
public class MyPlugin : IPlugin
{
    public void Initialize()
    {
        // Initialize plugin
    }

    public void Shutdown()
    {
        // Shutdown plugin
    }
}
```

### 2. Extension Pattern

```csharp
// Extension method
public static class ObjectExtensions
{
    public static void SafeDestroy(this uint obj)
    {
        if (GetIsObjectValid(obj))
        {
            DestroyObject(obj);
        }
    }
}

// Usage
object.SafeDestroy();
```

### 3. Async Pattern

```csharp
// Async operation
public static async NwTask<bool> MoveToLocation(uint creature, Location target)
{
    AssignCommand(creature, () => {
        ActionMoveToLocation(target);
    });

    // Wait for movement to complete
    await NwTask.Delay(100);

    return GetDistanceBetween(creature, target) < 2.0f;
}
```

## Core Utilities

### 1. Basetypes

**Purpose**: Defines basic types used throughout the system.

**Key Types**:
- `ObjectType` - Object type enumerations
- `DamageType` - Damage type enumerations
- `EffectType` - Effect type enumerations

**Usage**:
```csharp
// Check object type
if (GetObjectType(object) == ObjectType.Creature)
{
    // Handle creature
}

// Apply damage
ApplyEffectToObject(DurationType.Instant,
    EffectDamage(10, DamageType.Fire), target);
```

### 2. Global Usings

**Purpose**: Provides global using statements for common namespaces.

**Usage**:
```csharp
// Automatically available throughout the project
using SWLOR.Game.Server.Core;
using SWLOR.Game.Server.Core.NWScript;
using SWLOR.Game.Server.Core.NWScript.Enum;
```

## Core Integration

### 1. Service Integration

Core systems integrate with services:

```csharp
// Service using core functionality: an instance class behind an interface (Readmes/DependencyInjection.md)
public class CombatDamageService : ICombatDamageService
{
    public void ApplyDamage(uint target, int damage, DamageType damageType)
    {
        // Use core damage system
        var effect = EffectDamage(damage, damageType);
        ApplyEffectToObject(DurationType.Instant, effect, target);

        // Use core logging
        Log.Write(LogGroup.Combat, $"Applied {damage} {damageType} damage to {target}");
    }
}
```

### 2. Builder Integration

Builders use core systems:

```csharp
// Builder using core functionality
public class AbilityBuilder
{
    public AbilityBuilder UsesAnimation(Animation animation)
    {
        // Use core animation system
        _activeAbility.AnimationType = animation;
        return this;
    }
}
```

### 3. Event Integration

Core systems handle events:

```csharp
// Core event handling: a public instance method of a service, bound to the container's singleton
[NWNEventHandler(ScriptName.OnPlayerDamaged)]
public void OnPlayerDamaged(uint player, uint attacker, int damage)
{
    // Use core combat system
    var damageEffect = EffectDamage(damage, DamageType.Physical);
    ApplyEffectToObject(DurationType.Instant, damageEffect, player);

    // Use core logging
    Log.Write(LogGroup.Combat, $"Player {player} took {damage} damage from {attacker}");
}
```

### 4. Script Handler Order

At boot `ScriptRegistry.LoadHandlersFromAssembly` finds every `[NWNEventHandler(ScriptName.X)]` method by reflection, in the assemblies `GameAssemblies.GetAssemblies()` lists (the game build and, when engine tests are on, the engine-test assembly, which the bootstrapper loads from bytes into the game's load context), and registers it under its script name. A script runs its handlers front to back (a failing action handler is logged and the rest still run; every conditional handler runs and the results are ANDed). **The order is declared in `SWLOR.Game.Server/Core/ScriptHandlerOrder.txt`, the script handler manifest, and nowhere else.** Reflection order follows namespaces and file paths, so it is never consulted for a handler the manifest lists: moving a file, renaming a namespace or adding an unrelated file cannot reorder handlers. Some order is load-bearing: `Domain.Foundation.DBService.Connect` and `DBService.SyncIndexes` (the two parts of the old `DBService.Load`) must stay ahead of `Feature.EventRegistration.OnModulePreload` in `mod_preload`, because the first connects Redis, the second brings its indexes up to date and the third reads it.

**Where handlers live.** A handler is a public, parameterless instance method (`void`, or `bool` for a conditional script) of a service's instance class or of one of its listed parts, never of a static class: at boot the registry builds the container, binds each handler to the singleton of its class and registers it under its script name. The manifest names the instance class (`SWLOR.Game.Server.Domain.Foundation.DBService.Connect`), and `SWLOR.Architecture.Tests` fail a handler on any other type in the domain namespace of a converted service (`Domain.<Domain>` and its topics, where the services and their support types live since P2-Z2). The exceptions are the static helpers P2-Z3 moved out of `Service` that keep a boot handler: `Core.FrameProfiler.Load` and `Core.Log.OnApplicationShutdown` (listed in `StaticHelpersMovedOutOfService` of `ConvertedServicesTests`). Moving a handler to another class edits its manifest line in place (and, until the cutover, adds a line to `tools/Refactor/HandlerRenames.txt`).

**Format.** One block per script. The script name starts in column 0 (an optional `  # comment` may follow it), then one indented line per handler in run order: `action` (a `void` handler) or `conditional` (a `bool` handler), then `Namespace.Type.Method`. Blank lines, `#` comment lines and `== section ==` headings are ignored. Anything else is an error.

```text
mod_preload  # run by the engine before the module loads
  action      SWLOR.Game.Server.Domain.Foundation.DBService.Connect
  action      SWLOR.Game.Server.Domain.Foundation.DBService.SyncIndexes
  action      SWLOR.Game.Server.Feature.EventRegistration.StartServerEvents
  action      SWLOR.Game.Server.Feature.EventRegistration.OnModulePreload
```

**Adding a handler.**

1. Write the `[NWNEventHandler]` method. A handler of a boot script (`mod_preload`, `mod_content_chg`, `mod_cache_bef`, `mod_cache_aft`, `mod_load`, `db_loaded`, `app_shutdown`) also needs `[BootPhase(BootReload.<class>)]`, and a handler of `mod_enter` or `mod_exit` needs `[PlayerSession(PlayerReload.<class>, "<reason>")]` (`HotReload.md`, "Rules for new code"); `BootHandlerClassificationTests` and `PlayerSessionClassificationTests` fail without it.
2. Build, so the generator sees the new handler: `dotnet build SWLOR.Game.Server.Tests -p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly`.
3. Run the manifest generator: `SWLOR_UPDATE_SNAPSHOTS=1 dotnet test SWLOR.Game.Server.Tests --no-build --filter "FullyQualifiedName~ScriptHandlerOrderTests"`
   (PowerShell: `$env:SWLOR_UPDATE_SNAPSHOTS='1'; dotnet test ...; Remove-Item Env:SWLOR_UPDATE_SNAPSHOTS`). It rewrites the manifest from what the server would load, so existing handlers keep their order and a new handler is **appended to the end of its script's block**.
4. If the new handler must run before others, move its line in the manifest. The generator never reorders lines it already has.
5. Build again (same command as step 2) and run `dotnet test SWLOR.Game.Server.Tests --no-build --filter "FullyQualifiedName~ScriptHandler"`. The server embeds the manifest, so the assembly carries the new one only after a rebuild.
6. Commit the manifest with the handler. `ScriptHandlerOrderTests` fails while the manifest is not complete or names a handler that no longer exists.

**Renaming or moving a handler method or class.** Edit its manifest line in place. Regenerating instead would drop the old line and append the new name at the end of the script, changing when it runs.

**Until a handler is listed** it still runs, after every listed handler of its script and in discovery order, and the server logs it once at boot under the `Server` log group ("Script handler order: N handler(s) are not listed"). A listed handler whose method no longer exists is ignored and logged the same way ("match no handler"). Handlers in the engine test assembly are never listed; they run after the game's and are summarised in one line.

**Deployment.** The manifest is an embedded resource of `SWLOR.Game.Server.dll` (`ScriptHandlerOrder.txt`), so every way of deploying the server ships it with the code it orders: `SWLOR.CLI` `DeployBuild` and the production deploy copy the whole build output into the `dotnet/` folder that the Docker compose files mount. A missing, unreadable, malformed or empty manifest stops the boot with an exception that names the problem; the server never falls back to reflection order. The embedded copy is what runs, so rebuild after editing the file.

## Core Best Practices

### 1. Error Handling

```csharp
// Proper error handling in core systems
public static void SafeApplyEffect(uint target, Effect effect)
{
    try
    {
        if (GetIsObjectValid(target))
        {
            ApplyEffectToObject(DurationType.Instant, effect, target);
        }
    }
    catch (Exception ex)
    {
        Log.Write(LogGroup.Error, $"Failed to apply effect: {ex.Message}");
    }
}
```

### 2. Performance Optimization

```csharp
// Cache frequently used values
private static readonly Dictionary<uint, Area> _areaCache = new();

public static Area GetCachedArea(uint object)
{
    var area = GetArea(object);
    if (!_areaCache.ContainsKey(area))
    {
        _areaCache[area] = area;
    }
    return _areaCache[area];
}
```

### 3. Thread Safety

The server runs on the engine thread and the thread pool. Do not start a thread or a runtime timer (`System.Threading.Timer`, `System.Timers.Timer`, `PeriodicTimer`) and do not subscribe to a process-wide event: a build that a hot reload retires could not let go of them. Use `Scheduler`, `NwTask` and pool work (`HotReload.md`, "Rules for new code"; `ProcessWideRegistrationTests` enforces it).

```csharp
// Thread-safe operations
private static readonly object _lock = new object();

public static void ThreadSafeOperation()
{
    lock (_lock)
    {
        // Perform thread-safe operation
    }
}
```

## Core Extensions

### 1. Adding New Core Systems

To add a new core system:

1. Create system directory in `Core/`
2. Implement system interface
3. Add to CoreGameManager initialization
4. Document system usage

### 2. Extending Existing Systems

To extend existing systems:

1. Add new methods to existing classes
2. Follow existing naming conventions
3. Add appropriate error handling
4. Update documentation

### 3. Plugin Development

To develop new plugins:

1. Implement IPlugin interface
2. Add plugin to initialization
3. Handle plugin lifecycle
4. Provide plugin documentation

## Core Testing

### 1. Unit Testing

```csharp
[Test]
public void TestCoreFunctionality()
{
    // Test core system
    var result = CoreSystem.DoSomething();

    Assert.IsTrue(result);
}
```

### 2. Integration Testing

```csharp
[Test]
public void TestCoreIntegration()
{
    // Test core integration with services
    var service = new MyService();
    var result = service.UseCoreFunctionality();

    Assert.IsTrue(result);
}
```

### 3. Performance Testing

```csharp
[Test]
public void TestCorePerformance()
{
    var stopwatch = Stopwatch.StartNew();

    // Perform core operation
    CoreSystem.PerformOperation();

    stopwatch.Stop();
    Assert.Less(stopwatch.ElapsedMilliseconds, 100);
}
```

## Core Maintenance

### 1. System Updates

When updating core systems:

1. Maintain backward compatibility
2. Update documentation
3. Test thoroughly
4. Notify dependent systems

### 2. Plugin Updates

When updating plugins:

1. Check plugin compatibility
2. Update plugin interfaces
3. Test plugin functionality
4. Update plugin documentation

### 3. Performance Monitoring

Monitor core system performance:

1. Track execution times
2. Monitor memory usage
3. Check for bottlenecks
4. Optimize as needed

This documentation provides a comprehensive overview of the Core systems in SWLOR.Game.Server, covering the main systems, patterns, and best practices for working with core functionality.
