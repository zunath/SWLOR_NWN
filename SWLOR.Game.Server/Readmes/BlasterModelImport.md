# Importing and creating pistol blaster models

Use the repository [blaster skill](../../skills/swlor-blaster-models/SKILL.md)
for agent-assisted work. Commit only the finished model, compressed texture maps, material
definition and inventory icon for each weapon. Keep GR2/DDS inputs, Blender
scenes, per-model builders, manifests and review artifacts in ignored local
staging such as `.tmp/blaster/`. The normal game/HAK build uses the committed game
resources directly; it must not require those authoring files. Delete each
intermediate once used and empty the staging folder after the finished resources
are committed (see [AgentEnvironment.md](AgentEnvironment.md), "Disk hygiene").
Crafting stations and other placeables follow the same generation workflow with their own fit, walkmesh and
appearance steps: see [Placeables](#placeables-crafting-stations-with-trellis2).

## Slots and existing replacements

Modern pistol appearances use item class **WBwSh**. Logical pistol base item **11** and
the production native-sling base item **61** share these resources. Modern
production pistols use **61**, as enforced by `PistolBaseItemCompatibility`; native item 11
hardcodes the bow attachment and suppresses the off-hand weapon. Use the current
production blueprint and item types when building client fixtures. Recognized
legacy resrefs instead use `BaseItem.LegacyPistol` (**514**), as returned by
`PistolBaseItemCompatibility.GetCanonicalBaseItem`; preserve that canonical type
in legacy fixtures so their attachment and animation behavior is retained.
Native middle slots encode
`model * 10 + color`; the toolset shows `model-color`; the in-game appearance
catalog encodes `color * 100 + model`.

| Model | Native middle | Toolset | In-game editor | Texture |
|---|---:|---|---|---|
| Imported blaster_high41_a01 | 44 | 4-4 | Part #404 | blstr_h41 |
| Original Vesper-9 | 201 | 20-1 | Part #120 | blstr_vsp9 |

These are examples, not a complete free-slot inventory. Inspect the current HAK
resources, catalog and open asset PRs before selecting a slot. Choose another modern pistol for a new
design unless asked to revise one of them. Replacing a shared slot also changes
persisted items using it. Basic Pistol already uses middle 201. Preserve the
blueprint's base item and stats when selecting a different model. In temporary
fixtures, update both `ModelPart*` and `xModelPart*`: the extended fields take
precedence over the byte fields.

A middle slot uses `wbwsh_m_NNN.mdl` and `iwbwsh_m_NNN.dds` in
`SWLOR_Haks/sw_weapon/`. Register its catalog ID in
`PistolAppearanceDefinition.MiddleParts` if missing. Thus native 44 requires 404.
The example weapons use empty top/bottom parts 11. Texture resrefs must be unique,
meaningful and fit NWN's 16-character limit, including map suffixes.

## Generate local weapon sources with TRELLIS.2

`tools/GenerateWeaponModels.py` runs the retained
`tools/workflows/trellis2_weapon.json` image-to-GLB workflow against an already
running local ComfyUI instance. It uses Python's standard library, requires no
Xenomech checkout, and does not call Meshy or paid APIs. It does not install,
restart, or stop ComfyUI. The default endpoint is `http://127.0.0.1:8000`;
`--url` accepts another loopback HTTP endpoint. External API nodes are rejected.

Use a compatible ComfyUI build with the TRELLIS.2 and mesh processing nodes;
preflight checks their current input names, links and model choices. The tested
runtime reports ComfyUI 0.38.0 and includes these nodes in its core installation.
Its configured model search paths must contain:

- `diffusion_models/trellis_2_int8_convrot.safetensors`
- `vae/trellis_2_shape_vae_bf16.safetensors`
- `vae/trellis_2_texture_vae_bf16.safetensors`
- `clip_vision/dino_v3_L_naf_fp32.safetensors`
- `background_removal/birefnet.safetensors`

Create concept images and a schema-1 manifest outside Git, for example in a
new temporary directory. Paths in `image` are relative to the manifest, or
absolute. Explicitly Git-ignored staging is also accepted. Do not commit input
images, per-weapon manifests, prompt journals, GLBs or generated reports.

```json
{
  "schema_version": 1,
  "assets": [
    {
      "id": "spear_field",
      "image": "concepts/spear_field.png",
      "seed": 123,
      "shape_resolution": 512,
      "texture_size": 1024,
      "target_faces": 6000
    }
  ]
}
```

Shape resolution accepts 512 or 1024; 512 bypasses the shape upsampling stage.
Texture size independently accepts 512 or 1024. Seed is required; default shape,
texture and target-face budgets are 512, 1024 and 6000. Face count is a decimator
target, not a guarantee about the final mesh. Choose budgets from the weapon's
silhouette and source quality, then inspect the result before fitting.

```powershell
python -B tools/GenerateWeaponModels.py "$env:TEMP/weapon-sources/manifest.json" `
  --output "$env:TEMP/weapon-sources/generated" --preflight
# After the read-only preflight succeeds:
python -B tools/GenerateWeaponModels.py "$env:TEMP/weapon-sources/manifest.json" `
  --output "$env:TEMP/weapon-sources/generated" --timeout 1800
```

The runner holds one local GPU-owner lock, waits for an empty ComfyUI queue,
and finishes one owned prompt before submitting the next. It never clears the
queue or interrupts someone else's job. Each asset has a persisted deadline,
including queue wait. A rerun renews an expired deadline only while the job is
still `prepared` (never submitted); once submission has started, restarting
cannot extend it. The prompt and unique recovery token are journaled before
submission. Repeat the identical command to collect a
known job or reconcile a lost response against queue/history. If that cannot
identify exactly one job, the runner stops; inspect its journals and ComfyUI
history before deciding what happened. Do not delete the journal or blindly
resubmit. An expired running job remains owned by its recorded prompt ID and
can be collected once complete. A failed job stops the batch.

Each asset folder contains `source.glb`, unchanged embedded PBR image bytes,
`generation.json` with hashes/material bindings/channel metadata, and local
prompt/submission/history records. Base color uses sRGB; packed metallic/roughness
uses linear B/G channels. The workflow bakes an actual OpenGL tangent normal map
from the high-poly remesh into the decimated mesh's UVs and includes it in GLB
`normalTexture`; it does not invent normal detail from color. Preserve those UVs,
material subsets and authored normals during subsequent export. The workflow
version and required live node schemas are checked before any submission.

Generated sources still require geometry/material inspection, uniform fitting to
the native hand and slot, DDS conversion, compilation, matching inventory artwork,
and actual NWN screenshots. Generation or preflight success does not establish
usable topology, correct grip, orientation or native rendering. Use the GLB
adapter below, then complete native verification. Focused runner tests use no GPU:

```powershell
python -B -m unittest discover -s tools/tests -p test_generate_weapon_models.py
```

### Import Meshy weapon and shield sources

Local TRELLIS.2 remains the default generation path. Meshy is opt-in. Before
submitting paid Meshy generation, remeshing, retexturing or other credit-consuming
jobs, obtain the project owner's approval for the work and its credit budget.
Stay within that approved scope and budget. An available balance or API key does
not authorize spending, and approval for one batch does not authorize unrelated
future work.

The Meshy import tools below only convert already-downloaded local GLBs. They do
not submit Meshy API jobs, spend credits or add a paid fallback to local generation.

Keep paid generation jobs, budget journals, reference images and downloaded GLBs
in private staging. Review the source silhouette and PBR maps before fitting.
`tools/MeshyWeaponExport.py --mode prepare` accepts the same explicit uniform-fit
manifest as the GLB adapter. It snapshots each source, applies the reviewed fit,
and emits a native-coordinate GLB with explicit tangents and a new `fit.json`.
It rejects nonuniform source transforms, modifiers and missing UVs.

Meshy can intentionally produce open, double-sided surfaces. The explicit
`double_sided_policy: "duplicate_backfaces"` preserves them by adding reversed
faces with negated normals and tangent frames. It requires
`normal_basis_policy: "authored_tangent_seams"`. This policy restores the
source's corner normals before ASCII export, then restores authored normal,
tangent and sign seams after compilation by splitting welded vertices. Native
positions, UVs, face winding and draw indices are validated; shaded seams are
never averaged. The older `authored_tangents` policy keeps its stricter immutable
native-normal behavior. Client qualification is required for either policy.

The seam-restoration helper also compacts its static rigid RAW buffers. It drops
unreferenced compiler buffers and vertices, shares identical blocks, and merges
only vertices whose complete position/UV/normal/tangent/sign bytes match. Every
surviving shaded corner is checked byte for byte. `NativeTangentSeams.compact_model`
can apply the same pass to an existing compatible model; animated, skinned,
emitter and unsupported draw layouts are rejected without writing the file.
This reduces storage without changing the rendered triangles or silhouette.

For composite items, run `tools/MeshyWeaponParts.py` on the prepared manifest.
Declare `parts` using measured native Y cuts; `clip_ranges: [[lower, upper], ...]`
supports paired staff/twinblade roles, with `null` for an unbounded end. Supply
`joint_envelopes` entries with `y`, `center_xz`, `radii_xz` and `depth`, measured
from the existing native connectors, plus the complete assembly's
`part_icon_bounds`. The authoring step closes the new cuts, adds inward-extending
joint sleeves, and preserves the source surface UVs and corner frames. Its
output selects complete authored `source_nodes` for each part and shares maps
across roles. Node selectors cannot overlap or be combined with clipping.
Each envelope must stay within the part's own cut section (or, where the surfaces stop
short of the cut, their end section); the tool rejects a wider or off-axis one. A sleeve
outside the part reads as a metal bar: the fitted vibroblades sat 20 mm off the stock axis,
and their stock-centred 48 x 72 mm sleeves stuck out of every part, as did most fitted
greatsword, knife, polearm and twinblade sleeves, until
`tools/FitBladeJointInterfaces.py` removed them from the compiled parts.
Every top, middle and bottom must meet on the stock axis (X = Z = 0), where the stock parts
and the hand sit, so any combination lines up. Fit the source so the core of its grip (the
shaft for a polearm) is on that axis, not its blade or guard. The first fitted vibroblades
and greatswords sat 20 mm off in X and some knife, polearm and vibroblade sources up to
47 mm off in Z, so mixed parts met off-centre at every joint (November 2026 reports).
`tools/AlignWeaponPartJoints.py` moves each source, as one rigid piece, onto the axis (it
groups parts into sources by shared cuts and textures), and
`tools/tests/test_align_weapon_part_joints.py` audits every shipped source.
Keep a guard inside its family's middle band (greatsword Y 0.111 to 0.17, vibroblade 0.085
to 0.135, knife 0.075 to 0.098, the twinblade end bands). Most fitted greatsword guards and
several vibroblade, knife and twinblade guards are taller, so the stock cuts left guard
slices on tops and bottoms that showed as plates, horns and hooks under any other middle.
`AlignWeaponPartJoints.py` `GUARD_PIECES` lists each such part and the height its guard
reaches (one per joint for a twinblade end); the tool gives those pieces back to each middle
that shares the part's cut and has a source mesh in the same texture (or drops them where
that middle was never shipped), shrinks the middle's cap to the surfaces that still end at
the joint, and closes a top or bottom that now stops short with a collar (up to 60 mm) of
its own end outline. Run it on
every new fitted import and add any guard that crosses a cut. The flat cut caps
close each cut; four vibroblade bottoms that stop 3.5 mm short keep a collar of their own
grip end. Quarterstaffs are left as they are: a few of their sleeves stick out 1-5 mm, too
little to see, and the staff widening left some caps partly open behind them. Add a new family's measured joint planes to `FAMILIES` (or `PAIRED` for
staff-style roles), which build both `JOINTS` and the model name filter. `tools/tests/test_fit_blade_joint_interfaces.py` audits every shipped part.
Keep each part's own cross-section all the way to its cut. Never taper a source
surface down to the connector envelope near a joint: two such parts meet tip to
tip and the staff pinches at every boundary (the October 2026 staffs did this
over 25 mm). `tools/RepairStaffJointTransitions.py` widens such quarterstaff
bands in compiled parts, and `tools/tests/test_repair_staff_joint_transitions.py`
audits every shipped quarterstaff part for a pinched joint.
Shields keep one complete model and use the preparation output directly; retain
their measured grip, clearance and impact dummies.

Preparation and part authoring both require Blender's Python (`bpy`). For example,
with `$blender` set to the Blender executable and fresh staging output folders:

```powershell
& $blender -b --factory-startup --python-exit-code 1 `
  --python tools/MeshyWeaponExport.py -- --mode prepare `
  --manifest "$env:TEMP/weapon-sources/manifest.json" `
  --output "$env:TEMP/weapon-sources/prepared"

& $blender -b --factory-startup --python-exit-code 1 `
  --python tools/MeshyWeaponParts.py -- `
  --manifest "$env:TEMP/weapon-sources/prepared/fit.json" `
  --output "$env:TEMP/weapon-sources/parts"
```

Both entrypoints accept an optional `--repo` path. Part authoring preserves
manifest-level settings, including `empty_parts` and explicit
`composite_assemblies`. Explicit assemblies take precedence over generated
assemblies for their base item, including assemblies using partial hilt sources.

Run `MeshyWeaponExport.py --mode export` inside Blender on the resulting
`fit.json`, then `--mode package` with ordinary Python and the pinned compiler
and Crunch arguments described below. All stage outputs must be empty folders
outside the repository. Review renders, compiled resource validation, mixed
assemblies, actual hand/arm fit and native inventory selection before copying
finished resources into the HAK.

This path accepts static rigid models only. Animated projectile MDLs require a
separate animation-preserving rebuild: retain their native root, mesh names,
emitters and controller tracks, then compare those fields after compilation.
Do not replace a projectile with the static held-item export or bypass the
static seam patcher's animation/emitter rejection.

### Generate closed shield surfaces

Use `tools/workflows/trellis2_shield.json` for thin shield sources. It adds a
Blender 4.0 surface reconstruction stage before UVs and material baking; the
default weapon workflow remains available for other weapon families.

Snapshot `tools/TrellisShieldSurface.py` and `tools/trellis2_shield_nodes/` into
task-owned staging with the same relative layout. Link that snapshot's node
package into the task-owned ComfyUI `custom_nodes` directory, then start that
service with `SWLOR_BLENDER` set to the installed Blender 4.0 executable and
`SWLOR_SHIELD_CACHE` set to an absolute task-owned cache directory. Do not alter
or restart a shared service. Keep the helper snapshot unchanged while jobs run.
The ordinary generation runner, manifests, ownership lock and recovery journals
also apply to this workflow:

```powershell
python -B tools/GenerateWeaponModels.py "$env:TEMP/shield-sources/manifest.json" `
  --workflow tools/workflows/trellis2_shield.json `
  --output "$env:TEMP/shield-sources/generated" --preflight
```

After preflight succeeds, repeat with `--timeout 1800` instead of `--preflight`.
The continuous UDF high surface is voxel reconstructed, then collapsed to the
manifest's `target_faces` budget. This shield stage rejects an oversized result
when collapse returns more triangles than that limit. The
workflow unwraps that low surface and
establishes its normals before baking the original material field and high
surface detail onto that same mesh. Positive-Z float normals are validated
before UNORM8 rounding. The helper rejects textured inputs rather than
discarding authored materials or UVs. Preflight validates the Blender executable and cache settings before submitting
work. Cache keys include the Blender executable hash/build and helper hash;
ComfyUI history records those identities. Incomplete NPZ/report pairs from an
interrupted publication are rebuilt, while changed complete entries are rejected.
Payloads are flushed and their renames persisted before completion; both high
and low surfaces receive component-aware zero-volume checks. Export still
requires strict closed-surface validation.

The default voxel size is `.003` in source coordinates. A source that fails
closure needs inspection; any changed voxel size requires a separate workflow,
fresh output and new journals. Preserve the failed history. Direct raw decode
can retain perforated sheets even after closure, so inspect the front, rim,
back and rear grip before accepting any reconstructed source. Topology tests do
not establish visual quality or native hand fit.

Run the focused repair checks inside Blender 4.0:

```powershell
& 'C:/Program Files/Blender Foundation/Blender 4.0/blender.exe' `
  -b --factory-startup --python-exit-code 1 `
  --python tools/tests/test_trellis_shield_surface.py
```

### Inspect, fit and package a generated GLB

`tools/TrellisWeaponExport.py` runs `inspect` and `export` inside Blender 4.0;
`package` uses ordinary Python with NumPy, NWN Crunch EE and the installed NWN:EE
compiler. Every output directory must be empty and outside the repository.
The adapter reads `baseitems.2da` from the initialized HAK submodule; pass `--repo`
when the intended checkout differs from the tool's own checkout.

Create a separate local fit manifest. Inspection requires only `schema_version`,
and each asset's `asset`, `source`, `sha256` and `base_item`. Export additionally
requires the measured transform, native resource names, texture budget, attachment
review and icon canvas shown below. These values illustrate the schema, not an
approved fit or a free appearance slot; replace them from the inspected source
and audited consumers. `sha256` binds the complete self-contained GLB.

```json
{
  "schema_version": 1,
  "assets": [{
    "asset": "spear_field", "source": "generated/spear_field/source.glb",
    "sha256": "<source-sha256>", "base_item": 58,
    "model": "wplss_t_081", "texture": "spear_field", "texture_size": 1024,
    "scale": 1.0, "orientation": [[1,0,0],[0,1,0],[0,0,1]],
    "source_grip": [0,0,0], "target_grip": [0,0,0], "icon_size": [32,128],
    "parts": [
      {"model":"wplss_b_011", "clip_max_y":-0.1},
      {"model":"wplss_m_013", "clip_min_y":-0.1, "clip_max_y":0.1},
      {"model":"wplss_t_081", "clip_min_y":0.1}
    ],
    "attachment": {
      "review_notes": "Replace with measured hand, blade/edge and shared-slot findings",
      "axis_pairs": [
        {"source": [0,1,0], "target": [0,1,0]},
        {"source": [1,0,0], "target": [1,0,0]}
      ]
    }
  }]
}
```

```powershell
$blender = 'C:/Program Files/Blender Foundation/Blender 4.0/blender.exe'
& $blender -b --factory-startup --python-exit-code 1 `
  --python tools/TrellisWeaponExport.py -- --mode inspect `
  --manifest "$env:TEMP/weapon-sources/fit.json" --output "$env:TEMP/weapon-sources/inspect"
# After inspecting axes/materials and replacing the illustrative fit values:
& $blender -b --factory-startup --python-exit-code 1 `
  --python tools/TrellisWeaponExport.py -- --mode export `
  --manifest "$env:TEMP/weapon-sources/fit.json" --output "$env:TEMP/weapon-sources/export"
python -B tools/TrellisWeaponExport.py --mode package `
  --export "$env:TEMP/weapon-sources/export" --output "$env:TEMP/weapon-sources/package" `
  --crunch '<local-nwn_crunch.exe>'
```

Transforms use Blender's imported world coordinates, after glTF axis conversion:
`target_grip + orientation * scale * (point - source_grip)`. Use uniform scale,
a proper rotation and two independent reviewed axis pairs. Audit every native
B/M/T consumer before replacing shared resources: ModelPart1 is bottom, 2 middle,
3 top. Top-level `aliases` are only for simple models; composite variants use
role-preserving aliases on their individual parts.

Large shields use base item **56**, simple model family `ashlw_###`, inventory
artwork `iashlw_###.dds`, and a **64-by-128** icon canvas (64-by-96 logical
artwork). Export one complete model per shield appearance. Measure its native
root, front and up axes from the source shield and verify the left-hand grip.
Measure rear hardware in the actual native shield attachment frame; do not reuse
a handheld weapon's `lhand_g` transform. Do not apply composite weapon cuts. Preserve the two native shield impact
hooks with required `attachment_dummies`, each containing `name`
(`imp_shield_1` or `imp_shield_2`), root-space `position`, and a unit XYZW
`quaternion`. These hooks position impact effects; they are separate from the
grip geometry. Keep the existing appearance IDs and persisted item instances.
`parts` entries have `model`, `plane_y`, `clip_side` (`above`/`below`) and optional
`aliases` for complementary uncapped splits. Optional top-level `empty_parts`
entries require `model`, `base_item` and `icon_size` and are permitted only for
explicitly audited simple-model IDs. Composite weapons must export real bottom,
middle and top geometry; blank companion parts are rejected. Fit common joins,
cap or cover the cuts, and verify independent mixed assemblies in the native
client. Composite exports must supply all three roles within each asset, or explicitly
list `composite_assemblies` with `base_item`, `bottom`, `middle`, `top` and
`icon_bounds: {"min":[x,y,z],"max":[x,y,z]}` in fitted world coordinates. Every
referenced model must be exported in the same manifest. Grouped sources share
that framing for cameras and lighting; their icon canvases, art sizes, directions
and rolls must match, and geometry outside the frame is rejected. This supports
separately fitted source parts without absent companions or misaligned layers. Parts may use
finite `clip_min_y` and `clip_max_y` bounds for a middle interval, or the legacy
one-plane split. Multiple parts cut from one source must partition its Y axis
without gaps or overlaps; normal interpolation stays linear across all cuts and
normalizes only at the end. Neither clipping mode caps cuts automatically; author covered
connectors or closed ends before native qualification. The tool checks output
coverage and family/name collisions, not the full consumer graph.

Before choosing cuts, inspect world-transformed native geometry for the full PR
delta and the unchanged selectable parts in each affected appearance catalog.
Do not infer universal compatibility from three nonempty models or new-only
joint envelopes. Staff roles illustrate the difference: stock 01x-04x use bottom
for the central grip (Y -0.3 to 0.9), middle for both adjacent end bands (-0.6 to
-0.3 and 0.9 to 1.2), and top for both terminal sections (-0.8 to -0.6 and 1.2 to
1.4). Stock 05x has an authentic lower/center/upper partition. A paired-band role
therefore needs both disconnected sections within its native component; a generic
two-plane split does not fit every family. Inspect legacy whole-weapon, blank,
shifted-origin and differently partitioned exceptions separately. Empty axial
slabs can disprove a fit, while continuous axial coverage does not prove surface
contact, material continuity or visible compatibility. Confirm representative
mixed assemblies in the native client and state the remaining limits explicitly.

`icon_size` is the measured native power-of-two canvas, not just inventory cells.
For example, a 2-by-5 logical area occupies 64-by-160 artwork in a 64-by-256 canvas;
the adapter pads transparently without stretching it. Source material subsets,
UV seams and authored corner normals are retained. Unsupported material features
fail explicitly. Samplers support repeat wrapping, linear magnification and
trilinear minification; clamp, mirror and other explicit filters are rejected.
Normal reprojection fills all unused RGB texels from native-frame coverage before
mip generation, preserving covered texels and alpha. Every matched face must
cover a texel center; subtexel/degenerate UV faces fail explicitly. This removes untouched
source-frame padding from every mip footprint. A double-sided source is rejected unless the fit explicitly sets
`double_sided_policy` to `closed_surface` and its shells pass the closure/winding
and enclosed-cavity checks; inspect the resulting culling and shading too.

Inspection produces component/material reports, axis views and a local scene.
Export produces ASCII models, MTRs, TGA intermediates, icon previews and a local
`source_basis.npz` whose hash is bound into `export_manifest.json`. Package verifies
those hashes and compiles MDLs first. Its reusable `tools/TrellisWeaponNormals.py`
helper then matches native triangles, including barycentric matches for splits,
and reprojects baked source normals into the actual compiled normal/tangent/sign
basis before DDS compression. This accounts for glTF UV orientation and native
handedness without applying SWTOR channel unpacking. UV ownership conflicts and
unrepresentable negative tangent Z fail explicitly; they are never silently clamped.
The same package command above performs this step; keep the source-basis file
beside the export until packaging finishes. Package reports retain the matching,
quantization and map-hash evidence alongside directed corner and dependency checks.
The default `normal_basis_policy: "reproject"` remains strict and rejects ambiguous
interpolated tangent handedness. An explicitly reviewed asset may instead select
`normal_basis_policy: "authored_tangents"`: after compilation, the helper patches
only existing, uniquely owned tangent/sign streams. It preserves compiler normals,
positions, UVs, indices, materials and the staged normal TGA, and uses NWN's smooth
handedness interpolation followed by its sign threshold. Mixed-sign triangle
shading is undefined in glTF; this policy does not recover the high-poly normal
field or promise identical glTF shading. Reports bind the source GLB and immutable
basis hashes and record mixed-sign faces, byte preservation and encoding error.
Both policies require close native shading review, including seams and highlights.

Only the reviewed `package/runtime_resources` belong in the HAK. Local geometry
repairs must preserve or reproject their baked normal field before this final
source-to-native conversion; unit tangent checks alone do not establish matching shading.
Keep repair inputs, manifests and proof reports local, and verify hand contact,
attack poses, shared joins, ground appearance and inventory in NWN before adoption.

Run the committed adapter and shared converter tests inside Blender so geometry
and image checks execute as well as the pure Python checks:

```powershell
& $blender -b --factory-startup --python-exit-code 1 --python tools/tests/test_trellis_weapon_export.py
& $blender -b --factory-startup --python-exit-code 1 --python tools/tests/test_import_blaster_model.py
```
## Placeables: crafting stations with TRELLIS.2

The same image-to-GLB workflow makes placeables. `tools/TrellisPlaceableExport.py` is the placeable counterpart of the
weapon adapter: it reuses its GLB, material, normal-reprojection, compile and DDS code and replaces the grip fit, icons
and composite parts with a ground fit, a PWK walkmesh and a placeables.2da row. The seven crafting stations (Smithery,
Engineering, Fabrication, Cooking, Espionage, Research, Refinery) are made this way; `tools/StationModels.json` lists
each finished station (blueprint, model resref, 2DA label and sound type) and gains an entry as each one lands. Keep concept images, manifests, GLBs, renders and review scenes in
task-owned staging outside Git, as for weapons; only the finished MDL, PWK, MTR and DDS files go into `SWLOR_Haks/sw_plc/`.

### Concept images and generation

TRELLIS.2 needs one concept image per object. Any local image model works; the stations used SDXL
(`juggernautXL_v8Rundiffusion`) through the same ComfyUI service's core text-to-image nodes (add the checkpoint folder to
the service's `extra_model_paths`), at 1024 pixels, with a prompt for one object on a plain light background seen from a
three-quarter high angle, no people and no shadow. Generate several candidates and choose by eye. Pick a silhouette whose
plan proportions already match the footprint to fill: the fit scales uniformly, so a tall round forge cannot become a wide
bench. Prefer solid, chunky bodies standing directly on the floor; thin legs, grilles and wheels reconstruct poorly.

Generate with the unchanged runner and workflow (the weapon graph is family-neutral; only the manifest budgets differ).
Stations used shape resolution 512, texture size 1024 and 8,000-9,000 target faces:

```powershell
python -B tools/GenerateWeaponModels.py "$env:TEMP/stations/manifest.json" --output "$env:TEMP/stations/generated" --url http://127.0.0.1:8011 --preflight
python -B tools/GenerateWeaponModels.py "$env:TEMP/stations/manifest.json" --output "$env:TEMP/stations/generated" --url http://127.0.0.1:8011 --timeout 1800
```

Start your own ComfyUI on a free loopback port for the task (never restart a shared one) and stop it by PID afterwards.
ComfyUI 0.39 passed the weapon preflight. A generation takes about four minutes on the RTX 3080 Ti. Do not run an image
model and TRELLIS at once: both want the GPU and the runner's lock only covers its own jobs. A job that sits at step
0/12 "Model Initializing" with the GPU at 100 percent and about 11 GB used is starved by another process holding the VRAM
(`nvidia-smi`, then the process list); it never recovers on its own. Stop your own service, wait for or ask about the other
job (it is not yours to kill), move the stalled asset's folder aside (its journal names a prompt that no longer exists) and
rerun the command.

### Inspect, fit, export and package

```powershell
$blender = 'C:/Program Files/Blender Foundation/Blender 4.0/blender.exe'
& $blender -b --factory-startup --python-exit-code 1 --python tools/TrellisPlaceableExport.py -- `
  --mode inspect --manifest "$env:TEMP/stations/inspect.json" --output "$env:TEMP/stations/inspect"
& $blender -b --factory-startup --python-exit-code 1 --python tools/TrellisPlaceableExport.py -- `
  --mode export --manifest "$env:TEMP/stations/fit.json" --output "$env:TEMP/stations/export"
python -B tools/TrellisPlaceableExport.py --mode package --export "$env:TEMP/stations/export" `
  --output "$env:TEMP/stations/package" --crunch '<local-nwn_crunch.exe>'
```

`inspect` needs only `asset`, `source` and `sha256` and renders the six axis views so you can choose the yaw. Export
additionally takes `model` (resref, 16 characters), `short` (effect dummy prefix), `texture` (14 characters, so the `_n`,
`_s`, `_r` and `_e` maps fit the 16-character limit), `texture_size`, `scalar_texture_size`, `yaw_degrees` or an explicit
`orientation`, `fit` (exactly one of `width`, `depth`, `height` or `scale`), `center_xy`, `max_size`, `walkmesh` and the
policies below. The export refuses a resource name that already exists in the haks (`--allow-existing` re-exports your own).

- **Fit.** The model is rotated by the yaw, scaled uniformly and moved so the bottom of its bounding box rests on Z=0 with
  its center at `center_xy`. Model space is the placement's local space: the replaced station's origin, footprint and front
  stay where players know them, so no placed instance moves. Measure the old model and PWK, copy their center into
  `center_xy`, set `max_size` to the old size and aim the working side at the old use node. Read the old walkmesh from the
  haks (or `nwn_resman_extract` for base-game models) rather than guessing; some stock models are centered vertically.
- **Materials.** Base color and normal use `texture_size`; the specular and roughness maps use `scalar_texture_size`
  (512 saves memory). `emission` derives a glow map from bright base-color texels (`threshold`, `softness`, `gain`; add
  `saturation_min` to pick out colored lights such as a purple hologram instead of white-hot metal) for
  plasma, screens and furnaces; it becomes MTR `texture5`. Check the glow in the client, not only in Blender.
- **TRELLIS output needs explicit accommodations**, each recorded in the report:
  - ComfyUI 0.39 writes clamp-to-edge samplers, which the weapon exporter rejects. A clamped sampler is accepted only
    after every UV is proven to lie in 0..1 (clamp and repeat then sample identically) and is rewritten to repeat.
  - Decimated shells are never exactly closed and machines have intersecting parts, so `double_sided_policy: "near_closed"`
    replaces the weapon exporter's exact closure proof (`closed_surface` stays available). It keeps the generated winding,
    which agrees with the baked normals far better than a recomputed one (recalculating outward on welded topology raised
    the wound-against-normals area from 0.1-3.6 percent to 10 percent on two stations). It requires every substantial
    shell to have positive signed volume, at most `max_defect_fraction` (0.5 percent by default) of the edges to be open
    or inconsistently wound, and at most `max_opposed_fraction` (3 percent) of the surface area to be wound against its
    authored normals. A substantial inward-wound shell must be proven by ray test to be an enclosed cavity; it is then
    deleted from the export. Non-manifold edges where parts intersect do not affect culling and are only reported. Stations
    with real open shells (a range with legs and a thin back shield) need a larger per-asset limit and a visual check.
  - Blender's glTF import can zero a corner normal where coincident vertices disagree; such a vertex takes the glTF
    normal at the same position (or its face normal) and the count is reported.
  - The 8-bit normal bake has a few grazing texels at Z of about -0.004, which are raised onto the horizon (anything
    below -0.02 still fails).
  - Triangles with mixed tangent handedness need `normal_basis_policy: "authored_tangents"`, and the compiler's normal
    quantization may then need `authored_angle_limit_degrees` up to 1 (the weapon default stays 0.5). Blocky consoles with
    hard creases measured up to 80 degrees (the package report lists the maxima), probably because the face match picks a
    neighbouring source face at a crease; such a model needs a wide limit, so check its render before accepting it.
- **Walkmesh.** The PWK is the convex hull of the model in plan, simplified, inset by `walkmesh.inset` and laid flat at
  Z=0 as nonwalkable surface 7, as the old stations do. `use_nodes` (at most two) become `<4 characters>pwk_use01/02`; the
  engine silently ignores any other name and any node left at the origin (`PlaceableWalkmeshUseNodeTests`). A node must
  sit at least `min_use_clearance` outside the footprint. An empty list keeps the engine's default approach, which the
  Cookpot used. Review renders show the new footprint (red), the old one (yellow), the use nodes (green) and a 1.8 m figure.
- **Effect dummies.** The MDL carries `<short>_impact`, `_ground`, `_hand`, `_head` and `_head_hit` like the stations it
  replaces.

### Appearance row, module and haks

```powershell
python -B tools/PlaceableAppearanceTool.py install-haks --package "$env:TEMP/stations/package/runtime_resources"
python -B tools/PlaceableAppearanceTool.py swap-module
python -B tools/PlaceableAppearanceTool.py check
```

`install-haks` copies the package into `sw_plc` and appends one `placeables.2da` row per station (existing rows are never
edited). **A placeable's appearance ID is the row's physical position in the file, not its first-column label**:
`placeables.2da` has numbering gaps, so the label of the last row is about 100 higher than its ID, and the engine, the C#
reader and the Python test helpers all index by position. Using a label gives an invisible placeable. `swap-module` writes
the new ID into each station blueprint and into every placed instance in `Module/git` (area files copy the blueprint's
Appearance), editing only those digits so CRLF and float formatting stay untouched. Stock rows are shared by unrelated
decor, so a station gets its own row and the blueprint resref, tag, scripts and StructureType never change. Module changes
need a module repack and the new resources need a hak rebuild. Player structures spawn from the blueprint, so they follow
the new appearance after both.

`--config` points the tool at another model list in the same format. `tools/TrophyStandModels.json` holds the ten furniture
Trophy Stands, which are new blueprints (resref = model name) rather than stations swapped in place;
`tools/FieldCotModels.json` holds the five Meshy Field Cots the same way.
`tools/GardenPlotModels.json` holds the garden plots: the empty bed is the Garden Plot blueprint, and the sprouting, ripe
and withered models have a null `blueprint` because Farming creates them at run time (their rows are the `FarmingRules`
stage appearances). Each stage is only its plants: Meshy builds a whole bed per concept image and the frames came out
different at every stage, so the plants were cut out of each stage bed (the faces above its soil and inside the rim) and
stand on the empty bed's soil at `FarmingRules.GetCropModelHeight`. The sapling is a separate Meshy text-to-3d young tree.
Check a Meshy bed's soil from above and at a low angle before shipping: the empty bed came with frame shards poking
through the soil and a few down-facing dents, which show in the game as specks. Re-exporting a model that is already in the haks
but not yet on the live server needs `replaces_haks_resources: true` in the manifest.

### Meshy placeables

The Trophy Stands came from Meshy (opt-in and paid; see the weapon section above for the approval rule) with one owner-made
concept image each, `model_type: smart-topology`, `ai_model: meshy-t2`, `target_polycount: 8000`, `texture_model: meshy-7`
and `enable_pbr: true` (15 credits each). For anything with foliage use `ai_model: meshy-t2.5` at a higher
`target_polycount` (the garden plots used 12,000 for the bed and 20,000 per crop, same price): at 8,000 on `meshy-t2`
seedlings came out as pegs and plants as blobs. Meshy output differs from TRELLIS output in three ways:

- **Winding.** Meshy builds a model from separate open parts (a skull, a chain, a cloth). An open part has no meaningful
  signed volume, so `near_closed` rejects good models, and `reorient: propagate` turned 18-23 percent of their area against
  the normals. Use `double_sided_policy: "authored_winding"`, which keeps Meshy's winding (it agrees with Meshy's normals
  on all but 0.01-3.2 percent of the area) and applies only `max_defect_fraction` (the stands needed 0.5-25 percent: the
  cloth-draped Veilcarved stand is the high one) and `max_opposed_fraction`. Check open parts such as cloth and wings from
  behind in the client.
- **Normals.** Meshy ships a tangent-space normal map for its own mesh. Reprojection fails (faces with no texel-center
  coverage), so use `normal_basis_policy: "authored_tangents"` (the stands used `authored_angle_limit_degrees: 2`). When
  packaging stops with "Authored tangent conflict ... do not average" (the garden plot beds, whose soil and leaves split
  tangents at many shared corners), use `"authored_tangent_seams"`: export keeps Meshy's exact corner normals and
  packaging keeps each tangent seam instead of averaging it, as the weapon exporter does.
- **Tangents.** Meshy GLBs carry no `TANGENT` attribute. When the computed MikkTSpace tangents differ between corners of
  one vertex, export stops with "Missing source tangent requires splitting a Mikk seam". Re-export that GLB from Blender 4.0
  with `export_tangents=True` (it splits those vertices) and replace any zero-length tangent with a unit vector
  perpendicular to its normal ("Degenerate/nonfinite tangent basis" names it; one per model on two stands), then record the
  new file's `sha256` in the manifest. "Authored tangent conflict at compiled vertex" from `package` means corners that
  share a position, UV and normal (which the compiler welds) carry different tangents: give each such group one tangent
  in the GLB (projected sum, majority sign) before export.
- **Atlas seams.** Meshy packs its 2048 atlas charts edge to edge. After the downscale and mipmaps, neighbouring charts
  bleed into each other, which showed as dark specks on the Veilcarved Field Cot's cloth in the client. The Field Cots were
  re-baked in Blender 4.0 onto a padded Smart UV layout: same mesh, base color, roughness and metallic baked through an
  Emission shader from the old UV map into the new one (`margin` 16), no ray casting. Their normal maps were flat
  (Meshy's tilt the surface by about 2 degrees on average, and a re-baked map added visible island seams).
- **Geometry.** Smart topology can model fur as rows of dents: the first Resonant Field Cot came out polka-dotted, with a
  nearly flat normal map. Render each GLB from a three-quarter view before importing and regenerate any that read wrong.

Meshy faces the front of the concept image toward -Y after import; `yaw_degrees: 180` turns it to +Y, which points along
the placeable's `GetFacing`.

### Offline render of a station

Verify with `tools/VerifyNwnVisuals.py` on the real area that holds the stations (`dan_crafterbase` has all but the
Research terminal; add that blueprint to the fixture copy of the GIT). Use the real ARE/GIT/GIC, mount every module hak
(a subset leaves the player in limbo) and add the packed `placeables.2da` and the station resources in an extra hak.
Probe traps found on this work: NWScript `sin`/`cos` take degrees; a placeable's `GetFacing` is the direction of its model
+Y axis, so local `(x, y)` maps to the world with a rotation of `GetFacing - 90`; `SetCameraFacing` pitch is measured from
the vertical (about 12 for top-down, 35-40 for a three-quarter view); an interior area stays black beyond line of sight
until `ExploreAreaForPlayer`; wait about 30 seconds before the first capture. A frame that is black except for a round
window around the player is not fog: it is the interior's wall or roof being cut open around the player because the camera
sits behind a wall or above the roof. Use a pitch of about 30-40 and a camera yaw that looks over open floor (a
three-quarter view from the side the station faces), and put wide stations (a research desk is 3.6 m) on open floor, since
one placed against a wall is half hidden by it. Capture the old and the new model from the same camera, keep the native
PNGs, and say that the in-game check with a real server is separate.

### Meshy creatures

`tools/MeshyCreatureExport.py` turns a textured Meshy GLB into a skinned creature that plays a stock animation set. The
manifest names a reference model (an ASCII decompile, `cleanmodels decompile`, of the segmented creature it replaces or
of its stock counterpart, such as `c_wolfwint`, `c_direwolf` or `c_yeti`) and that model's supermodel. The new model keeps
every reference node under its name, drops the rigid body-part meshes and adds one skin weighted to the nearest
reference segment. Stock creature animation sets (`c_wolf`, `c_direwolf`, `a_da`/`a_ba`) position only the root dummy,
so the tool scales the source uniformly to the reference height and spreads the joints in X and Y to the mesh instead
of squeezing the mesh onto the old bounds. Use `spread_from: {"x": "feet", "y": "feet"}` for quadrupeds, whose long
tails and muzzles throw off the bounds, and a `regions` entry for parts that hang beside the wrong segment (the
Thornbound Warden's tail beside its hind legs). Read `review_side.png` and `review_front.png` (fitted segments drawn
over the source) before packaging.

The Eshan creatures (Echa'olm, Thornbound Warden, Gorak Vesh) used one nano-banana-pro concept each (9 credits) in a
neutral standing pose that matches the reference's bind pose (quadrupeds four-square, bipeds with arms hanging), then
`meshy-t2.5` smart topology at `target_polycount: 8000` with `texture_model: meshy-7` and `enable_pbr: true` (15
credits). Each creature gets its own `appearance.2da` row copied from the row it replaces, with only `LABEL` and `RACE`
changed. Verify the idle, attack and run poses in the client on the real spawn area; clear the hover highlight with
`SetObjectUiDiscoveryMask` or hostile creatures render red.

### Astromech chassis

`tools/AstromechCreatureExport.py` turns a generated astromech chassis into a rigid machine instead of a skinned
creature. Meshy cannot rig a non-humanoid, so nothing here uses its rigging or motion tools. See
`AstromechPlayableSpeciesPlan.md` for the design and the approved generation recipe.

The exporter's models are an intermediate and are not committed. A playable species has a dynamic body
(`ContentStandards.md`), so `tools/AstromechDynamicBody.py` re-cuts the exporter's output into the body the game
loads:

- **Dynamic body.** One skeleton for both genders (`pmr0`, `pfr0`, race letter `R`), one animation bank
  (`a_astro`), and each chassis as four part models: dome `p?r0_headNNN`, barrel `_chestNNN`, legs `_leglNNN` and
  `_legrNNN`. Every chassis is measured against the one skeleton and each mesh is moved by the difference, so a
  matched set stands as its chassis did. Parts mix freely in the Appearance Editor; a dome on another design's
  barrel is seated by `AstromechBody.FitDome`, whose table holds the height of each design's dome seat. A new design
  needs a row there, in `AstromechRacialAppearanceDefinition` and in `AstromechBody.DesignCount`.
- **Animation names.** A dynamic body is asked for the humanoid animation names. The bank holds every engine-native
  name as a chassis clip with its nodes renamed (`NATIVE_ANIMATIONS`, `source_clip`). The arm chain is folded onto
  one point at the front of the barrel; the clip that slid a built-in tool out now slides the hand, and whatever it
  holds, out of the barrel.
- **Held tools.** The shock prod and blaster mount are items with their own item classes (`WAmPr`, `WAmBl`), cut
  from the tool meshes of chassis 1. Each blueprint part number gets a model, so adding a tool tier needs a rerun
  (`--tools-only`).
- **Tint bindings.** The parts name the chassis materials (`c_astro_NN`), which are marked `explicitMeshMaterial` in
  `TintMapSources.json` so the part loader's palette does not replace them. After installing parts, run
  `python -B tools/GenerateTintMapAssets.py --refresh-model-bindings` from the hak root: it gives each part folder
  its own copy of the material and writes the `tintmap.2da` rows. Restore every file whose
  `git diff --ignore-cr-at-eol` is empty.
- **Paint.** The chassis shows through every module and takes the dyes of the worn Chassis Plating: cloth 2 is the
  main paint, cloth 1 the accent panels, metal 2 the trim. `tools/GenerateAstromechModules.py` gives each plating a
  paint job and clears the part models it copied (thigh 6 would otherwise draw the legs of design 6); `AstromechBody`
  holds the paint of a chassis with no plating on.
- **Inventory icons.** `tools/BuildAstromechIcons.py` draws them from the packed models with the Appearance
  Editor's renderer. An armor icon is built from the armor's part numbers, and an armor with none shows a bare
  torso, so every plating carries torso 240 (`AstromechBody.PlatingTorso`): no body has a model under it, so the
  chassis still shows through, and its icon (`ip?_chest240.plt`) is a chassis body as a palette picture that wears
  the plating's dyes. Never give any body a chest model numbered 240. The prod and blaster mount get the picture
  of the held tool on their bottom part icon and empty middle and top icons, as DDS inside the 32x64 slot with the
  8x8 registration TGA. Rerun it after a tool tier adds part numbers or the tool models change.

The rest of this section is the exporter:

- **Segments.** The source is one mesh made of many separate shells. Each whole shell goes to the head, the body or a
  leg by its area-weighted centroid against the manifest thresholds, so a part is never torn along a boundary. Each
  segment is its own mesh on its own node. Read `review_segments.png` before packaging.
- **Shared animation model.** Every chassis names `c_astromech` as its supermodel and carries no clips of its own. The
  clips live in the exporter as data. Only the root dummy and the two tool nodes may carry position keys; the torso, head
  and legs carry orientation keys only, so chassis of different proportions share the clips. A tool hangs from an
  unkeyed socket dummy, which every clip must declare or the compiler drops the tool from that clip.
- **Built-in tools.** The prod and the blaster are separate generated parts on the two sockets. They rest inside the
  body and slide out in the attack and ability clips. The export fails when a retracted tool is not inside the body mesh.
  The dynamic body leaves these meshes out of the parts and holds them as items; their tracks move the hand.
- **Fishing clips.** Every exported chassis carries a rod and line, and the fishing clips (`cfish*`) swing it. The
  dynamic body leaves the built-in rod out: the astromech holds the fishing rod item, and the same clips swing the
  hand that carries it. The server maps the work animation to those clips while an astromech fishes
  (`AstromechWorkAnimation`).
- **Dye mask.** The exporter classifies the base color into three dye layers (accents cloth 1, panels cloth 2, dark
  metal 2) and writes a PLT named after the material, a normal map and a starter MTR. Copy the packaged textures and
  material (not the models) into `sw_cr_creature` and run `python -B tools/GenerateTintMapAssets.py
  --generate-preserving` from the hak root: it emits the `tm_*` map and the `fs_plt_tinter_nm` material, and removes
  the PLT. Then mark the new entry `explicitMeshMaterial` and build the parts (above). The run can also
  rewrite line endings in unrelated materials; restore every file whose `git diff --ignore-cr-at-eol` is empty. The
  mask holds a metal layer, so the material keeps its normal map and binds no specular or roughness map
  (`TintMapRendering.md`).
- **Skinned GR2 sources.** A chassis entry with `"kind": "gr2"` takes a model skinned to a skeleton instead of a
  generated mesh; pass `--addon-root` for the pinned importer from `tools/SetupBlasterImporter.ps1`. Triangles go to the
  segment of their dominant bone, and the pivots come from the skeleton's hip and head bones. The model's own tool arm
  becomes the prod node; there is no blaster part. Such a family names its own copy of the clip model (`c_astromechb`)
  with a shorter tool retract, because its arm is as long as its body is deep. These sources carry no dye mask, so the
  mask comes from the diffuse map: `panel_hue` marks the main paint when it is itself saturated, omitting `accent_hue`
  takes any saturated paint as trim. The shade of every layer is centred on the palette midtone (5th percentile
  0.25, median 0.50, 95th percentile 0.75) so a chosen colour renders as chosen. Painted detail such as
  lenses and decals takes the color of the layer it falls in.
- **Package.** `--mode package` compiles the models with cleanmodels and compresses textures with NWN Crunch, as for
  other Meshy creatures. Commit the compiled MDL, DDS and MTR files only.
- **Voice set.** `tools/GenerateAstromechSoundset.py` synthesizes the sounds and the SSF from a phrase table; nothing is
  sampled.
- **Portraits.** `tools/BuildAstromechPortraits.py` builds a chassis portrait from two client captures taken from one
  camera in a still scene: the chassis in its default paint, and the same view with the chassis hidden. It cuts the
  chassis out by the difference (shadows are left out), sets it on a drawn backdrop and writes the four portrait sizes.
  Register each in `portraits.2da` under the astromech race, once with `Sex` 0 and once with `Sex` 1, so character
  creation offers it to both genders. A new character keeps the one picked there; `Astromech.DefaultPortrait`
  replaces any other portrait.
- **Paint colors.** Pick a paint by looking at it in the client. The tint shaders light a color from its nearest
  palette swatch, so some values (light greys near 228, pure white) do not render as entered.

Verify in the client that the body plays its clips, that a held prod and blaster slide out, that the dyes of the
worn plating change the three zones on every part, that mixed parts sit together, and that the voice set plays.

## Import a rigid, opaque GR2 blaster

Use Blender **4.0** and the pinned SWTOR-Slicers GR2 importer **4.2.1**:

```powershell
powershell -ExecutionPolicy Bypass -File tools/SetupBlasterImporter.ps1
```

Setup downloads and verifies the add-on into `.tmp/blaster-tools`; it does not
change saved Blender preferences. Transparent, animated or emissive weapons need
separate material/geometry work rather than silent flattening by this preset.

Extract each archive into its own ignored input folder to avoid overwriting shared
texture filenames. Classify the actual mesh visually: rifle-named shared textures
do not establish that a model is a rifle. This importer and hand fixture are for
pistols; use the rifle-specific workflow for a rifle. Inspect material assignments
for missing or shared texture sets before conversion.

Copy the supplied inputs to an ignored local input folder. Create a local
`import.json` alongside them with this structure, replacing the filenames, slot,
texture resref, transforms and SHA-256 values for the asset being imported:

```json
{
  "schema_version": 1,
  "base_item": 11,
  "middle_slot": 44,
  "texture": "blstr_h41",
  "material_mode": "opaque",
  "scale": 9.6,
  "rotation_degrees": [84, 180, 0],
  "translation": [0, 0.035017366, -0.032737051],
  "texture_size": 1024,
  "sources": {
    "model": "blaster_high41_a01.gr2",
    "diffuse": "blaster_high41_a01_v01_d.dds",
    "normal": "blaster_high41_a01_v01_n.dds",
    "specular": "blaster_high41_a01_v01_s.dds"
  },
  "sha256": {
    "model": "<model SHA-256>",
    "diffuse": "<diffuse SHA-256>",
    "normal": "<normal SHA-256>",
    "specular": "<specular SHA-256>"
  },
  "attachment": {
    "source_muzzle_axis": [0, 1, 0],
    "source_grip_axis": [0, 0, 1]
  }
}
```

Use lowercase SHA-256 values from `Get-FileHash -Algorithm SHA256`. These transforms
apply to the supplied example's raw GR2 coordinates only, not an already fitted
MDL. The converter ignores the importer's automatic viewport rotation.

Run from the parent repository, with a new empty output directory:

```powershell
& 'C:/Program Files/Blender Foundation/Blender 4.0/blender.exe' `
  -b --factory-startup --python-exit-code 1 `
  --python tools/ImportBlasterModel.py -- `
  --manifest .tmp/blaster/inputs/import.json `
  --addon-root .tmp/blaster-tools/Granny2-Plug-In-Blender-2.8x-4.2.1 `
  --output .tmp/blaster/review
```

Inspect the staged model, maps, transparent 64x64 inventory icon, preview and
report. Compress the large maps as described below, then copy only reviewed game files
into `SWLOR_Haks/sw_weapon/`.
Inputs, manifest, generated scene and report stay local.

SWTOR packed normals use alpha for X and inverted green for Y; reconstruct and
normalize Z. Red/blue are not normal channels. Diffuse stays opaque; colored
specular RGB is retained. SWTOR gloss alpha is not NWN roughness. This conversion
uses NWN's default roughness and approximates the source material. Invert source
green exactly once during unpacking; Blender-baked OpenGL normals already have the
target convention and do not need another inversion. DDS row orientation is a
separate operation from changing normal Y.

For the supported SWTOR packed material, inspect the normal texture's blue channel
as the emission mask. A bright diffuse panel alone does not imply emission. Where
the mask is meaningful, multiply decoded diffuse RGB by the mask in linear light,
encode the result as a color DDS and bind it to MTR `texture5`. Zero-mask texels must
remain black; do not add a map when the mask is all zero. Review alignment on the
textured mesh. The generic opaque importer does not perform this emission step;
handle it explicitly after import. Preserve separate material subsets rather than
applying a fallback finish to the whole weapon when one source texture set is missing.

## Original designs and later edits

Author new geometry, UVs and material maps in a local Blender scene or local
design script. Use a distinct silhouette suitable for the setting. Keep model
authoring separate from gameplay stats and canonical manufacturer claims.
`write_mdl` in `tools/ImportBlasterModel.py` is reusable for exporting static
meshes supplied as `(vertices, UVs, triangle faces)` tuples with matching vertex
and UV counts. Split vertices at UV/hard-edge seams as needed before export.

For later changes to an existing weapon, start from its committed MDL,
MTR and DDS maps. They contain the shipped geometry, UVs and material inputs. Work on
a local copy, preserving resource names and UVs for a fit-only change. Apply
position/pitch changes around the grip and retain the approved uniform scale.
Do not apply the raw GR2 example transform a second time to an exported MDL.
Original procedural materials and source texture packing are not required to
edit the finished model or its textures.

NWN:EE PBR uses MTR `texture0` for base color, `texture1` for OpenGL tangent normals,
`texture2` for scalar specularity, and `texture3` for linear roughness. The standard
`inc_material` shader derives metallicness as `clamp(3 * specularity - 0.6, 0, 1)`.
Keep scalar maps linear. Use distinct responses for exposed metals, coatings,
composite grips and glass; avoid strong baked highlights.

TRELLIS marks most hard surfaces as metal but gives them dark base colors
(median linear luminance 0.085; real metal reflects 0.5-0.95) and satin
roughness. NWN tints the reflection of a metal texel by its base color and picks
the environment-map mip as `roughness * 30 - 1`, so that output renders near
black and matte, which players read as cloth or plastic. `TrellisWeaponExport.py`
therefore passes every material through `tools/TrellisNwnMaterial.py`: metal
base color rises toward the physical range while keeping its hue (saturated
finishes gain less), metal roughness tightens to 0.06-0.25, and non-metal texels
get specularity 0.06 instead of a glossy 0.2. Its command line applies the same
correction to already shipped maps and refuses maps it has converted before. Prefer few meshes and
512-1024-square atlases sized to visible detail. The imported pistols span roughly
1,200-6,100 triangles; these are reference costs, not a reason to flatten a design
into coarse slabs. Compare shape construction, grip transitions, recessed detail
and material wear against accepted SWTOR assets under matching light. Preserve
silhouette and visual quality while reducing wasted geometry and texture space.

Validate the exported maps themselves: MTR bindings, dimensions, scalar channels,
normal lengths, UV assignment and visible material response. Review renders use
studio lighting; verify PBR in NWN with enhanced lighting enabled as well.

## Compress game textures with NWN Crunch

Use [NWN Crunch Enhanced Edition](https://neverwintervault.org/project/nwnee/other/tool/nwn-crunch-enhanced-edition)
for standard DDS output. Download/extract it into ignored local tooling; do not
commit its executable, archive, logs or intermediate textures. The tested Windows
64-bit build is dated March 3, 2023. These are runtime DDS files, distinct from the
original packed SWTOR DDS inputs kept outside Git.

Use 512-square maps where sufficient and at most 1024-square maps for typical
handheld blasters. Preserve smaller source maps; do not upscale a 256/512 map to a
larger atlas just because the manifest uses a common `texture_size`. The generic
importer resizes maps to that setting, so stage per-map corrections when needed.
Compare textured previews before reducing larger maps;
filter color in linear light and reconstruct/renormalize tangent normals. Constant
material maps can use 4x4 DDS with full mipmaps. Avoid allocating large maps to solid
colors. Preserve approved fit and silhouette when optimizing.
`TrellisNwnMaterial.trim_dds_mips` can lower a reviewed material's resolution by
retaining an existing complete BC mip chain from a smaller level onward, without
recompression. It preserves the filtering already encoded in those levels; it
does reduce detail. Compare identical views before and after, retain larger maps
where highlights or seams degrade, and qualify the final material in the client.
Share maps and whole material bundles only when their content and shader roles
match. Keep the compiled bitmap fallback consistent with the MTR base color, and
prove resources have no remaining HAK or stock-resource consumers before deleting
retired assets.
For opaque blaster maps, use these explicit options with `-fileformat dds
-unflip -yflip -dropEmptyAlpha -dxtQuality uber`:

| Map | Additional options | Stored channels |
|---|---|---|
| Base color / colored emission | `-DXT1 -gamma 2.2` | BC1 RGB |
| Tangent normals | `-DXN -normalize -renormalize -uniformMetrics -gamma 1.0` | BC5/ATI2 XY |
| Scalar specularity/roughness | `-DXT5A -setAtoY -gamma 1.0` | BC4/ATI1 scalar |
| Colored specular (imported blaster) | `-DXT1 -uniformMetrics -gamma 1.0` | BC1 RGB |

NWN's normal shader reads RG and reconstructs Z, so BC5 preserves the channels it
uses. Do not apply scalar conversion to colored specular maps. Linear-map mipmaps
need gamma 1.0. Keep the generated mip chain for 3D weapon maps. Small
64x64 inventory icons also use DDS. Use `-fileformat dds -unflip -yflip
-DXT5 -dxtQuality uber -gamma 2.2 -mipMode None` for these icons. DXT5 retains
transparency and produces a 4,224-byte standard DDS with one image level. Do not
use `-A8R8G8B8`: the native `CResDDS::GetChannelCount` recognizes DXT1, DXT5,
ATI1 and ATI2, but returns zero for the uncompressed RGBA FourCC. A generic DDS
decoder accepting the image does not establish game compatibility.
Verify both decoding and layered icon composition in the toolset,
then verify native inventory selection as described below. Keep the artwork in
the DDS; when no TGA of that name exists in any layer, add the 8x8 registration
stub described below.

For example, after extracting `nwn_crunch.exe` into `.tmp/blaster-tools/nwn-crunch/`:

```powershell
& .tmp/blaster-tools/nwn-crunch/nwn_crunch.exe `
  -file .tmp/blaster/review/resources/blstr_vsp9_n.tga `
  -out .tmp/blaster/review/resources/blstr_vsp9_n.dds `
  -fileformat dds -unflip -yflip -dropEmptyAlpha -DXN `
  -normalize -renormalize -uniformMetrics -gamma 1.0 -dxtQuality uber
```

Standard NWN DDS needs the vertical flip; check decoded orientation against the
TGA using the toolset's texture loader. Verify dimensions, mip levels, opacity,
color error, normal angular error and scalar response before publishing. Normal
Z may be reconstructed for comparison rather than read as a stored BC5 channel.
Inspect texture details and the textured model; confirm game lighting in the client.

Replace each runtime TGA, including inventory icons, with its DDS using the same basename. Do not keep
both formats for the same map: texture lookup can prefer the TGA. The one exception is the 8x8
inventory-icon registration stub described under "Inventory lookup and unique artwork". MTR bindings are
extensionless and do not change. Vesper-9 keeps four 1024-square maps; the imported
blaster keeps two 1024-square maps and its 256-square specular map.

## Inventory lookup and unique artwork

Every catalog appearance needs its own visible artwork matching the finished
model. Replacing geometry in an occupied slot also requires reviewing that slot's
icon. Audit the entire pistol catalog, including the transparent end layers:

```powershell
python -m unittest discover -s tools/tests -p test_pistol_inventory_icons.py
```

This requires Pillow and the initialized HAK submodule. It checks committed game
resources without authoring inputs: model/icon presence, 64x64 dimensions,
DXT5 encoding, transparency, distinct visible pixels and invalid TGA companions of DDS icons. Legacy
TGA-only slots are included in the artwork audit; new/replacement icons use DDS.
Review a labeled contact sheet and provide an icon preview with the handoff.

**Resource validation is not native inventory validation.** A DDS can decode in
the custom toolset and be packed correctly while the game still selects an old
icon. Restart the client and switch between distinct appearances, including the
starting pistol. Confirm the inventory/equipment icon changes with the held model.
If it does not, inspect resource discovery and load precedence before redrawing
artwork or changing item stats/appearance IDs.

NWN:EE Windows x64 build **8193.37-17 / 26c6e573** has a second, separate issue:
`CNWCItem::UpdateIcons` checks only TGA resource type 3 for each composite part
and for complete (simple) item icons such as shields.
Without a same-named TGA in any loaded resource layer, it replaces the requested
resref with the base item's generic icon, even when the requested DDS exists.
The Basic Pistol's native slot 201 and Part #111 demonstrate this fallback;
simple shield slots 57-60 also fall back when their icons are DDS-only.
The artwork can be unique and correctly packed while the displayed icon is wrong.

Once that TGA check passes, the inventory draws the same-named DDS, not the TGA
(verified on stock 8193.37-17 with a magenta stub TGA beside a DDS icon, and again
with the shield and greatsword icons in the weapon/shield texture fix). So keep
the artwork in the DDS and give each icon that has no TGA in any layer (HAKs or
the base game) an 8x8 registration stub: `tools/FixWeaponInventoryIcons.py audit`
lists them and `stubs` writes a bottom-left TGA thumbnail of the DDS art beside
each one. Do not change persisted weapon appearances to dodge the check. The
pistol icon audit accepts only the exact 8x8 bottom-left registration format
beside DDS artwork, rejects full-size TGA shadows, and requires registrations for
the twelve slots without stock registrations. The rifle audit
(`test_rifle_inventory_icons.py`) still rejects a TGA beside a DDS; its icons
have no stubs yet. Broader engine background is available in the
[texture notes](https://nwn.wiki/spaces/NWN1/pages/38174958/Textures).

The inventory shows only the top-left `InvSlotWidth x InvSlotHeight * 32` pixels
of each icon layer (64x160 for greatswords and twinblades, inside a 64x256
canvas). Render inside that area, in the stock frame of the family, so layers
join where retained stock layers expect them; `FixWeaponInventoryIcons.py audit`
also lists art outside the slot, and `reframe` scales it back uniformly.

### Optional Windows client compatibility patch

`tools/PatchDdsInventoryIcons.py` creates a separate client executable for the
verified build. At the original composite-part and simple-icon lookup calls, it
preserves the TGA check, then tries DDS resource type 2033 for the **same resref**
before allowing the original generic-icon fallback. Existing TGA icons and genuinely missing
resources retain their old behavior. No TGA resources are added or fabricated.

The tool validates the complete source SHA-256, refuses other builds and previously
modified binaries, and refuses to overwrite either the source or an existing
output. It validates both lookup call sites and preserves the entry point and
original code apart from those two calls; generic fallback and PLT lookups are
unchanged. It adds a readable/executable section with Windows unwind metadata, and recalculates
the PE checksum. It does not patch a running process, replace Steam's executable,
change the server or distribute a game binary through Git/NWSync.

To validate the supported executable without writing:

```powershell
python tools/PatchDdsInventoryIcons.py --source 'C:/Program Files (x86)/Steam/steamapps/common/Neverwinter Nights/bin/win32/nwmain.exe' --check-only
```

To opt into the patch, use `--output` instead of `--check-only`, choosing a new
filename such as `nwmain-dds.exe` **beside the original executable** so the normal
game assets and DLLs resolve. Launch that separate executable directly to use the
fix; the normal Steam launch still uses the original. Roll back by launching the
original executable. Each affected player needs a compatible client, and any game
update needs a fresh verification; do not bypass the version check.

Native regression tests require `pefile`, `unicorn`, the initialized HAK submodule
and `NWN_EE_NWMAIN` pointing to the original Windows executable:

```powershell
python -m unittest discover -s tools/tests -p test_dds_inventory_client_patch.py
```

These tests execute the original and patched lookup instructions with a simulated
resource index, reproduce the fallback for the reported pistol and shield slots,
cover every shipped DDS pistol icon, and check native DDS format recognition, preserved TGA
behavior, missing-resource fallback, unchanged generic/PLT calls, PE integrity and
unwind metadata. They do not exercise the GPU or inventory window; record live
client verification separately.

## Hand fit

Fit the grip with uniform scale and preserve natural proportions. NWN pistol
space uses barrel **-Z** and grip **-Y**. The approved example's grip pivot is
`(0, 0.03, 0.015)`; its six-degree pitch correction rotates around that pivot.
Do not normalize every blaster to a compact pistol's total length. The example
scale 9.6 is a starting point, not a batch-wide fit guarantee: source grip sizes
vary. Choose a new import's scale from the length its reference should have, then
seat it by moving it, and review both sides. Widen the review camera for long barrels rather than truncating the check.

The male human right-hand reference is `pmh0_handr001`. Custom pistol animation
uses **bowshot**, whose hook retains its rest orientation; generic **xbowshot**
rotates it differently. The human `rhand` hook sits at
`(0.0110681, 0, -0.0961281)` relative to `rhand_g`.

Fit a pistol to that reference hand only. Other bodies and hand models are corrected by the hand, not the
weapon: see [WeaponHandFit.md](WeaponHandFit.md). That helper uses only the male bare hand. The female normal human bind socket
is `(0.00101395, 0.0104238, -0.0818723)` relative to `rhand_g`; do not reuse the
male socket for a female reference. Inspect the actual female and male hands,
open or fingerless glove styles, both equipped hands, and the playable normal
body families in the client. Some hand meshes have permanently open fingers.

Measure each actual handle's butt, neck, width and depth. Compare sections at
the fingers' contact positions; a sample near the butt or a single Z threshold
does not establish palm contact.

**Never resize a pistol that players already have to fit a hand.** Seat it by
moving its root. Handles are drawn for guns of many sizes, so a big gun's handle
may be thicker than the fist or show below it; that is accepted, a gap or a hand
through the gun's body is not. If a gun cannot be seated at its own size, ask
the owner. `PistolGripAssetTests` holds every selectable pistol to its length and
to its seat within 1 mm; record both there when adding or deliberately reseating
one. Bolts of a Twin Pistol pair leave from one point per hand and body frame
(`PairedMuzzleCatalog`), set for a median gun, not from each gun's own muzzle. Good starting values on the
male human fist: trigger about 65 mm above the hook (lower on a short handle, so
its butt still reaches 26 mm below the hook), handle centred across the hand and
5 to 10 mm behind the hook at finger height. `WeaponHandFitCatalog` rests the
handle in the left hand where the right one holds it, so apply both hands' moves
when checking the height.
Inspect the palm, back of the hand and reverse side for gaps and penetration.
Positive weapon-space Z raises a hanging pistol toward the wrist; choose its
offset from those contact views rather than a common catalog-wide Z target.
Preserve muzzle attachments and model animation tracks as well as visible
geometry. When fitting an animated model through its root, apply the same
transform to animated root positions and retain event timing.

Fixture body parts have extended fields too: keep `BodyPart_*` and
`xBodyPart_*` synchronized. Set the intended parts with `SetCreatureBodyPart`
and log `GetCreatureBodyPart` with each capture, alongside gender, phenotype,
native base items and weapon appearance parts. A blueprint label alone does not
prove that the client rendered the intended hand. Equipped armor can override
those body parts: reproduce and log its hand appearance too. Permanently open
fingers cannot demonstrate a closed grasp. Compare the actual left mesh as well;
the male human bare left hand is asymmetric, not just a mirrored right hand.

When cloning a model into a temporary comparison slot, rename only its model
header and root node. A texture can share the original model's resref; replacing
every occurrence also renames that texture and invalidates the material check.

Render a local review scene already in NWN coordinates with:

```powershell
& "$env:LOCALAPPDATA/SWLOR/tools/cleanmodels-qt/1.1.7/cleanmodels-qt/cleanmodels.exe" decompile `
  SWLOR_Haks/sw_pt_rhand/pmh0_handr001.mdl .tmp/hand001.mdl
& 'C:/Program Files/Blender Foundation/Blender 4.0/blender.exe' `
  -b --factory-startup --python-exit-code 1 `
  --python tools/RenderBlasterGrip.py -- `
  --source .tmp/blaster/review/review.blend --hand .tmp/hand001.mdl `
  --output .tmp/blaster/grip-review
```

The helper expects a scene with its camera and lighting, such as the importer's
review scene. `--fit` accepts a local JSON 4x4 `matrix` when an authored scene uses
different coordinates. Omit it for an already fitted scene. The reference hand
is a review fixture and must not enter the exported weapon.

## Validation and normal deployment

When changing the converter, run its focused tests:

The exporter writes transformed corner normals explicitly, including duplicated
vertices at UV seams. Do not drop those normals and rely on smoothing group 1:
the compiler would introduce hard lighting seams at the duplicated vertices.
Set `CLEANMODELS` to the pinned `cleanmodels.exe` path to include the
compiler normal-preservation round trip in the tests below. Ordinary Python
runs the portable tests and skips Blender-only coverage when unavailable.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 4.0/blender.exe' `
  -b --factory-startup --python-exit-code 1 `
  --python tools/tests/test_import_blaster_model.py
```

Check new geometry/export changes with `SWLOR.NWN.Formats.Mdl.MdlReader`: finite
vertices/UVs, valid face indices, material names and complete texture references.
Verify that the target native slot maps to an entry in the appearance catalog
and has both model and inventory resources. Validation must inspect game resources
directly; it must not depend on committed source manifests or Blender files.

Ship **compiled NWN:EE MDLs** using [cleanmodels-qt v1.1.7](https://github.com/plenarius/cleanmodels-qt/releases/tag/v1.1.7),
which bundles CleanModels CLI v4.4.2. ASCII models force the client to compile
geometry on first load, which can cause a visible hitch. Install the pinned
Windows release once (archive and executable hashes are verified):

```powershell
powershell -ExecutionPolicy Bypass -File SWLOR_Haks/tools/SetupModelCompiler.ps1
```

The tools discover `%LOCALAPPDATA%/SWLOR/tools/cleanmodels-qt/1.1.7/cleanmodels-qt/cleanmodels.exe`.
For a different install folder, set `CLEANMODELS` or pass `--compiler <path>`.
Use the CLI bundled with the GUI; neither the old `nwnmdlcomp.exe` nor the game
executable is part of the compile path. HAK packaging copies the precompiled
bytes; leave the unused `CompileModels` configuration field false.

Stage ASCII MDLs and all maps/MTRs in a local resource folder, then run:

```powershell
python tools/CompileBlasterModels.py `
  --resources .tmp/blaster/review/resources --output .tmp/blaster/compiled
```

The helper compiles the selected models as one CLI batch, makes staged MTRs
available for tangent generation, records `compile.log`, and checks every output's
binary section sizes before publishing any MDL. Optional `--models wbwsh_m_044`
limits the selection. Use a fresh output directory. Copy only compiled MDLs into
runtime staging; logs and ASCII intermediates stay local.
Check compiled geometry, UVs, normals, EE material names and texture dependencies
with the native reader before packing. Verify tangent data when changing export or
compiler paths, and compare visible triangle corners and UVs against the staged
ASCII to detect compiler changes. Compilation may split seam vertices or
remove degenerate triangles; vertex counts alone do not establish geometry loss.
Remove exact zero-area export faces and compact unused vertices where practical.
When comparing before/after compilation, match triangle corner positions and UVs,
not vertex indices. Any removed face must be proven zero-area; do not waive a
mismatch for a visible face. On vertices referenced by faces, check finite unit
normals/tangents, near-zero normal/tangent dot product and handedness of +1 or -1.
The compiler may retain unused vertices after removing degenerate faces; their
zero handedness is not a rendered tangent failure. The helper's header/report checks
alone do not establish material, tangent or visual correctness.
For later edits, read the binary with `MdlReader` and export a local editable mesh;
use CleanModels when an ASCII decompile is needed, and verify the round trip.

The normal Windows server build deploys its initiating Debug/Release/custom
output and rebuilds changed HAKs into `debugserver/hak`. Verification builds use
`-p:RunPostBuildEvent=Never` to skip deployment. Standalone CLI `-o` uses the
Release output produced by `RunCLI.cmd`.

For requested deployment, extract the affected resources from the packed HAK
with `nwn_erf.exe -f <hak-path> -x <resource-names>` into a fresh scratch directory.
Compare hashes with committed `sw_weapon/` inputs. Check the actual server/client
HAK paths and restart NWN to clear cached models and textures. A resource-only
replacement needs no module repack; blueprint changes do.

Verify inventory/ground appearance, idle/attack grip, muzzle direction and body
sizes in the client. Imported slot 44 has user approval for its final size/fit;
Vesper-9 has offline hand and deployed-HAK verification, with live-client review
pending. Record checks and feedback in the PR. See the skill's
[troubleshooting reference](../../skills/swlor-blaster-models/references/troubleshooting.md)
for stale deployment or appearance-editor problems.

Publish companion HAK PRs for parent submodule changes and link them both ways.
Only game resources belong in an asset PR; reusable tooling belongs in the
process PR. Repeat slot replacements individually and preserve unrelated changes.
