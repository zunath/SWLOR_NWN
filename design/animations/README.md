# Game animations

This branch contains perk playback, the in-game animation tester, authored clips, and the
current animation production plan, plus a standing fishing sequence. The command-line generator uses the shared headless
animation library and works without the separate Avalonia animation editor.

The active ability library covers 281 animation entries and 506 ability-rank bindings: 213 custom
perk requirements, 67 active Mimicry techniques, and Call Beast as its own action.
Stealth retains its native toggle and has no custom project, installed clip, or tester entry.
The perk plan keeps its explicit `Native` exclusion without an internal animation name.
Beast abilities are excluded because their models have separate animation sets; player
Beast Mastery actions remain included. The Design Bible's Animations tab has been retired;
`animation-plan.csv` now retains all 119 image references and documents every entry's
internal name, base motion, source project, and review status.
The installed registry and tester also include the activity clips: Fishing6, Fishing7, Fishing8,
the crafting-revamp fishing Line, station and gathering clips (see
[Crafting and gathering work clips](#crafting-and-gathering-work-clips)) and TwinPistolCycle. These activity
clips are separate from the 281-entry ability inventory and Bible.
The seven original Vibroblade clips are preserved. The other custom ability motions have
273 individual choreography recipes; Provoke uses stock NWN Taunt, while Throw Lightsaber
uses the master branch's custom throw through its original animation slot in game and in the
tester. The Throw Lightsaber recipe remains an authoring reference. Recipes
combine observed native phases with directed poses and require in-game visual review.

`active-abilities.json` is the explicit authoring and feat-binding contract;
`animation-names.json` reserves the stable internal names. Names are at most 12 characters,
leaving room for `_in` and `_out` within NWN's 16-character limit. Animators should use the
Bible's **Internal Name** exactly. Display names and C# identifiers are separate from it.
`active-manifest.json` records actual motion sources, durations, and source hashes.
Related abilities intentionally share base movement families while retaining independent
names and editable projects. Skeletal animation does not create the effects shown in the
reference images or change ability mechanics.

Generate and install through the headless CLI:

```powershell
dotnet build tools/SWLOR.AnimationDrafts/SWLOR.AnimationDrafts.csproj -p:RunPostBuildEvent=Never
dotnet tools/SWLOR.AnimationDrafts/bin/Debug/net10.0/SWLOR.AnimationDrafts.dll generate-active SWLOR_Haks/sw_cr_creature/a_ba.mdl design/animations/active-abilities.json design/animations
# Installation accepts a subset; generation above must always use the complete inventory.
New-Item -ItemType Directory -Force artifacts/animations | Out-Null
$animationEntries = Get-Content design/animations/active-abilities.json -Raw | ConvertFrom-Json
ConvertTo-Json -InputObject @($animationEntries | Where-Object Id -eq 'IronWallStance') -Depth 30 | Set-Content artifacts/animations/install-batch.json
dotnet tools/SWLOR.AnimationDrafts/bin/Debug/net10.0/SWLOR.AnimationDrafts.dll install-active . artifacts/animations/install-batch.json a_ba a_fa
python -B SWLOR_Haks/tools/CompileModels.py --since HEAD --apply
python tools/UpdateAnimationBible.py design/animations/active-abilities.json
powershell -ExecutionPolicy Bypass -File tools/UpdateCombatUpgradeAudit.ps1 -RefreshLocalBible
```

New or explicitly replaced animations require an individual recipe in the category's
`choreographies.json`, or an explicit `SourceAnimation` in the input inventory. Generation
rejects missing motion direction instead of choosing a generic animation from ability-name
keywords. The separate legacy Vibroblade workflow remains available.

Generation preserves existing projects unless explicitly passed `--overwrite`; preserve
manual edits before using that switch. `--replace <Id>` regenerates only the selected ability
projects and preserves existing shared bases. Generation stages projects, provenance, and the
runtime catalog together and restores earlier outputs if publication fails. Duplicate feat
bindings are rejected before generation or installation. Authoring transactions have a 512 MiB
snapshot budget covering the existing library and the new output bytes. For large revisions,
run several `generate-active ... --replace Id1 Id2 ...` commands with small groups (for example,
16 animations), always using the complete inventory. Each command publishes its own complete
manifest and catalog atomically; the commands together are not one transaction. A budget
failure leaves that command's outputs unchanged. Reduce the replacement group and retry;
if the existing library itself reaches the budget, stop and use a separately designed bounded
publication workflow rather than increasing the guard or passing a partial inventory.

Bulk installation validates all projects first
and restores earlier changes if a later installation fails, preserving concurrent edits and
reporting any retained recovery backups. Install large revisions in small subsets, compiling
between batches so the next transaction reads compact native banks. A subset only updates its
clips; it preserves the rest of the registry. Rebalance banks if their editable sources still
exceed the per-transaction budget. Compile the changed HAK models and regenerate robe
bridges using the workflow below before deployment. The generator's foot-floor and release
checks do not replace testing with actual equipment in NWN.

Installation retains SHA-256 and length fingerprints for untouched model dependencies,
instead of accumulating the complete inherited bank binaries in the 128 MiB input budget.
The complete parsed model corpus has a separate 128 MiB input limit, checked before each
allocation. An edited bank is promoted to a verified full before snapshot, and its editable
companion remains a full transaction input. Apply verifies
the fingerprints and holds read leases through publication; a batch rechecks earlier model
dependencies between steps and at completion. Rollback restores only files published by the
batch, never a concurrently changed read-only source.

Generated gameplay playback is limited to player creatures. Scripted ranged attacks use
their authored impact gesture independently of damage resolution; ranged stances use a
single entry gesture. Queued ranged attacks, channels, space, stealth, and explicitly
preserved native choreography retain their native contracts. Where an authored preview
exists, it remains available in the tester; native-mode Stealth has no tester entry.
NPCs retain their native playback.

## Device and companion choreography

All 27 Devices clips and all seven Beast Mastery actions have individual
timed recipes in `devices/choreographies.json` and `beast-mastery/choreographies.json`.
Reward presents an offering, Soothe Pet gives a slow calming signal, Tame gives a cautious
invitation, and Revive Beast kneels to assist before rising. These are humanoid gestures;
they do not assume a particular beast model's size or animate the beast itself.
Grenades use throwing preparation, release, and follow-through. Projectors, beacons,
support devices, and companion commands have separate gestures. Emergency Bunker deploys
from a standing pose. Flamethrower follows the master branch's `CastOutAnimation`
playback: that enum's numeric value, 86, selects NWScript `CUSTOM64`. Its source clips
are `custom64start` and `custom64lp` in `a_ba_casts`, rather than the similarly named
`castout` motion. The 2.1-second sampled draft still requires comparison with native playback
in the live game.

Grenade abilities play the same named motion as the tester. Their C# ability logic owns
blast and visual effects; the animation does not provide a native projectile carrier.
Existing gameplay timing remains separate from the authored throw's visual beats.

### Emote clips are fitted to each body

The emote clips (`custom<N>start/lp/end`, played by the emote chat commands and the Emotes
window) are posed on the male human and live only in the shared `a_ba_non_combat2`,
`a_ba_non_combat`, `a_ba_dnc` and `a_ba_int` banks. Played unchanged on a narrower or shorter
body, hands meant to rest on the body miss it: crossed arms hang in front of the chest, praying
hands pass through each other, a facepalm stops short of the face.

`SWLOR_Haks/tools/GenerateEmoteBodyFit.py` gives every playable body except the male human
(`pfh0`, `pfe0`, `pfd0`, `pfo0`, `pfz0`, `pme0`, `pmd0`, `pmo0`, `pmz0`) an `a_emo_<body>` bank
below its `a_vio_<body>` bank; the male Droid has no violin bank, so its bank goes below
`a_rfl_pmz0`. It holds a copy of every
emote clip that body inherits from the male banks, with the upper arms and forearms re-solved so
each palm sits where the male human's sits on his own body (same height along, direction around
and clearance from the nearest body parts). Free gestures, the hands' own rotation, every other
joint and every key time are unchanged, and bones are only rotated. Clips a female bank already
owns (the `a_fa_int` waltz and hug) are left alone. The robe animation banks carry the same arm
rotations, recorded as a base rotation revision in `RobeRgbModels.json`.

Rerun it whenever a shared emote clip changes or a new emote number is added to the tool's
`EMOTES` table; `TestEmoteBodyFit.py` fails while a fitted bank still holds an older copy.
From `SWLOR_Haks`:

```powershell
python -B tools/GenerateEmoteBodyFit.py --game-data "<NWN>\data"             # ASCII banks
python -B tools/CompileModels.py --model a_emo_pfh0 --model a_emo_pfe0 --model a_emo_pfd0 --model a_emo_pfo0 --model a_emo_pfz0 --model a_emo_pme0 --model a_emo_pmd0 --model a_emo_pmo0 --model a_emo_pmz0 --game-data "<NWN>\data" --apply
python -B tools/GenerateEmoteBodyFit.py --game-data "<NWN>\data" --finalize  # exact inherited tracks, fitted arms, splice
python -B tools/GenerateEmoteBodyFit.py --game-data "<NWN>\data" --update-robe-banks --apply
python -B tools/GenerateEmoteBodyFit.py --game-data "<NWN>\data" --check
python -B -m unittest TestEmoteBodyFit                                       # from SWLOR_Haks/tools
```

Rebuild `sw_cr_creature`, `sw_anim_f` and `sw_anim_m` together.

### Inherited clips animate bone rotation only

A clip lives in a shared supermodel chain while the bind pose belongs to each appearance,
so an inherited clip must never key a wearer bone's position or scale. The wearer bones are
`torso_g`, `pelvis_g`, `neck_g`, `head_g` and the left/right `bicep`, `forearm`, `hand`,
`thigh`, `shin` and `foot` joints. Keying one stamps the authoring rig's proportions onto
every other body, scaled by that appearance's `animationscale`, and the replacement latches:
native idle animates rotation only and cannot restore the overwritten offset. Native BioWare
clips key bone rotations and the root position alone for exactly this reason. Root travel and
part attachment dummies (`rootdummy`, `head`, `lhand`, `rhand`, `lforearm`, `impact`, garment
helpers) are not bones and may still carry authored translation - the native lightsaber throw
moves `rhand` deliberately.

This caused lowered heads after Skirmisher Stance and Blaster Beacon, a compressed Cathar/Horc
skeleton after Fury Stance, and then a second wave from three native clips that the robe
bridges copied verbatim into every shared garment bank: `custom49lp` (Throw Grenade) displaced
`head_g`, `torso_g` and the right arm, `custom59start/lp/end` (Point Pistol) displaced the shins
and right foot, and `2hslashl` displaced the left arm on every two-handed swing. Because those
clips are native rather than authored, the earlier `sw_`-only audit did not see them.

`AnimationMdl.Export` now drops bone position and scale channels outright, and keeps the
bind-value comparison (within one micrometre / 0.000001 scale) for everything else; compare
against the destination bind after retargeting, including its animation-scale conversion.
`RobeAnimations.tracks` applies the same rule when a bridge copies body tracks, so
regenerating the robe catalog cannot reintroduce it. Apply the rule to entry and exit phases,
and regenerate body banks and robe bridges together.

Run `python -B SWLOR_Haks/tools/TestInheritedBoneProportions.py` to check every clip in the
humanoid player chain - authored and native, body banks and the complete robe catalog - and to
confirm that every distinct player skeleton keeps its bone lengths and scales throughout.
`python -B SWLOR_Haks/tools/StripInheritedBoneTracks.py --check-only` reports the same offenders
and, without the flag, removes them in place and refreshes the editable bank sources. Robe
bridge banks are then closed up into the packed native compiler layout - an in-place strip
leaves vacated key slots that `RobeAnimationBanks` rejects, which blocks `GenerateRobeRgbModels.py`
- and their `RobeRgbModels.json` digests are refreshed; `--check-only` also reports unpacked banks.
`python -B SWLOR_Haks/tools/TestAuthoredAnimationBindChannels.py` remains the narrower authored
head/neck and Fury Stance audit.

Each recipe contains an ability `Id`, a motion `Description`, `Duration` in seconds,
and labeled `Beats`. Beat `Time` is in seconds and `SourceTime` is a normalized position
within `SourceAnimation`. An optional per-beat `SourceModel` selects another model's motion.
The recipe-level `InPlace` option removes horizontal root travel for a stationary preview,
while preserving vertical motion and joint rotations; native gameplay still owns movement.
Optional `LeftHand` and `RightHand` targets use absolute model-space
metres; `TorsoDegrees` supplies the torso adjustment. Forward spans using the same native
animation continue sampling its intermediate motion even when hand or torso controls are
present. This retains the underlying leg, hip, and recoil movement. When a directed span
resets to an earlier source phase, it blends the endpoint poses for recovery. Spans without
hand or torso controls retain native reverse playback for deliberate rising cuts and loop wraps.
Hand direction retains the native local wrist grip for equipped weapons. When a hand target
starts or ends, the arm rotations blend between the native pose and the solved target pose
so the constraint does not snap the arm into position.

Optional per-beat `RootOffset` supplies a body displacement in model-space metres
(X lateral, Y forward, Z up). Use it to load a stance, drive a release, absorb recoil, or
settle a guard. The legs bend to retain the source pose's foot positions and sole orientations;
native steps still follow their source trajectories. Unreachable displacements are reduced
to preserve foot contact. Limits are 15 cm per horizontal axis and 10 cm vertically; current
recipes generally use smaller shifts. Weight changes should follow the ability's effort,
not repeat an unrelated bounce. Entry and recovery use unmodified native idle and cannot
have offsets. Absolute Defense remains the unchanged visual benchmark for this pass.
The generator automatically reads each category's recipe file. Regenerate selected entries
with `generate-active ... --replace <Id>` and reinstall before compiling body and robe models.
The provenance manifest records recipe paths, per-ability recipe hashes, additional model
dependency hashes, and editable project hashes.

These revisions have offline generation checks, but no live NWN visual approval. Review them
in `/animations` with the intended weapon and shield after deploying both body and robe HAKs.

Berserker Stance retains the native weapon-ready elbow bends and local grips while its
torso leans and its legs shift weight. Its former outward/backward hand targets inverted
the forearms; do not restore those targets without checking elbow rotation as well as
hand position. The focused stance regression samples the hold at 120 Hz, and installed
motion checks cover both male and female exports. Live equipment review is still required.

## First Aid and Ghost Protocol

The twelve First Aid abilities have individual recipes in `first-aid/choreographies.json`.
Stim motions distinguish forearm injection, inhalation, shoulder compression, defensive
bracing, and multiple doses. Kits use dressing, infusion, cleansing, or urgent stabilization
gestures. Kolto Mist has an underarm canister motion; Resuscitation lowers beside the patient,
performs two compressions, and rises. Ghost Protocol's recipe in
`espionage/choreographies.json` operates a wrist cloaking control and settles into a low
escape posture. These recipes use the same generation and provenance workflow described above.
The native Stealth toggle has no custom animation and remains separate from Ghost Protocol.
Review the new motions with equipped items in the live game; the skeletal clips do not
create medical props or alter healing, resource costs, or stealth mechanics. Current equipment
remains visible. Focus Stim and Resuscitation place the weapon hand forward and outward
to clear the head in sampled equipped poses while preserving the native wrist grip. This
is offline asset verification, not a claim of live NWN visual validation.

## Rifle choreography

Use the effective `a_ba` `xbowrdy` and `xbowshot` clips for rifle poses. Both male and
female native model chains resolve those overrides before `a_ba_med_weap`; selecting
the older model explicitly bypasses the grip used by ordinary attacks. Hold the sight
picture before the native shot at source time 0.50, and return through recoil instead
of holding the raised muzzle at 0.62 or 0.68. Preserve the native two-handed path and
the hand and `rhand` weapon-attachment rotations together when raising or lowering the
rifle. Set `FollowSourceMotion` on the outgoing beat when the next beat uses the same
source clip and model: it follows the complete native path even while lowering back
to an earlier source time, preserving the support-hand contact through the transition.
Basic Rifle's model is unchanged from master; compare authored poses against
ordinary attacks with that same equipment before adjusting a weapon's geometry.

Rifles and cannons also have a persistent native `xbowr` holding layer. The usual
custom-emote carrier leaves that layer active, overriding the authored arms even
when both clients receive the correct replacement mappings. Named playback uses
NWN's existing Dodge Side animation (114) for these weapons because it clears
the holding layers before starting the replacement clip. `plpause1` temporarily
maps to literal `xbowr` so that removal reaches the previously active layer;
`xbowr` maps to the controller-free `sw_nohold` clip to prevent later holding
refreshes from overwriting the pose. All mappings share playback ownership and
are restored on completion, interruption cleanup, death, or native handoff.

Two-handed, polearm, and double weapons (greatswords, staffs, saberstaffs, halberds,
twin electro blades: the `TwoHanded` and `Polearm` grips) keep the equivalent
`plpause1` holding layer, which held the weapon upright over the shoulder through
the clip. They use the same Dodge Side carrier with the mirrored mappings:
`xbowr` maps to literal `plpause1` so that removal reaches the existing layer, and
`plpause1` maps to `sw_nohold`. The rifle mappings do not clear this layer.
Offline client captures (ticket 1565512326117986450) verified both genders.

A native animation keeps these holding layers too. The client removes them only when the engine
puts the creature in combat, as dealing damage does, or when Dodge Side plays, and it puts them back
every two seconds outside combat. A thrown saberstaff that missed therefore left over the shoulder.
`NamedAnimation.ReplaceWindup` with `liftHoldSeconds` plays a Dodge Side mapped to `sw_nohold` just
before such an animation and keeps the hold mapped away while it runs. That Dodge Side lasts 0.25 seconds
because the server tells clients about a creature's animation only every 0.2 seconds: at 0.05 seconds the
client usually never heard of it and the staff still left over the shoulder.

`sw_nohold` is a single shared support clip, not an ability or tester entry.
Run `python tools/EnsureWeaponCarryOverlay.py --apply` in the HAK repository after
replacing `a_ba_casts.mdl`. The installer compiles only the tiny support clip and
preserves every existing animation byte. Robes inherit it from the common tail;
they do not need regenerated animation families for this addition. Rebuild
`sw_cr_creature.hak` and deploy it together with the server playback changes.
Live client layer inspection verified the native holding-layer conflict and the
Dodge Side cleanup; visual motion approval still requires in-game review.

## Force choreography

Throw Rock uses a leading-hand gather and lift, then a compact forward release
at 1.5 seconds. The opposite hand stays close to the body, and a planted weight
shift carries the motion through the end of the 2.9-second clip. Keep the same native
base pose throughout the active gesture: switching to idle during the wind-up
previously collapsed the stance and snapped the forearm. Its regression checks
foot contact, local grip and arm rotation speed between the authored keys.

All 25 Force entries have individual recipes in `force/choreographies.json`. Directed pushes,
precise lances, inward drains, mind gestures, target wards, and area releases use different
hand paths and timing. Force Lightning reuses the original `a_ba_casts` CUSTOM64 start and
loop at native speed; gameplay restores its three-second native discharge. The tester's
leap sequences use the original CUSTOM65 phases at their existing playback speed.
Native gameplay retains movement for Force Leap and Force Intercept. Throw Lightsaber
uses the master's `Animation.SaberThrow` alias for `ANIMATION_LOOPING_CUSTOM46` (68)
at 2x speed in both gameplay and the tester. This requires the master model's
`custom46start`, `custom46lp`, and `custom46end` in `a_ba_non_combat`; it is not a stock
NWN throw. Its `sw_thro_sabe` name and editable project remain
available as an authoring reference; the generated clip is not selected for playback.

The native throw's bent-knee stance needs a keyed `rootdummy` height: retaining
standing height lifts both feet above the floor. Its editable native source is
`SWLOR_Haks/model_sources/sw_cr_creature/a_ba_non_combat.mdl.ascii`. The correction
changes only the root position tracks in the three CUSTOM46 phases; the original
rotations, throw motion, events, and durations remain intact. When adding the
missing height tracks, compile that source as a candidate, then use
`SWLOR_Haks/tools/UpdateNativeRootTracks.py` with the original compiled model and
the three named phases. It copies only the new position controllers, preserving
the original model's other bytes instead of introducing legacy decompiler rounding
into unrelated motion. Install the result as `sw_cr_creature/a_ba_non_combat.mdl`
before refreshing the authoring reference and robe banks. Changing `sw_thro_sabe`
alone does not change native playback.

Ordinary Force gestures play at their declared activation or impact stage without extending
cast timers. Creeping Terror's field creation uses activation playback; it does not replay
the gesture on each damage pulse. Skeletal poses do not create lightning, stones, shields,
or other visual effects. Test with actual equipment after deploying both body and robe assets.

## Animation tester

Provoke uses NWN's native `FireForgetTaunt` (108) for both ranks and for tester
playback. Native timing follows the character model. Its historical `sw_provoke`
name remains a searchable alias; the old generated sword clip is not selected.
The Bible synchronizer reads explicit native preview declarations from ability
definitions so later refreshes preserve this distinction.


Use `/animations` to open the searchable **Animation Tester**. It is available to everyone
on the Test environment, and to DM/Admin accounts on other environments. Search by readable
name (`covering strike`), identifier (`CoveringStrike`), or installed name (`sw_coverings`).
Choose a skill category on the left to narrow the list, or **All animations** to search across
categories. Counts show installed clips; search works within the selected category. Changing
category resets pagination while keeping the search text. Categories start with the authored
catalog and include the skills declared on abilities, falling back to their associated perk category
for buffs and casts without a declared skill. Shared clips appear in each applicable category.
Clips without a categorized ability binding remain available under **Other**.
The list reads the generated `AuthoredAnimation` catalog automatically and shows 20 matches
per page, so additional installed clips require no separate debug list.
While a DM possesses an NPC, the window opens on the DM's screen and previews on that NPC.

Equip the weapon and shield you want to inspect, stand outside combat, and click **Play**.
The selected clip runs once on your character without damage, costs, or perk effects. Click
**Play** again after the status returns to **Ready** to repeat. Play buttons stay disabled
for the clip duration and a short recovery interval, including when searching, changing
categories, or reopening the window. NWN queues some one-shots instead of interrupting them;
overlapping preview requests can otherwise start late, play too quickly, or appear missing.
This guard prevents overlapping requests from this window, but does not override native
client animation scheduling (for example, an ambient head turn already in progress).
**Stop** and closing the window release only the preview started by
that window, preserving any newer ability animation. `/animtest <name>` remains available
with the same staff/Test permissions. Updated model assets require a client and server restart.

The current animation backlog is in [the animation production plan](ANIMATION-PLAN.md),
with a searchable [CSV](animation-plan.csv). It groups current active perks,
preserves matching Bible image references, and identifies installed clips and shared-motion candidates.

## Authored clips and generation

### Fishing activity

`fishing/` contains the same cast, wait, reel, and idle sequence at six, seven, and eight
seconds. Only the holding interval varies, preserving the activity's random wait time.
Fishing selects the matching `AuthoredAnimation.Fishing6`, `Fishing7`, or `Fishing8` clip.
Movement, combat, death, rod removal, and point exhaustion release only the animation
owned by that attempt. Completion callbacks capture the attempt ID so an old timer cannot
finish a restarted cast. Fish rewards, bait consumption, and catch odds are unchanged.

The editable sources are installed on both humanoid supermodel chains. `/animations`
lists them under **Other**; equip a fishing rod to check the actual attachment in game.
The recipe uses `activity: "Fishing"` and an empty `abilityDefinition`. Activity recipes
must name a real non-invalid `ActivityStatusType`; perk recipes still require a current
ability definition. Generate and install with the same commands below, substituting the
`fishing` folder and each `Fishing6`, `Fishing7`, and `Fishing8` project.

The HTML preview draws a 1.72m rod proxy from the native right-hand attachment, using the
bamboo rod's measured forward extent. It shows the saved skeletal poses, not live client
playback. After installing, compile the banks and regenerate the clothing bridges as below.

### Performance clips

`performance/` holds the Performance skill's motion. The two ability activation clips, `Dance`
(`sw_pf_dance`) and `PlayInstrument` (`sw_pf_play`), are in the active inventory with native-sourced
recipes in `performance/choreographies.json`: native `pause1` and `pausewalkl` with directed hands, so
they end in native idle like every inventory clip. The other 144 clips are activity clips like
Fishing's (`activity: "Performing"`, empty `abilityDefinition`). Fifteen are authored in
`performance/recipe.json`, thirty-seven in `performance/props-recipe.json`; seven SWG loops are imported through `performance/swg-imports.json`;
eighty-five Flanged Jessoon copies of the horn clips are derived by `tools/DeriveJessoonPerformanceMotion.py`.

| Group | Clips (project Id = internal name) | Length |
|---|---|---|
| Routine loops | CantinaShuffle `sw_dn_shufl`, LightFeet `sw_dn_light`, PowerStep `sw_dn_power`, Quickstep `sw_dn_quick`, VigorReel `sw_dn_vigor` | See source table below |
| Dance steps | DanceStepLeft/Up/Down/Right `sw_dn_stepl/u/d/r` | 0.6 s |
| Dance flourishes | DanceSpin `sw_dn_spin`, DanceDip `sw_dn_dip` | 1.5 s |
| Strings | StringsLoop `sw_str_loop` (5.2 s), StringsLow/Mid/High `sw_str_low/mid/high` (0.5 s), StringsFlourish `sw_str_flour` (1.5 s) | |
| Horns | HornLoop `sw_hrn_loop` (5.2 s), HornLow/Mid/High `sw_hrn_low/mid/high` (0.5 s), HornFlourish `sw_hrn_flour` (1.5 s) | |
| Flanged Jessoon | JessoonHumanLoop/Low/Mid/High/Flourish `sw_jhm_*`; the other sets likewise, `sw_j` + body letter + `m`/`f` (HumanFemale `jhf`, Trandoshan `jtm`/`jtf`, MonCalamari `jmm`/`jmf`, Bothan `jbm`/`jbf`, Rodian `jrm`, Wookiee `jwm`/`jwf`, Cathar `jcm`/`jcf`, Ugnaught `jum`/`juf`, Ewok `jem`/`jef`) | As the horn clips |
| Vocals | VocalsLoop `sw_voc_loop` (5.2 s), VocalsLow/Mid/High `sw_voc_low/mid/high` (0.5 s), VocalsFlourish `sw_voc_flour` (1.5 s) | |
| Vocals, low mouth | VocalsLowMouthLoop `sw_vlm_loop` (5.2 s), VocalsLowMouthLow/Mid/High `sw_vlm_low/mid/high` (0.5 s), VocalsLowMouthFlourish `sw_vlm_flour` (1.5 s) | |
| Vocals, mid mouth | VocalsMidMouthLoop `sw_vmm_loop` (5.2 s), VocalsMidMouthLow/High `sw_vmm_low/high` (0.5 s), VocalsMidMouthFlourish `sw_vmm_flour` (1.5 s) | |
| Pipes | PipesLoop `sw_pip_loop` (5.2 s), PipesLow/Mid/High `sw_pip_low/mid/high` (0.5 s), PipesFlourish `sw_pip_flour` (1.5 s) | |
| Pipes, wide hands | PipesWideLoop `sw_pwd_loop` (5.2 s), PipesWideLow/High `sw_pwd_low/high` (0.5 s), PipesWideFlourish `sw_pwd_flour` (1.5 s) | |
| Violin | ViolinLoop `sw_vio_loop` (5.2 s), ViolinLow/Mid/High `sw_vio_low/mid/high` (0.5 s), ViolinFlourish `sw_vio_flour` (1.5 s) | |
| Tambourine | TambourineLoop `sw_tam_loop` (5.2 s), TambourineLow/Mid/High `sw_tam_low/mid/high` (0.5 s), TambourineFlourish `sw_tam_flour` (1.5 s) | |
| Tambourine, wide hands | TambourineWideLoop `sw_twd_loop` (5.2 s), TambourineWideLow/High `sw_twd_low/high` (0.5 s), TambourineWideFlourish `sw_twd_flour` (1.5 s) | |
| Finale | PerformanceBow `sw_pf_bow` | 1.5 s |

`props-recipe.json` owns the microphone, panpipes, violin and tambourine clips; their provenance
is in `props-manifest.json`. Generate that recipe into a temporary directory with the same
`generate` command, then copy its projects into this directory and its manifest to
`props-manifest.json`. Install with Category `Performance` and the internal names above.
`leftGrip` optionally aims a held left-hand prop along a world-space direction, just as `blade`
aims the right-hand prop. Recipes without it retain their native left wrist orientation.
`rightGripAxis` optionally identifies the prop's long axis in item-local coordinates instead
of assuming the sword's +Y axis. The tool accounts for the native `rhand` attachment when
aiming it along `blade`. The violin bow uses its measured diagonal axis; other recipes keep
their prior grip and output bytes.
`rightHandAttachment` optionally supplies a constant unit quaternion on the native `rhand`
hook. The drum and violin bow use this to keep the wrist neutral while aiming the measured
prop frame; it does not rotate the inventory item. `leftElbow` and `rightElbow` optionally set
the bend planes for instrument contact. Omitted controls preserve existing recipes.
`leftPalmFacing`, together with `leftGrip`, aims the tapping palm's native +X normal;
forearm roll carries the twist while the wrist follows the contact angle.
`head` optionally turns the head in degrees (nod forward, yaw, side tilt) on top of its level default.
`leftHeel` and `rightHeel` lift a heel in degrees and pitch the toes down; the recipe moves the ankle
target so the foot pivots on its ball. The motion-level `leftHandFollowsHead` and `rightHandFollowsHead`
carry a hand's targets rigidly with the head, relative to the first pose, so a prop authored at the mouth
stays there while the head nods, turns and sways. Recipes that omit these controls bake unchanged.

`RefinePerformancePropMotion.py` authors the microphone, panpipes and tambourine clips from scratch
(`--output` writes the recipe, `--check` confirms the committed one is current). A performer who moves
only the hands reads as a statue holding a prop, so each family shares one relaxed stance (feet under
the shoulders, hips 2 cm above the combat-ready crouch) and layers weight shift, a knee dip, hip and
chest counter-rotation, head motion and a heel lift under the hands. The singer delivers two phrases
per loop with an elbow-led free hand. The pipes slide under the lips from note to note, rest on each
one and breathe between phrases; their hold keeps the fitted angle at the mouth through a directed grip
frame, with both elbows below the hands. The tambourine is held in front of the chest: the palm draws
back, accelerates in, bounces off the skin and settles, the drum gives under the hit and its jingles
ring on, and two bars of each loop are shaken instead of struck. Tambourine keys run at 60 Hz for the
strikes and shakes; vocals and pipes keep the 20 Hz grid. The three accents of a family differ, and
every clip still starts and ends in its family's hold.
Microphones and violins occupy the left hand; a violin also requires its bow in the right.
Violin play retains the native `torchl` hold on the left arm. Fit its bow against that
composed hold, not the draft's hidden left-arm pose. `RefinePerformancePropMotion.py`
pins the native carry and item models, composes their actual attachment transforms, and
keeps playable bow hair at the string surface near the bridge. Its violin solve keys run
at 60 Hz to preserve contact between short accent keys; this is separate from measured
client video FPS. Check the installed male and female rigs and native front/side motion,
including frog/tip clearance, wrist bend and elbow clearance throughout the stroke.

After installing the five violin projects, run `tools/PublishViolinBowMotion.py`
with the pre-correction asset `--baseline`, a staging `--output` and `--apply`,
then compile `an_a_ba` and `an_a_fa`. This copies only the four bow-arm rotation
tracks into the pinned body banks; dense solve keys must not resample body translations.
Revise the existing robe extensions with `ExtendRobeAnimations.py --revise-rotations`
before fitting other bodies.

`SWLOR_Haks/tools/GenerateViolinBowContact.py` fits the normal E/D/O bodies and
female Human/Droid offsets against their own static torch carry and arm lengths.
Generate its eight `a_vio_*` banks in a staging `--output`, install and compile
those banks, then run `--finalize`. The inheritance is body -> existing rifle bank
-> violin bank -> original ancestor: body roots and rifle clips stay intact.
Run `--update-robes --output <new-output> --apply` to copy only the three right-arm
rotations into the seven affected robe extensions. The shared weapon hook and
garment skeletons stay unchanged. Run `TestViolinBowContact.py` with `NWN_GAME_DATA`
set to the installed KEY/BIF directory, and `ExtendRobeAnimations.py --check` with
`--game-data`, before rebuilding the body and both animation HAKs. Confirm the
compiled native motion on all normal body families and both genders.

Singing clears the microphone's native `torchl` arm layer once at the opening, then suppresses
its refresh on the looping carrier. The mapping is owned by the playback and restored on exit
or equipment changes; other animation callers keep their existing torch behavior.
Panpipes, tambourines and violin bows lift the polearm carry layer at the opening, then stay
on the looping carrier. All clips in each new family return to their common playing hold.
The pipes use an outer-edge grip with the row turned inward by a native item-part Z rotation,
with offsets in `HornFit` checked close up from front, side and angle on every playable body.
The female body holds the pipes at the chin, so every full-height female species raises them three
centimetres; Cathar and droid arms stop short of the mouth (his cheek, her neck, the droid's jaw), and the
short Ugnaught and Ewok bodies hold them beside the mouth, so `HornFit` moves the pipes to the mouth on
those bodies too. Wookiees have their own fit for the wide-hands clips described below. The other male
bodies line up without an offset. Judge the fit in close-ups: a few centimetres below the mouth does not
show in a full-body view.
These middle-part offsets apply only while music
plays and are removed on stop or unequip. Tambourine clips hold the drum in front of the chest
with its face outward and its ribbons down, with free-hand strikes and wrist shakes.

Ugnaughts sing with their own `VocalsLowMouth` clips (`sw_vlm_loop`, `sw_vlm_low`, `sw_vlm_mid`, `sw_vlm_high`,
`sw_vlm_flour`): the same motion with the microphone hand 10 cm lower on the authoring rig. One clip serves
every body and holds the microphone at a Human-height mouth; an Ugnaught's mouth sits lower on its head,
where that hand lands over the eyes, and an item fit cannot move a hand. `PerformanceAnimations.FitToBody`
swaps the clips by appearance when they play, so Ewoks, who share the Ugnaught rig and line up, keep the
ordinary clips. The recipe tool writes the five copies from the ordinary vocals, and they may differ from
them only in the microphone arm. Install them like any other clip, then add them to the robe layers with
`ExtendRobeAnimations.py --baseline <pre-change-sha> --variant sw_voc_loop=sw_vlm_loop ... --output <new-output> --apply`:
each variant copies an owned clip's garment tracks, events and part IDs and takes only the body rotations
that differ, so no robe is regenerated. A clip the extension does not own (the horn clips live in the base bridges)
is copied from the bridge each layer extends, which carries the identical rig, and one clip may give several variants.

Wookiees have three more sets, selected the same way. A female Wookiee's mouth sits between a Human's and an
Ugnaught's, so she sings with `VocalsMidMouth` (`sw_vmm_*`, the hand 5 cm lower). A Wookiee's large hands
overlap at the mouth and push the pipes aside, so both genders play `PipesWide` (`sw_pwd_*`, each hand 5 cm
further out), and `HornFit` then centres the pipes on the mouth for that hold. Their thick forearms cross
over the tambourine and hide its skin, so both genders play `TambourineWide` (`sw_twd_*`, the holding hand
and the striking palm each 14 cm further out), and `HornFit` slides the drum back under the palm. Each set
has a loop, low and high accents and a flourish; there is no middle accent, and `FitToBody` plays the low
accent for it.

`an_a_ba` and `an_a_fa` are full at 128 clips, so the installer puts further clips into the next bank of the
rig with room; the tambourine set went to `ab_a_ba_005` and `ab_a_fa_005`. Two things are needed the first
time an overflow bank takes a clip:

- Its editable source may still carry `orientation 0 0 1 0` on the root node, written by an older compiler.
  The current compiler writes no controller for that zero rotation and then rejects the round trip, so delete
  that one line from the root before compiling. The recompiled root also loses its zero translation;
  `ExtendRobeAnimations.py` treats both as the same skeleton.
- Name the bank when adding the robe variants: `--variant sw_tam_loop=sw_twd_loop ... --body-bank
  sw_cr_creature/ab_a_ba_005.mdl --body-bank sw_cr_creature/ab_a_fa_005.mdl`. The banks of a rig must add
  the clips together, every existing clip must be unchanged, and the bank is then recorded with the others.
- A variant only one body plays can be limited to that body's robe layer with `@` and the layer's body prefix
  (`--variant sw_hrn_loop=sw_jhf_loop@pfh`); the manifest records the limit, and `--check` expects the other layers
  to inherit the body bank's copy.

To publish a revision of these three families, generate the recipe into a staging directory, copy the
fifteen changed projects and the manifest, `install-active` them into `a_ba` and `a_fa`, and compile
`an_a_ba` and `an_a_fa`. Then revise the robe layers from `SWLOR_Haks` with
`ExtendRobeAnimations.py --revise-rotations --baseline <pre-change-sha> --clip <internal-name> ...`:
besides bone rotations it now carries the root dummy's translation, which these clips use for weight
shift and the knee dip. A bone translation is still rejected. Finish with `--check`.

Every dance clip starts and ends in one relaxed dance stance (`readyBlade` in the recipe), and the
strings and horns clips start and end in their playing hold, so loops, steps and flourishes chain
without a seam; the installer's `_in` and `_out` phases blend to and from native idle. Strings hold
a right-hand instrument in the engine's polearm carry grip; the free left hand plays near the
upper soundboard or lower harp strings. The imported string loop evaluates that native carry
layer when fitting hand contact. `NativeCarry` records the four right-arm orientation controllers
from the reference `a_ba.plpause1` at time zero; the client still plays its native carry animation.
Horns hold the instrument at the mouth with the bell forward and down. Both use the item
attachment at `rhand` like the fishing rod, so check them with real instruments equipped.
The horn recipe uses the existing `shield` facing control to set left-forearm roll, even
without a shield equipped. `[-120, 165, 30]` keeps the left hand upright in the note and
flourish holds; the imported saxophone loop inherits that hold. Rotate the forearm along
its elbow-to-wrist axis so the hand follows it without moving the wrist or instrument.
The kloo horn only lines up once the instrument's polearm carry layer is gone. Mapping `plpause1`
to `sw_nohold` stops the layer refreshing but cannot remove one already on the character, which
leaves the horn on the shoulder, so its opening `PlayInstrument` clip plays once on the Dodge Side
carrier to remove it. Later clips stay on the looping carrier.

The Flanged Jessoon (`wmgfs_m_211`, a long Bith saxophone) plays its own copies of the five horn clips.
`tools/DeriveJessoonPerformanceMotion.py` writes them from the horn projects. The male Human set is the reference: the
body motion and the instrument path stay, the right hand slides 6 cm down the body and the left hand closes on the tube
under the flange with the right hand's grip mirrored, so the hands sit 20 cm apart on the straight body instead of
bunched under the mouthpiece. Every body holds the same instrument, so its hands belong at the same places on it, but
the bodies' arms, heads and hands differ too much for one copy. Each distinct body (skeleton, hand part and mouth)
therefore has its own set, seventeen in all: it holds the Jessoon at that body's mouth at the reference's angle to the
head, and puts each visible hand (the centre of the hand mesh, not the hand node, which sits differently in each body's
hand) where the reference hand sits on the instrument, turned the same way. A short arm keeps the right hand as low as it
reaches, in whole centimetres (`--rises` finds it). KelDor and the droids play the Human sets and the female Rodian the
female Bothan's, which they match within a centimetre or two. `PerformanceAnimations.FitToInstrument` picks the set by
appearance and gender, and `tools/SolveJessoonFits.py` solves each body's `HornFit` from the compiled banks, keeping
that species' hands where its set puts them and the mouthpiece where the client-checked horn fits put it. Install the
eighty-five projects like any other clip, then add them to the robe layers in one `--variant` run, each set limited to
its own skeleton's layer (`sw_hrn_loop=sw_jhf_loop@pfh`, and so on, with both `--body-bank` spill banks); robe wearers of
other bodies never play it, so the other layers do not carry it.

The slitherhorn keeps the carry layer: its mouthpiece reaches the lips from that pose, and sits at
the chest without it. It is fitted in item-local coordinates from close male and female
client views. The lower stem, grips and bell keep their original coordinates (vertices at or
below original Y=0.04). The editable model is
`SWLOR_Haks/sw_item_source/wmgfs_m_221.mdl.ascii`; copy it to
`SWLOR_Haks/sw_weapon/wmgfs_m_221.mdl`, then compile with
`python -B SWLOR_Haks/tools/CompileModels.py --model wmgfs_m_221 --apply`.

`HornFit` moves the held horn per body, because one playing clip serves very different heads and
shoulders. It adds a separate middle-part Z offset to the slitherhorn on normal Human bodies:
0.035 m for males and -0.028 m for females, including their robe variants. Each horn's other
fits are profiles by appearance and gender, measured against the playing pose and applied only
while music plays, so a carried horn is not tilted. Most kloo horn fits are a Y rotation at the
grip, which keeps it in the right hand; Cathar males also slide it up the shaft and tip it back,
since their arms hold it far out in front of the head. In item-local space +Z runs down the kloo
horn's shaft and a negative Y rotation tips its mouth end forward; the slitherhorn keeps its carry
layer, so the same offsets move it the other way (+Z takes its mouth end toward the face). Judge a
fit from the side as well as the front: a horn
held out in front of the face looks right head-on. Equipment and appearance refreshes rebase
against the saved fit delta, preserving cosmetic transforms and removing only this offset on
unequip. The saved delta belongs to the item's UUID, so a native `CopyItem` with copied locals and
reset transforms starts unfitted.

The SWG loops retain their original duration and speed. The first and last 0.25 seconds blend to
the shared stance, without extending or retiming the clip. Locomotion is folded into `rootdummy`
and its net drift is removed, so it does not move the game object. Instrument tracks are mirrored
and calibrated to the existing playing holds; the left hand stays on the strings or horn, and
the horn's mouth contact is fitted from the existing horn accents. Native carry layers remain unchanged.

| SWLOR clip | SWG performance | Source animation | Length |
|---|---|---|---|
| Cantina Shuffle | Basic 2 | `all_b_dnc_goofy_base_loop.ans` | 6.0 s |
| Light Feet | Popular 2 | `all_f_dnc_f_gogo_loop.ans` | 6.8 s |
| Power Step | Poplock 2 | `all_m_dnc_m_poplock_base_loop.ans` | 8.2 s |
| Quickstep | Footloose 2 | `all_m_dnc_m_african_base_loop.ans` | 155/30 s |
| Vigor Reel | Jazzy 2 | `all_b_dnc_tatooine_jazz_loop.ans` | 202/30 s |
| Strings Loop | Guitar | `all_b_dnc_musician_guitar_loop.ans` | 5.2 s |
| Horn Loop | Saxophone | `all_b_dnc_musician_sax_loop.ans` | 5.2 s |

The original dance names come from SWG's [performance table](https://github.com/SWG-Source/dsrc/blob/master/sku.0/sys.shared/compiled/game/datatables/performance/performance.tab)
and [logical animation table](https://github.com/SWG-Source/clientdata_OLD/blob/e345de3e1f963be3b70f99add04e14e660122ead/appearance/lat/all_m.lat).
The importer reads CKAT 0001 and KFAT 0003 tracks and the common `all_b.skt` skeleton. Source file
and skeleton hashes are mandatory; supply the provided `appearance.zip`, or a directory with the
same `appearance/` resources. Source archives stay outside the repository.

Generate the authored activity clips with the Fishing command, import the SWG loops, and install the whole group with
`install-active` so each clip keeps its assigned internal name. The batch file only needs `Id`,
`InternalName`, `Category` (`Performance`), `Type` and `Description`, and stays in the ignored
`artifacts/animations/` folder:

```powershell
python -m pip install -r tools/requirements-swg-animation.txt
dotnet tools/SWLOR.AnimationDrafts/bin/Debug/net10.0/SWLOR.AnimationDrafts.dll generate SWLOR_Haks/sw_cr_creature/a_ba.mdl design/animations/performance/recipe.json design/animations/performance --overwrite
python -B tools/ImportSwgPerformanceAnimations.py --source "C:/path/to/appearance.zip" --overwrite
dotnet tools/SWLOR.AnimationDrafts/bin/Debug/net10.0/SWLOR.AnimationDrafts.dll install-active . artifacts/animations/performance-batch.json a_ba a_fa
python -B tools/ImportSwgPerformanceAnimations.py --source "C:/path/to/appearance.zip" --finalize-installed --overwrite
python -B SWLOR_Haks/tools/CompileModels.py --since HEAD --apply
python -B SWLOR_Haks/tools/GenerateRobeRgbModels.py --game-data "C:/path/to/Neverwinter Nights/data" --apply
python -B SWLOR_Haks/tools/PruneRobeAnimationBridges.py --apply
```

Finalization verifies float32 installation values, ignoring quaternion noise below 1e-12, before
refreshing portable provenance hashes. Use the normal versioned robe rebuild for these clips; retained bridge
families are immutable. The cue and flourish lengths remain 0.6/0.5/1.5 seconds.

A recipe pose may add `rootYaw` (degrees): the root and every hand, foot and blade target turn together
about the vertical axis through the root, so `DanceSpin` is authored unturned and rotated by one field.
Poses without it generate byte-identical projects. `DanceSpin` pivots on the left foot, which sits
under the root, and turns a full revolution.

### Crafting and gathering work clips

The crafting revamp adds fifteen activity clips for the playable species on the normal phenotype. They install into
the same `a_ba` and `a_fa` chains as every other clip, have no ability definition, and appear in `/animations` under
**Other**. The lookups that choose them are in `WorkAnimation` (`SWLOR.Game.Server/Service/AnimationService/`).

| Group (folder) | Id | Internal name | Seconds | Plays |
|---|---|---|---:|---|
| `crafting-stations/` | `ForgeWork` | `sw_forgework` | 3.40 | Smithery: loop for the whole Plasma Forge session and quick craft |
| | `Circuitry` | `sw_circuitry` | 2.90 | Engineering: loop for the Circuit and quick craft |
| | `Fabricate` | `sw_fabricate` | 3.60 | Fabrication: loop for the Fabricator and quick craft |
| | `Cooking` | `sw_cooking` | 3.20 | Cooking (Agriculture): loop for the Kitchen and quick craft |
| | `Compound` | `sw_compound` | 3.30 | Espionage: loop for the Reaction and quick craft |
| `gathering/` | `Survey` | `sw_survey` | 3.00 | Prospecting Survey |
| | `Strike` | `sw_strike` | 1.90 | Prospecting Strike |
| | `HvyStrike` | `sw_hvystrike` | 2.70 | Prospecting Heavy Strike |
| | `Extract` | `sw_extract` | 2.80 | Prospecting Extract |
| | `Search` | `sw_search` | 3.00 | Search: Search a spot (and Sift) |
| | `Dig` | `sw_dig` | 3.20 | Search: Dig Deeper |
| `fishing/` | `Reel` | `sw_reel` | 3.05 | Line: Reel |
| | `GiveLine` | `sw_giveline` | 2.40 | Line: Give Line |
| | `HoldRod` | `sw_holdrod` | 3.50 | Line: Hold |
| | `LandFish` | `sw_landfish` | 3.40 | Line: the action that lands the fish |

Station clips are closed loops (`"loop": true` in the recipe: the last pose equals the first, with no idle blend). The
station session starts the clip with a ten-minute duration, so the engine repeats it natively, and the end of the station
work stops it; a rifle or cannon holder keeps the native pose because their hold layer plays through a one-shot carrier
(`NamedAnimation.CanLoop`). Every other clip is a one-shot that blends out of and back into the native idle, like the
fishing cast. Set Hook has no clip.

Recipes name `"activity": "Crafting"`, `"Gathering"` or `"Fishing"`. `Fishing` is an `ActivityStatusType`; the other two
are not busy states, so the generator accepts them from `PreviewWriter.WorkActivities`. Author, install and compile
exactly like the fishing clips:

```powershell
dotnet tools/SWLOR.AnimationDrafts/bin/Debug/net10.0/SWLOR.AnimationDrafts.dll generate SWLOR_Haks/sw_cr_creature/a_ba.mdl design/animations/gathering/recipe.json design/animations/gathering --overwrite
dotnet tools/SWLOR.AnimationDrafts/bin/Debug/net10.0/SWLOR.AnimationDrafts.dll install . design/animations/gathering/Strike.swlanim a_ba a_fa
# from SWLOR_Haks:
python -B tools/CompileModels.py --since HEAD --apply
python -B tools/TestInheritedBoneProportions.py
```

`design/animations/verification/crafting-revamp/` holds the robe bridge audit notes and scripts. The offline renders of the installed banks
(male and female rigs, key beats of every clip) are generated, not committed, and are regenerated from the installed banks. They are not NWN client evidence: the live-client check, with real equipment, is outstanding
until the Closeout joint pass. The robe bridges (`sw_anim_m`, `sw_anim_f`) were regenerated with the workflow in
[Clothing animation bridges](#clothing-animation-bridges) (HAK PR #584), so every shared robe family owns all 15 clips and
the garment attachment joints follow them. `robe-bridges.md` in the same folder records the coverage audit
(`robe_bridge_audit.py`) and the skeleton contact sheets (`render_robe_sheet.py`); both run from `SWLOR_Haks`. Regenerate
the bridges again whenever a clip in the a_ba or a_fa chain changes, and deploy the male and female bridge HAKs together.

### Library layout

```text
design/animations/
  README.md                    Workflow and library conventions
  registry.json                Installed names, targets, and canonical ProjectPath values
  ANIMATION-PLAN.md             Readable production backlog
  animation-plan.csv            Searchable production backlog
  active-abilities.json         Active actions and exact feat bindings
  animation-names.json          Stable internal names reserved for animators
  active-manifest.json          Generated motion provenance and source hashes
  <skill-category>/            Editable sources for each skill group
  vibroblade/
    *.swlanim                  One editable source per animation
    recipe.json                Repeatable pose-authoring controls
    manifest.json              Bible references and generated-source hashes
```

Add future skill groups beside `vibroblade`; use lowercase folder names with hyphens and
keep each animation in one owning group even when several perks use it. Shared motions can
live in `shared/`. A categorized project named to match its animation is reused on
first installation. Projects saved elsewhere are copied into `uncategorized/`.
Subsequent installations reuse the registry's `ProjectPath`. To reorganize an installed source,
move its file and update that path together. Legacy registries retain existing flat sources
until explicitly reorganized. Keep generated previews, GIFs, render data, and scratch drafts
in the ignored `artifacts/animations/` directory.


The seven current Vibroblade perk references on the Bible's **Animations** tab have editable sources in
`design/animations/vibroblade/`. Keep these `.swlanim` files long term: they preserve
the rig and editable poses used to export the installed MDLs. The game reads MDLs from the HAKs.
The recipe records procedural pose controls; the manifest records Bible references and hashes.
Neither replaces hand-edited projects. There is one canonical project per animation.

The seven `.swlanim` files are editable authoring projects. These drafts use the native
male humanoid `a_ba` rig and remain editable through the CLI workflow. One-shot moves start and finish in
the native standing pose. Shield Wall keeps a guard loop for its channel, with a separate exit
that returns to the target model's neutral pose.
All seven are installed into the `a_ba` and `a_fa` humanoid supermodel chains in `sw_cr_creature`.
The registry points to these same editable sources; installation does not keep a second copy. The images establish the main
pose; wind-up, recovery, and durations are authored interpretations for review. The shield
barriers, hit effects, blood, targets, and gameplay outcomes pictured in the references are
not part of the skeletal clips. Covering Strike uses a planted guarded thrust, Riot Blade a
compact descending cut, Rending Strike a rising diagonal, and Savage Cleave a broad waist-height
sweep with a low recovery. These motions return to their starting position; actual character
travel requires separate gameplay support.

After rebuilding C# and deploying the updated creature and clothing HAKs to the server and client, use the existing
Shield Bash, Shield Wall, Covering Strike, Invincible, Riot Blade, Rending Strike, and Savage Cleave
perks. Every rank references its generated `AuthoredAnimation` clip. Shield Bash and Riot Blade
replace native melee swings while readied and restore them after consumption/cancellation;
they do not enqueue another animation at impact. Other clips play once at activation, or loop
for a longer cast/channel. Damage, costs, cooldowns, and movement rules are unchanged.

`/animtest ShieldBash` previews a clip on your character; `/animtest` lists all names. This debug
command is available to DM/Admin accounts and everyone on a test server. Hacking Blade and Carve
are outdated spreadsheet entries with no current matching abilities, so they are excluded
from the recipe, installed models, registry, and preview list. Perk recipe entries must identify an
existing `IAbilityListDefinition`; generation rejects stale entries instead of inventing perks.

To update an installed draft from the command line, run this against an
isolated checkout with the complete HAK source chain available:

```powershell
dotnet build tools/SWLOR.AnimationDrafts/SWLOR.AnimationDrafts.csproj -p:RunPostBuildEvent=Never
dotnet tools/SWLOR.AnimationDrafts/bin/Debug/net10.0/SWLOR.AnimationDrafts.dll install . design/animations/vibroblade/ShieldBash.swlanim a_ba a_fa
```

The command uses the shared animation installation transaction, then the HAK and C# builds
must be deployed again. Review both the parent repository and HAK submodule changes.
If backup cleanup fails after installation, the command lists the retained `.bak` files.
Review those files before removing them manually; failed installs also report retained backups
with their recovery details.

`manifest.json` records each Bible row, image link, interpretation, key poses, and validation
hash. `design/animations/vibroblade/recipe.json` preserves the authored pose controls so Codex
can make repeatable changes such as a stronger lunge or a faster cut. It does not call an
external AI service. Back up manual edits before regenerating the originals.

Regenerate with a local copy of the HAK source model (substitute your actual path):

```powershell
dotnet build tools/SWLOR.AnimationDrafts/SWLOR.AnimationDrafts.csproj -p:RunPostBuildEvent=Never
dotnet tools/SWLOR.AnimationDrafts/bin/Debug/net10.0/SWLOR.AnimationDrafts.dll generate C:/Projects/SWLOR_NWN/SWLOR_Haks/sw_cr_creature/a_ba.mdl design/animations/vibroblade/recipe.json design/animations/vibroblade --overwrite
```

The generator checks joint reach, foot clearance, a matching start/end pose, project loading,
and native MDL exchange before writing outputs. It does not write a browser preview into the
source library. Generate a preview from the saved projects without rebaking or changing them:

```powershell
dotnet tools/SWLOR.AnimationDrafts/bin/Debug/net10.0/SWLOR.AnimationDrafts.dll preview design/animations/vibroblade artifacts/animations/vibroblade/preview.html --overwrite
```

Open that HTML file in a browser to select a motion, slow playback, orbit the mannequin,
and jump to its main poses. Its accessory proxies use NWN's attachment points; verify final
equipment and motion in NWN. `AnimationDraftAssetTests` also checks planted
feet during interpolation and correspondence with the Bible references. Recipe vectors use
native metres (`+Y` forward, `+Z` up); `chest`, `hips`, and `shield` use degrees in the order
forward lean, yaw, side bend. Each beat overrides the corresponding ready pose, and the
generator solves limb positions at 20 frames per second with smooth timing between beats.
Mark contact and passing beats with `"through": true` to carry velocity through them. The
generator uses shape-preserving cubic interpolation, with zero velocity at unmarked beats
and direction changes; targets never overshoot. The four sword attacks use this to continue
through contact while separating wind-up, strike, and recovery.
Native shield meshes face `-X` with their top along `+Y`. NWN attaches shields to the
`lforearm` dummy beneath `lforearm_g`; weapons attach to `lhand` / `rhand`, which have
offsets from the `lhand_g` / `rhand_g` body pivots. See the
[native attachment node reference](https://nwn.wiki/spaces/NWN1/pages/38176272/Model+Special+Nodes).
Rotating a hand to aim a shield makes the preview misleading and twists the wrist in game.
The generator instead braces the forearm across the guard and rolls it about the elbow-to-wrist
axis, retaining the native socket offsets and a neutral left wrist. This applies to all seven
moves, since a shield may remain equipped during a sword attack. To inspect
actual equipment rather than the HTML mannequin's stand-ins, export posed triangles with:

```powershell
dotnet tools/SWLOR.AnimationDrafts/bin/Debug/net10.0/SWLOR.AnimationDrafts.dll render-data SWLOR_Haks/sw_cr_creature/a_ba.mdl design/animations/vibroblade artifacts/animations/animation-poses.json --frames --shield SWLOR_Haks/sw_weapon/ashlw_113.mdl --sword SWLOR_Haks/sw_weapon/wswls_t_122.mdl
```

Add `--overlay SWLOR_Haks/sw_cr_creature/an_a_ba.mdl --registry design/animations/registry.json`
to sample installed clips against the target model's skeleton and animation scale. The renderer
follows the overlay's supermodel chain, so a manifest may span several rebalanced banks; each
clip's `PoseSource` identifies the bank that supplied it. Overlays in configured HAK source
directories resolve parents through those layers. Standalone exports resolve sibling MDLs,
including exports inside the repository's `artifacts/` directory. The aggregate bank input
limit is checked before each parent is allocated or read.
For female validation use `a_fa.mdl` and `an_a_fa.mdl`. These are offline renders of game assets;
they do not verify the live client's playback, model cache, equipment choice, or transitions.

## Clothing animation bridges

All MDLs published in the HAK folders must be compiled. After installing or updating banks,
run the native compiler from `SWLOR_Haks` before regenerating clothing:

```powershell
python -B tools/CompileModels.py --since origin/feature/combat-upgrade --apply
```

Use the actual changed bank resrefs when the library grows. Compilation audits every output
and retains editable bank text in `model_sources/<hak-folder>/<bank>.mdl.ascii`, outside the
packaged HAK folders. Commit these companions with the compiled MDLs. They retain all existing
animation blocks and hashes of both source text and compiled bytes so subsequent editor/CLI
installs can update compiled banks without discarding other clips. Missing or mismatched pairs
are rejected. The `.swlanim` files remain the canonical pose projects; these bank sources are
the reproducible inputs for the compiled model resources. Recompile after each installation.

### Rebalance growing banks before installing updated clips

Banks are limited to 128 clips and 24 MiB of editable MDL text. Older, larger banks can be
split without resampling any animation. Run one rig at a time from the game repository;
each command verifies source hashes and commits its chain atomically under the existing
128 MiB transaction budgets. Registrations and internal animation names stay unchanged.

```powershell
dotnet run --no-build --project tools/SWLOR.AnimationDrafts -- rebalance-banks . a_ba
```

Compile the changed and newly created male banks from `SWLOR_Haks` using `CompileModels.py`
as above, then run the female transaction and compile its outputs:

```powershell
dotnet run --no-build --project tools/SWLOR.AnimationDrafts -- rebalance-banks . a_fa
```

Compile between rigs because the female chain inherits male banks. Only after compilation,
install the updated clips and compile again. Rebalancing
preserves complete main/start/end animation groups and the original native supermodel chain.
If one animation group alone exceeds the bank limit, the command rejects it without writing.

If a whole-rig rebalance exceeds its input budget, select one existing owned bank with
`--bank an_a_fa` (substitute the exact bank resref) and compile before selecting the next.
The transaction still validates and protects the complete compiled chain and registration;
only the selected bank's editable companion is loaded. This lets large libraries split
banks incrementally without raising memory limits or dropping concurrent-edit checks.

For an update that would outgrow an already packed bank, add `--clips-per-bank 64` to make
more room before reinstalling. The default remains 128. A limit of `1` is a diagnostic
option for small libraries; it still obeys the 32-model chain limit and will usually be
rejected for large libraries. Neither option changes any motion keys or raises byte limits.

Keep bank animation blocks sorted by name; the installer now sorts the complete bank before
compilation. Offline pose sampling alone does not validate native animation lookup or equipment
overlays. Fishing rods use the standard wield setting in `baseitems.2da`: the polearm setting
adds a shoulder-rest overlay that masks the right arm during the fishing clip. Validate fishing
with the rod equipped after replacing the HAKs, restarting the server, and reopening the client.

RGB robe phenotypes also have generated animation bridges for their separate garment joints.
The generator shares one body track set per native body base. Garment joints share a
track only when their original name, parent, and complete animation
controllers match. Different robe rigs retain separate joints in that shared
supermodel; their wearable models bind to the appropriate joints. This removes
repeated body animation data without flattening robes onto a single garment rig.
Each wearer retains its own local defaults and authored skin bindings; an
inherited animation overrides channels by native part ID. Different bind
positions therefore do not require duplicate copies of identical motion.
Native compilation rebuilds the part IDs. Resource names and phenotype
assignments of wearers stay stable.

The initial shared conversion reduced the compiled robe animation banks from
2,146,927,180 bytes (64 families, 175 banks) to 939,143,268 bytes (14 shared rigs,
69 banks), saving 56.26%. The largest bank is 14,679,932 bytes. Validation covered
all 1,596 wearers, 84,770 body-pose samples, and 485,210 garment-clip comparisons
against the previous compiled rigs. These figures cover the animation banks;
robe meshes, textures, and other HAK resources are additional.

Sharing lowers the total compiled payload across robe styles. The first wearer
of a body type can inherit more garment tracks than its former individual
family, while other styles can reuse that rig. Check entry/loading time with a
single wearer and with mixed robe styles on the actual client before deployment;
compiled byte counts and offline pose checks do not measure runtime memory or
loading performance.
Publish generated robe updates in the same HAK PR as the humanoid animation banks that
caused them, as a separate commit after the body banks, and point the parent game's submodule
at the complete body-and-robe result. Deploy the body and robe HAKs together.
After changing animations inherited from a body rig, regenerate those bridges from the HAK
repository before packaging; otherwise a robe can continue using its older movement tracks:

```powershell
python -B tools/AlignRobeAnimations.py --game-data "<NWN installation>/data" --apply
python -B tools/GenerateRobeRgbModels.py --game-data "<NWN installation>/data" --apply
python -B tools/PruneRobeAnimationBridges.py --apply
git add -A -- sw_anim_m sw_anim_f sw_pt_root sw_pt_robe sw_2da tools/RobeRgbModels.json
python -B tools/PruneRobeAnimationBridges.py
python -B tools/GenerateRobeRgbModels.py --check --game-data "<NWN installation>/data"
```

The alignment pass updates ordinary clothing overrides to the body's current
clip timing and standard skeleton motion, retaining independent cloth helpers.
It validates the compiled corrections and updates affected descendants' native
part IDs without re-exporting unchanged binary meshes or bindings. RGB roots
bind each garment wearer joint beneath the matching body bone with no tracks,
so emotes, latched channels and canceled casts cannot separate the robe from
its wearer (see `SWLOR.Game.Server/Readmes/TintMapRendering.md`).

For a packaging or sharing conversion that must preserve all installed movement,
add `--verify-existing-motion` to generation. This additionally compares each
existing wearer's local garment binds and all inherited garment animation keys
against the new compiled rigs before installing anything. Do not use this flag
when deliberately editing motion; the normal source, skin, and body audits still
apply to those changes. The staging `sharing.json` and `report.json` record the
family counts and validation results.

For a correction to an existing clip, add `--update-animation sw_berse_stn` to
generation (substitute the exact internal name; repeat the option for multiple clips).
This keeps the shared rig resource names and bank layout instead of allocating another
full family. Before allowing reuse, it compares compiled models with just those named
clips removed: the skeleton, part IDs, binds, every other animation and its events must
remain byte-identical. An ambiguous prior family or any unrelated difference fails
before installation. Structural changes still require the normal versioned workflow.

For new clips with an unchanged rig, `ExtendRobeAnimations.py` can add a thin layer ahead
of the installed banks. Generate a candidate stage with `GenerateRobeRgbModels.py`
**without `--apply`**, then pass that stage, the pinned pre-change asset revision,
and each new internal clip name to the extension tool. It includes `_in` and `_out`.
The tool requires an identical compiled skeleton and native part IDs, verifies every
existing body clip, and copies only the selected additions. Existing robe banks stay
byte-identical. Each playable normal-body wearer's only change is its fixed-width
parent name; no phenotypes, meshes, materials, dyes or tables are regenerated.

```powershell
python -B tools/ExtendRobeAnimations.py --candidate-stage <stage> --baseline <pre-change-sha> --game-data <game-data> --clip sw_voc_loop --output <new-output> --apply
python -B tools/ExtendRobeAnimations.py --check --game-data <game-data>
python -B tools/GenerateRobeRgbModels.py --check --game-data <game-data>
```

Repeat `--clip` for every addition. The baseline must match the current robe manifest.
The manifest records the extension's baseline, clip list, old and new parents, wearer
coverage and pose checks. `--check` revalidates the installed layers against those Git
blobs, including the unchanged parent banks and every byte outside the wearer parent
name. Package `sw_anim_m`, `sw_anim_f` and `sw_pt_root` with the changed body bank HAK.

For a correction to clips already in an extension that changes only bone rotations and the root
dummy's translation, use
`--revise-rotations --baseline <pre-correction-sha> --clip <internal-name> --output <new-output> --apply`
with `--game-data`. It requires identical body nodes, channel layouts, other tracks, clip
headers and rig data. Selected tracks may gain solve samples. The old layer's values
must match the pinned body bank, and every unselected native component stays byte-identical.
All extension body poses are checked again before installation. Then rerun `--check`.

Run these commands from `SWLOR_Haks`. The staging step includes newly allocated bridges,
pruned deletions, wearable models, tables, and the generated catalog. Package and deploy
`sw_anim_m.hak`, `sw_anim_f.hak`, `sw_pt_root.hak`, `sw_pt_robe.hak`, and `sw_2da.hak`
together with the HAK containing the changed animation overlays (usually `sw_cr_creature.hak`).
Keep the male and female bridge packages separate so each archive stays below 2 GiB.
Each individual resource must also be smaller than NWSync's 15 MiB limit. The robe
generator now partitions compiled animation bridges into banks below 14 MiB. The
original bridge name remains the entry point; `_b01`, `_b02`, and later banks
inherit the rest of its clips before reaching its original supermodel. Every bank
retains the full skeleton and native part IDs. Animation names, durations, events,
and controller bytes are preserved, and joining the banks must reproduce the
original compiled bridge byte for byte. Never raise NWSync's size limit to publish
an oversized bridge.

To repair an existing validated robe catalog without regenerating its poses or
wearable models, run from `SWLOR_Haks`:

```powershell
python -B tools/RepackRobeAnimationBanks.py --apply --stage output/nwsync-banks
python -B tools/GenerateRobeRgbModels.py --check
python -B tools/CheckNwsyncResources.py
```

The repair validates all owned inputs, stages the complete bank set, checks exact
binary reconstruction and native decompilation, and then installs it with a
recoverable journal and the manifest last. An interrupted installation is rolled
back on the next invocation after reserved-path checks and before other validation. Reusing the
staging directory reuses checks only when the original model, validator, compiler,
and staged output hashes still match. It does not change wearable roots, phenotype
tables, ability references, or authoring projects. Commit the new bank files and
`tools/RobeRgbModels.json` together with the changed bridge heads. Rebuild and
publish both `sw_anim_m.hak` and `sw_anim_f.hak`; NWSync needs the complete updated
chains. This partitions transfer resources without reducing the total animation
data needed by a wearer. This repair can recertify only the two packaging scripts;
changed generation, pose, skin, or animation inputs require a full regeneration.

Choose a staging directory inside `output`, such as `output/nwsync-banks`.
`output/nwsync-bank-install` and its `.lock` path are reserved for installation
and recovery; neither those paths nor their descendants may be used for staging.

`BuildHaks.cmd` runs the resource-size audit before building. Other packaging paths
must run `CheckNwsyncResources.py` too; it checks every configured HAK resource,
including files outside the generated animation catalog.

Both build configurations and the module's HAK list must include `sw_anim_m` and `sw_anim_f`.
Install the matching package versions on the server and client, then restart both.
The generator audits body poses, weapon attachments, garment bindings, and source/output hashes.
The cleanup keeps every bridge referenced by a current or retired body model, including transitive
parents across all configured HAK layers. It removes only verified, unreachable generated files;
historical resref assignments remain reserved. Run it from a checkout containing all tracked models.
