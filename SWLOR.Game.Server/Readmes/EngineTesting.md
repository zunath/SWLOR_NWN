# SWLOR.Game.Server In-Engine Integration Testing

This document describes the in-engine integration test system: how it works, the full
`EngineTestContext` API, how to write a new test, and how to run the suite locally and in CI.

Read only the sections the task needs:

- Writing a test: "How to Write a New Engine Test" (attribute contract, `EngineTestContext` API, player fixture, timing, worked example).
- Migration or persistence change: "Persistence and migration coverage".
- Ability or perk coverage: "The ability behavior coverage program" and "The perk coverage program".
- Output locking for the maintainability refactor: "Characterization scenarios (output locking)". After every `master` sync: "Refreshing the snapshots after a `master` sync".
- Persistence, event chains or migrations without the engine: "Integration tier (real Redis, fake engine)".
- Running tests: "How to Run Locally". Concurrent runs collide on one compose project; see `AgentEnvironment.md`. A run that
  crosses 10:00 UTC is killed by the server's daily restart ("CI", "The daily server restart").
- The nightly and labelled-pull-request workflow: "CI".
- Changing the runner itself: "Project Layout and Isolation", "Architecture Overview", "Environment Variable Reference".

## What It Is and Why

`SWLOR.Game.Server.Tests` (the NUnit suite) covers pure C# logic and data - calculations, builder
wiring, Bible/2DA consistency - but it never touches the NWN engine. It cannot spawn a creature,
run a real attack roll through the native combat hooks, or drive a perk through the actual feat
activation pipeline.

The in-engine test system closes that gap. When the server boots with
`SWLOR_ENGINE_TESTS_ENABLED=true`, every method tagged `[EngineTest]` is discovered by reflection
and executed inside the live NWN server, after the module has finished loading. Tests run against
real spawned creatures in an instanced arena and exercise the real systems directly:

- **Real feat activation** - `AbilityUse.TryUseAbility` is called exactly as it would be from a
  player's feat use, including activation delays, FP/Stamina costs, and impact effects.
- **Real status-effect ticks** - effects are applied through `StatusEffect.ApplyStatusEffect` and
  observed on the shared status-effect tick interval, not simulated.
- **Real native combat hooks** - `ActionAttack` drives the actual attack-roll/damage-roll pipeline
  through NWNX, and results are read back off the target's real hit points.

This is the intended venue for integration-testing new combat-upgrade perks and abilities
end-to-end, in addition to their NUnit coverage.

## Integration tier (real Redis, fake engine)

`SWLOR.Game.Server.IntegrationTests` runs the server's real container (`CompositionRoot.RegisterServerServices`) and the real
`DBService` against a throwaway `redislabs/redismod:latest` container, with `FakeNWScript` and the plugin fakes standing in for
the engine. It covers persistence round trips of every entity type, search queries, index rebuilds, event chains
(first entry, skill XP, perk refund, bank, market, quests) and the server-migration runner. It is not part of
`run-unit-tests.sh`; the `integration-tests` job of `maintainability-ci.yml` runs it.

```bash
dotnet build SWLOR.Game.Server.sln -c Release -p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly
bash scripts/ci/run-integration-tests.sh [--filter <expr>] [--out <dir>] [--dump <dump.rdb>]
```

The script starts its own container (tmpfs data, published on 127.0.0.1 only, removed on exit) and sets `NWNX_REDIS_HOST` and a
throwaway marker key; the tests refuse a Redis that is not local and marked. It needs Docker and `SWLOR_Haks` with `sw_2da`,
`sw_tlk` and `sw_ability`. Tests extend `IntegrationTestBase` (empty database, container and fake engine per test).
`--dump` (or `SWLOR_INTEGRATION_DUMP`) enables the production-copy test: it copies that `dump.rdb` into a container of its own
(the file is only read), runs the pending migrations and checks a second boot changes nothing. Never commit or print dump contents.

## Project Layout and Isolation

All engine-test code lives in its own project, **`SWLOR.Game.Server.EngineTests`**, which
references the game project - never the other way round. Nothing in `SWLOR.Game.Server` references
a test type.

```
SWLOR.Game.Server.EngineTests/
  EngineTest.cs            the runner
  Framework/               EngineTestContext, [EngineTest], result/report/exception types
  Definitions/             hand-written suites
    AbilityBehaviors/      per-tree ability behavior cases
    PerkCoverage/          per-perk coverage cases
```

**Test code cannot reach production.** The production deploy stages only the game project's
output, which does not contain `SWLOR.Game.Server.EngineTests.dll` (the test project deliberately
omits the game project's post-build deploy target). The engine-test runner scripts stage the
*test* project's output instead - it carries the game assembly along as a project reference, so
that one directory holds everything the server needs.

Because nothing references it, the test assembly is never loaded implicitly. `ServerBootstrapper`
loads it explicitly - only when `SWLOR_ENGINE_TESTS_ENABLED` is set, and only if the file exists
(so it is a silent no-op in production) - just before `LoadScripts()`, so the script registry's
assembly scan finds its `[NWNEventHandler]` methods. It is loaded into the game assembly's own
`AssemblyLoadContext` from its bytes (`Core/EngineTestAssemblyLoader`); a plain `Assembly.LoadFrom` would land in
the default context and hand the test code a second, incompatible copy of every game type it references.
On the host entry that context is the generation's, so the test code unloads with the generation and a hot reload
that publishes the engine-test assembly with its candidate runs the new build's tests (`HotReload.md`).

What *does* live in game code is a small set of public observability/determinism seams the tests
consume: `Combat.SetAbilityHitResolutionOverride` / `SetAutoAttackHitResolutionOverride`,
`Ability.GetLastCompletedAbilityImpactSummary`, `AbilityActivation.GetLastActivationDenialReason`, and
`Stat.SuppressNaturalRegenVariable`.

## Architecture Overview

The runner lives in `SWLOR.Game.Server.EngineTests/EngineTest.cs`, with its supporting types in
`SWLOR.Game.Server.EngineTests/Framework/`. The runner is made content (`DependencyInjection.md`, "Content injection"): when
`ServerBootstrapper.LoadEngineTestAssembly` loads the assembly, the container's content factory builds each class there that
declares an instance `[NWNEventHandler]` (`EngineTestAssemblyLoader.CreateHandlerOwners`), and `LoadScripts` binds those handlers
to the built instances after the container's own singletons. The runner takes the factory (`IContentFactory`) through its
constructor; nothing reaches it through a static.

1. **Trigger** - `EngineTest.ScheduleEngineTests` is an `[NWNEventHandler(ScriptName.OnModuleLoad)]`
   handler. It checks `ApplicationSettings.EngineTestsEnabled`; if false, it does nothing. If the
   server's `ServerEnvironment` is `Production`, it logs an error and refuses to run even if
   enabled. The environment must also be EXPLICIT (`ServerEnvironmentIsExplicit`): an unset or
   mistyped `SWLOR_ENVIRONMENT` still resolves to `Development`, but the runner fails closed on
   it - a typo'd production value must not silently become a test-eligible environment.
   Otherwise it schedules `RunAllTestsAsync` via `DelayCommand` after
   `EngineTestStartupDelaySeconds` (default 15s), giving the module time to finish booting. A
   static `_hasRun` flag guards against scheduling twice on repeated `OnModuleLoad` events.

2. **Discovery** - `DiscoverTests` reflects over every loaded assembly's methods,
   collects the ones carrying `[EngineTest]`, and orders them by `Category` then `Name`. If
   `SWLOR_ENGINE_TEST_FILTER` is set, only tests whose `Name` or `Category` contains the filter
   text (case-insensitive) survive.

3. **Arena resolution** - `ResolveArena` takes the module's starting location/area, resolves an
   arena resref (the `SWLOR_ENGINE_TEST_ARENA_RESREF` override if set, otherwise the starting
   area's own resref), and calls `CreateArea` to instance a fresh copy of it. If instancing fails,
   it logs a warning and falls back to running directly in the actual module starting area. The
   spawn `Location` (the anchor `EngineTestContext.GetArenaLocation` offsets from) is the module's
   starting position when the arena is a starting-area copy, or the area's geometric center when
   an override resref is used - the module entry coordinates aren't meaningful in an unrelated
   area, so pick a small, flat area when overriding. After arena creation the runner yields for
   one second so the instanced area's initialization scripts (which only run once the creating
   script finishes) settle before the first test acts inside it.

4. **Per-test execution** - `RunSingleTestAsync` builds a fresh `EngineTestContext` for each test,
   validates the method signature, invokes it via reflection (an instance test on a new instance of its class, which the
   runner's content factory builds with its services for that run), and races it against a timeout task
   (`attribute.TimeoutSeconds`, default 60s) using `NwTask.WhenAny`. `EngineTestSkippedException`
   maps to `Skipped`, `EngineTestAssertionException` maps to `Failed`, any other exception is
   unwrapped from `TargetInvocationException` and also maps to `Failed` (and is logged to
   `LogGroup.EngineTest`). A timed-out test is marked `Failed` with a "Timed out after Xs" message
   and is cooperatively cancelled via the context's `CancellationToken`; the runner grace-waits up
   to 10s for it to unwind before cleanup. If the test still hasn't stopped after the grace
   period, the **remainder of the suite is aborted** - every not-yet-run test is reported as
   `Skipped` with an explanatory message - because a task still acting on the shared arena would
   make later results untrustworthy. `context.Cleanup()` always runs in a `finally` block,
   destroying every object/area the test tracked (and restoring the shared RNG if the test
   seeded it), and the runner waits one frame (`NwTask.NextFrame()`) between tests so destroyed
   objects are fully gone before the next test starts.

5. **Report + console markers** - Every test line is echoed to the console prefixed
   `[ENGINE_TESTS]` as `PASS`/`FAIL`/`SKIP {Name} ({duration}ms) - {message}`, so CI log scraping
   doesn't need the JSON. After the run, `EngineTest.WriteReport` serializes an `EngineTestReport`
   (`StartedUtc`, `FinishedUtc`, `Total`, `Passed`, `Failed`, `Skipped`, `Results`) to
   `engine-test-results.json` under `EngineTestResultsDirectory` (or `./engine_tests/` if that
   settings value is unset), followed by a `[ENGINE_TESTS] SUMMARY total=... passed=... failed=...
   skipped=...` line and a final `[ENGINE_TESTS] COMPLETE` marker.

6. **Auto-shutdown** - If `EngineTestShutdownOnCompletion` is true (the default), the server calls
   `AdministrationPlugin.ShutdownServer` three seconds after the summary is printed, so a headless
   run (Docker/CI) terminates on its own once results are captured.

## Environment Variable Reference

All values are read once into `ApplicationSettings` (`SWLOR.Game.Server/ApplicationSettings.cs`).

| Variable | Settings property | Default | Meaning |
|---|---|---|---|
| `SWLOR_ENGINE_TESTS_ENABLED` | `EngineTestsEnabled` | `false` | Master switch. When false, `ScheduleEngineTests` does nothing on module load. |
| `SWLOR_ENGINE_TEST_RESULTS_DIRECTORY` | `EngineTestResultsDirectory` | `{SWLOR_APP_LOG_DIRECTORY}engine_tests/` if `SWLOR_APP_LOG_DIRECTORY` is set, otherwise `null` (the runner then writes to `./engine_tests/`) | Directory the JSON report is written to. |
| `SWLOR_ENGINE_TEST_FILTER` | `EngineTestFilter` | `null` (no filter, all tests run) | Case-insensitive substring matched against a test's `Name` or `Category`. |
| `SWLOR_ENGINE_TEST_STARTUP_DELAY_SECONDS` | `EngineTestStartupDelaySeconds` | `15` (float) | Seconds after `OnModuleLoad` before the test run starts. |
| `SWLOR_ENGINE_TEST_SHUTDOWN` | `EngineTestShutdownOnCompletion` | `true` | Whether the server shuts itself down ~3s after the run completes. Set to `false` to keep the server up for debugging. |
| `SWLOR_ENGINE_TEST_ARENA_RESREF` | `EngineTestArenaResref` | `null`/empty (uses the module's starting area's own resref) | Overrides which area resref is instanced as the test arena. Override arenas anchor spawns at the area's geometric center, so pick a small, flat area. |
| `SWLOR_ENVIRONMENT` | `ServerEnvironment` | `Development` (any unset/unrecognized value) | `"prod"`/`"production"` -> `Production` (engine tests refuse to run); `"test"`/`"testing"` -> `Test`; `"dev"`/`"development"` -> `Development`. Anything else also resolves to `Development` but is NOT explicit (`ServerEnvironmentIsExplicit=false`) and the engine test runner fails closed on it. |

Booleans accept `true`/`1`/`yes` as true and `false`/`0`/`no` as false (case-insensitive); any
other value - including unset and typos - keeps the setting's declared default, so a mistyped
`SWLOR_ENGINE_TEST_SHUTDOWN` can't leave a headless server running forever. Floats fall back to
their default on a parse failure.

## How to Write a New Engine Test

### The attribute contract

```csharp
[EngineTest("Human-readable test name", Category = "MyCategory", TimeoutSeconds = 30f)]
public static async Task MyTest(EngineTestContext ctx) { /* ... */ }
```

or, for a class that takes its services through its constructor (the form tests convert to, wave by wave, as content is
converted; `Definitions/InstanceEngineTests.cs` is the example):

```csharp
public sealed class MyEngineTests
{
    public MyEngineTests(IContentFactory content, IPerkService perk) { Content = content; Perk = perk; }
    private IContentFactory Content { get; }
    private IPerkService Perk { get; }

    [EngineTest("Human-readable test name", Category = "MyCategory")]
    public async Task MyTest(EngineTestContext ctx) { /* Perk.GetPerkLevel(...), Content.Create<...>(...) */ }
}
```

- The method must be **public**: static, or an instance method of a non-abstract class. The runner builds the class with its
  content factory for each run (a new instance per test), so its constructor takes registered services only (named like the
  old `GameServices` properties) and must not call the engine. Static tests run as before until wave C9 converts them.
- It must take exactly **one parameter of type `EngineTestContext`**.
- It must return **`Task`** - and only `Task` (`Task<T>` does not pass the signature check,
  `EngineTest.IsValidTestMethod`). `void` bodies are rejected because the per-test timeout is
  COOPERATIVE: the engine is single-threaded, so a timeout can only preempt a test at an
  `await`, and a synchronous `void` body would run entirely outside its reach. `async void` is
  additionally unobservable: the runner would have no task to await, so it would report a pass
  and clean up while the test was still running.
- **Timeout semantics**: `TimeoutSeconds` bounds a test only at its awaits. The runner yields one
  frame before invoking the body (arming the timeout first), and the context's wait helpers honor
  cancellation on every poll - but a synchronous segment between awaits cannot be interrupted.
  Sweep-style tests must yield periodically inside long loops (`await NwTask.NextFrame()` every
  N items - see `PerkSweepEngineTests`). The NWNX thread watchdog (below) is the hard backstop
  for a segment that never returns.
- A misplaced attribute (private method, instance method of an abstract class, wrong parameters) is reported as a
  **failed** test with an invalid-signature message rather than silently skipped; a class the factory cannot build fails the
  test with the factory's message.
- `Name` (constructor argument) is required. `Category` defaults to `"General"`. `TimeoutSeconds`
  defaults to `60f`.
- Tests failing the signature check are reported as `Failed` with a descriptive message rather than
  crashing the runner.

### `EngineTestContext` API

Every `[EngineTest]` method receives one of these, scoped to that single test run.

| Member | Description |
|---|---|
| `TestName` | The test's `Name` from its attribute. |
| `Arena` | The instanced arena area (`uint`) this test runs in. |
| `GetArenaLocation(xOffset = 0f, yOffset = 0f, facing = 0f)` | Builds a `Location` in the arena, offset from the arena's known-walkable spawn point. |
| `SpawnCreature(resref, xOffset = 0f, yOffset = 0f)` | Creates a creature blueprint at an arena location, asserts it's valid, normalizes it to the standard Defender faction (blueprint factions vary - stock `nw_rat001` ships as Hostile), and tracks it for automatic cleanup. Returns the creature. |
| `Track(uint obj)` | Registers any object for automatic destruction when the test finishes. |
| `CreateInstancedArea(areaResref)` | Creates an additional instanced area copy, asserts it's valid, and tracks it for cleanup. Returns the area. |
| `SetNPCPerkLevel(npc, PerkType, level)` | Caps an NPC's effective perk level via the `PERK_LEVEL_{id}` local int. NPCs default to a perk's max level when this is unset. |
| `SetNPCResources(npc, fp, stamina)` | Sets an NPC's current FP/Stamina pools (stored as the `FP`/`STAMINA` local ints NPCs use). |
| `MakeHostile(creature)` | Moves a creature to the standard `Hostile` faction so other spawned creatures treat it as an enemy. |
| `SeedRandom(seed)` | Reseeds the shared combat RNG (`Domain.Foundation.Random.SetSeed`) so hit/crit/damage rolls are deterministic for this test. Cleanup restores a fresh time-seeded RNG afterward, so determinism never leaks into later tests or a server kept running for debugging. |
| `Assert(condition, message)` | Throws `EngineTestAssertionException` (-> `Failed`) if `condition` is false. |
| `AssertEqual<T>(expected, actual, label)` | Throws with a formatted `"{label}: expected 'X' but was 'Y'."` message if not equal. |
| `Fail(message)` | Unconditionally throws `EngineTestAssertionException`. |
| `Skip(reason)` | Throws `EngineTestSkippedException` (-> `Skipped`). |
| `WaitUntilAsync(Func<bool> condition, float timeoutSeconds, string description)` | Polls `condition` every 250ms; throws an assertion failure naming `description` if `timeoutSeconds` elapses first. Honors runner cancellation. |
| `DelaySecondsAsync(seconds)` | Awaits a fixed real-time delay (`NwTask.Delay`). Honors runner cancellation. |
| `CancellationToken` | Signaled by the runner when the test exceeds its `TimeoutSeconds`. The wait helpers above honor it automatically; pass it to any direct `NwTask.Delay`/`NwTask.WaitUntil` calls so a timed-out test stops promptly instead of running on underneath the next test. |
| `Log(message)` | Writes to `LogGroup.EngineTest`, prefixed with `[TestName]`. |
| `Cleanup()` | Destroys every tracked object/area. Called automatically by the runner after the test - you normally don't call this yourself. |

### Determinism

Combat rolls go through the shared `Domain.Foundation.Random` instance. Call `ctx.SeedRandom(someFixedSeed)`
at the start of a test that depends on hit/crit/damage outcomes so repeated runs behave the same
way (see `CombatPipelineEngineTests`, which seeds with a fixed integer before commanding an
attack).

### NPC perk level and FP/Stamina setup

NPCs resolve an uncapped perk level to that perk's max rank. Use
`ctx.SetNPCPerkLevel(npc, PerkType.X, level)` to pin it to a specific level for the test. Spend
pools (FP/Stamina) aren't otherwise initialized on a freshly spawned NPC - set them explicitly with
`ctx.SetNPCResources(npc, fp, stamina)` before activating any ability that costs one.

### Faction control

Freshly spawned creatures aren't hostile to each other by default. Call `ctx.MakeHostile(target)`
before commanding an attack so the attacker's `ActionAttack` treats it as a valid enemy.

### Player fixture

`PlayerAbilityFixture.CreateAsync` builds a headless player: it reloads a spawned `civilian` as a
native PC creature, places it in the arena, then registers a fake `CNWSPlayer` client and a
persisted `Player` record so `GetIsPC` and player DB paths work. Disposing it unregisters the
client and deletes the record; the test context destroys the creature.

Three engine rules shape the setup:

- `LoadCreature` restores the template's area ID. The fixture clears it before entering the
  arena; otherwise `CNWSCreature::AddToArea` treats the creature as already present and skips the
  area's native object list. When such a creature moves, `CNWSArea::UpdatePositionInObjectsArray`
  swaps entries at index -1 and overwrites the list's heap header. The server then aborts while
  freeing the module's areas at shutdown (`free(): invalid next size`, `munmap_chunk(): invalid
  pointer`, `double free or corruption`) even though every test passed. The fixture asserts its
  membership in the arena's object list, and `PlayerFixtureCombatEngineTests` covers hostile
  melee against it.
- The creature enters the arena before its client is registered. With a client registered,
  `AddToArea` sends the area to the client and keeps the creature out of the area until the
  client reports the area loaded, which a headless client never does. For the same reason, do
  not move the fixture to another area while it is a player.
- Loading with the `IsPC` field also sets the native player flag, and the engine ignores
  `DestroyObject` on a creature with that flag. The fixture clears the flag after loading and
  sets it only while the identity is installed, so the creature is destroyable after `Dispose`.
  A fixture that kept the flag would never be destroyed, and leftover fixtures would pile up in
  the arena during multi-case sweeps.

The new record seeds strong combat values (Attack, Accuracy and Force Attack 150, Evasion 100, max FP
and STM 10000) that no worn gear grants. Gear-fed records are rebuilt from the worn gear after every
equip change and at login (`Readmes/CodingStandards.md`), so equipping an item that feeds one of
them, or logging the character in, replaces the seeded value with the gear total. A test that counts
equipment totals calls `fixture.MatchEquipmentRecordsToGear()` first, so its baseline is the gear.

### Persistence and migration coverage

Converting saved data successfully does not establish that players can keep using it safely.
For changes to persisted gameplay objects, exercise the affected gameplay, change its state,
save it through the normal gameplay path, and reload it. Migration tests must start with a
legacy fixture and run the actual conversion first. Repeat the save/reload cycle at least twice and assert
the final equipment, ownership, item counts, and stack quantities that apply to that object.
Include missing or mismatched historical item IDs when identity controls removal or replacement.

Droid inventory regressions live in `DroidInventoryEngineTests`. Its legacy inventory and
equipment replacement scenarios migrate serialized controllers, verify retry stability, then
equip, remove, replace, dismiss, and resummon through the live engine. Both the `Migration` and
`DroidInventory` filters select these scenarios; `DroidInventoryCoverageTests` guards their discovery labels.
Run `DroidInventory` for droid item persistence changes and include the relevant lifecycle tests
when validating a migration. NUnit discovery checks do not replace the actual engine run.

### Timing guidance

Status effects tick on the shared status-effect interval, roughly every 6 real seconds - not every
frame. When waiting for a status effect to apply, expire, or otherwise react to a tick, give
`WaitUntilAsync` generous margin well past the nominal duration (the shipped suite waits up to 40s
for a 5-second-duration effect to expire). Ability activation delays are typically only a second or
two, but still poll rather than assume synchronous application.

### Worked example

This is `AbilityActivationEngineTests` (`SWLOR.Game.Server.EngineTests/Definitions/AbilityActivationEngineTests.cs`)
in full - it drives a real ability through `AbilityUse.TryUseAbility` and verifies both the FP
spend and the resulting status effect. Note that all NWScript functions (`GetLocation`,
`GetIsObjectValid`, `AssignCommand`, ...) are available unqualified inside test methods - the
project globally imports `SWLOR.NWN.API.NWScript.NWScript` (see `GlobalUsings.cs`):

```csharp
public static class AbilityActivationEngineTests
{
    private const int StartingFP = 50;
    private const int StartingStamina = 50;

    [EngineTest("Renewal I activation spends FP and applies its regeneration status effect", Category = "Ability", TimeoutSeconds = 30f)]
    public static async Task RenewalActivationSpendsFPAndAppliesStatusEffect(EngineTestContext ctx)
    {
        var npc = ctx.SpawnCreature("nw_rat001");
        ctx.SetNPCResources(npc, StartingFP, StartingStamina);

        var used = AbilityUse.TryUseAbility(npc, npc, FeatType.Renewal1, GetLocation(npc));
        ctx.Assert(used, "TryUseAbility should report success activating Renewal I on its caster.");

        // Renewal I has a 1s activation delay before its impact (and cost deduction) apply;
        // give it generous margin.
        await ctx.WaitUntilAsync(
            () => StatusEffect.HasStatusEffect<RegenerativeHealingStatusEffect>(npc),
            10f,
            "Renewal I's regeneration status effect to appear on the caster after its activation delay");

        var remainingFP = Stat.GetCurrentFP(npc);
        ctx.Assert(remainingFP < StartingFP, $"FP should have decreased below {StartingFP} after casting Renewal I, but is still {remainingFP}.");
    }
}
```

### The ability behavior coverage program

Beyond hand-written suites, per-ability coverage is data-driven. Each ability tree has an
`IAbilityBehaviorSource` in `Definitions/AbilityBehaviors/` declaring one
`AbilityBehaviorCase` per registered `FeatType`: who the ability targets, what weapon (if any) must
be equipped, and which observable outcomes to assert (status effects and stat adjustments on the
activator/target, status removal, healing, revival health, temporary HP, movement, target damage,
FP/Stamina cost, and recast). The shared `AbilityBehaviorExecutor` turns every case into a live
activation through `AbilityUse.TryUseAbility`:

- **Casted** abilities assert declared status effects/damage after the activation delay, plus costs
  and recast. Damage assertions also require the caster to be the target's last damager, so a
  placed arena creature engaging the hostile target can't produce a false pass. During the sweep,
  `Combat.SetAbilityHitResolutionOverride(true)` forces ability hit resolution (restored in a
  `finally`) - cases assert what an ability does on a hit, and a legitimate 5% miss chance across
  hundreds of cases would otherwise make every sweep red. Auto-attacks are simultaneously forced
  to miss (`Combat.SetAutoAttackHitResolutionOverride(false)`) so the caster's resumed melee
  swings can't satisfy a damage assertion on a broken ability's behalf. Hostile targets get a
  large temporary-HP buffer so ability damage registers without killing them - deaths would
  route through the corpse/loot pipeline and leave non-destroyable bodies between cases.
  Case-level skips are surfaced in the tree test's result message (and therefore the JSON
  report), not just the log.
- **Weapon** (queued-on-hit) abilities assert queue state (`CombatQueuedWeaponAbility.IsWeaponAbilityQueued`),
  costs (applied at queue time), and recast - then LAND the queued hit: the executor flips the
  auto-attack override to forced hits for just this attack, orders `ActionAttack` at the target
  (spawning a temporary hostile dummy for self-target queued cases), and requires the queue slot
  to be consumed within the wait window (queue expiry alone takes 30s, so consumption proves a
  landed hit exercised the real on-hit impact pipeline). The override is restored to forced
  misses in a `finally` so a timeout can't leak forced hits into subsequent cases. Because the
  ability's damage rides the same landed hit as the weapon swing, damage-declaring queued cases
  additionally require the ability's own completed impact summary to report
  `AttributedDamage > 0` - damage the impact actually queued, not merely a target it visited -
  so a queued ability that loses its damage cannot pass on the swing's HP drop.
- **Stance** abilities assert their stance status effect on the activator.

Cost assertions verify the exact AMOUNT, not just that the pool shrank: the executor derives the
expected FP/STM deduction from the definition's activation requirements (via the same public
adjustment seams the runtime cost path consults) and requires the post-deduction pool to equal
before-minus-expected. This is stable because the fixture suppresses the caster's natural
regeneration (HP, FP, and STM - `Stat.SuppressNaturalRegenVariable`), which also prevents an
out-of-combat regen tick from satisfying a healing assertion on a deliberately wounded caster.
The one exception is abilities whose impact refunds part of their own cost in the same window -
their cases set `ImpactRefundsCosts` naming the rider in Notes, and fall back to requiring a net
dip. **The rule for new cases**: if a casted ability declares a cost and its definition carries a
resource-restoring rider that targets the SAME pool (`RestoreStaminaOnHit`,
`RestoreStaminaIfAnyCriticalHit`, `RestoreSecondaryTargetStamina`, a direct `Stat.RestoreStamina`
in the impact action, and their FP equivalents), the case must set the flag. A rider on the OTHER
pool does not need it - an FP refund cannot mask a stamina deduction. Conditional riders
(crit-gated, all-hits-gated) matter most: they fire only sometimes, so an unflagged case fails
intermittently rather than every run.

Beyond status effects/damage, cases can assert exact activator or target stat adjustments,
removal of pre-applied ailments, healing on either actor, revival plus a minimum post-revival HP
floor, movement to a maximum target distance, and new raw temporary-HP effects. Healing fixtures
are deliberately wounded and have natural regeneration suppressed. Temporary HP compares effect
counts before and after impact, so a hostile target's fixture damage buffer cannot create a false
pass. `SetupNPCPerkLevels` seeds `PERK_LEVEL_` locals on the caster before activation, pinning
perk-investment-gated branches (e.g. Leadership toggle auras read their aura level through
`Perk.GetStatBonus`, which resolves NPC perk levels from those locals with no max-level fallback)
so the asserted branch is deterministic.

When a tree sweep accumulates 25 case failures it aborts and reports the remaining cases as not
run: that volume signals a systemic problem (broken fixture, dead arena, stale build) rather
than 25 independent ability bugs, and running out hundreds of remaining cases would just burn
the suite's wall clock repeating the same failure.

Coverage is enforced by an NUnit ratchet (`SWLOR.Game.Server.Tests/Feature/AbilityBehaviorCoverageTests.cs`):
every feat registered by an `IAbilityListDefinition` must have exactly one behavior case unless its
tree is on the ratchet's explicit not-yet-covered list. **Adding a new ability without adding a
behavior case fails the unit test suite.** Cases that genuinely can't run in-engine yet carry a
`SkipReason` (they count as declared, execute as skipped, and should be burned down over time).
The same ratchet requires each executable case to assert every FP/STM cost declared by the
definition and each executable impact to declare at least one observable gameplay outcome.
Focused waiver fields exist for same-tick resource refunds and effects the harness genuinely
cannot observe (currently enmity-only impacts); generic notes do not bypass either check. Contract
checks also reject vacuous movement thresholds, revival without a dead target, cleanse assertions
without pre-applied ailments, and stale waivers after a real assertion is added.

Batch status:

| Batch | Trees | Status |
|---|---|---|
| 1 | Force, FirstAid, Leadership, Espionage, Armor, CombatAnalyzer, top-level, Vibroblade, HeavyVibroblade, TwinBlade, Vibroknife, Katar, Spear, Staff, Lightsaber, Saberstaff, Rifle, Pistol, Throwing, Devices | LIVE-VALIDATED (2026-07-24 full sweep: green) |
| 2 | NPC, Mimicry, Beastmaster | LIVE-VALIDATED (2026-07-24 full sweep: green) |

The ratchet's not-yet-covered list is now **empty**, and the full suite runs GREEN against a live
server (37/37 tests; 688 cases: 677 passed, 0 failed, 11 skipped). Ally-target abilities are
covered via `AbilityTargetKind.FriendlyCreature` (same-faction spawned ally), with fixture flags
for dead targets (`TargetStartsDead`), party membership (`TargetJoinsCasterParty`, formed through
the real associate-add pipeline), and pre-applied source-tracked status effects
(`TargetSetupStatusEffects` or `TargetSetupStatusEffectFactory`, source reassigned to the caster -
Guarded tracking registers by the instance's source). Use `ExpectedRemovedTargetStatusEffects` to
prove a cleanse actually removes the named setup effects. The 11 remaining skips are the
beast-management flows hard-gated on
`GetIsPC` plus live player DB records; they genuinely require a connected client and each carries
a precise `SkipReason`.

Perk passives are behaviorally verified per level by `PerkLevelBehaviorEngineTests`: for every
perk level declaring stat bonuses, an NPC holding that level must receive exactly the bonus the
built data declares from `Perk.GetStatBonus` (expectations derive from the perk data itself), and
a canary proves `Stat.GetStatAdjustment` consumes the contribution.

To cover a new ability: add one `AbilityBehaviorCase` to its tree's `*AbilityBehaviors.cs` (create
the source class for a brand-new tree and remove the tree from the ratchet's exemption list). Run
the behavior tests alone with `SWLOR_ENGINE_TEST_FILTER=AbilityBehavior` - the full behavior sweep
is minutes long and intended for nightly/CI rather than every local iteration.

### The perk coverage program

Every registered perk (462 across all trees, including Beast) has a `PerkCoverageCase` in
`Definitions/PerkCoverage/` declaring its structure: level count, per-level SP
prices, and granted feats in order. Enforcement is split by where each check can actually run
(PerkBuilder.Build() reads 2DAs, so perks cannot be built in plain NUnit):

- **NUnit ratchet** (`PerkCoverageTests`): source-scans the perk definitions and requires exactly
  one case per registered perk (no dupes, no orphans), verifies every ability's perk reference
  resolves to a registered perk (the static HackingBlade regression guard), and sanity-checks
  case coherence. Runs at merge time.
- **In-engine sweep** (`PerkSweepEngineTests`): verifies every case against the perk actually
  BUILT by its definition (levels/prices/feats must match exactly - an unintended progression
  change fails until the case is deliberately updated), validates stat-bonus StatTypes, and
  exercises NPC `Perk.GetPerkLevel` plus the PERK_LEVEL cap round-trip for all 462 perks and
  all ~600 ability perk references. LIVE-VALIDATED (2026-07-24: 462/462, 0 failures).

Active perks' behavior is covered transitively: their granted feats flow through the ability
behavior cases above. To cover a new perk: add one `PerkCoverageCase` to its tree's
`*PerkCoverage.cs` - the ratchet fails until you do.

New hand-written tests belong in `SWLOR.Game.Server.EngineTests/Definitions/`, one file per suite,
following the same shape: `SpawnCreature`, drive the real system under test, assert on the real
resulting state via `WaitUntilAsync` where a delay or tick is involved. The current suites (see
that directory) also cover harness sanity (`HarnessSanityEngineTests`), ability registration
(`AbilityRegistrationEngineTests`), status effect application/expiration/removal
(`StatusEffectEngineTests`), the native combat pipeline (`CombatPipelineEngineTests`), and NPC perk
level resolution (`PerkEngineTests`) - each is a good reference for a different corner of the API.

## How to Run Locally

`scripts/run-engine-tests.ps1` (Windows) and `scripts/run-engine-tests.sh` (bash) are functionally
identical and are kept in sync. Both run against a **server home** directory - the folder mounted
as `/nwn/home`, holding `modules/`, `hak/`, `tlk/`, `swlor.env` and receiving `dotnet/` and
`app_logs/`. The home resolves in this order: the `-ServerHome`/`--server-home` argument, the
`SWLOR_ENGINE_TEST_SERVER_HOME` env var, the repo's `enginetests-home/` directory when it holds
`swlor.env`, the repo's `debugserver/` directory when it exists (the dev-machine convention used by
the normal `SWLOR.Runner` flow), and finally
`SWLOR.Game.Server/Docker/` (a last resort: that folder is tracked compose
*configuration*, not a runtime home; the CI workflow passes its own `--server-home`). Both scripts:

1. Build `SWLOR.Game.Server.EngineTests` (and, for the host entry, `SWLOR.Game.Host`) in `Release` (unless skipped) with
   `-p:RunPostBuildEvent=Never` (so the normal Windows-only CLI post-build deploy step doesn't run), then stage the
   output into `<server home>/dotnet` for the chosen entry (see "The .NET entry" below): the game build and the
   engine-test assembly from `SWLOR.Game.Server/bin/{Configuration}/net10.0` and
   `SWLOR.Game.Server.EngineTests/bin/{Configuration}/net10.0`.
2. Delete any stale `engine-test-results.json` from a previous run.
3. Run `docker compose -p <project> -f <repo>/SWLOR.Game.Server/Docker/docker-compose.enginetests.yml
   up --abort-on-container-exit --exit-code-from swlor-server` from the server home (the project
   defaults to `swlor-engine-tests-<worktree folder>`, so a run only tears down its own containers and never another
   worktree's; override it with `-ComposeProject` / `--compose-project`, `swlor-engine-tests` gives the old shared name), then tear down.
4. Parse the resulting JSON report, print a table of every test (category, name, outcome, duration,
   message), print the summary line, and exit non-zero unless the server container exited cleanly,
   at least one test ran, and none failed.

**Prerequisites**: the `dotnet` SDK (unless `--skip-build`), `docker compose`, and - for the bash
script only - `jq` (used to parse the JSON report; the run fails at the reporting step without it).

**This assumes the server home already has `modules/`, `hak/`, and `tlk/` populated with the
current module and hak assets** - the normal dev/deploy-machine flow. The script itself only
builds and stages the compiled .NET assembly; it does not pack the module or build the haks.

**Linux without the Windows deploy flow** (for example Claude Code cloud sessions):
`scripts/prepare-engine-test-home.sh` fills `enginetests-home/` with `swlor.env`, server-only
HAKs, the TLK, the packed module, and the Docker images, after which `scripts/run-engine-tests.sh`
runs as usual. The server-only HAKs keep every resource except models, textures, and sounds,
which become zero-byte files - Beamdog's dedicated-server data does the same with the base game's
models and textures, because the server never reads them - so the HAKs take about 0.4 GB instead
of 11 GB. Never deploy them. It packs with the native tools that `Setup.sh` prepares, about
4 minutes in all, and later runs skip steps whose inputs are unchanged (`--force` redoes them).
A full sweep took about 75 minutes in a 4-core cloud session when the suite had a few hundred tests; with 910 it takes about
3 hours (the `CI` section has the details), so pass `--timeout-minutes 270`. The `CI` section below runs this flow on a hosted
runner, with a 300 MB sparse `SWLOR_Haks` fetch in place of the full checkout.

Usage:

```bash
# PowerShell
./scripts/run-engine-tests.ps1
./scripts/run-engine-tests.ps1 -SkipBuild -Filter Combat
./scripts/run-engine-tests.ps1 -ArenaResref my_test_arena -Configuration Debug

# bash
scripts/run-engine-tests.sh
scripts/run-engine-tests.sh --skip-build --filter Combat
scripts/run-engine-tests.sh --arena-resref my_test_arena --configuration Debug

# explicit server home (otherwise: env var, then debugserver/, then SWLOR.Game.Server/Docker/)
./scripts/run-engine-tests.ps1 -ServerHome D:\nwn\home
scripts/run-engine-tests.sh --server-home /opt/nwn/home
```

`-Filter`/`--filter` and `-ArenaResref`/`--arena-resref` are passed straight through as
`SWLOR_ENGINE_TEST_FILTER` and `SWLOR_ENGINE_TEST_ARENA_RESREF` env vars picked up by
`docker-compose.enginetests.yml`.

**The .NET entry.** Both runners boot the server through the host by default (`-Entry host` / `--entry host`), as
development servers do; `-Entry native` / `--entry native` boots `SWLOR.Game.Server`'s own bootstrap, production's entry.
The compose file boots the entry the runner staged, whatever the home's `swlor.env` says. `-Collectible true|false` /
`--collectible true|false` sets the host's collectible switch (blank keeps the host's default, collectible outside
production). A run on either entry is a full run: the suite, the report and the exit code are the same.

| | host (default) | native |
|---|---|---|
| Staged into `<home>/dotnet` | `SWLOR.Game.Host` | the game build |
| Staged into `<home>/dotnet/game` | the game build and `SWLOR.Game.Server.EngineTests.dll` | nothing |
| NWNX entry (`NWNX_DOTNET_*`) | `SWLOR.Game.Host`, `SWLOR.Game.Host.Bootstrap.NativeBootstrap`, `Initialize` | `SWLOR.Game.Server`, `SWLOR.Game.Server.Core.ServerManager`, `Bootstrap` |

The runners hand the choice to compose through `SWLOR_ENGINE_TEST_DOTNET_ENTRY`, `_ASSEMBLY`, `_ENTRYPOINT`, `_METHOD` and
`SWLOR_ENGINE_TEST_GAME_COLLECTIBLE`; hot reload is off in every engine run (`SWLOR_ENGINE_TEST_HOT_RELOAD`, default
`false`; only `scripts/run-hot-reload-check.sh` turns it on, and with `--engine-filter` each new generation schedules the filtered suite
again; the `HotReloadPlayers` scenario keeps a headless player across those reloads). Compare the two entries with the same filter, for example
`-Filter CombatLoad -Entry host` and `-Filter CombatLoad -Entry native`, and read the tails, not p50 ("Combat load
measurement"). `EngineRunnerParityTests` keeps the two runners, the compose file, the workflow and
`Update-EngineCharacterization.ps1` on the same switches and values.

`docker-compose.enginetests.yml` itself only starts the two services actually needed to run tests
(`redis`, `swlor-server`) - not the full dev stack in `docker-compose.yml`. Redis uses a `tmpfs`
data directory so every run starts against a fresh, empty database, there are no restart policies
(a container exit is final and observable), and it overrides `SWLOR_ENGINE_TESTS_ENABLED=true`,
`SWLOR_ENVIRONMENT=test`, `SWLOR_ENGINE_TEST_RESULTS_DIRECTORY=/nwn/home/app_logs/engine_tests/`
(pinning the JSON report to where the runner scripts look, regardless of where the server home's
`swlor.env` points `SWLOR_APP_LOG_DIRECTORY`), and `NWNX_METRICS_INFLUXDB_SKIP=y` (no InfluxDB
service exists in this compose file) on top of the normal `swlor.env` defaults.

The `redis` service keeps the production image (`redislabs/redismod:latest`) but passes
`FORK_GC_CLEAN_THRESHOLD 100000000` to RediSearch, so the search GC never cleans during a run. The
bundled RediSearch build (commit `669b3f0c`) sets a numeric range's cardinality array to NULL when
GC removes every entry in that range, and the next value indexed into the range segfaults Redis in
`NumericRange_Add` (`Accessing address: 0xfffffffffffffff4`). Player fixtures create and delete
their `Player` records case after case, so long sweeps such as the Mimicry behaviors emptied those
ranges and killed the run (Redis exit 139, server exit 137, no report). The command repeats the
image's default module list; keep it in sync if the image changes.

**Hard wall clock**: both runner scripts enforce a timeout on the containerized run
(`-TimeoutMinutes` / `--timeout-minutes`, default 90, which a full sweep of 910 tests now exceeds: pass 270). On expiry
the stack is torn down and the run is reported as failed. This exists because
`docker compose up --abort-on-container-exit` blocks until a container exits, and a server that
boots healthy but schedules no tests - a missing harness assembly, a filter matching nothing -
idles forever without exiting. Such a server is fully responsive, so the thread watchdog below
does NOT catch it; only the wall clock does.

**Blocked-main-loop backstop**: the compose file force-enables the NWNX thread watchdog
(`NWNX_THREADWATCHDOG_SKIP=n`, 30s check period, 20 missed checks) - per-test timeouts are
cooperative (`CancellationToken` polled between frames), so a test or product bug that hard-blocks
the server's main thread would otherwise hang the container until the CI job timeout. The watchdog
kills the process when the main loop stops responding for ~10 minutes, turning a wedged run into
an observable non-zero container exit. It is set in the compose `environment:` block precisely so
a server home whose `swlor.env` disables the watchdog can't silently remove the backstop.

**Keeping the server up for debugging**: export `SWLOR_ENGINE_TEST_SHUTDOWN=false` in your shell
before invoking the script (or before running `docker compose` directly) - the compose file reads
it as `${SWLOR_ENGINE_TEST_SHUTDOWN:-true}`, so the container will stay up after the run completes
instead of self-shutting-down 3 seconds later.

### Combat load measurement

`CombatLoadEngineTests` measure server frame time under a busy fight instead of asserting gameplay.
They skip unless the filter names their category, so normal sweeps never run them:

```bash
./scripts/run-engine-tests.ps1 -Filter CombatLoad
```

Each test records 10 s of idle frames, then 60 s of a skirmish in a quiet arena: 15 NPCs a side, or
20 headless players against 15 NPCs. A driver keeps every combatant casting heals, party buffs, auras,
zones and area attacks, and every combatant has the Embattled trait. The result line (console
`[COMBAT_LOAD]` and the JSON report) gives frame-time p50/p95/p99/max, slow-frame count, and per-second
counters from `FrameProfiler` (DB calls, broadcasts, status effect changes, stat lookups, telegraph
uniforms, top handlers and status effects by time).

Before measuring, every combatant joins a party of five: NPCs as henchmen, players through the Party
service's invitation-accept event, since a headless player has no client to accept. Players then get
the aura area that module entry normally applies, and a stack of each consumable the rotation uses.
The test checks that a party buff and a party aura reach another player. A run fails if any NPC dies, or
if players (or NPCs, in the NPC-only scenario) never succeed at some rotation ability, because either
would quietly shrink the workload.

Read the numbers with these limits in mind:

- The idle server sleeps between frames, so p50 mostly measures that sleep. Compare tails, slow-frame
  counts and managed milliseconds per second.
- The test environment enables the Attack and AI log groups, which production does not. When the
  server home's log directory is a Windows bind mount, those writes can stall single frames for
  hundreds of milliseconds. Point `SWLOR_APP_LOG_DIRECTORY` inside the container for measurement runs.
- Headless players have no client: NUI windows, client network sends and character-sheet refreshes
  cost nothing here. Measure those paths with real clients and `SWLOR_FRAME_PROFILER_ENABLED=true`.
- Combat rolls are seeded, but AI timing still varies between runs; repeat a run before trusting a
  small difference.
- The driver waits on wall-clock time, so when frames run long it issues fewer casts. Compare casts
  completed alongside frame times; a saturated server reports close to 1000 managed ms per second.

### View model binding transcripts

`ViewModelBindingTranscriptEngineTests` (category `ViewModelTranscript`) record what six windows publish to the client and compare it with
fixtures captured before the view model split (`Readmes/MaintainabilityRefactorViewModelSplit.md`). The fixtures need the full engine hak set,
so a default sweep skips them: they run only when the filter names the category (`./scripts/run-engine-tests.ps1 -Filter ViewModelTranscript`).
On a mismatch the run writes the new transcript to `/nwn/home/viewmodel-transcript-<name>.txt` (the server home) and the message says where it went.

### Characterization scenarios (output locking)

`SWLOR.Game.Server.EngineTests/Characterization/` locks today's engine-side outputs for the maintainability refactor
(`MaintainabilityRefactorSpecs.md`, P0-4d2). Each scenario drives the real systems through fixed creatures, records what
a refactor could change into a snapshot, and compares it with the checked-in file. They all use `Category =
"Characterization"`:

```powershell
scripts/run-engine-tests.ps1 -Filter Characterization
```

What they record (snapshot area in brackets):

| Scenario | Records |
|---|---|
| Weapon attacks, one per weapon class (14) [`Combat/WeaponAttacks.*`] | 30 swings through the native `ResolveAttackRoll` and `GetDamageRoll` hooks: hit, critical, miss, physical damage |
| Weapon procs, melee and ranged (2) [`Combat/WeaponProcs.*`] | The same swings with damage, bleed, poison and stamina-restore riders: damage, stamina, status effects on the target |
| Abilities, one per skill (20) [`Ability/*`] | Representative abilities through `AbilityUse.TryUseAbility` (the snapshot still labels the path `UsePerkFeat.TryUseAbility`): accepted or denied, impact summary, FP and stamina spent, HP change, status effects with remaining seconds, queued state, recast (seconds from the frozen clock until the cooldown the activation started ends) |
| Status effects (1) [`StatusEffect/TickingAndExpiry`] | Bleed, poison, burn, regeneration, stat buffs, stun, extend and refresh, stepped a second at a time over a frozen clock |
| Kill (1) [`Skill/KillXP`, `Loot/KillCorpse`] | Skill XP a headless player earns from combat points when a real module creature dies, and the corpse loot |
| Loot tables (1) [`Loot/TableDraws`] | `Loot.SpawnLoot` draws from eight table setups: items, stack sizes, item properties, gold |
| Crafting (2) [`Craft/*`] | Two attempts at different recipe tiers through the crafting window: status, progress, quality, durability, item made, XP |

How they stay deterministic:

- **Clock.** Every scenario creates a `FrozenClock` (`Characterization/Support`), which holds `Clock` at 2026-01-15 12:00 UTC
  and moves it only when the scenario calls `Advance`. Status effect durations, tick anchors and temporary modifier
  expiry are then functions of the scenario's own steps. Only the files listed in `tools/Refactor/ClockSeamFiles.txt` read time through `Clock` (it includes `Recast`, `AbilityCooldownVisual`, `Enmity`, `MeleeTechnique`, `AIService` and the crafting window); a reader outside the list still sees the system clock, so add its file there and re-run `tools/Refactor/Apply-ClockSeam.ps1` before recording what it produces. Status effects tick by advancing one second and running
  `StatusEffect.OnNWNStatusEffectInterval`, which is what the server does every second.
- **Random.** `ctx.SeedRandom(seed)` runs inside the same synchronous step as the calls that roll, and is repeated
  before each independent step, so a draw by another system between frames cannot shift a sequence. Weapon swings are
  resolved in a loop with no `await`, so no frame, timer or animation can change how many happen.
- **Quiet fixtures.** `ScenarioArena` instances a flat corridor and clears its spawn tables; `ScenarioActors` spawns
  stock humanoids with AI, heartbeat and perception scripts removed, regeneration suppressed and 2000 HP. Nothing but the
  scenario acts.
- **Recorded values.** Only values that do not depend on object ids, wall-clock time or frame timing: recast cooldowns are
  recorded as seconds from the frozen clock, never as absolute times, and there are no ids. Each snapshot's `inputs` line states the fixtures and the seeds.

Snapshots use the JSON format of `SWLOR.Game.Server.CharacterizationTests` (`Characterization/Support/SnapshotTable.cs` and
`SnapshotJson.cs` are copies; the engine-test assembly does not reference that project). The server runs in a
container that cannot see the source tree, so `Characterization/Snapshots/**/*.json` are embedded in the assembly at
build time and the scenario compares against the embedded file.

The snapshots depend on the module and the 2DA and TLK data, as well as on the code. Pack the module from the checkout
you are testing (`Module\PackModule.cmd`) and use `sw_2da`, `sw_ability` and `sw_tlk` built from the pinned
`SWLOR_Haks` commit before judging a mismatch; a stale server home produces diffs that no code change explains.
`tools/Refactor/Update-EngineCharacterization.ps1` does all of that (see "Refreshing the snapshots after a `master`
sync" below); the steps here are what it automates.

To regenerate after an intended, approved behaviour change:

```powershell
$env:SWLOR_UPDATE_SNAPSHOTS = "1"
scripts/run-engine-tests.ps1 -Filter Characterization
```

The compose file passes the variable through, the scenarios write each snapshot that differs to
`<results directory>/characterization/`, and the runner scripts copy those files into the project's `Snapshots` folder.
Review the diff of the snapshot files, then run again without the variable (the run builds again, which embeds the new
files). Never regenerate to make a failing scenario pass.

To add a scenario: create a `FrozenClock` and a `ScenarioArena`, spawn fixtures with `ScenarioActors`, seed `Random` inside the
step that rolls, build a `SnapshotTable` of the outcomes and call `ScenarioSnapshot.Verify(area, name, table)`.

#### Refreshing the snapshots after a `master` sync

Every sync of `feature/maintainability-refactor` (`tools/Refactor/Sync-MaintainabilityBranch.ps1`) can change the module
or hak content the scenarios read (loot tables, recipes, abilities, 2DA rows, TLK text), so the engine snapshots must be
brought in step with the branch after each sync. In the worktree that holds the merge (snapshot folder clean, sparse
`SWLOR_Haks` at the commit the branch pins, which the sync script moves), with Docker running:

```powershell
powershell -NoProfile -File tools/Refactor/Update-EngineCharacterization.ps1            # update, then confirm
powershell -NoProfile -File tools/Refactor/Update-EngineCharacterization.ps1 -WaitMinutes 45   # queue behind another run
powershell -NoProfile -File tools/Refactor/Update-EngineCharacterization.ps1 -CheckOnly        # compare only, change nothing
powershell -NoProfile -File tools/Refactor/Update-EngineCharacterization.ps1 -Entry native     # boot the runs through the native entry
```

The runs boot through the host entry unless `-Entry native` says otherwise (`-Collectible true|false` is passed on to the
runner for the host); both pass the same `-Entry` to `scripts/run-engine-tests.ps1`. The snapshots must be identical under
both entries, so a refresh on either entry that changes them is a finding, not a result.

It runs the procedure above without the manual preparation, in about 30 minutes (measured 28: module pack 3.5 minutes,
hak build 10 seconds, each of the two engine runs 12 minutes including its build):

1. Refuses to start (exit 5) while this worktree's `swlor-engine-tests-<worktree folder>` compose project has any container.
   `scripts/run-engine-tests.ps1` tears that project down at the start and the end of a run, so a second run from the same
   worktree would destroy the first run; other worktrees have their own project and are not affected. The
   script never stops or removes those containers; wait and run it again, or pass `-WaitMinutes`.
2. Packs the module from the worktree under the throwaway name `swlor_et_characterization` and rebuilds `sw_2da` and
   `sw_ability` and copies `sw_tlk.tlk` from the worktree's pinned `SWLOR_Haks`.
3. Prepares a throwaway server home outside the repository (default `C:\Temp\swlor-engine-characterization-<id>\`):
   `swlor.env` and `settings.tml` from `SWLOR.Game.Server/Docker`, the module, the TLK, and a hak set in which every
   other hak is an NTFS hard link to the shared dev server's hak set (`-BaseHakDirectory`, default `debugserver\hak`; the
   files are only read). Nothing is written to `debugserver`, `enginetests-home` or the repository's ignored folders.
4. Runs `scripts/run-engine-tests.ps1 -Filter Characterization` with `SWLOR_UPDATE_SNAPSHOTS=1`, lists the snapshot
   files that changed with their changed row counts, then runs it again without the variable to confirm (skipped when
   nothing changed, because the first run already compared every snapshot).
5. Removes the home and the compose containers its runs created. `-KeepHome` keeps the home and `-ReuseHome <folder>`
   repeats a run in it without packing again.

The script commits and reverts nothing. **Explain every changed row before committing:** find the `master` commit or file that
explains it (`git diff -U0 -- SWLOR.Game.Server.EngineTests/Characterization/Snapshots`, then `git log origin/master --
<file>` for the loot table, recipe, 2DA row or text behind it). Content that `master` changed is drift to record; any row
that no `master` content change explains is a regression in the branch: stop, keep the evidence and report it instead of
committing the snapshot. Commit the explained snapshot files with the sync (or the sync's follow-up) and say in the sync log
which master commits caused them.

Exit codes: 0 passed; 1 an engine run failed (after a failed update run the snapshots written are partial: discard them,
do not commit); 4 the script could not run (dirty snapshot folder, `SWLOR_Haks` not at the pinned commit, no Docker,
no base hak set); 5 the compose project is in use. The script is also the way to check that the committed snapshots still
match the branch at any time (`-CheckOnly`), for example after a `SWLOR_Haks` pointer change.

## Coverage floors

`bash scripts/ci/run-unit-tests.sh --out <dir>` ends with `tools/Refactor/check_coverage.py <dir>/coverage`, which merges the
Cobertura files (a source line counts once, covered if any project hit it), drops the `excludes` listed in
`tools/Refactor/CoverageFloors.json` (each with its reason) and compares the `SWLOR.Game.Server` figure and each area with the
file's floors. Areas: each top-level folder, `Domain/<Domain>`, `Service` (the files directly in the folder: static helpers and data types) and `Service/folders` (the old `Service.<Name>Service` support folders, empty since P2-Z2 moved them into `Domain/<Domain>`, so it has no floor), and every other
`SWLOR.*` assembly. A file an `areaFiles` entry matches (a pattern, the area, and the reason) counts in that area instead, and
still in the overall figure: engine-only code (native engine calls that only a running server reaches, covered by engine tests)
that moves into a `Domain/` folder counts in `Engine-only code`, so the `Domain/` floors keep measuring unit-testable logic
(owner ruling, 2026-11-30). A drop fails the run; `--no-coverage` or naming projects skips the check. Integration-tier coverage stays
out of the measure (it needs Docker and Redis and runs in its own job).

- Coverage rose: the check says so; run `python tools/Refactor/check_coverage.py <dir>/coverage --update` and commit the JSON.
  `--update` only raises floors (whole percents, rounded down). Lowering one is a by-hand edit with the reason in the pull
  request (code moved to another area, or deleted); never lower a floor to hide missing tests.
- `--top-files N` lists the files with the most uncovered lines. Tests: `python -B -m unittest tools.tests.test_check_coverage`.

## CI

`.github/workflows/engine-tests.yml` runs the suite for the maintainability refactor (`MaintainabilityRefactorPlan.md`) on
`ubuntu-24.04` (the server image is Linux, and Docker on Windows runners cannot run Linux containers). Triggers:

- `schedule`: nightly at 01:00 UTC (21:00 US Eastern), the whole suite.
- `pull_request` into `feature/maintainability-refactor`, only with a label. `engine-tests` runs the whole suite;
  `engine-tests-characterization` runs only the Characterization scenarios (`-Filter Characterization`), which are the
  refactor's output lock and take about 40 minutes with setup. With both labels the whole suite runs. A run starts when the
  label is added and again on every push while it is on; adding some other label does not restart it.
- `workflow_dispatch` with an optional `filter` (the same text `--filter` takes; a short one such as `a` matches nearly every
  test), a `timeout_minutes` wall clock (10 to 270, default 270; a narrow filter can ask for less), a `ref` (default
  `feature/maintainability-refactor`), an `entry` (`host`, the default, or `native`, passed to the runner as `--entry`) and a
  `collectible` (blank, `true` or `false`, passed as `--collectible`). The nightly and the labelled pull requests always boot
  the host.

GitHub fires `schedule` and lists `workflow_dispatch` only for workflow files on the default branch (`master`), and the refactor
branch does not merge there until the end. The workflow therefore checks out the refactor branch itself for those two triggers,
so an identical copy of the file on `master` is all the nightly needs. Until a copy exists there, only the labelled pull
requests run it.

What a run does, all through the scripts a cloud session or dev machine uses (run them in this order to reproduce a CI run):

1. Chooses the filter and the wall clock from the trigger, frees runner disk space, checks out the branch (a pull request's
   merge result), and runs `tools/WaitOutServerRestart.py` (see "The daily server restart" below).
2. Installs the pinned .NET SDK, runs the unit tests of the summary tool, the restart check, the HAK staging and the HAK fetch
   (seconds), installs `libpcre3` and downloads the pinned native NWN tools (`tools/native-tools.json`, checksum verified)
   for `nwn_erf` and `nwn_gff`.
3. `scripts/ci/fetch-engine-test-haks.sh` fetches the part of the pinned `SWLOR_Haks` commit the server needs. The module lists
   all 119 HAKs, but the dedicated server never reads models, textures or sounds (`prepare-engine-test-home.sh` makes those
   zero-byte files), and they are 147,000 of the 207,000 files. The script does a blobless depth-1 fetch (4 MB of trees) and a
   sparse non-cone checkout of the HAK folders and `sw_tlk` without those file types (in any case): about 59,000 files, 300 MB,
   50 MB over the wire. The full history is never cloned. The left-out files stay in the index as skip-worktree entries; do not
   write files at those paths or run `git sparse-checkout disable` or anything else that needs their content in that checkout,
   or git downloads the 11 GB of blobs. (`git diff HEAD`, `git ls-files` and `git ls-tree`, which `prepare-engine-test-home.sh`
   runs, need no blob and no network there.)
4. `scripts/prepare-engine-test-home.sh` builds the server-only HAKs and the TLK from it (the names of the left-out files
   come from the index, so the HAKs equal those built from a full checkout), packs `Module/` with `SWLOR.CLI --pack`
   (the Characterization snapshots need the module and the 2DA/TLK data of the branch itself), and pulls the Docker images.
5. `scripts/run-engine-tests.sh` builds the test project (and the host) and runs the suite in the pinned server image on the chosen entry, with a wall clock of
   270 minutes (120 for the quick label; a manual run can ask for less). Its exit code is the job's result.
6. `tools/EngineTestSummary.py` writes the job summary (verdict, failed tests, per-category table, slowest tests) and
   annotations, and the job uploads the `engine-test-results` artifact (14 days): `engine-test-results.json`, the runner output
   `engine-tests.log`, and the server's `logs/` and `app_logs/`.

Time: setup is expected to take 25 to 30 minutes (on a 20-core dev machine the module pack alone took 3.5 minutes and the HAKs
about 3; the hosted runner has four vCPUs and has not been timed). The whole suite (910 tests, 6 of them skipped by design) took
about 3 hours locally (142 minutes for the first 901 tests, then the long ones: the five `WeaponRotationBalance` tests run 6.8
minutes each); the Characterization scenarios take 11 minutes. Test time is mostly in-game waiting, so a hosted runner should
be close to the local figure.

The job fails when any engine test fails, when no test ran, when the server container exits non-zero (even after a green
report), and when the server dies without writing a report. A run that hits its wall clock fails too, and says so: the log
carries `TIMED OUT after N minute(s)`, and the summary and an error annotation call it a timeout, not a failed test. The job's
own limit (355 minutes: setup 30, a restart wait of at most 15, the build 5, the wall clock, teardown 5, the upload 10) is
above that on purpose, so GitHub never kills the job before the script has reported.

### The daily server restart

`ServerTasks.ProcessAutoRestart` shuts the game server down for the whole 30 seconds after 10:00:00 UTC every day, with no
exception for engine-test runs. A run that crosses that moment ends without a report ("No report found ... the server likely
crashed", with `Server shutting down for automated restart.` in the log); it happened to the first full local run of this
workflow, 26 minutes in. Do not start a long engine run in the hours before 10:00 UTC. The workflow handles it three ways: the
nightly starts at 01:00 UTC, `tools/WaitOutServerRestart.py` waits up to 15 minutes when a run would cross the restart and
otherwise fails the job at its first step with an error saying to run it again after 10:01 UTC (a job has six hours in all, so
a long wait leaves no room for a 3 hour run). It plans for the worst case, setup and build (35 minutes) plus the whole wall clock: 305
minutes for a full run, so a full run started between about 05:00 and 09:45 UTC fails at once, and 155 minutes for the quick
label. And
`EngineTestSummary.py` names the restart when it cuts a run off anyway. The
real fix is in: `ProcessAutoRestart` now skips the restart when `ApplicationSettings.EngineTestsEnabled` is on (production never
enables it; `ServerTasksAutoRestartTests`). The waiting check can be deleted once every engine-test image carries that guard.

Running the same steps on your machine: `scripts/ci/fetch-engine-test-haks.sh` (needs `SWLOR_Haks` empty or absent: it replaces
it), then `scripts/prepare-engine-test-home.sh --server-home <dir>`, then `scripts/run-engine-tests.sh --server-home <dir>`.
On a Windows checkout `prepare-engine-test-home.sh` and `run-engine-tests.sh` carry CRLF line endings; convert them first
(`sed -i 's/\r$//'`), or use `run-engine-tests.ps1` with a home from the normal deploy flow.

**This workflow has not yet run on GitHub-hosted runners**: Actions has been locked for the account by a billing issue since it
was written. Its steps were verified one by one on a dev machine (see the pull request that added it); what only a hosted
runner can show is the apt and native-tool step, free disk space, Docker Hub pulls, and the job's total time. Treat the first
runs as a shake-out.

## Known Gaps and Non-Goals

- **No real player client.** Flows that require an actual connected PC - NUI-driven perk purchase
  UI, DB-backed player character persistence, GUI button/event handling - are not covered. Tests
  drive spawned NPC actors directly through the same shared pipeline code a player action would
  eventually reach (e.g. `AbilityUse.TryUseAbility`, `StatusEffect`, `Perk.GetPerkLevel`), rather
  than simulating a client.
- **Base-game blueprint resrefs are assumed present.** The shipped suites spawn stock blueprints
  like `nw_rat001` and `nw_bandit001` from the module's palette; this is only verified at runtime
  (a failed `CreateObject` fails the `Assert` inside `SpawnCreature`), not checked ahead of time.
- **Production guard.** The runner refuses to start if `SWLOR_ENVIRONMENT` resolves to `Production`,
  even when `SWLOR_ENGINE_TESTS_ENABLED=true` - this is a live game server and the suite is not
  meant to run against it.
