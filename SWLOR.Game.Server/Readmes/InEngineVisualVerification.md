# In-engine visual verification

The shared procedure for NWN client evidence. Read it before verifying any change.

**Every change with an in-game effect needs evidence from the actual NWN:EE client before handoff, unless the user explicitly says otherwise.** A change with no in-game surface is the only exception (see the last route below). Show the screenshots to the user and describe the validation in the pull request. Static previews, coordinate audits, builds, and tests supplement this evidence; they never replace it. Pick the route by what produces the change:

- **Offline launcher** (most of this guide): anything the module and haks render without the C# server, such as placements, models, textures, equipment, VFX, and areas. Inspect every changed placement and the relevant appearances or states.
- **Live server** ("Server behavior" below): anything the C# server produces, such as combat, abilities, NUI windows, conversations, chat commands, migrations, and economy behavior.
- A change with no in-game surface (toolset app, CLI, docs, agent rules) has nothing to capture; say so in the handoff.

Sections: Hard rules Â· Run the launcher Â· Build a faithful fixture Â· Capture Â· Equipment and garment captures Â· Server behavior Â· Client traps Â· Public access Â· Evidence and cleanup

## Hard rules

1. **Use only the established procedures**: the repository launcher, `python tools/VerifyNwnVisuals.py` (backed by `tools/nwn_visual_check/`), for offline captures, and the containerized client in "Server behavior" for live checks. Never launch the Windows `nwmain.exe` directly, write your own launcher or AppContainer/desktop code, or copy helpers from another repository. If a procedure fails, report the error and mark the affected items unverified. There is no visible fallback.
2. **No focus or real input.** Never call `SetForegroundWindow` or `SetCursorPos`, send real mouse or keyboard events, switch desktops, or show the client window. Script camera and movement in the fixture's NWScript probe.
3. **An automated NWN client is never audible, on Windows or Linux.** Both launchers zero all four volume channels in the isolated profile and disable splash and intro movies, which play audio even at zero volume. The containerized client also runs on null audio drivers with no host sound device; never mount `/dev/snd` or a PulseAudio or PipeWire socket into it. Never start `nwmain-linux` directly on the host, where it plays through the user's speakers. To check a sound, record it to a file inside the container. Never change the user's `settings.tml`, system mixer, or audio devices. If sound is heard, stop the owned run and fix its launcher or profile.
4. **Own only your process.** Record the launcher's client PID and confirm it exits on success or failure. Never terminate `nwmain.exe` by name; another agent or the user may be running a client.
5. **Keep generated files outside the repository.** Fixture sources, HAK copies, evidence, and reports go in a task-owned temp directory such as `C:\Temp\review\`. Keep the evidence after cleanup and leave `git status` clean.

## Run the launcher

Prerequisites: Windows 10+, Python 3.12+, an installed NWN:EE client, and Pillow (`python -m pip install -r tools/nwn_visual_check/requirements.txt`). The client is found in the usual Steam/GOG locations; otherwise set `NWN_CLIENT` or pass `--client <path>\bin\win32\nwmain.exe`. GFF/ERF/script tools are found in `tools/SWLOR.CLI`, `SWLOR_Haks`, then PATH, or passed with `--tools`. Every Windows firewall profile must be enabled; the launcher checks this without changing it. `python -B tools/VerifyNwnVisuals.py --help` lists the options.

```powershell
python tools/VerifyNwnVisuals.py `
  --module C:\Temp\review\visual_review.mod `
  --hak-dir C:\Temp\review\hak --tlk C:\Temp\review\sw_tlk.tlk `
  --output C:\Temp\review-evidence `
  --capture "VISUAL_CLOSE_READY=close" --capture "VISUAL_OVERVIEW_READY=overview" `
  --complete-marker VISUAL_REVIEW_COMPLETE --timeout 120
```

- `--output` must be a new directory for every run, including recaptures. `--timeout` is 1 to 600 seconds.
- `--sources <dir>` replaces `--module` and builds a flat fixture directory (`module.ifo.json`, ARE/GIT/GFF JSON, NSS, binary resources): JSON through `nwn_gff`, NSS compiled against the client with `--no-ovr`, packed with `nwn_erf`. Point it only at fixture resources, never the production module. `nwn_visual_check.module.pack_hak(source, output, tools)` packs current source HAK folders.
- Keep tileset `.set` files CRLF (the HAK repository's `*.set text eol=crlf` rule), including files read straight from Git objects. LF-only SET files overrun the native loader's stack buffer (`0xc0000409`) before the module starts; the module and HAK builders reject them before packing.
- Each `--capture` marker must match a complete `WriteTimestampedLogEntry` payload and triggers a fresh 1280x720 native screenshot. Markers and labels must be unique. Two pending uncaptured markers, a blank frame, an early exit, a missing marker, or a timeout fails the run.
- The output directory receives native PNGs, `client.log`, `isolation.json`, and `manifest.json` (input and capture hashes, PID, completion and cleanup status). The manifest proves capture and isolation, not visual correctness.
- The launcher copies inputs into a fresh key-free profile on an unused port, stops the owned process, and removes the profile when the run ends. If cleanup fails, it records the leftovers under `%LOCALAPPDATA%/SWLOR/NwnVisualChecks/cleanup` and recovers them on the next run (or via `offline_client.retry_retained_processes()`). Never delete AppContainer profiles or ACLs by hand; report unresolved cleanup errors.
- `--anisotropic-filtering 1|2|4|8|16` writes the client's Anisotropic Filtering option into the managed profile on every run (default 1, off). Players report artifacts that only show with it on, so recapture such reports at the setting they use.
- The CLI has no other profile overrides, Player-DM login, or arbitrary window messages. Report DM-only UI and keyholing customization as unverified instead of editing the managed profile or building another launcher.
- Launcher self-tests: set `SWLOR_NATIVE_ISOLATION_TESTS=1`, run `python -B -m unittest discover -s tools/tests -p test_nwn_visual_check.py -v`, then clear the variable.

If copying an engine log fails, the cleanup journal retains the owned profile's
diagnostics and `.preserve-engine-log` marker while removing staged inputs. If
both the log copy and marker creation fail, the journal records the preservation
intent and the staged inputs remain. Retry the managed cleanup until the marker
exists; that retry creates the marker and retains the diagnostics while removing
staged inputs. Confirm the recorded owned client has exited before copying the
original `logs/nwengineLog*.txt` files into the evidence directory. Only after
the final log copy succeeds, clear the marker in the recorded owned profile and
retry cleanup to remove the remaining profile and its journal record.

## Build a faithful fixture

1. Record the source commit, changed subjects, area resrefs, tags, authored XYZ and facing, and SHA-256 hashes of the inspected source files.
2. Make a flat fixture folder with `module.ifo.json`, the affected area's real `Module/are` and `Module/git` resources (plus GIC when needed), required blueprints, and the probe `.nss`. Keep the area geometry and all placed objects, and the subject's authored position, facing, appearance, and equipment. An empty test room cannot validate world placement.
3. Build or copy the HAKs named by `Module/ifo/module.ifo.json`, with the matching custom TLK, from current assets. An installed HAK may predate the change.
4. Without NWNX, an offline fixture may disable server event scripts and conversation dispatch in the temporary copies; document it. Never alter collision or move scenery to make a placement look valid. Behavior that needs the server needs a server check as well.
5. Hook the temporary module's OnClientEnter (or equivalent) to the probe; C# does not run offline, so an unhooked probe emits no markers. Keep instrumentation out of production content.

Read source JSON in its actual encoding (the module IFO uses a legacy encoding), and never rewrite production JSON through a serializer to build a fixture.

## Capture

- Set each camera after the area load settles and wait for a fresh render before emitting its marker. Timings such as camera at 4 s, marker at 7 s, overview at 10 s, marker at 13 s are examples, not proof: inspect images for loading screens, stale frames, wrong angles, and occlusion, and recapture failures.
- For equipment studies, use `AttachCamera` on the subject instead of placing an invisible player at the same coordinates. Creature collision can displace either one and invalidate the framing. Keep that player within unobstructed sight of the subject and log `GetObjectSeen`: an attached camera can show an unseen creature translucently. Log the runtime gender, phenotype, body parts, equipped native base items and appearance parts with the capture; synchronized byte and extended blueprint fields are still required.
- Emit each marker as the entire payload (`WriteTimestampedLogEntry("VISUAL_CLOSE_READY")`), hold the view a few seconds, and never emit two markers back-to-back. End with `VISUAL_REVIEW_COMPLETE` after the final view is held. Use the same strings in the launcher arguments.
- Log the subject's `GetPosition` and `GetFacing` at capture and compare them with the authored data. The engine moves creatures off blocked coordinates; an adjusted spawn does not verify the requested one. Correct the source and recapture.
- Capture at least a clear close view and a contextual overview for each moved NPC or object. Keep the native PNGs; contact sheets may resize copies but must link the originals. Do not edit away clipping or obstacles.

## Creature animation batches

- **Look at the model before the motion.** A new or replaced creature model is first compared with its reference part by part, from still frames at full size (`CreatureModels.md`). Clean animation does not make a wrong model right.
- Watch each creature walk, run, attack, fall, and recover at normal speed in the client previews. Check a full stride and the transitions between actions for sliding, snapping, and misplaced limbs.
- Review forward and backward knockdowns from ground level and from the opposite side. Follow the fall through impact, the held pose, and the first push off the ground. Check where the chest, hips, and supporting limbs meet the terrain. For a snake or worm, follow the underside along the body.
- Exercise the ordinary knockdown effect, death, and recovery in the client as well as previewing the named animations. Compare the last frame of each transition with the pose the engine holds next. Preserve previously approved actions when fixing a specific state.
- **Feet stay on the ground.** List every new or changed creature model in `SWLOR_Haks/tools/CreatureGroundContact.json` and run `python tools/CheckCreatureGroundContact.py` in the haks checkout before filming. It poses the compiled model through its standing, reaction and attack clips and fails when every foot is off the ground at once, a planted foot slides, or the body sinks. An idle that bobs on all its feet, a strike that hops or drifts, and a planted foot that slides all read as floating. Planted feet are not enough, so the check also fails a pose that pops out of the motion for one frame (`flash`) and a whole-body move that is out and back within four frames (`burst`): both read as a glitch however well the feet hold. An idle or ready loop also fails when the front feet or the rear feet are all in the air while the other end stands (`lift`): a rear-up in an idle reads as the front of the creature floating. The client does not blend into a strike, so an attack clip whose first or last pose is away from the ready loops (`cut`) makes the creature snap into a crouch or a rear-up on one frame and snap back on another; every attack clip must start and end in the ready stance. The combat steps (`ccwalk*`) are measured as well and must stay on the ground and close to the ready stance. A creature with model type F in `appearance.2da` is measured on the humanoid clips it plays. Skin that rests on the ground without being a foot (a tail tip, a belly) is named under `dragging`, a creature without feet gives the reason under `no_feet`, and a clip that cannot meet a limit needs an `allow` entry with its measured value and the reason. Store the hashes with `--record` after the final compile and pick-bounds pass (`SWLOR_Haks/README.md` Creature ground contact).
- **Judge the recording frame by frame at full size.** Film each creature standing idle for several seconds as well as fighting. Frame the scene so the whole idle creature, feet included, is inside the picture and clear of the client's bottom bar, and measure that in an idle frame of every recording: a recording that clips the creature cannot show a bobbing idle. Confirm each recording shows the model it is named for: a model no creature blueprint uses (a player beast's look) needs a test blueprint with its appearance row, or the scene films another model. Cut frames at the recorded resolution around every idle stretch and every strike; never judge from a shrunken contact sheet. Against a fixed line, the feet and the body's lowest edge must not move during an idle stretch, and the planted feet must stay where they were through a strike. Then judge the motion itself: a weapon must be raised and cut through the target, a bite or claw must reach it, and the body must not snap between poses. A weapon swing is carried by the shoulder and elbow: the hand travels up, over and down through the target with the blade held at a steady angle to the forearm, and the downswing takes four frames or more. A blade that spins about a hand that stays at the hip is a wrist twirl, not a strike. A beast strikes with what it has (horns, jaws, a stomp) and keeps its legs under it: front legs that fling above the head, or a body that is reared within a few frames, read as a glitch however well the hind feet hold. Step through every recorded frame of at least one whole attack: a rear-up, lunge, flailing leg or pose pop that lasts two frames hides between frames cut every quarter second, and a strike that looks like a stomp at 1/15 s can be a leg thrown over the head at 1/30 s. Look at the whole idle stretch and the whole fight, not only the strike: lay every frame of the window over one fixed ground line, long enough for the idle clip to loop, and look at the frame before the strike starts and the frame after it ends for a one-frame change of pose. Widen the crop until the whole creature is in it; a large creature that overlaps its target is cut in half by a crop that stops at the target. Call a creature checked only after looking at those frames. Take the idle and fight windows of each recording from its real timestamps, never from the scene's nominal times: the first frame's wall-clock time is the `start:` epoch that ffmpeg prints for its screen-capture input in `<label>.ffmpeg.log`, and the spawn and attack-order times are in the driver log. Do not use the `started_utc` the launcher stores, which is written before the capture runs: under load the recorder starts seconds late and an "idle" window then shows the fight. Film the fight at the distance players see. A creature ordered to attack walks in and stops 1.5 m from its target, but one that already stands inside its attack range (2 to 4 m out for most rows) attacks from where it stands and its strike lands in thin air. Spawn it 6 m or more away, order the attack at once, and film the idle afterwards with a fresh creature spawned beside the target, so both the fight and the idle creature sit near the middle of the picture. A large creature (`CREPERSPACE` 2.5 or more) that walks in on an immobilised NPC target shoves the target along and lurches after it every round, which is the scene's fault, not the model's: spawn it `CREPERSPACE` + 0.9 m from the target so it attacks without walking, and confirm in the driver log that its position does not change during the fight.
- Play the delivered 60 fps files before handoff and verify their source cadence. For a preview assembled from individually rendered client poses, verify the source animation time of each pose and identify the recording method. Keep the review links and approval count tied to the model revision shown.

## Equipment and garment captures

Use `GarmentModelRules.md` for the required coverage and acceptance criteria.
The capture must establish the actual rendered subject and state:

- Assert expected gender, base/render phenotype, equipped base item and appearance
  parts at every marker, with position/facing. Wait for equipment/model loading and
  retry the fixture setup if necessary. Missing armor, a wrong part or a stale pose
  invalidates that frame even when the launcher succeeded; exclude and recapture it.
- Name sides anatomically, relative to the wearer. Prove an ambiguous orbit with
  asymmetric equipment (for example left thigh 14/right thigh 1, then swap them).
  In the verified top-down fixture at subject facing 90, `SetCameraFacing` 270 is
  front, 180 is RIGHT, 0 is LEFT and 90 is rear. Recheck after changing facing or
  camera mode; a filename saying "left" does not prove the visible side.
- Initialize the fixture clock before scheduling delayed probes. `SetTime` after
  scheduling can advance multiple capture markers together. Clear/settle action
  queues and equip before starting the measured pose; resolve player pose labels
  to actual API constants and inherited clips instead of inventing a missing ID.
- Record pose start, elapsed capture time and resolved clip duration. Sample the
  observed contact interval and nearby phases in regression tests. A fixed delay
  or requested run is not proof of a stride or a matched animation phase: inspect
  the native image, recapture idle/pre-stride frames, and label phase differences
  honestly in before/after motion sheets.
- Use the real rendering path for the claim. A manual generated-body/alias fixture
  can check bone binding while omitting the server's hide masks or dye projection;
  robe/skin overlap there is not proof of a good combined outfit. Full server-driven
  projection and dye behavior require the live route below.

Keep raw failed/earlier captures and a correction map if an old label was wrong.
Link each contact-sheet crop to its native original. Reuse earlier evidence only
when the inspected model, material, animation and relevant projection dependencies
remain unchanged; a new Git commit alone neither invalidates nor validates it.

## Server behavior

The offline launcher cannot run C#, so server behavior needs a private server with a client connected to it. `python tools/NwnLiveClient.py` (backed by `tools/nwn_live_client/`) runs both in Docker; use only this tool for live checks. Engine tests (`EngineTesting.md`) supplement this; they are not client evidence.

Prerequisites: Docker Desktop (with the WSL2 backend and an NVIDIA GPU for the default renderer; otherwise see **Renderer** below), Python 3.12+, a Release build from your worktree (`dotnet build SWLOR.Game.Server\SWLOR.Game.Server.csproj -c Release -p:RunPostBuildEvent=Never`, or `--dotnet <dir>`), the Steam NWN:EE install (it ships `bin/linux-x86/nwmain-linux`; otherwise `--client-install`), the repacked module and deployed haks and TLK (default: the main checkout's `debugserver/`, or `--module`, `--hak-dir`, `--tlk-dir`), your `cdkey.ini`, and your 8-character public CD key from a server log "Joined as Player" line (`--public-cdkey` or `SWLOR_LIVE_PUBLIC_CDKEY`; keep it out of commits and pull requests). `--help` on each command lists the options.

```powershell
python tools/NwnLiveClient.py up --name my-check --character <test character>.bic --play
python tools/NwnLiveClient.py capture <run dir> in-area
python tools/NwnLiveClient.py record <run dir> instrument-loop --seconds 30 --fps 60
python tools/NwnLiveClient.py ui <run dir> click 742 591   # also rightclick, doubleclick, drag, move, key, type
python tools/NwnLiveClient.py ui <run dir> scroll up 8     # camera zoom; up/down, 1..20 wheel steps
python tools/NwnLiveClient.py console <run dir> status      # one nwserver console line
python tools/NwnLiveClient.py down <run dir>
```

- **Server:** its own Compose project, `swlor-live-<label>`, with no published host ports (the client reaches the server on the project's network, so stacks never collide), a tmpfs Redis, `NWN_PUBLICSERVER=0`, blank passwords, webhooks and tokens, the repository `swlor.env` as the base, your build, the module, and the TLK copied into the run directory (`state.json` records their hashes and the commit stamped into the server build), and read-only module, hak, and TLK mounts. The haks stay shared; `down` fails if the hak folder changed during the run. A sleeping container named `<project>-reservation` (running, so `docker container prune` leaves it alone) claims the project name on the Docker daemon until `down`, and the run directory must not exist yet; the tool creates it owner-only. Pass environment-gated test-driver switches with `--server-env KEY=VALUE`; driver code stays uncommitted.
- **Development stack only, never production:** the master server is blocked so other sessions' CD-key use cannot lock you out (`[masterserver.key-authentication] mode = "if-reachable"` from `SWLOR.Game.Server/Docker/settings.tml`, plus `extra_hosts` mapping `nwmaster2.beamdog.net`, `nwn.beamdog.net`, and `api.nwn.beamdog.net` to `127.0.0.1`), and NWSync is blank.
- **Character:** `--character` copies the `.bic` into `servervault/<public key>/` (`NWN_SERVERVAULT=1`) and seeds its Player record with pending initialization, so the server runs normal first-login setup on that copy. The `.bic` needs an object UUID; `--no-seed` skips the seed.
- **Client:** the Linux client in its own container on a private Xvfb display, with all volumes at zero, movies off, a 1280x720 window at UI scale 1.0, HAK and TLK aliases pointing at the mounted haks, chat-window logging, and a copied `cdkey.ini`. `ui` input (xdotool) never reaches the user's desktop. Character select can take several minutes to appear while the client loads the haks; `--play`, or `play <run dir>`, clicks Play at (742,591) every 20 seconds until SWLOR's Connection log shows the character entering (the server log's "Joined as" line is written at connection, before character select), then waits until no area transition has started for `--settle` seconds (default 45) and SWLOR's loading-screen frame is gone from the client screen. Still inspect every capture.
- **DM checks:** `--dm-avatar <dmvault .bic>` instead of `--character` launches `-dmc +connect <server> +password <per-run password>`, with `NWN_DMPASSWORD` set and `SWLOR_SUPER_ADMIN_CD_KEY` set to your public key so DM authorization accepts you. Play stays disabled until an avatar is selected, so `play` clicks the first list row before each Play click.
- **Test conditions:** live areas spawn hostiles. Clear creatures from the test areas and wait until the character is out of combat before acting; log combat state with each step. The server's automated restart at 10:00 UTC boots everyone; do not span it.
- **Lifetime and teardown:** the server and client stop themselves after `--max-minutes` (default 120), and a failed `up` tears itself down unless `--keep-on-failure`. `down` boots the character through the server console first (a killed client holds its CD key until the server's `net.udp.window.timeout`, which this stack raises from 60 seconds to 5 minutes on both server and client so a client stalled loading haks on a busy machine is not dropped), stops the client, runs `docker compose -p <project> down --volumes --remove-orphans` on its own project only, deletes the copied key, profile, and server home, and writes `evidence/cleanup.json`. It exits non-zero if any container, volume, network, key, or character copy remains.
- **Evidence:** `<run dir>/evidence` (default run directory `%TEMP%\swlor-live\<project>`) keeps the captures, `captures.jsonl`, `ui-actions.log`, client and server logs, the containers' stdout (NWNX logs there), and `cleanup.json`. If the stack cannot start or a capture is incomplete, report the affected items as unverified with the error.
- **Video:** `record` captures only the private NWN window, silently, for 1 to 120 seconds. It writes H.264 MP4, an FFprobe report, the encoder log, and a hashed `videos.jsonl` entry. The default is 60 fps; 15 and 30 are also supported. Inspect playback and encoder statistics: a file's frame rate alone does not establish the game's render rate. Do not interpolate frames to disguise low game performance.
  Raw acquisition timestamps and image checksums are retained in `*.frames.md5` before lossy encoding and output frame duplication. The manifest reports acquisition cadence and identical source images separately from encoded FPS; a static pose can legitimately repeat. Verify the native FPS counter while the subject moves, raw acquisition gaps, and decoded subject motion before describing a recording as 60 fps.
- **Renderer:** the client renders on the WSL2 GPU through D3D12 by default (`--gpu-renderer wsl-d3d12`), behind the same private Xvfb display and isolated input; only the WSL driver and library directories are additionally mounted, read-only. Before starting the server, `up` runs the client image once to confirm hardware D3D12 in `evidence/renderer.txt`, and it stops with an error when Docker cannot mount `/usr/lib/wsl`, has no GPU to give the container, or the check lands on llvmpipe or Microsoft's Basic Render Driver. It never falls back on its own. Docker Desktop shares only NVIDIA GPUs with containers, so machines without one (AMD or Intel graphics, the Hyper-V backend, native Linux, macOS, cloud sessions) need the software renderer: pass `--gpu-renderer software`, or set `SWLOR_LIVE_RENDERER=software` in that machine's environment once so every `up` uses it (Windows: `setx SWLOR_LIVE_RENDERER software`, then open a new shell). The option overrides the variable, and `up` logs which renderer it chose and from where. Mesa llvmpipe on four worker threads reaches about 2 fps, enough for screenshots and UI checks but not for animation, motion, or frame-rate evidence. Report the renderer from `renderer.txt` with any recording.
- **Motion cadence:** `up --show-render-stats` exposes NWN's own FPS counter. All focus states use a 120 fps cap.
  `--motion-capture` reduces post-processing and disables shadows in the owned profile, retaining HDR bloom and final compositing. It preserves models and animation timing but is intended for motion checks, not lighting or material approval. When the user prioritizes cadence over resolution, `--window-size 960x600`, `800x600`, or `640x480` starts a smaller native window at UI scale 1.0; the default remains 1280x720. At 640x480, the minimum UI scale clips parts of the interface, so use it only for motion checks. Record and report the native size without upscaling. These options do not guarantee a renderer rate; measured source repeats still invalidate a sustained 60 fps claim. Never resize a running client, modify the user's profile, or stop another session's client to improve capture performance.

## Client traps

- Offline `+TestNewModule` runs need no CD key. Never copy the user's credentials into an offline profile.
- `-dmc` ignores `+TestNewModule` and plays the intro movies; do not add it to offline runs.
- Do not resize the client window; a DPI-unaware resize at 150% scaling produced black captures.
- Do not capture during area loads or transitions or in a tight loop; both have frozen the client.
- Offline captures do not establish server or NUI behavior.

## Public access

A good-looking placement can still be unreachable. For each moved NPC, start on a known public route outside the surrounding enclosure and walk normally to interaction distance (about 1.5 m), adding approaches when walls, doors, or scenery make access ambiguous. Record the start coordinates and final `GetDistanceBetween`. Never teleport beside the NPC or through walls for the tested approach; any collision bypass used to place the camera must end before walking. State separately whether doors, faction travel, and live conversation dispatch were tested. (This caught an NPC reachable only from inside an enclosed strip.)

## Evidence and cleanup

- Save a manifest mapping each subject to source hashes, authored and observed transforms, screenshot filenames and hashes, camera settings, approach results, client PID, isolation metadata, and completion status. Keep earlier captures and logs when recapturing.
- Inspect every final image: identity, orientation, ground contact, clearance from furniture and walls, and the surrounding route. Evidence is valid only for unchanged source and assets; recapture after any later visual change.
- Give the user a labelled image for every changed placement, links to the original captures, and explicit limitations. Show the images or open the report; do not merely say screenshots were taken.
- In the pull request, describe method, coverage, approach results, limitations, and artifact location, marked as local (reviewers cannot open local paths).
- Repack the production module after final corrections, extract its GIT resources, and verify final placements against the inspected plan. Report packing and live deployment separately.
- If the client cannot run or a capture is incomplete, report the affected items as unverified with the concrete blocker. Never substitute an illustration, toolset view, or another subject's screenshot.
