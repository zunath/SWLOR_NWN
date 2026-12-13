# Tint-map material lighting

## Keep dye colors stable

Players choose dyes and expect them to look the same after every update. Shader,
palette, mask, and material edits have each shifted existing armor colors, so
these rules hold for every change in `SWLOR_Haks`:

- **No silent dye changes.** `SWLOR_Haks/tools/CheckDyeAppearance.py` fingerprints
  every tint material (each `sw_tint_mtr` material and any other MTR that samples
  the dye palette: its directives and the exact content of every texture and TXI
  it binds, tint masks included), every custom shader those materials use, the
  palette atlas, and each existing model's rows in `tintmap.2da` and
  `cloaktint.2da` (material and dye layers), and compares them with
  `tools/DyeAppearanceBaseline.json`. `BuildHaks.cmd` runs it,
  and `TestDyeAppearance.py` covers it. A failure means existing parts would take
  dyes differently. Undo the change, or, when the change is intended, get the
  owner's approval, capture before/after client screenshots of the affected parts
  with the same dyes next to an unchanged part (`InEngineVisualVerification.md`),
  run `CheckDyeAppearance.py --update`, and put the captures in the pull request.
  New materials are additions and need no update.
- **Dyed metal follows the palette.** A material whose mask has Metal 1 or Metal 2
  binds no specular (`texture2`) or roughness (`texture3`) map: the engine takes
  metal reflectance from a bound specular map instead of the palette, and dyed
  metal turns pale and nonmetallic. Keep authored normal maps. When imported
  armor ships such maps, add them to `PALETTE_SPECULAR_MAPS` so the generator
  unbinds them. Maps shared with nonmetal parts use `PALETTE_SPECULAR_MASK_MAPS`
  to opt in only the affected metal mask (forearm 30 shares its maps with the
  cloth-only forearm 103). `tools/PaletteMetalMaterials.json` records audited
  playable materials, their exact metal masks and original reflectance inputs.
  Those combinations bind neither map, without changing other materials or masks
  that share the textures.
  Profile signatures still retain the authored inputs so aliases do not move.
  The remaining 44 grandfathered entries are unused material variants or bindings
  outside the playable normal-phenotype model and helmet catalogs. Keep them in
  `legacyMetalSpecular`; `--update` never adds to it, and corrected materials leave
  it. Active playable armor, collars, headgear and droid parts have been corrected.

The generated tint materials share three fragment shaders in
`SWLOR_Haks/sw_shader`: `fs_plt_tinter`, `fs_plt_tinter_nm`, and
`fs_plt_hair_nm`. A change to palette lighting must cover all three, including
materials shared by multiple models through `tintmap.2da`.

Authored CU head materials use four custom profiles: `fs_head_legacy`,
`fs_head_plain`, `fs_head_mapped` and `fs_head_hair`.
Each includes `inc_hd_tint`; the wrappers select lighting features while MTR
parameters select cutoffs, hair filtering, eye limits, lip coverage and glow.
`fs_head_plain` still receives lighting; it omits mapped textures and environment
reflection. The three equipment shaders retain their existing behavior.
Head materials that contain Metal 1 or Metal 2 use a profile with
`ENVIRONMENT_MAP 1` (normally `fs_head_hair`), so the engine receives the native
palette's reflectance coverage. Removing specular-map bindings alone is not
sufficient on an environment-disabled profile. `HeadTintAssets.py --check`
validates both the metadata profile and the declared fragment shader.

The 83 legacy materials with default head settings reuse `fs_plt_tinter` and
its coating binding at texture slot 8. Materials with authored head effects
retain a custom profile and coating slot 4, preserving their detail maps at
slot 8. The generator rejects native reuse that would discard an authored
effect or occupy an authored texture slot. Profiles do not enable roughness
or self-illumination maps when none are bound.

Masked eye/lens emission intentionally pierces fog, as requested by the owner.
Only authored detail-glow masks and designated glow layers bypass fog attenuation;
skin, hair, metal and whole-surface effects retain native fog. All paths still
receive native final color correction, and visual-effect coatings suppress head
emission. `TestHeadTintMaterials.py` checks this distinction with native fog and
color-correction GPU comparisons.

Female Human 316-318 use `metalReflectanceScale=0.04` to retain their subdued
authored finish. This scales the native palette's environment coverage only on
Metal 1/2 before the installed engine derives specularity and roughness. It does
not bind authored specular or roughness maps or darken the color artwork. The
default is 1.0, preserving every other head's lighting; generated MTRs explicitly
reset the value to prevent it leaking between materials. Dedicated 512px normal
maps retain the large panels' detail on 316 and 318.

`tools/HeadTintAssets.json` owns the head MTR declarations, texture policies,
compiled-model checksums and model/material/channel rows. Committed textures
are authoritative. `HeadTintAssets.py --apply` regenerates the shared wrappers,
MTRs and TXIs; it does not recover textures or shaders from historical commits.
`GenerateTintMapAssets.py` preserves these declared head resources and rows
instead of inferring or overwriting them.

Head accessory overrides remain on the creature in `TMH_` state. Until an
override is saved, Cloth, Leather and Metal use the equipped chest armor's
global dyes, matching native NWN. With no armor, they use the creature default.
Changing the outfit does not replace an explicit head palette or RGB choice.
Right-click an accessory swatch to clear the saved choice and restore the
authored default or outfit dye. Switching heads leaves inherited colors unset.
The Appearance tab displays the four native channels and only the additional
Cloth, Leather and Metal channels used by the current head. Labelled swatches
pack into two columns, with at most five rows in the existing preview band.
Changing heads removes unused channels; a removed selection falls back to Skin.
The palette and RGB editor stay in place. Head size and X/Y/Z position remain
in Settings, with a Reset Head button and saved player values.
Authored lip surfaces use the approved muted rose RGB default (142, 65, 72)
until edited; explicit palette choices, including palette 0, still win.
`headtintdefs.2da`, generated from the head manifest, records these defaults by
model, material and layer; other head accessories keep the outfit fallback.
Its `COLOR` is a palette index (0-175) or a packed `TintMapColor` RGB value.

Head color maps use BC1, normals use BC5, scalar masks/specularity use BC4 and
two-channel masks use BC5. Ordinary maps retain full mip chains. Newly authored
packed shade/category maps retain a single BC5 level with `mipmap 0`. Shared
legacy masks can retain mip chains; head shaders fetch their categorical layer
IDs unfiltered from level 0, separately from shade filtering. Shade samples blend
from a close biased sample to unbiased mipmaps as the pixel footprint grows,
matching native tint shaders while preventing categorical dye-boundary contamination. Dimensions
are powers of two. Authored head maps
are DDS; all head profiles reuse the existing shared `plt_palette` resource
without a head-specific palette copy or TGA exception. Texture roles and codecs
are recorded and checked in the head manifest. Changed playable
head models are checked against the per-model budgets in the manifest. The 60 CU
heads restored from the initial 10,000-triangle reduction have a 30,000-triangle
LOD 0 target; the other changed heads retain their 10,000 budget. ContentStandards
requires LOD 1 at 10,000 and LOD 2 at 3,000 for every changed head above
10,000. This update retains the 30,000-triangle close-model ceiling and includes
65 authored three-level sets, checked by `SWLOR_Haks/tools/HeadLodAssets.py`.
The original 16 sets and the additional 49 required sets keep their approved
close geometry; identified eyelash meshes are omitted from reduced levels.
The scoped color replay below keeps loaded levels current, with a brief
cached-color flash still possible on first load or helmet removal. The draft
submission retains that limitation for maintainer review.

When resizing packed head shades, use `HeadTintResampling.resize_shades` before
encoding BC5. Lanczos on a floating-point plane can produce negative values and
values above 255; encoding those values directly wraps endpoints and creates
bright or dark patches. Round and clamp to uint8 first. For a shade-only repair,
`replace_shades` preserves the existing compressed categorical plane byte for
byte, keeping eye, lip and accessory channel ownership unchanged. The regression
test reproduces the unsafe conversion and checks the repaired DDS with a separate
decoder.

Run `python -B tools/HeadTintAssets.py --check` and
`python -B tools/GenerateTintMapAssets.py --check` from the HAK checkout.
With the installed game data, run `python -B tools/TestHeadTintMaterials.py
--game-data "<NWN install>/data"` and `python -B tools/TestTintShaderMaterials.py
--game-data "<NWN install>/data"`. These compile the current profiles, validate
material-state resets and compare native palette/RGB values against the installed
original palettes. No pre-squash Git history
is required. Native client evidence is also required for visual changes.

The current item catalog includes helmet and cloak materials; weapons
continue to use their native model/color choices. Hand-slot resolver support
does not by itself introduce weapon tint assets. Before registering tintable
weapons, provide distinct material identities or occurrence-specific rendering
for independently colored copies of the same equipped model: creature material
uniforms alone cannot distinguish identical main-hand and off-hand materials.

Cloaks retain their native geometry, PLTs, inventory icons, and `.lod` sharing.
Their mesh material is `cloaktint`; `cloaktint.2da` maps `cloakmodel.TEXTURE` to
the original PLT layers and a tile in four checked-in BC5 atlases. The complete
tint refresh writes `cloakTexture` after its single shader reset, then writes
the normal palette/RGB rows. `fs_cloaktint` uses the same tint and lighting code
as `fs_plt_tinter`, sampling only the selected tile. Native palette choices
continue to update the inventory icon; custom RGB uses the existing item dye
variables and survives editor reopening. The Toolset crops the same atlas tile
for its viewport and thumbnails. `CloakTintAssets.py --check` validates the
checked-in assets during a build, including a binding for every cloak MDL;
explicit authoring requires `--game-data`. The client draws every cloak mesh with
the `cloakmodel.TEXTURE` PLT, even where its bitmap names the model, another PLT,
or nothing that exists (model 007's only visible mesh is the `cala_cloak` skin), so
every mesh is bound. Authoring refuses a mesh naming a real TGA, DDS, or MTR.
Cloak palette alpha is reflection coverage only when the native cloak has an
environment map. Otherwise it controls binary cutout coverage, including the
Mantle's invisible Cloth 2 preset 61. The shared material uses the opaque pass:
`fs_cloaktint` discards palette alpha below 0.5 and keeps the remaining pixels
opaque, independently of the wearer's material fade. This matches the repository's
punch-through cutoff; fractional palette alpha does not request blended rendering.
These cloaks must not acquire metal reflection from alpha. Exact RGB tints take
their nearest swatch's shading (see "Preserve exact custom RGB") but keep each
layer's first palette row as coverage for every layer on cutout cloaks; reflective
cloaks keep nonmetal RGB opaque and use that row's alpha only for metal reflection.
The cloak shader enables `FORCE_ALLOW_DISCARD` before `inc_standard`: the opaque
white placeholder otherwise lets NWN suppress the cutout even when palette alpha
is zero. The GPU regression checks composited pixels around the cutoff with
blending enabled and disabled, in both native `NO_DISCARD` modes.

Authored MTRs can inherit a same-name DDS/TGA without declaring `texture0`.
`TintMapMaterialSources.json` records that input as `implicitTexture0`.
Helmet 101 and both human neck 12 textures have obsolete PLT atlases that differ
from their authored diffuse artwork. Every playable family's neck 12 (human, elf,
half-orc and dwarf bodies) shares one skinned respirator mesh whose UVs fit that
artwork, so its bitmap names `pmh0_neck012`/`pfh0_neck012` and it binds the authored
material; the male export's `pmh0_neck012.001` bitmap once left it on the unrelated
torso-skin atlas. `TestTintMaterialProfiles` guards each model's respirator mesh.
`GenerateAuthoredDiffuseTintMaps.py` registers a uniform channel selector while
retaining the full-resolution diffuse and normal/specular textures. Cloth 1
controls helmet 101; Skin controls the necks' authored surfaces. Female left shin
264 is not one of them: its leftover DDS repeats the shared shin 264 palette's art
(identical UVs, correlation 0.996), but it overrode the palette natively, so the
left shin ignored dyes the right one took. `MIRRORED_MATERIAL_PROFILES` in
`GenerateTintMapAssets.py` gives it the right shin's profile; both sides now dye alike.
The mapped shader's opt-in `useAuthoredDiffuse` preserves original colors for
native presets and reset. Explicit RGB replaces the hue using the original
luminance detail, without sampling the obsolete PLT. Helmet 101 retains its
generated render heads and RGB editor support. Other materials leave this mode off.
After regenerating controls, run `GenerateTintMapAssets.py --refresh-model-bindings`
and `GenerateHelmetRgbModels.py --apply`. Rebuild `sw_shader`, `sw_item`,
`sw_pt_helm`, `sw_pt_neck`, `sw_pt_lshin`, `sw_pt_head`, `sw_tint_mtr`, the changed
`sw_tint*` mask HAKs, and `sw_2da` together, then restart the client.
These necks also feed the generated neck skin aliases; rerun
`GenerateNeckModels.py --apply` after any neck source changes.

## Preserve the authored palette rows

Converting a PLT material must preserve the creature and equipment color IDs.
The placed Force Sensitive Civilian in `ooc_area` has the same values as
`master`: skin 2, hair 31, cloth 174/3, and leather 3/174. In the palette atlas,
hair row 31 is blue and cloth row 174 is brown. The generated materials' row-zero
defaults instead produce brown hair and pale cloth; seeing those defaults means
the runtime palette overrides were not applied or retained. The blueprint
colors themselves are unchanged.

A complete creature or world-item tint refresh must reset the shader overrides
once, before writing any rows. Every subsequent row write in that refresh must
leave earlier rows intact. The 89.8193.37-17 client replays the native override
list in order. A type-0 reset becomes an empty value, and the client's material
setter restores **all** shared-material defaults without filtering by the
requested parameter name. Thus named resets can erase earlier valid rows even
when the server's native list still contains those row values. This also applies
to the composed models used by creature body parts.

Both complete refreshes and individual row updates must use a write-only row
helper. Only the complete refresh may clear old RGB/custom-mode parameters.
Palette IDs and blueprint colors remain unchanged.

Skin, hair, and tattoo updates write the blanket row first, then the same row
for each resolved material, including exposed skin and fur on equipment.
Named attachment records must follow the wildcard because the NWNX tweak
removes earlier named records for that parameter. Authored material exceptions
are applied last. This preserves explicit attachment colors during mesh
replacement without changing the equipment's cloth, leather, or metal dyes.

## Preserve exact custom RGB

RGB edits persist the requested bytes in the existing TMC/TMG/TM variables.
The editor must load these values after reopening, not remember a requested
color in a session cache while rendering a nearest preset. Native preset
clicks clear the corresponding RGB override; unset armor parts inherit TMG,
and explicit part colors remain independent. These edits do not replace or
re-equip items.

Palette-menu and creature RGB edits share `RefreshAfterColorChange`: publish the
complete tint state immediately, then reapply it after the model refresh interval.
Native palette writes and RGB phenotype transitions can replace client head/body
meshes after the initial publication. The delayed callback reads the current
colors and material selections; it must not retain the earlier edit's color or
selection, which could overwrite a newer edit or miss a replacement head/robe.

`TintMapShaderColor.Encode` carries all 24 RGB bits through the existing scalar
row parameter. Atlas coordinates occupy [0,1). A custom value is the packed RGB
plus one, a whole number in [1, 2^24]. The client never uploads the float it
receives: `CNWCAnimBase::SetMaterialShaderParamList` prints the four values with
`"%f %f %f %f"` and parses that text again, so only six decimals survive. The
former fractional encoding in [1,4) lost its low two or three bits there, and
colors with a blue byte near 0 or 255 wrapped (RGB 21,11,1 arrived as 21,10,254,
bright blue). Whole numbers up to 2^24 print and parse exactly. The GPU tests
pass every script-set row through the same text (`client_parameter`). Every tint shader
(`fs_plt_tinter`, `_nm`, `fs_plt_hair_nm`, `fs_cloaktint`, `fs_hav_*`) decodes
this value before lighting.

Exact RGB is shaded with the row of its nearest palette swatch: the shade-128
midtone the editor shows (`TintMapPaletteColors`), with the row's environment
coverage. The swatch lends two things. Its contrast (the row's luminance over
the midtone's) scales the color's own luminance. Its change of hue and
saturation from shade to shade is applied relative to the color's own chroma:
the row's chroma at that shade over its midtone chroma, times the color's
chroma, with chroma taken as a complex number in the plane orthogonal to the
luminance weights. A color equal to a swatch therefore renders exactly like
that palette color, reflection included, on every layer, while a neutral color
stays neutral on a colored swatch's row. A nearly neutral swatch has no
reliable hue, so its ratio fades to plain scaling below about 8 levels of
midtone chroma, and the rest of its row is added back only for colors within
16 levels of it. Reflection coverage fades from the swatch row's to the
layer's first palette row's over 8 levels from the swatch: the metal palette
mixes shiny rows (coverage 0.5) and painted rows (0.8), and taking the nearest
swatch's coverage outright made neighbouring dark metal colors flip between
very dark and grey or silver as the nearest swatch changed (bug report
2026-11-20 follow-up). `SWLOR_Haks/tools/TintRgbShading.py` is the reference
the tests check every shader against.

Do not offset the swatch row by the color's difference from its midtone, as
the 2026-11-17 release did: a dark neutral color far from any neutral swatch
then takes a colored row's hue. Graphite 20,20,24 picked olive cloth row 167
and went green in shadow and blue-white in highlights (bug report
2026-11-20). A swatch darker than two levels lends the layer's first palette
row's shading and coverage instead of its own. The black rows have no shading
and differ only in reflection, which a custom color cannot choose: cloth
black resolved to the half-reflective row 57 (the lowest black ID), so hoods
dyed 0,0,0 or 2,2,2 rendered a flat grey sheen. Skin row 31 rises from a
1-level midtone to white and turned near-black skin white. Do not go back to
one reference row for all colors either: palette rows fall to black at very
different rates, and row zero (a light blond for hair) left dark RGB hair two
to four times brighter and flatter than the same palette color on head 053's
low-shade hair (bug "Hair Color Palette", 2026-11).

Custom colors never take the rust swatch, color 175 of every palette (midtone
114,97,32). Its row interleaves two ramps, so its shade alternates at every
step and the PLT's smooth shading turns into a rusted texture. Olive-brown
picker colors (about 0.1% of the RGB cube) chose it as their nearest swatch
and rendered rusted (bug report 2026-12). The lookup leaves it out
(`PALETTE_TEXTURED_COLORS` in `GenerateTintMapAssets.py`), and
`TintMapPaletteColors.GetClosestColorId` skips `TexturedColorId`, which keeps
the Toolset previews and the robes' nearest-preset projection in step. A
color at its midtone takes the next nearest smooth swatch. The swatch stays a
preset with its texture.

Custom metal never takes the metal palette's effect rows 48-55 either. They
are not ramps of their midtone: 50-53 rise through copper to a grey midtone,
51 and 53-55 jump between bands, and 48 and 49 cycle through a rainbow under a
dark blue midtone. Dark picker colors from the bottom-left of the colour
square chose them: 56,43,43 took row 52 and rendered bright peach, 46,56,54
took row 53 and rendered gold, and navy took 48 or 49 and rendered teal and
white bands (bug report 2026-12-09). The metal lookup group leaves them out
(`PALETTE_METAL_EFFECT_COLORS`), and `TintMapPaletteColors.IsTexturedColor`
skips them on Metal1 and Metal2 only; the same IDs are smooth rows on the
other palettes. `TestPaletteSwatchLookup` and `TintRgbShadingTests` fail if
another palette row ripples, jumps more than 30 levels between neighbouring
shades, or carries a hue its near-neutral midtone lacks; exclude it in both
places.

Atlas rows 1536-2047 hold the swatch lookup the shaders read: four groups
(skin; hair; metal, shared by Metal1/Metal2; cloth, shared by leather and
tattoo) of 128 rows, one texel per 32-level RGB cell, listing up to three
candidate color IDs in red, green and blue. A candidate is every swatch whose
midtone falls in the cell plus the swatches nearest the cell centre; the
shader keeps the nearest candidate, the earlier on a tie. Equal midtones keep
the lowest color ID, like `GetClosestColorId`, so the fully reflective black
row 61 is never chosen; neither is the rust row 175 nor a metal effect row. About 0.2% of other colors get a swatch a few levels
farther than the true nearest. `GenerateTintMapAssets.py
--refresh-palette-lookup` rewrites these rows; the asset audit rejects stale
rows, nonempty rows 1232-1535, and shared palette blocks that diverge. Rows
0-1231 stay the native palettes.

Cloaks keep their coverage rule: cutout cloaks use each layer's first palette
row as coverage, and reflective cloaks use it only for metal, so a custom
color can neither cut a cloak away nor make its cloth reflective. Helmet 101's
authored-diffuse mode keeps its luminance-only RGB and first-row metal
coverage. Authored normal, specular and roughness maps still pass through
standard material lighting. Preset lookup and authored colors are unchanged.

The Toolset's CPU previews (`TintMapTextureRenderer`) shade RGB with
`TintRgbShading`, a port of `TintRgbShading.py` that `TintRgbShadingTests`
checks against the reference, including every swatch sent as RGB and the
reported black and dark neutral dyes. Its area viewport (NWN.Toolset
`AreaViewportControl`, package 0.1.0-preview.6) still shades RGB with the
2026-11-17 offset formula in the package's shader and does not yet apply the
chroma-relative shading or the dark-swatch rule, so near-black and dark neutral
custom colors look different there than in the game until the package changes.
It takes the swatch row the host passes as `PaletteRow`;
`SwlorAreaViewportMaterialProvider` passes `GetClosestColorId`'s exact nearest
swatch, so the 0.2% of colors the atlas lookup resolves to a farther swatch can
differ slightly from the game in both Toolset paths. The cloak material sets
`CustomColorsUseLayerCoverage`, which keeps the reflective cloak coverage rule;
the viewport does not model cutout cloaks.

Run `TestTintRgb.py --game-data <NWN data directory>` for GPU RGB and metal
material checks. `TestTintShaderMaterials.py` validates native engine shader/MTR
and preset parity, including every swatch sent as exact RGB against its
installed palette row at every shade and layer. `TestPaletteSwatchLookup.py`
checks the lookup rows and the shading reference without a GPU, including the
reported black and dark neutral dyes.
`python -B -m unittest discover -s tools/tests -p test_toolset_tint_shader.py`
draws the Toolset's production desktop and ES shader pairs on Windows, checking
swatch-row RGB shading and coverage, every fifth swatch sent as RGB against its
palette row, and lit metal reflection without normal or specular maps.
`TintMapShaderColorTests` exhaustively checks every RGB byte combination;
the native AppearanceEditor tests cover scalar storage, drafts, reopening,
inheritance and preset reset. Shader changes require rebuilding sw_shader.hak
and fully restarting the client.

The editor's global and per-part swatches draw exact RGB over their native
preset image. NUI polyline points must be a flat array of alternating X/Y floats,
not an array of `NuiVec` objects; the latter silently leaves the preset visible.
Keep the preset image and custom fill in the same draw list: NUI only retains
one `draw_list` on each widget. The native editor tests validate the serialized
coordinates and both drawing layers for all 120 swatches, along with the color
and custom-mode publications after an RGB edit.

## Preserve native palette transport on separate attachments

The 89.8193.37-17 client does not replay creature material overrides onto the
separate robe and worn helmet attachments. Its ordinary body and head receive
those records. Publishing rows on the equipped helmet item alone does not
update its worn attachment. Tintable helmets use the head path described below,
and robes use the body-root path
described below. A successful server-side creature-row test alone therefore
does not establish that an attachment received its colors.

NWN has another per-material transport: `PLTscheme[15]`. The native body-part
loader fills it from the wearer and equipment when its selected PLT resource
exists, and the renderer supplies it to custom shaders. Converted robes and helmets retain
tiny, one-pixel PLT control resources for that lookup. Their visible shade and
layer data still come from the full BC5 tint mask; the control is not artwork.
Do not reconvert or remove these controls, replace stock PLTs, or treat them as
authored diffuse textures when resolving model materials.

Materials on proven native-selected attachment subtrees opt into the fallback and use negative row
defaults. A received nonnegative scripted row still takes priority. Otherwise,
the shader decodes the native color byte from the corresponding scheme entry
and uses that color in the existing 2048-row tint atlas. The native scheme
uses 256-row palette blocks divided by 1792, so it cannot be sampled as an
atlas coordinate directly. Skin, hair, tattoos, cloth, leather, and metal all
need the same conversion.

Native body parts, helmets, tails, and wings select `pal_armor01` for both
metal layers. `pal_armor02` is a different palette and is not the native Metal2
selection for this corpus. Keep the established Metal2 atlas base at row 528,
but fill it from `pal_armor01` and use matching picker colors. Do not modify
the original palette resources themselves. The GPU regression checks every
color and shade against the original palette RGBA, including this distinction.

The native scheme carries palette IDs; explicit material rows carry exact RGB.
Helmet render heads receive those rows without changing native dye fields. Unsupported
robe/body combinations retain the nearest-preset compatibility projection for
persisted RGB, with RGB editing disabled and presets available. Preserve those
robes' authored palette values separately from projected values so reset restores
the original color and per-part inheritance. NPCs without overrides must retain
their raw palette fields.

### Shuttle Pilot helmet regression

The placed starter-area Shuttle Pilot (`ooc_area`, tag `novapilot`) wears helmet
114 and female human chest 249. Its embedded equipment is unchanged from master:
helmet Cloth1/Cloth2 135, Leather1 23, Leather2 20, Metal1 135, Metal2 0;
armor Cloth1 132, Cloth2/Leather1/Leather2 20, Metal1 133, Metal2 0. The original
PLT sources and geometry also match; the conversion changed material bindings.
Do not recolor the NPC to compensate for a renderer defect.

The installed master HAK used for the reference screenshot predates Republic
Armor Update (#320). Its female human chest 249 uses a 256-by-256, two-layer
PLT, while master source and the converted material use that update's 512-by-512,
five-layer replacement. With the same dyes, the replacement has a lighter torso.
Retain the replacement artwork: tint parity must use its source PLT, rather than
recoloring the NPC or reverting the texture to reproduce that older screenshot.

In the 89.8193.37-17 Windows client, the `CNWCAnimBaseParts` material replay path
visits the body, head, and three accessory objects, but omits the worn helmet.
The server can correctly publish `helm_114` rows while the helmet still uses its
positive row-zero MTR defaults, producing the reported tan crest. The generated
`helm_114.plt` control restores its native scheme; negative MTR defaults select
that scheme. The normal/specular textures and full-resolution BC5 mask remain
unchanged. Explicit item material rows support exact RGB on dropped helmets.
A complete helmet refresh resets the item's old rows once,
then writes every effective layer, including the wearer's skin and hair colors.

The generator applies the native fallback across the helmet catalog, proving
each native named subtree and isolating shared materials used by ordinary heads.
`GenerateHelmetRgbModels.py --apply` copies every helmet registered in `tintmap.2da`
into compiled `p<gender><race>0_head1NNN` resources: head 1000 + NNN for `helm_NNN`,
for both genders of every playable body race (`BODY_RACES`: `h`, `e`, `o`, `d`, `z`).
The rule is the mapping; no table records it. Only fixed-size model/root name fields
change; geometry, controllers, skin bindings, materials and raw vertex data stay
exact. The tint generator excludes these derived heads from material-scope inference
and audits their exact source bytes.

The 89.8193.37-17 client resolves a head as `p<gender><race>0_head<id>` for any
phenotype (phenotype.2da `DefaultPhenoType` is 0), but never falls back across race
or gender: a wearer without a matching resource renders headless. Each playable
species' appearance.2da `RACE` letter therefore needs both genders; most species use
`h`, Bothan/Rodian/Wookiee use `e`, Cathar `o`, Ewok/Ugnaught `d`, Droid `z`.
`HelmetTintTests` fails when a species in `RacialAppearanceRegistry` uses a letter
the generator does not cover.

The native helmet slot scales the helmet by appearance.2da `HELMET_SCALE_M/F`; a head
does not. While projected, `HelmetModelRenderer` sets the creature-head visual transform
to the creature's own head size times that helmet scale, and restores the head size
when the helmet hides or is removed. The head transform is saved with the creature (character
files, the DM Creature Manager, `CopyObject`), so the captured head size is kept beside it in the
creature's `HELMET_RENDER_BASE_HEAD_SCALE` local while projected; without it every saved spawn read
the projected head as its own size and multiplied the helmet scale in again, until DM creatures had
huge (scale above 1) or tiny (below 1) heads. A creature saved before that local existed is
recognized by its helmet's `HELMET_RENDER_HEAD_HIDDEN` marker, and
`HelmetModelRenderer.RecoverSavedHeadScale` removes one helmet scale, then more only while the head is
outside the editor's head-size range, so a chosen size that is itself a power of the helmet scale is
never lost. Recovery runs only in the state such a save leaves (marker on the worn helmet, no stored
base): show/hide choices and unequips recover before they clear the marker, restoring the head clears
the marker in the same step, an authoritative head size (player data at login, the editor,
`/headscale`) set in that state becomes the base, and equipping a helmet drops a marker it carried
from another wearer. All head
size reads and writes (appearance editor, `/headscale`, login, space exit) go through
`HelmetModelRenderer.GetHeadScale`/`SetHeadScale` so the saved head size never includes
the helmet scale.

For parts appearances, `HelmetModelRenderer` selects this head in the replicated
creature appearance and suppresses the separate helmet there, but only when the
wearer's head resource exists. It also sets the helmet's native hidden-when-equipped
flag. Full creature updates (login, area entry, an object coming into view) send the
worn helmet from the inventory unless that flag is set, and the replicated head item is
not part of that message, so without it every client attaches the native helmet over
the tinted head. `CNWSCreature::UpdateAppearanceForEquippedItems` honors the same flag.
A `HELMET_RENDER_HEAD_HIDDEN` local marks a flag set only for this projection, so read
and write the owner's show/hide choice through `HelmetModelRenderer.IsShownByOwner` and
`SetShownByOwner`, never through `GetHiddenWhenEquipped`/`SetHiddenWhenEquipped`.
Unequipping or losing support releases the flag. The native stats head, equipped item
and palette fields remain unchanged. The existing creature material publication
now reaches the visible helmet geometry through the client's head replay path.
Hiding or unequipping the helmet restores the canonical head; non-parts appearances
and any body race without generated heads keep the native helmet. The editor offers
RGB only where the head path renders; other wearers keep preset colors. Presets and RGB
publish the effective rows, and reset restores the authored dye without a
nearest-palette approximation.

Run `GenerateHelmetRgbModels.py --check` and `TestHelmetRgbModels.py` after
changing helmet geometry or registration. Rebuild `sw_pt_head.hak`, deploy it with
the server assembly, and restart the client to reload its cached models.

`TintMapEngineTests.ShuttlePilotRefreshInstallsAuthoredRows` checks the placed
NPC's replicated render head, canonical head, equipped-item identity,
visibility restoration, unchanged native dyes and exact RGB/reset rows in NWN. The GPU harness
compares the actual helmet BC5 material with native versus scripted dyes and
requires the old row-zero defaults to produce a different result. These checks
do not attach a game client to the test server; verify the pilot in a fresh
client session after deployment. Pack `sw_tint_mtr`, `sw_pt_helm`, `sw_pt_head`,
and `sw_2da` together for this fix, along with any changed tint masks. Confirm
that the deployed, packed module declares all four tint HAKs (`sw_tint_mtr`,
`sw_tint0`, `sw_tint1`, `sw_tint2`). The checked-in module list already includes
them, but an older compiled module may omit them. `ModuleDeclaresTintAssets`
checks the running module's native HAK list to catch that deployment failure.

## Exact RGB on robes

`RobeModelRenderer` uses `roberender.2da` to select a generated body root for
every worn robe the catalog supports, whether or not it has an RGB override.
Palette-only robes receive their palette rows through the same material
scalars. The body root contains the robe's geometry and therefore receives the
same material scalars as other body parts. The separate native robe attachment
animates its own skeleton and can drift from the body, so it is used only for
robes without a generated root (large and mounted bodies).
Robe choices must have an actual MDL for the wearer's gender, race and original
body phenotype. `RobeAppearance` checks the module's resource search space, which
includes native models without RGB materials. The shared style list alone is not
proof of availability: male human styles 18, 19, 24 and 166 have no models, while
female human styles 19 and 24 do. The editor filters these combinations and uses
the displayed model ID directly when stepping across gaps. The ordinary equipment
refresh queue, editor opening and outfit application restore robe 0 when the
equipped armor's robe is unavailable for its current wearer,
retaining its other parts, dyes, properties and identity. Saved outfit templates
are unchanged. This is a missing-model recovery, not a replacement mesh for a
gender that the source robe does not support.

An empty robe attachment for that phenotype preserves the original robe number
and its native body-part hiding rules without drawing a second copy.
These tiny attachments must remain MDLs. The native robe lookup falls back to
the base phenotype when only a `.lod` exists, drawing the original robe over
the RGB body root. `ModelLodAssets.py` retains and validates the empty MDLs;
visible geometry can still be shared.

`SWLOR_Haks/tools/GenerateRobeRgbModels.py` keeps two independent joint trees
inside each generated body root. The wearer's complete canonical skeleton stays
unchanged, including hand, foot, weapon, neck, and cloak attachments. The robe's
authored skeleton and meshes sit beneath a private `rg_model` branch. Garment
joint names and skin bone references are renamed together; mesh data, material
references, bind transforms, and native inverse skin binds are preserved.
Duplicate legacy nodes are removed or renamed only after checking actual binary
bone references and child/animation relationships. Empty `rp_` spacers give all
robe bodies of one base body the same body-node indices; see
[Neck skins on robe skeletons](#neck-skins-on-robe-skeletons).

Generated robe phenotypes also need their own native cloak geometry resources.
After changing the robe or cloak catalog, run
`python -B SWLOR_Haks/tools/GenerateRobeCloakModels.py --game-data <installed-game-data-directory>`.
It writes MDLs in place of its existing redirects, so then run
`ModelLodAssets.py --apply --game-data` and `CloakTintAssets.py --game-data` in that order.
The manifest records each HAK cloak source's digest and the compiler. `--check` fails
when a source changes or, for sources still stored as ASCII (the female Cathar
`pfo0_cloak_001` to `007`), when CleanModels changes, because the generator compiles
those on every run. Before this guard the Cathar robe cloaks kept their pre-CleanModels
compile from October 11 until November 2026.
The build rejects a cloak source recorded as unavailable once a HAK provides it.
Commit `tools/RobeCloakModels.json`, canonical cloak MDLs and their phenotype-specific
`.lod` redirects in `SWLOR_Haks/sw_pt_cloak`. They share the exact geometry, materials,
skin binds and animation parents. `tools/ModelLodAssets.json` records each redirect's
source hash and canonical dependency. The server's model availability checks follow
valid LOD chains and reject missing targets and cycles. Toolset appearance catalogs,
item previews and area models resolve those same redirects.

Only these generated robe-phenotype cloaks may be redirects: they have no MDL on
master, so a client that ignores them simply shows master's missing robe cloak.
Every other model stays a native MDL even when another model is byte-identical.
Background-client checks against master's MDLs showed area tiles drawn as voids,
a missing tower shield and placeable, and the wrong cross-race torso through
redirects, and with `graphics.lod.enabled = false` the client ignores redirects
entirely (redirected helmet heads vanished). `ModelLodAssets.py --check` rejects
any redirect outside the robe cloak catalog.

For explicit model authoring, first run `python -B tools/ModelLodAssets.py --expand`
from `SWLOR_Haks`, edit or regenerate the models, then run
`python -B tools/ModelLodAssets.py --apply --game-data "<NWN>/data"` to publish
checked-in redirects again. Overrides of base-game model names stay MDLs and are
listed as `native_overrides`: an MDL-first lookup would otherwise load the stock model.
The check fails if one of those MDLs is deleted, or if a redirect's name or target
is defined by more than one HAK, since HAK priority could then load an unvalidated model.
`--apply` rebuilds the list from the game data, so it goes stale when models that
replace base-game ones are added without rerunning it: by November 2026 it lacked
3,675 of them. `ModelLodAssets.py --check --game-data "<NWN>/data"` also fails until the
list names exactly the HAK models that share a base-game name. `BuildHaks.cmd` runs the
check without game data, so run it with game data after adding or removing such models.
This is an authoring operation. Normal builds validate the checked-in LOD assets
and package them with `nwn_erf --add-restypes lod:2078`; they never generate MDLs.
`CheckPackedLods.py` then fails the build if a packer without that option dropped
any `.lod` from the archives, so build haks only with the matching `SWLOR.CLI`.
The Python authoring/audit reader reconstructs original model identities in memory
and verifies their exact source hashes without creating loose MDL files.
Changing a robe phenotype also refreshes the equipped
cloak after the body update, including when returning to the base body.
Equipped cloak edits also delete the affected open inventory GUI slot
before resending it. Resending an add for the same item ID alone leaves the native
client's icon cached. This refresh changes only client GUI state; item ownership,
equipment and equip/unequip events remain untouched.

`RobeSkeleton.py` generates shared animation parents for every converted model,
including custom coats and robes with different joint hierarchies. Body and
robe tracks have separate native part IDs. Ordinary body clips retain their
original controllers, duration, and events; garment overlays follow the same
phase without replacing the wearer's tracks. Each distinct garment hierarchy
receives its own private animation path. This avoids inheriting a body's missing
hands through an incomplete robe skeleton or replacing body bind transforms
with the robe's transforms. It applies across the catalog, with no robe-number
exceptions or opt-in conversion list.

A garment's copies of the wearer's skeleton joints (`rootdummy`, `torso_g`,
`pelvis_g`, neck, head, arms, hands, legs and feet) are bound as static children
of the matching body bone. Their local transform is computed from both bind
poses, so each joint keeps the garment's authored world bind and its native
inverse skin binds unchanged. They carry no animation tracks of their own.
Independent cloth helpers stay beneath them and keep their authored curves.

Those static joints still need engine part IDs. The compiler numbers only nodes
with tracks, so a track-less joint gets part -1, and the engine animates nothing
beneath a -1 node. In 145 of 1,609 generated roots, coat tails, skirt bones and
belt flaps sat at their bind shape. On robes 20, 21 and 236 that shape hugs the hips,
so long pelvis parts poked through the back of the coat. The native robes swing
those helpers through `a_fa_coat`. After compiling each animation bridge,
`RobeAnimations.number_static_garment_ancestors` gives every such `rg_` joint an
unused part ID in the geometry and in every clip. No controllers are added, so each
wearer keeps its own adapter transform. Wearer roots compiled against the
bridge inherit the IDs by name, which `validate_body_parts` confirms.
`validate_static_garment_parts` fails a bridge that still has a tracked node beneath
an unnumbered garment joint.

Do not copy body tracks onto garment joints instead. The engine keeps channels
that a clip omits from the previous clip: `custom1start`/`custom1lp` (Point
and the carrier for every authored ability animation), the talk clips that
holocom holograms play, greeting, salute, read and drink all rotate `rootdummy`
without positioning it. A mirrored garment root that reset itself to bind while
the body kept a seated, kneeling or knocked-down root offset left the whole robe
standing 0.7m-1m away from its wearer. Layered overlays and runtime animation
replacements likewise drive only the body's own subtree. Binding to the real
bone makes that separation impossible. `validate_garment_body_motion` fails a
build in which any garment wearer joint is not a child of its body bone or has
its own controllers, and `TestSharedRobeFamilies` replays sitting then pointing
with latched channels against compiled models.

`tools/AlignRobeAnimations.py --game-data "<NWN data>" --apply` repairs the
ordinary robe parents before RGB generation. It aligns common clips to the
current body chain, preserves cloth helper motion and geometry, and rebuilds
descendants against their updated parent part IDs. Unchanged binary descendants
receive only ID remapping, including private ID collisions and local tracks;
their geometry, controllers, pointers, and inverse bindings remain unchanged.
Missing legacy robe parents
fall back to the canonical body. Every output must pass mesh, hierarchy, and
skin-binding checks before the batch replaces HAK sources.

The compiler matches part IDs against its immediate parent. The generator
checks the compiled IDs, not only ASCII joint names. Native inherited tracks
are mapped by their original IDs: some stock cloak helpers have different IDs
between animation sources and smaller body roots. The generated root retains
the wearer's animation scale; local source translations are compensated when
moved into an inherited clip so dwarf and halfling animations are not scaled
twice. Tiny rotations are recovered directly from binary quaternions because
the legacy decompiler can round them to identity.

`RobePoseAudit.py` compares the full canonical body subtree and evaluates every
resolved body clip at five phases against the original native animation. It
also verifies each garment's world bind pose and actual weighted-bone inverse
bind bytes. Compiler round-trip validation checks mesh/controller data and
vertex attributes before any generated resource is installed. Run
`python -B -m unittest discover -s SWLOR_Haks/tools -p "TestRobe*.py"` for focused
regressions, and run the complete generator for corpus validation.

Robe generation is a deterministic Python batch; it does not call an AI service.
Compiled robe animation bridges are packaged in `sw_anim_m` and `sw_anim_f`,
selected by their `pm*_raNNN` / `pf*_raNNN` resource names. Wearable body roots
remain in `sw_pt_root`, and attachments remain in `sw_pt_robe`. Both HAK build
configs and the module HAK list must mount these packages. This avoids packing
the whole expanded bridge library into a single archive exceeding 2 GiB.
The CLI rejects HAK inputs reaching that conservative compatibility budget,
including archive tables, before deleting any previous build outputs.
Splitting archives preserves model bytes and supermodel references; it does not
reduce the total inherited animation data or establish in-game load performance.
Ordinary separate robes can inherit animation from their phenotype supermodel.
The RGB roots described above additionally contain independent garment skeletons:
changing only their supermodel would leave the renamed garment joints without
their animation tracks. A catalog audit found different shared-bone rest transforms
in 1,517 of 1,596 original robes, plus cloth bones and local animation overrides.
Do not remove those tracks or merge skeletons without compiled binding and motion
validation; a matching joint name alone is insufficient for this conversion.

Run `python -B tools/GenerateRobeRgbModels.py --apply --game-data "<NWN data>"`
from `SWLOR_Haks`. A current catalog exits after verifying all repository and stock
source/output hashes. `--force` bypasses that no-op for an explicit generation run.
The generator writes `model_builds` records only after validation succeeds. Reuse
requires exact generated source, compiler, immediate compiled parent, validation
code, original inverse-bind source, canonical body, and owned output hashes. An
edited source, output, compiler, or validator invalidates the corresponding proof.
For a wearer root, the parent is its bank's skeleton and part IDs without the clips,
since the compiler copies no clips into the root. An animation release that keeps
the bank skeleton therefore reuses every root and rebuilds only the banks; the
whole-chain pose checks below still evaluate every root against the new clips.
The exception is a bank that gets a new name because something else still inherits
from it (see below): each active root then names the new bank, so it recompiles, and
those changed roots must ship with the banks.
Whole-chain body-pose checks still run during generation even when models are reused.
Staging `compilations.json` records compilation-only checkpoints for interrupted
builds. They require matching source, compiler, parent, original binding data,
canonical body, postprocessors, and output bytes. Resumed compilations still run
every current validation and receive no validated cache record until those pass.
Large dummy banks are exported in bounded, independent validation chunks. Their
joined compiled bytes must match the complete bank, and their native exports
must preserve the full ordered animation inventory and common geometry. This
avoids the legacy exporter's poor performance on very large unsplit banks.
Each shared bridge source is generated once, then its model-name token is replaced
for the allocated resource; controller curves are not regenerated a second time.

Each body keeps one bank name across animation changes. When a family's clips change
(a new or revised body animation), the generator rewrites its installed bank under the
same name, provided every model that inherits from the bank is a wearer it rebuilds in
the same run. Those wearers then compile to the same bytes unless the bank's part IDs
changed, so an animation release ships only the changed banks, and the neck and shoulder
manifests that record root hashes stay current. The bank may gain or lose tail parts;
the generator deletes tails the head no longer chains to. If anything else still
inherits from the bank (a retired phenotype's root, or the unselected wearers of a
`--model` build), the family gets a new name and the old bank stays unchanged for those
models until `PruneRobeAnimationBridges.py` removes it. Retired names are never reassigned.
A family whose older bank is pinned that way can have several banks installed. The
generator then revises the one installed bank that nothing outside the build inherits
from, and allocates a new name only when none, or more than one, is free.
`--update-animation` is the exception: it revises a named clip in the installed bank
without that check, so every model inheriting from the bank gets the revision, retired
wearers included.
The report's `banks_revised_in_place` and `stale_banks` list what happened to changed
families. `banks_revised_in_place` omits banks revised by `--update-animation`; the
build log's `Verified in-place motion revision` lines name those.
The September 2026 corpus measured 4.3 seconds for an unchanged `--apply`, compared
with approximately 121 minutes for the preceding full rebuild. This is a no-op
measurement, not a changed-build benchmark. All 3,256 compiled outputs remained
byte-identical when adopting the validated build cache.

Models built with the legacy compiler could add inverse local translations without composing
their rotations. A rotated skin beneath a translated parent therefore receives
incorrect inverse bone translations; robe 116 was displaced by roughly 1.7m
on human bodies. Compilation previously corrected a mesh only when every used binding
matches that compiler calculation, using `inverse(boneWorld) * meshWorld`.
Unrelated authored inverse bindings remain intact. The repair covers all 40
source variants of robe 116 and their generated RGB roots. Regression coverage
includes an actual compiled rotated mesh, its skinned vertex positions, and a
scan of the complete robe catalog; preserving old inverse-bind bytes alone is
not sufficient to prove correct placement. CleanModels composes these transforms
directly; the current adapter does not apply that legacy postcompile repair.

Robe 236 (Long Duster) keeps the models released with the Combat Upgrade
(SWLOR_NWN #2277, SWLOR_Haks `8a1ab83c7f`). After that release its torso covering
was made rigid (#432), then skinned to the torso with the hood and belt (#455), and its
generated skirts were re-weighted (#539, #549). Players found the result worse than
the released robe, so it was reverted in November 2026.
`SWLOR_Haks/tools/RestoreRobe236Release.py --apply` rebuilds the 16 native phenotype
0/22 models from pinned release blobs and keeps three later corrections: animation part
IDs follow the current coat animation parents; the female Ewok/Ugnaught model keeps its
own sit and sitdown clips as `AlignRobeAnimations.py` aligned them (its released geometry
is recompiled with the aligned clips' exact controller values, because released clips
would fork the animation bridge shared by every female-dwarf robe); and the male
Ewok/Ugnaught right sleeve keeps its forearm cuff weights. Then regenerate the `p??200`
RGB roots from those models with `GenerateRobeRgbModels.py`, so normal bodies draw the released coverings:
a cloth-physics torso panel (rigid on elves) and a hood and belt that ride the torso
joint without skin weights. `BindRobePanels.py --all` skips robe 236, and both panel
tools refuse `--robe 236`. `TestRobe236Release.py` checks the native bytes, part IDs,
generated coverings and these exclusions. Accepted trade-off: the reports behind the
reverted repairs (a September 16 report of the torso panel displaced above the hood,
and a later one of the upper robe displaced after movement or a skill) can recur. The
November live check on all eight bodies showed no displacement after conjure, walking
or idle, but it did not cover every ability clip.

The panel tools still own every other robe. `MakeRobePanelsRigid.py --robe <id>
--game-data "<NWN data>" --apply` removes cloth simulation from static panels whose
dangly constraints are all zero, keeping the authored vertices, materials, transforms,
animation IDs and skin bindings; it skips ASCII targets. `BindRobePanels.py --all
--game-data "<NWN data>" --apply` gives each static attachment in the catalog a single
full weight on its body bone, so it uses the bone-following renderer instead of drifting
after animation changes. New inverse binds come from the compiled world transforms.
Run `TestRigidRobePanels.py` and `TestBoundRobePanels.py`, then rebuild `sw_pt_robe`
and `sw_pt_root`.

Normal-body robe 236 uses the generated `p??200` roots, whether or not the
item has custom RGB. Its skirts are weighted to separate coat helpers, as in the native robe.
An earlier repair weighted them to `pelvis_g`, the thighs and the shins instead, so they
followed the legs in authored ability clips such as Force Leap. Those clips animate the body
but omit the coat helpers. That binding made the coat hug the hips and let long pelvis parts
poke through the back. Once the helpers received engine part IDs (see above), it was retired.
`RobeSkirtBindings.py` now copies the native robe's skirt palettes, bone maps, inverse binds
and weights back onto the unchanged RGB rig. Its rest-shape error is below 1e-7 m. Geometry,
traversal, animation IDs and every other skin stay byte-identical. The trade-off matches the
native robes: in ability clips that omit the coat tracks, the skirt holds its previous pose
while the legs move. The generator applies no skirt policy, so regeneration keeps the native
weights.

Run `python -B SWLOR_Haks/tools/RobeSkirtBindings.py --apply` to repair the existing
catalog, or `--check` to verify it. `TestRobeSkirtBindings.py` checks that all eight
variants use the native coat-helper bones, that the restoration is idempotent, and that
every weighted helper sits below numbered joints.
Rebuild/install `sw_pt_root.hak` together with `sw_anim_m.hak` and `sw_anim_f.hak`:
the helper part IDs live in the animation bridges too, and with older bridges the
skirts stay static. No module repack or C# deploy is required.

SWLOR's custom emote slots (`customN` start, loop and end clips: crouch, kneel, squat, lie
down and the rest) carry no tracks for the robe cloth helpers, so the engine latched the
coat panels, skirt bones and belt flaps in their idle pose and the coat jutted out from the
hips like a board (robe 12 on emotes). `FillRobeEmoteMotion.py` adds orientation tracks for
every untracked cloth helper in those clips of the eight playable-body bridges. Each cloth
chain hangs from its hip anchor, runs over the knee on its side only while that knee reaches
out that side (front cloth forward, back cloth backward), and lies along the floor, toward
the feet when the wearer lies down. Authored cloth tracks, body tracks, other clips and the
skeleton stay byte-identical, and `GenerateRobeRgbModels.py` applies the same fill when it
packages new bridges. Ability clips (`sw_*`) are unchanged: their cloth still holds its
previous pose. Run `python -B SWLOR_Haks/tools/FillRobeEmoteMotion.py --apply` to repair the
installed banks or `--check` to verify them;
`python -B -m unittest discover -s SWLOR_Haks/tools -p "TestFillRobeEmoteMotion.py"` guards
every emote clip of every playable bridge. Rebuild `sw_anim_m.hak` and `sw_anim_f.hak`; no
module repack or C# deploy is required.

Stock body clips also animate attachment joints that have no part ID (part -1), and the
engine applies those tracks by joint name: `belt_g1` repeats the pelvis sway so rigid belts
turn with the hips, and the female clips turn `lshoulder_g`/`rshoulder_g` under the shoulder
pads (pause1, walk, the two-handed clips). Bridge generation maps body tracks by part ID
only (`Library.body_track_names`), so every robe phenotype lost them. Rigid belts (3 to 12,
23 and every other belt that is not a skin) then stayed square to the root while the hips turned under them, offset
and tilted against the robe-free body; skinned belts with part-skin aliases (19, 30, 31,
110 to 114, 153, 223 to 227) are weighted to the pelvis and were unaffected.
`RestoreRobeBodyTracks.py` copies every such track byte for byte, with its -1 part ID, from
the wearer's body clip into the same clip of the eight playable-body bridges, exactly as the
stock clip carries it. Joints whose body tracks never leave the bind pose (`cloak_g`, `head`
and others) are left alone, and garment tracks, other body tracks and the skeleton stay
byte-identical. Keeping part -1 matters: numbering these joints would renumber every robe
root compiled against the bridge. `GenerateRobeRgbModels.py` applies the same restoration
when it packages new bridges. Run
`python -B SWLOR_Haks/tools/RestoreRobeBodyTracks.py --apply --game-data "<NWN>/data"` to
repair the installed banks or `--check` to verify them;
`python -B -m unittest discover -s SWLOR_Haks/tools -p "TestRestoreRobeBodyTracks.py"`
(stock animations from `NWN_GAME_DATA` or the default Steam install) checks every playable
bridge and replays idle, walk and run on a robe wearer against the plain body. Rebuild
`sw_anim_m.hak` and `sw_anim_f.hak`; no module repack or C# deploy is required.

Several chest, belt, pelvis, neck and shoulder parts carry long skirts or capes in the part
mesh: the coat skirts of chests 028, 059, 154, 269 and 310, the skirt belts 019, 110, 112
and 114, skirts in the pelvis family, and the full-length capes of neck 291 and shoulders 260.
Each half of a skirt or cape was weighted to its own thigh and shin, so striding pulled the
halves apart: the back tore open and the legs showed through it. A body part only reaches
the normal body's bones, and a least-squares fit shows no blend of them reproduces robe
236's coat helpers. Four test-server rounds (October 2026) narrowed the binding down:

- Pelvis only: no tear, but a frozen shell the legs strode through.
- Pelvis plus the stock back belt flap (`fb1_g01`, `fb2_g01`, `fb4_g01`), which the walk, run,
  sit, kneel, knockdown and `sw_*` ability clips swing like coat tails: it moved like fabric,
  but hung off to one side when standing. The flaps hang from `rootdummy`, not the pelvis,
  and the stock idles stand in a contrapposto: in `pause1` the root sits 7 cm to the right
  of the feet, the left foot 10 cm forward and out, the right foot back, and the flap leans
  3 to 14 degrees sideways. A coat that ignores the legs hangs with the hips, narrower than
  the stance, its left panel behind the forward leg.
- Each side on its own leg below the hips, the back seam on both thighs and the flap below:
  centred, but the back's upper band followed the thighs while its lower part hung from the
  flap, so it bent at the buttocks into a stiff shell (up to 33 degrees further out than the
  original when standing), and in a run the side panels followed the striding legs into a
  tent while the back stood out level (up to 97 degrees).

For the models it owns in `ChestSkirtBindings.json`, `ChestSkirtBindings.py` keeps the flap-and-pelvis back that moved like fabric and lets
only a share of each side panel follow its own leg (`LEGS`, 60%). Above the hip joints a
vertex keeps the pelvis binding. From the hips to the middle back flap joint it eases onto
the pelvis and, away from a seam (`SEAM` to `SIDE`, 30 to 90 degrees round from the back,
and from the front of a closed skirt), that share of its own thigh, and below the knee its
shin. Over the same band the back flap takes a share that is full at the back and fades to
nothing at the front (`FALLOFF`, 180 degrees), so the side panels trail with the back; a
closed skirt's front hangs from the front tabard flap (`FRONT_FALLOFF`). Vertices on the
body's axis stay on the pelvis (`AXIS`). Chest 269 and belts 019, 112 and 114, whose backs
are cut flared, take 60% of the flap: at full strength they stood out level behind runners.
Capes hang below the shoulders from the stock cloak bones (`CLOAK_COLUMNS`, three columns
of four joints the walk, run and idle clips swing like a stock cloak), split by height and
sideways between the joints around them, and ease back onto the source's torso binding at
the top. Below the hips (capes: below the cloak's second row) the weights depend only on
the bind position, so even uneven source weights move together; the geometry, inverse
binds and bone tables stay as they were, missing bones take free palette slots, and the
bind shape is unchanged.

The engine pairs clip tracks with the wearer's joints by part ID, and the dwarf (Ugnaught,
Ewok) and half-orc (Cathar) roots number their flap and cloak joints apart from `a_ba`, so
neither ever moves on them (client-verified for the flaps). On those bodies a skirt's legs
carry, below the hips, the share the source gave them there on average (`still_share`) and
the pelvis the rest, with a narrow back seam (`STILL_SEAM`, 25 degrees; per style
`still_seam`), and capes keep their original binding.
Bothan female chest 310 is not rebound: its external bone table does not match the `pfe0`
skeleton. Belt 226 and pelvis 198 stay as originally rigged at the test server's request;
the manifest's `restored` list keeps them so.

Human pelvis 034 has a separate owner: `PelvisSkirtBindings.py` and its pinned
manifest. It retains the accepted 2026-10-31 released pelvis 035 rig, original rear
panels, UVs and width, with local front/side position corrections and corresponding
native metadata. Legacy human 035 is protected in the generic manifest's `restored`
list. Do not reapply the generic thigh/flap weights to either human model. Canonical
034 keeps its existing material identity and dye mapping for the 035-to-034 migration;
matching UVs do not make their dye masks interchangeable. Its focused guard is
`TestPelvisSkirtBindings.py`; regenerate part-skin aliases after its recipe changes.
See `GarmentModelRules.md` for the required fit/motion and clipping acceptance checks.

The engine keeps a joint that a clip does not track where the previous clip left it. SWLOR's
custom emotes (`/paraderest` among them) carried no flap tracks, and their libraries'
skeletons lacked the flap joints, so the flaps kept the idle's sideways lean and the
flap-hung skirts hung up to 22 cm to one side in parade rest. `FillEmoteFlapTracks.py`
copies the stock belt and flap joints (`belt_g1` and its chains, with their part IDs and
bind transforms) into the skeletons of the emote libraries `a_ba_non_combat` and
`a_ba_non_combat2`, and gives each of their 145 custom emote clips one rest key (identity)
on every flap joint; the engine only applies clip tracks for joints the animation model's
skeleton carries (client-verified: tracks without the skeleton joints changed nothing). No
other unregistered normal-phenotype part may use these flap joints: belt 226 and pelvis
198, back on their original leg weights, no longer do. The shared tracks also reach the
accepted flap bindings of canonical human pelvis 034. `TestFillEmoteFlapTracks.py`
checks consumers against both the generic and specialized recipe manifests; robe aliases
are checked on their receiving skeletons by `TestPartSkinModels.py`. These consumers change only in
the custom emotes; the dwarf and half-orc roots number their flaps apart and are
unaffected. The custom emotes in the other animation libraries (`a_ba_med_weap`, whose
point-pistol clips another tool owns, `a_ba_int`, `a_fa_int`, `a_ba_dnc`, `a_ba_casts`,
`jedi_anim`), the robe phenotypes' own banks, and stock clips without flap or cloak tracks
(`runfl`, `runfr`, `pausewalkfl`, `pausewalkfr`, injured walks) still hold the previous pose,
as do the cloak bones in every custom emote, as stock cloaks do.
Neck 32 is a hooded cloak built as a dangly mesh fixed to the neck, so it only swayed
around the neck and the striding legs passed through its lower half. `NeckCloakSkins.py`
decompiles it, turns the dangly mesh into an externally skinned mesh with the same geometry,
materials and UVs, keeps the hood and collar on the neck and hangs the cloak from the cloak
bones as above, then compiles it with CleanModels against the wearer's skeleton; every
compiled vertex must sit where the original put it. The dwarf and half-orc bodies keep the
dangly original.

The following numerical tolerances bound specific legacy fixtures, not an acceptable
visible clipping budget. Passing them does not clear an on-screen breakthrough;
`GarmentModelRules.md`'s native acceptance criteria still apply.

`TestChestSkirtBindings.py` measures every rebound model against its original. Over the
walk and run clips the hem of every skirt that reaches below the knee moves against the
pelvis, at most 7% of leg samples show behind a skirt or cape where its bones swing (55%
hip-bound; on flapless bodies no more than the original plus 3 points, or 10%), at most 25%
poke out in front of a closed skirt (originally up to 75%), the 99.5th-percentile edge
stretch stays below 4x (13.7x with the original leg weights), the back panel leans out at
most 65 degrees on average while running, and an open coat reaches at most 30 cm in front
of the hips below the knees (the tent reached 50). Standing (`pause1`, `pause2`) each hem
edge stays within 17 cm of where the original put it beside the feet and the hem at most
20 cm further off-centre (`/paraderest`: 12 and 5 cm), and the back panel leans out at
most 20 degrees more than the original's. `TestNeckCloakSkins.py` checks the neck 32 skins
rebuild byte for byte, keep the hood on the neck and the cloak on the cloak bones, and
cover the legs from behind in walk and run. `TestFillEmoteFlapTracks.py` checks the
emote libraries rebuild byte for byte, change no existing track, carry the flap joints in
their skeletons and hold the flaps straight under the hips in `/paraderest`. The originals
are read from the Git blobs recorded in `ChestSkirtBindings.json`, `NeckCloakSkins.json`
and `EmoteFlapTracks.json`. Other parts with
leg-weighted skirts are unchanged.
Run `python -B SWLOR_Haks/tools/ChestSkirtBindings.py --apply` and
`python -B SWLOR_Haks/tools/NeckCloakSkins.py --apply` (needs CleanModels) and
`python -B SWLOR_Haks/tools/FillEmoteFlapTracks.py --apply`, then
`python -B SWLOR_Haks/tools/GeneratePartSkinModels.py --apply`,
`python -B SWLOR_Haks/tools/GenerateShoulderModels.py --apply` and
`python -B SWLOR_Haks/tools/GenerateNeckModels.py --game-data "<NWN>/data" --apply`, which
renumber the robe-body aliases whose bone mapping changed. Their `--check`,
`CheckNeckModels.py` and the three test modules (stock dwarf and half-orc animations from
`NWN_GAME_DATA` or the default Steam install; a few minutes) guard them. Rebuild
`sw_pt_chest.hak`, `sw_pt_belt.hak`, `sw_pt_pelvis.hak`, `sw_pt_neck.hak`,
`sw_pt_lshoul.hak`, `sw_pt_rshoul.hak`, `sw_cr_creature.hak` and `sw_2da.hak` together
and restart the server,
which reads the renumbered aliases from `partrender.2da`, `shoulderrender.2da` and
`neckrender.2da`.

Robe 236's tint map is built from its original PLT, not the March 2026 revision
(SWLOR_Haks #291) that raised the coat's Leather 1 shade from a mean of 38 to 61 and
made every dye render the coat much lighter. Both genders share that source. The
tint shaders reproduce the native PLT exactly, so a lighter coat means a lighter
source, not a rendering defect. `TestRobe236CoatShade.py` fails if the materials
are regenerated from the brightened PLT.

The catalog audit extends this treatment to every visible static attachment
under a body bone, including nested belts, chest ornaments and leg coverings.
It scans all 7,171 native attachments and RGB roots by mesh flags and hierarchy,
without a robe-number or mesh-name repair list. A September 30 pass bound 696
additional models across 33 robe styles. Moving cloth and independently animated
attachments retain their authored motion; invisible skeleton meshes are excluded.
Constant animation reset tracks count as static only when every controller value
matches the attachment's own bind pose. A different reset remains animated.
Duplicate visible leaves are renamed only after checking animation and skin-bone
references. Scaled static geometry is baked into the skin vertices, with inverse
translations divided by the bone's bind scale, preserving its world shape.
ASCII attachments without existing skins can be compiled and round-trip validated
as a binding reference; ASCII models with existing skins fail closed because their
authored inverse binds have no compiled preservation reference.
Run `BindRobePanels.py --all --game-data "<NWN data>" --apply` from
`SWLOR_Haks/tools` to validate and repair new matching attachments, or use
`--all --audit --game-data "<NWN data>"` for a read-only corpus check. The audit
returns a failing exit code when matching unbound geometry remains. The catalog
regression checks every attachment and every vertex of body-bound child skins
through sampled bone translation, rotation and scale changes. Both
`sw_pt_robe` and `sw_pt_root` must be rebuilt after a repair.

`animation_bridges` in `RobeRgbModels.json` preserves stable shared parent names.
The manifest records generator/source/output hashes, pose coverage, and any
missing animation-source fallback. Missing authored parents use the body's
available clips and are explicitly recorded; they never retain the old unsafe
robe-as-body inheritance path. Regeneration retains validated roots, empty
attachments and animation parents for retired phenotypes so saved creatures
keep their complete dependency chain. Retired bridge names remain reserved.
A body whose base root (`p<gender><race>0`) exists in neither the HAKs nor the base
game cannot be worn, so regeneration deletes that body's generated roots,
attachments and banks. It verifies every one of them, and every dropped tail bank,
before deleting any file. A robe registered only on such a body takes no phenotype.
The unused `b` race letter was
removed this way in November 2026: no `appearance.2da` row used it.
Bridge identities include the generated hierarchy, bind transforms and animation
controllers, so removing one member of a shared family cannot overwrite tracks
still used by a retained root. Legacy names are reused only after their compiled
content is validated against the complete generated source.

The manifest includes `CompileModels.py`, `GenerateTintMapAssets.py`, the stock
robe importer/inventory, `parts_robe.2da`, `tintmap.2da` and `hakbuilder.json`
as required inputs.
Python, JSON and 2DA hashes normalize line
endings for Windows/Linux checkouts; compiled models remain byte-exact.
Generation compares the stock inventory against the installed game's selectable
models before producing outputs. Allocation reserves existing body, attachment
and animation-bridge resrefs as well as phenotype rows, and verifies prior path
and hash ownership before replacing or retaining generated resources. Source
model bytes and generator/catalog input hashes are checked again immediately
before applying compiled outputs; changed inputs require a new generation.
The manifest records those captured hashes, never later versions read during
output copying. Audits also verify each tracked model remains the active HAK
resource and reject new overrides of stock dependencies. The palette
audit validates the entire atlas, including its TGA header, against the
authoritative source checksum.

The catalog currently covers 1,596 normal-body models across 184 robe styles.
Phenotype IDs are a native byte, so generated IDs are reserved in the range
34-255 and are never recycled. Normal body type 0 covers the current authored
NPC corpus; large and mounted body types retain the native fallback. Reserved
rows are internal rendering metadata, not character-creation choices.

Stock KEY/BIF resources must also be included: scanning HAK files alone omitted
robe3 and 97 other selectable stock model variants. Run
`SWLOR_Haks/tools/ImportStockRobeTints.py --game-data "<NWN>/data" --apply`
before regenerating robe roots. The importer preserves HAK overrides, excludes
invalid `parts_robe.2da` rows, compiles affected ASCII inputs, converts missing
stock PLTs, and binds imported variants that use already-converted masks.
`TintMapStockRobes.json` records all 132 selectable stock model names and native
palette choices; the robe audit requires those models in the RGB catalog.
Rebuild the three `sw_tint*` texture HAKs and `sw_tint_mtr.hak` as well when
importing masks. The male and female robe3 assets use Leather1, Cloth1/2, and
Metal1/2; Leather2 has no pixels in those authored masks.

The NWScript `SetPhenoType` command silently rejects IDs above 99 despite the
native byte fields. The renderer uses the typed native API to write the same
two fields as that command (`m_pStats.m_nPhenoType` and
`m_cAppearance.m_nPhenoType`), then requests replication. It does not call an
equipment or stat rebuild. The engine test exercises a catalog ID above 99
and checks that both fields agree.

The model resolver always uses the original body type and robe resource name
for material selection and saved colors. Removing the robe or the last effective
RGB override restores the base phenotype. Saved generated phenotypes normalize
through the reserved table rows, including when a robe is later retired. Mount
phenotypes are not replaced. The renderer changes no equipped item, item property,
model number, ownership, or equip/unequip event; native engine tests verify this
with real event observers and gameplay-state snapshots.

Regenerate after changing a source robe or base skeleton, and rebuild
`sw_anim_m.hak`, `sw_anim_f.hak`, `sw_pt_root.hak`, `sw_pt_robe.hak`, and `sw_2da.hak`
together. Follow the [animation rebuild workflow](../../design/animations/README.md#clothing-animation-bridges)
to stage new bridges, pruned files, and the generated catalog before packaging. The tint generator
keeps derived roots out of material-scope inference and checks their source/output
hash manifest instead. A full client restart is required after installing models
or phenotype tables. The female human robe187 prototype was verified in the
89.8193.37-17 client: all eight converted material instances received exact Cloth1
RGB (205,228,197), and walking/sitting kept skirt, sleeves, hands, and feet intact.
Only surfaces using the selected layer change color; Cloth1 alone does not recolor
the entire dress.

The full catalog was also checked with the male human player switching between
robes 7 and 187. Both outfits were intact in the supplied client views. After
returning to robe187 (generated phenotype 171), a read-only client inspection
confirmed all ten material instances received exact Leather1 and Leather2 RGB
(205,228,197); the cloth channels retained their separate palette values. This
also verifies client rendering with a generated phenotype above 99. Other styles
still require visual spot checks in the client.

## Match material parameter arity to the shader

Declare each palette row with exactly one value, for example
`parameter float rowHair 0.086182`. The shader declares `uniform float rowHair`.
Adding three zeroes to the MTR declaration makes NWN retain a four-component
parameter and upload it with `glUniform4fv`. OpenGL rejects that call for a scalar
uniform with `GL_INVALID_OPERATION`, leaving the shader's row-zero initializer
unchanged. Correct native server rows and successful shader linking cannot detect
this failure.

The script API's `SetMaterialShaderUniformVec4` transport remains valid. With a
one-component MTR declaration, the client reads the first supplied value and uses
`glUniform1f`. The MTR declaration determines the GPU upload size; the script
transport does not require a four-component MTR parameter.

The production GPU test must parse MTR component counts and follow NWN's upload
dispatch. It must reject the former four-component declaration and verify that
authored NPC rows replace shader defaults. A harness that always calls
`glUniform1f` bypasses the defect. Keep atlas pixels and palette IDs unchanged;
the correction belongs in every generated material and in the generator.

After correcting these declarations, rebuild and deploy `sw_tint_mtr.hak`,
then fully restart the client to reload its cached materials. This repair does
not require changing NPC blueprints, repacking the module, or recompiling models.

Generated MTRs declare the active row uniforms, mask dimensions, and applicable
cutout settings. Obsolete RGB and custom-mode parameters are removed when
refreshing materials; declaring uniforms absent from the shader creates repeated
link warnings during model loading.

### Keep head LOD colors current

`HeadLodColorRefresh` replays only the named tint rows of normal-phenotype PCs
whose distinct reduced models are registered in `headloddefs.2da`, generated
from the authored `HeadLodAssets.json` catalog. Ordinary model redirects and NPCs
do not start a scheduler. Each eligible PC's own connected client is an observer,
including when that PC is alone; requiring another PC would leave that player's
own distant head with stale colors. No NPC or empty-area replay runs.

One half-second scheduler per eligible PC replays a captured color and coating
snapshot. Normal color/appearance publications and coating refreshes replace
that snapshot; ticks do not resolve inheritance, read dye locals, or scan effects.
Materials also used by non-head parts are excluded so this refresh cannot take
over equipment dye ownership. Area exit, visible helmets, head/species/gender
changes, logout, destruction, and module reload cancel the old scheduler. The
normal destination-area color publication starts a new eligible session.
Helmet removal also publishes the eligible head's current tint rows in the
post-unequip event and restores its head projection, before the normal deferred
equipment refresh. The module unequip event is too early to inspect the changed
head slot reliably. This removes an avoidable server-side delay, but the Windows
helmet-removal check still shows initial head colors before replay corrects them.
The timing change is not a complete visual fix.

The first transport component retains the exact existing palette coordinate or
encoded RGB scalar. A bounded positive counter in the unused second component
makes an otherwise identical native override record change, so the client applies
it to the active LOD. Keep the MTR declaration scalar: its GPU upload still uses
only the first component. The periodic pass must not reset shaders, write a
wildcard row, rebuild appearance, alter saved colors, or refresh outfit materials.
Settled color matching does not establish transition latency; client checks must
cover zooming, observers, all used layers, palette reset, and helmet/head changes.
The initial appearance of an inactive LOD can still show a cached color until the
next replay. A shorter replay interval alone cannot guarantee a correct first
frame. Record this separately from sustained color divergence when reviewing
client recordings, and do not mark transitions approved from settled screenshots.

The `Tint` native engine tests cover automatic civilian spawn, repeated complete
refreshes, and individual color edits. They inspect the native parameter list,
including the absence of reset records. These checks validate the server state;
visual matching and spawn responsiveness still require a fresh client session.

## Initialize lighting from the final palette surface

NWN's `SetupStandardShaderInputs()` initializes more than texture coordinates
and normals. It also calls `SetupSpecularity()` and caches specularity,
roughness, metallicness, and specular color for `ApplyStandardShader()`.

The tint shaders call standard setup before replacing its diffuse input with
the PLT palette. The engine explicitly supports surfaces with
`texture0Bound == 0`; on that path, standard setup assumes full environment
reflection. Merely assigning the correct `fEnvMapLevel` afterward leaves the
cached lighting metallic. Even when the white placeholder is bound, its color
is not the final palette albedo.

After setting both the palette environment coverage and the final
`FragmentColor`, call `SetupSpecularity(FragmentColor.rgb *
materialFrontDiffuse.rgb)` again, before `ApplyStandardShader()`. Use the same
lighting preprocessor guard as the engine so shader quality modes without
fragment specular lighting still compile.

Preserve the engine's authored specular and roughness maps, material overrides,
palette alpha, and hair cutouts. Disabling specularity globally or editing each
NPC would hide the initialization error and remove intentional material detail.

Dyed metal is the exception (see "Keep dye colors stable"): a bound specular map
replaces the palette's metal reflectance. `PALETTE_SPECULAR_MAPS`
(`GenerateTintMapAssets.py`) lists the maps of the two sets added in haks #529: the
Republic Trooper (chest 99, pelvis 156, shoulders 197, biceps, forearms and hands
101, thighs 121, shins 102, feet 186, helmet 37) and the Havoc armor (chest
316/317, pelvis 270, shoulders 261, biceps 278, forearms 282, hands 267, thighs 269,
shins 272, feet 272, helmet 321). They are about 0.1 to 0.3 on metal and made dyed
metal a pale nonmetallic sheen; players reported both sets as washed out next to
other parts with the same metal color. The generator writes `texture2 null` and
`texture3 null` for listed maps and keeps the normal and illumination maps; material profile
signatures still see the authored maps, so scoped alias names do not change.
`TestPaletteSpecularMaps.py` guards the list and the checked-in materials.

Match the engine's color-space ordering as well: blend the legacy reflection
gray into the palette RGB **before** `ApplyColorSpace`, then perform the optional
environment-map blend in linear space. Mixing gray into already-linear RGB
brightens reflective palette colors when gamma correction is enabled, washing
out dark hair and metal dyes (including female chest 304's two metal layers).
`SWLOR_Haks/tools/TestTintPaletteLighting.py --game-data <NWN data directory>`
compares diffuse and cached specular color against the installed engine's
unmodified `SetupStandardShaderInputs`, using all native palette colors,
shades, layers, shader qualities, lighting modes, and gamma settings. This
shader-only correction requires rebuilding/deploying `sw_shader.hak` and a
full client restart; the palette artwork and character colors stay unchanged.

## Compile against the engine's conditional declarations

The base shader disables normal mapping but still samples `texUnit1` for
optional legacy cutout alpha. NWN's `inc_common` declares that sampler only
when `NORMAL_MAP == 1`, so the base shader must supply its own declaration
under the opposite guard. The mapped variants use the engine declaration.
Missing this declaration causes a shader compile failure when the module loads
the generated materials. Fixing compilation alone does not validate texture
loading or prevent the DDS overread described below.

Compile and link the production vertex/fragment pairs with the installed
engine's complete include tree for each supported shader quality. A material
test adapter that declares extra uniforms cannot validate this contract; keep
its numerical lighting checks separate from the production compilation checks.

## Compile every shader for mobile

Mobile NWN:EE clients compile every shader as GLSL ES 1.00 with `MOBILE`
defined. One shader that fails there breaks its pass: a failing post-process
shader (`fsfbpostpr`) turns the whole 3D view grey while music and the GUI still
work, and a failing tint shader drops every dyed part. Desktop accepts all of
these, so desktop testing never shows them. The post-process pass broke on mobile before
(fixed in haks #557), and the tint shaders broke again when haks #664 added
unguarded derivatives.

- `SWLOR_Haks/tools/CheckMobileShaders.py` compiles every shipped shader with
  glslang in all 24 quality, lighting, keyhole, and gamma configurations. It runs
  in `BuildHaks.cmd`, so a HAK build stops on a shader mobile cannot compile.
  Run it with `--shader <name>` while editing one shader; for an include, that
  compiles every shipped shader that includes it. A complete shader another one
  includes is compiled on its own too, unless it is only included for an older
  client build (`fsflowmap_34`); the skip line names the condition.
- It needs Khronos glslang, and `BuildHaks.cmd` stops without it. On Windows,
  unzip the official `windows-x86_64-release` zip from the KhronosGroup/glslang
  releases (check its published SHA-256), then put its `bin` folder on `PATH` or
  set `GLSLANG` to `bin\glslang.exe`.
- Each run compiles with `#version 100`, `precision mediump float;`, `#define
  MOBILE`, and the client macros, and compiles shaders that use derivatives a
  second time as a driver without `GL_OES_standard_derivatives` would. It prints
  where this prelude may differ from the real mobile one, which a desktop
  install does not contain: precision qualifiers are erased because the desktop
  engine includes misplace them, the engine includes are desktop copies, and the
  fixed macros take desktop values.
- glslang enforces the GLSL ES 1.00 Appendix A limits the stock mobile shaders
  meet (no `while` or `do`-`while`, constant-index sampler, varying, attribute,
  and constant matrix indexing). The stock code breaks the other three: the
  lighting include loops to `numLights` and indexes the light uniform arrays,
  the stock `fs_pltgen` indexes `PLTscheme[int(...)]` as the tint shaders do,
  and the stock post-process pass indexes a local array with a variable. Mobile
  drivers that run NWN therefore accept them, and the check leaves them
  unenforced. A unit test fails once the engine includes meet them.
- Put mobile-only code in `#ifdef MOBILE ... #else <desktop code> #endif` so the
  desktop text stays exactly as it was and dyes are unchanged.
- ES 1.00 has no uniform initializers. A shader that gives a uniform a nonzero
  default declares it bare under `MOBILE`, and every material that uses the
  shader sets the parameter; the check fails a material that relies on a
  desktop-only default, including one declared in a shipped include.
- `dFdx`, `dFdy`, and `fwidth` need `GL_OES_standard_derivatives`: enable it
  under `#ifdef GL_OES_standard_derivatives` and give mobile a fallback for
  drivers without it.
- No implicit int-to-float conversion (`float(worldtimerTimeOfDay)`), no bitwise
  operators, no `#if` on a macro an earlier include has not defined, and no
  `texelFetch`, `textureSize`, `texture()`, or `textureLod` outside
  `#if __VERSION__ >= 130`.
- The engine's own includes are read at run time from the local NWN:EE install
  (`data/base_shaders.bif`): `NWN_GAME_DATA`, `--game-data`, or the default Steam
  `data` folder. Beamdog's shader files are never committed. Without an install
  a direct run skips the shader compile with a message, and `BuildHaks.cmd`
  (which passes `--require-install`) fails. Every run, `--shader` included, also
  checks the materials. After a client update, update
  `BUILD_VERSION` and `BUILD_REVISION` in the script.

## Store a full mip chain in every packed mask

Each generated ATI2/BC5 DDS in `sw_tint0`, `sw_tint1`, and `sw_tint2` stores
every mip level down to 1 x 1. Set `DDSD_MIPMAPCOUNT`, set `dwMipMapCount` to
the number of levels stored, and ship a same-resref TXI containing `mipmap 1`.
`write_packed_dds` does this: shades are box-filtered, and an odd dimension is
filtered by area so its last row or column still counts. A lower level whose
layer ids BC4 cannot encode gets one placeholder id per block, because those ids
are never read. Masks, TXIs, and generated MTRs and models come
from the tools in `SWLOR_Haks/tools/`: change the tool and regenerate, never
hand-edit the output.

A DDS must declare exactly the levels it stores. The installed 89.8193.37-17
client's compressed upload loop derives further levels from the texture
dimensions when mipmaps are enabled, regardless of the DDS mip count. An
NPC-spawn crash dump confirmed a `glCompressedTexImage2D` call requesting the
512 x 512 first mip (262,144 bytes) from a pointer exactly 1,048,576 bytes after
a 1024 x 1024 BC5 base level. That DDS contained no mip payload, and the driver
faulted reading beyond the buffer. So a base-only DDS with `mipmap 1` can crash
the client. Inspection of the installed client confirmed that TXI `mipmap 0`
controls the condition that skips this upload loop.

These textures stay single-level with `mipmap 0`:

- The cloak atlas (`mipmaps=False` in `CloakTintAssets.py`). `fs_cloaktint`
  reads it with a `-10` bias and has no far-shade blend. `CloakTintAssets.py`
  derives that shader from `fs_plt_tinter`, restoring the base-level reads first
  (`BASE_LEVEL_READS`). A new `texture2D(texUnit7, ...)` read in `fs_plt_tinter`
  fails `CloakTintAssets.py --check`, which stops `BuildHaks.cmd`, until the cloak
  shader handles it. The check does not catch a new `texelFetch` read, which would
  sample the whole atlas, so review any such read for cloaks by hand.
- The palette atlas `plt_palette`. Its rows are categories.

Use `python SWLOR_Haks/tools/GenerateTintMapAssets.py --refresh-packed-metadata`
to rebuild the chain and TXIs for existing masks. It leaves each base level byte
for byte the same. Generation, relocation, deduplication, and removal must
preserve each DDS/TXI pair. `tint_dds_layout` in `TestTintShaderMaterials.py`
and the C# corpus test both reject a base-only header, a truncated chain, a
missing TXI, and `mipmap 0`; keep the Python negative controls. Rebuild and deploy
all three `sw_tint*.hak` archives after this repair.

`RobeRgbModels.json` hashes `GenerateTintMapAssets.py`, so any generator edit
fails `GenerateRobeRgbModels.py --check`. Regenerate the robes, or refresh the
hash when the change cannot reach robe output.

## Sample the shade and the layer id differently

A packed mask holds two channels per texel that need opposite sampling. Most
tint bugs come from mixing them up. These rules apply to `fs_plt_tinter`,
`fs_plt_tinter_nm`, `fs_plt_hair_nm`, and the `fs_hav_*` shaders.

- **Red is the shade: average it at a distance.** Up close, read the exact
  base-level shade with `texture2D(texUnit7, wrappedUV, -10.0).r`. Once a texel
  is smaller than a pixel, blend to the mipmapped shade,
  `texture2D(texUnit7, vVertexTexCoords).r`, weighted by
  `far = clamp(max(length(dFdx(texels)), length(dFdy(texels))) - 1.0, 0.0, 1.0)`
  with `texels = vVertexTexCoords * tintMapSize`. A base-level shade at a distance
  picks one texel per pixel, which shows as grain and glitter. A mipmapped shade
  up close averages across a dye border, which makes the border fizz.
- **Green is the layer id: never filter it.** Read it with
  `texelFetch(texUnit7, texel, 0)` under `#if __VERSION__ >= 130`. Halfway between
  two ids is a third, wrong layer. A texel-center `texture2D` read is not enough:
  with mipmaps present, anisotropic filtering (16x is the client default) samples
  several texels even at level 0. Lower mip levels of the green channel are
  never read, so they just keep one id per block.
- **Take derivatives from unwrapped UVs.** `fract(vVertexTexCoords)` jumps at a
  UV seam, and a mip level picked from it there is the smallest one. Sample
  mipmapped reads with `vVertexTexCoords`; the mask repeats.
- **`ResolveTintTexel` takes a texel center.** Fetch that texel with `texelFetch`.
  The smoothing path blends finished colors, never ids or shades.

Known limit: far away, a pixel at a dye border averages the shades on both sides
and colors the result with one layer's ramp, so the border color can blend a
little. It only shows once a texel is smaller than a pixel.

Robes render native palette colors through `useNativePalette`, but they still run
the tint shader, so every sampling bug above shows on them. A robe is the quickest
place to see grain and border fizz.

## Sample reflections isotropically

With the client's Anisotropic Filtering option above 1, the engine's biased
environment-map lookups in `inc_standard` and `inc_lighting` pick a sharper mip
level from the footprint's minor axis. Reflection coordinates come from vertex
normals, so that level changes at every triangle edge and dyed metal breaks into
pale triangular patches (reported on female bicep 61, forearm 58 and hand 63;
every metal dye on every tint-shader part tested showed it). Matte dyes hide it
because they have no environment coverage.

The generated tint shaders (`fs_plt_tinter`, `fs_plt_tinter_nm`,
`fs_plt_hair_nm`, and `fs_cloaktint` through `CloakTintAssets.py`) wrap
`#include "inc_standard"` in a `texture2D` macro under `#if __VERSION__ >= 130`:
biased reads use `textureLod` at the isotropic level
`log2(max(length(dFdx(texels)), length(dFdy(texels)))) + bias`, the level they
have with the option off, and unbiased reads keep the client's filtering. Keep the
wrapper in these shaders, and check reflection changes in the client at 1 and 16
(`--anisotropic-filtering`, `InEngineVisualVerification.md`).

Known gap: `fs_hav_emit` (forearm 282) also has environment coverage and does not
carry the wrapper, so its metal can still show the patches. The other `fs_hav_*`
shaders have no environment coverage. Wrapping `fs_hav_emit` changes its dye
baseline and needs its own before/after captures and owner approval.

## Check a shader or mask change in the client

1. Build the override from the shader versions the live server ships, not from
   `master`. A shader newer than the client's haks can fail to compile and turn
   every dyed part magenta. Find the live version by hashing the shader in the
   client's nwsync cache against `git log` of the file.
2. Put the changed shaders, masks, and TXIs in the game's `development` folder,
   which outranks every hak. Keep a list of what you put there, and remove exactly
   that list afterward.
3. Restart the client fully. A shader change does not show otherwise.
4. Look at a dyed robe from far away (grain), the robe collar up close (border
   fizz), a dyed helmet, dyed hair, and a cloak.
5. Read `logs/nwengineLog.txt` in the game's user folder. `Failed to link material
   custom parameter` for every row uniform means the shader did not compile.
6. Compare with the override off before blaming a change. Split the override
   (masks only, shaders only) to find which half causes a defect.

`GenerateTintMapAssets.py --check`, `GenerateRobeRgbModels.py --check`,
`TestTintMaterialProfiles.py`, and `TestDyeAppearance.py` run anywhere.
`TestTintShaderMaterials.py` and `TestHelmetTintFiltering.py` render through WGL
and need Windows and `--game-data`.

## Smooth dye edges on reported materials

By default `fs_plt_tinter` and `fs_plt_tinter_nm` take each pixel's dye layer
from the nearest mask texel and filter only the shade. The native PLT renderer
filtered the resolved colors instead, so on a converted part every boundary
between two dye layers can render as a texel staircase. Players see this as a
lower-resolution, jagged texture, even though the mask matches the PLT exactly.
Materials listed in `SMOOTH_TINT_MATERIALS` (`GenerateTintMapAssets.py`) get
`smoothTintEdges 1.0`, which resolves the four neighboring texels and filters
their colors like the native PLT. Current opt-ins: helmets 53 and 287, and
neck 267 with its scoped aliases. Every converted multi-layer mask uses the
nearest-layer default, so a new report of jagged dye edges usually needs only
a new opt-in. Confirm it against the pre-conversion PLT before adding one.
`TestHelmetTintFiltering.py --game-data <dir>` guards the opt-in list and
compares each opt-in mask's edges with resolved-color filtering on the GPU.
Rebuild `sw_tint_mtr.hak` after a change and restart the client.

## Draw ProgFX coatings on tint materials

Environment-map visual effects (`progfx.2da` Type 1: stoneskin, greater
stoneskin, barkskin, Shadow Shield, petrify, ice skin) make the client draw a
legacy mesh with the effect's `vdu_tex_*` texture in place of its diffuse.
The client never swaps a texture an MTR binds, so tint materials showed no
coating. Every generated tint MTR therefore binds `texture8 progfx_coat`
(`texture4` on `cloaktint`, whose atlases fill 6-9) and declares
`parameter float progFxCoat 0.0`. Every complete tint refresh writes the active
coat's atlas cell plus one after its shader reset. When the engine applies or
removes a coating visual effect or petrification, `ProgFxCoatRenderer` runs a
complete refresh 0.5 s later: the client reloads the creature's materials for
those effects and drops every shader parameter, dyes included, so writing only
the coat left parts at their default palette rows. `ProgFxCoatEffectHooks`
observes the engine's own visual-effect and petrify handlers: NWNX effect events
skip visual effects, and a DM's `##dm_visualeffect` applies one outside any
script. Without a duration, `##dm_visualeffect 14` applies an instant effect,
which never coats anything, not even a plain creature model; test with a
duration such as `##dm_visualeffect 14 60`. The tint shaders then use the coat as the diffuse color, its
alpha as the environment coverage, and the coat as the vertex-lit environment
map, like the client's legacy path. At zero the palette path is unchanged.

The coat reaches only the materials the server writes. Those are the tint
selections from `tintmap.2da`, plus the undyed materials that
`progfxcoat.2da` lists for a model that binds them: the Havoc lamp box
`havoc_box` on chest 316. Such a material binds the same `progfx_coat` texture
and `progFxCoat` parameter, and its shader (`fs_hav_static`) replaces only the
authored diffuse; the lamp's emission still lights. `HavocGlowAssets.py`
validates the 2DA against its model bindings. The `troopbracer` overlay on
forearm 282 draws only glow pixels, which stay lit, so it binds no coat.

`SWLOR_Haks/tools/ProgFxCoatAtlas.py` builds `sw_vfx/progfx_coat.tga` (4 x 2
cells of 256 texels; hak overrides such as SWLOR's `vdu_tex_grstone` win over
stock). Its cell order must match `ProgFxCoatRenderer.CoatTextures`; a new
coating texture needs a cell in both. The coat lines are kept out of material
profile signatures, so they never rename scoped aliases. Native robe meshes
and worn helmets that render as separate attachments do not receive creature
material parameters and stay uncoated. The client's procedural animation of
`vdu_tex_shade` is not reproduced; the coat uses its static base texture.

## Regression scene and checks

### Cover native body-part texture fallbacks

The native segmented-body loader selects a PLT using the exact model name,
then the same gender and race with phenotype zero, then the same gender with
human phenotype zero. Female parts finally fall back to male human phenotype
zero. Converting the PLT removes that implicit lookup: every eligible mesh in
each affected model must explicitly bind the selected tint material, and the
exact model name must appear in `tintmap.2da` so runtime colors reach it.
The native loader formats part indices with `%03u`; an unpadded texture name
does not precede the padded human fallback in that lookup.

For example, the placed male bounty hunter uses `pme0_shinl249`,
`pme0_shinr249`, `pme0_footl247`, and `pme0_footr247`. Their legacy bitmap names
are `shin` and `but`; the native loader selects the corresponding `pmh0_`
PLTs. All four masks use Leather2, whose authored item palette ID is 23. A
canonical human MTR alone cannot replace the missing racial model binding.

Audit the complete active modular-model corpus through the native fallback
chain. A small list of known NPC parts cannot establish coverage. Once a PLT
is selected, the native loader replaces every mesh surface in the body-part
subtree, including meshes with existing bitmap or material names. Match that
behavior and verify the resulting binary mesh bindings as well as catalog
rows. The GPU regression resolves the reported feet and shins through
the catalog and checks their actual packed masks select Leather2 row 23 with
zero environment-map coverage.

A part whose meshes take different dye masks is the exception. Neck 152 binds
its frames, lenses and collar to their own materials (`p?h0_n152fr`, `ln`, `nk`:
Metal 1, Leather 1, Cloth 1), so the old single neck palette must not replace
them. Their `TintMapSources.json` entries set `explicitMeshMaterial`; the generator
then keeps each mesh's material and writes one `tintmap.2da` row per material.
The source conversion preserves the flag. The lens materials add `transparency 1`
and `sample_framebuffer 1` (and keep `twosided 0`) so the partly transparent
lenses draw after the head; without them, heads with alpha-cutout hair or fur
showed a white fill through the lenses. The generator keeps both directives.

A surviving stock PLT does not protect a stock part that stays in the KEY/BIF
layer. Many stock parts name another part's texture as their bitmap (female
chest 4 names `pfh0_chest001`, belt 5 names `pmh0_belt007`). Once that name is
a generated tint MTR, its non-null `texture0` wins over the selected PLT, and the
part draws the other part's mask on its own UVs. Every such stock armor part of a
playable model family on the normal phenotype (`ContentStandards.md` Characters) is
imported into its part folder and bound to the palette its native lookup selects,
converting that stock PLT when no tint source exists yet. Converting a stock PLT
creates a new MTR name that other stock parts may also borrow, so repeat the
import until `python -B SWLOR_Haks/tools/TestStockPartTintBindings.py --game-data
"<NWN>/data"` reports no borrowed tint maps. Import the stock MDL first and
convert its PLT with `--generate-preserving`; the remaining imports bind through
`--refresh-model-bindings`.

A stock part that keeps its own native PLT renders palette presets but never exact
RGB, and a stock part whose palette is converted but whose MDL stays in the KEY/BIF
layer has no `tintmap.2da` row, so runtime colors never reach it. Every part the
appearance editor offers to a playable body is therefore imported and converted the
same way, and every resolved catalog model must have a `tintmap.2da` row.

PLT replacement changes the underlying diffuse texture, not the existing
SharedMaterial configuration. Preserve the original normal, specular,
emission, transparency, and cutout settings; the fallback PLT's same-name MTR
does not become the new configuration. An authored non-null `texture0` takes
priority over the underlying PLT, so those fixed-diffuse meshes retain their
original material and shader. This also applies to an unresolved texture: the
native renderer binds its missing texture instead of falling back to the PLT.
Resolve original resources using the module's `Mod_HakList`, where the first
entry wins. `hakbuilder.json` controls packaging, not runtime resource priority.

`TintMapMaterialSources.json` records the original MTR declarations, Git
provenance, module priority, and lineage of retired bitmap aliases. Reproduce
it with `CaptureTintMaterialSources.py --check`, supplying the recorded
`hakCommit`, `moduleCommit`, and `convertedCommit` as `--baseline`,
`--module-baseline`, and `--converted-baseline`, plus `--game-data`. When the
repositories are separate checkouts, pass `--module-repo <SWLOR_NWN-path>`;
the default assumes the HAK repository is nested inside the module checkout. Profile
aliases preserve these inputs separately from the selected PLT. Fixed materials
whose names collide with generated tint materials have preserved copies in
`sw_item` and do not appear in the tint catalog.

Use `python SWLOR_Haks/tools/GenerateTintMapAssets.py --refresh-model-bindings`
to regenerate these bindings and their catalog without recompressing textures.
Compile any changed ASCII models before packaging. Rebuild every changed model
HAK together with `sw_2da.hak`, `sw_tint_mtr.hak`, and any changed preserved
material HAK; the server must reload the catalog and the client must reload the
model resources. ASCII models with duplicate node names must be compiled before
binding, so each mesh can be addressed by its unique binary material offset.

### Ship compiled models

`HakBuilder` packages the model bytes already present in each source folder;
the legacy `CompileModels` configuration field does not invoke a compiler.
Leaving converted MDLs in text format makes the client compile them while
loading creatures. The tint asset audit rejects active tint models in this
format.

Install the pinned CleanModels CLI with `SWLOR_Haks/tools/SetupModelCompiler.ps1`,
then use `SWLOR_Haks/tools/CompileModels.py` before packaging changed model folders.
The shared adapter uses CleanModels v4.4.2 from cleanmodels-qt v1.1.7; it does not
patch or run the legacy compiler. `CLEANMODELS` selects a custom install path.
The new compiler hash invalidates generation caches; existing shipped assets
retain their original compiler provenance until explicitly regenerated and validated.
Historical bank repacking records the current audit compiler separately in
`validation_compiler_sha256` and checks current tool fingerprints without
relaxing resource hashes. Cross-compiler motion revisions preserve the original
rig and unselected native components, remapping only candidate animation IDs.
New compiler proofs track MTR contents and unresolved material lookups so
material-only edits invalidate no-op runs, model caches, and checkpoints.
The adapter fills omitted static identity rotations in temporary ASCII inputs
because v4.4.2 otherwise emits non-unit quaternions for those defaults. The bank
reader supports both compiler layouts and relocates parent offsets without
changing controller or event bytes.
Select individual resources with repeated `--model <resref>` arguments, or a
branch's changes with `--since <HAK-base-commit>`. Supply `--game-data
"<NWN>/data"` for stock supermodels. The default run stages and validates;
`--apply` replaces source MDLs only after the entire selected batch passes.
The script also compiles the required ASCII supermodel dependencies.

Legacy sources may need `--repair-legacy-inputs` for omitted neutral UV data or
an unused final constraint. Each repair is recorded. The explicit
`--allow-missing-supermodels` option retains unresolved supermodel names while
compiling the local hierarchy as NWN does; it rejects any skin bone that would
require the missing model. CleanModels preserves authored skin weights, normals,
and vertex colors directly; the adapter no longer tags UVs, patches vertex
arrays, or repairs legacy compiler skin bindings after compilation.

Validation must inspect the binary geometry, UVs, skin weights, vertex colors,
node transforms, and material bindings. A decompile-only comparison is
insufficient: the old decompiler can merge vertices with distinct skin weights
and omit vertex colors. Preserve authored colors and bindings when repairing
legacy exporter omissions; do not substitute default colors to make an audit
pass. Rebuild every affected model HAK and verify its packed MDLs against the
validated source bytes.

The audit also checks exact binary section lengths and bounded node/material
pointers. Ten older robe resources had variable-length renames inside fixed-size
string fields: `pfe22`/`pfo22` robes 027, 172, 174, and 200, plus `pfh22` robes
172 and 174. Restoring their string padding preserves the authored names and
all numeric geometry data. A fallback text scan must never hide structural
corruption in a deployed binary model.

The legacy `pmo0_forel129` source also had an empty dangly `period` value.
Its male human, dwarf, and elf counterparts agree on period 10 with the same
displacement and tightness. Compile it with the explicit, audited repair
`--dangly-period pmo0_forel129:pmo0_forel129g:10`; this fills the missing value
and must never overwrite a supplied value or become a general default.

Keep restored geometry and its palette mask paired. The base male hand models
`pmh0_handl001` and `pmh0_handr001` use master geometry and require master's
256-by-256 masks; retaining the earlier stock 64-by-64 masks changes their
shading. The existing base male feet still use their matched stock models and
masks. The material-profile tests protect both pairings.

### Neck skins on robe skeletons

External neck skins index bones by depth-first skeleton traversal, not animation
part number. Inline robe bones shift that traversal. `neckrender.2da` selects
compiled aliases whose bone tables match the wearer's actual root, preserving
the original vertices, weights, inverse binds and material names. Both naked
neck packets and equipped armor packets use these aliases; saved armor, body
stats and outfit selections retain their authored IDs. The equipment packet
hook restores the original field immediately after the synchronous writer.

Garment joints must stay beneath their body bones, so each robe would otherwise
shift later body nodes by a different amount and need its own aliases.
`GenerateRobeRgbModels.py` inserts empty `rp_` dummies before body nodes until
every robe body of one base body (for example all `pfh` robes) has the same
body-node indices. One alias per source neck then serves all of them; the
generator fails if any robe body breaks that layout. Aliases skip the stock
skinny and horse-rider phenotypes (1, 3, 5, 6, 8), which no SWLOR creature
uses. Regeneration deletes unused aliases and keeps their IDs reserved in
`NeckModels.json` so an ID never renders a different neck.

After changing body roots, robe bodies, neck meshes or phenotype fallbacks, run
`python -B SWLOR_Haks/tools/GenerateNeckModels.py --game-data "<NWN>/data" --apply`,
then repeat with `--check` and run `TestNeckModels.py --game-data "<NWN>/data"`.
The HAK build rejects stale source/output hashes, a deleted repository input,
and edits to the generator, skin remapping, or model parser code. Generated aliases must stay
excluded from tint source discovery: they share the source neck's materials.
Rebuild `sw_pt_neck.hak` and `sw_2da.hak` and deploy the matching server assembly.

### Other part skins on robe skeletons

Chest, pelvis, belt, hand, shin and shoulder meshes can be external skins too,
with the same traversal problem (female human pelvis 10 under robes 20, 21 and
236 bound its thighs to `rp_` spacers; the male one bound to cloak bones).
`SWLOR_Haks/tools/GeneratePartSkinModels.py` covers every modular armor slot
except necks and male human shoulders, which keep their own generators. It
resolves each robe body's part through the phenotype default chain, compares
the source's bone table with that body, and emits one compiled alias
(`<prefix>0_<part><id>`, IDs from 1000) per source and mapping. Robe bodies
of one family share a layout, so `partlayout.2da` maps each robe body to a
layout and `partrender.2da` lists that layout's aliases; the tables stay
small and the aliases cost about 142 MB. ASCII parts are compiled by the
engine and none are external skins.

`PartSkinModelRenderer` projects only the equipped armor's parts in the item
appearance packet; saved armor keeps authored IDs. Naked body parts are not
projected: the appearance editor and droid records read those IDs directly.

After changing robe bodies, base bodies or part meshes, run
`python -B SWLOR_Haks/tools/GeneratePartSkinModels.py --apply`, then `--check`
and `python -B -m unittest TestPartSkinModels` from `SWLOR_Haks/tools`. The
HAK build runs `--check`, which re-plans from the current sources. Rebuild the
`sw_pt_*` HAKs that gained aliases and `sw_2da.hak`, and deploy the matching
server assembly.

### Exercise the reported NPCs

The placed Bounty Hunter and Force Sensitive Civilian in `ooc_area` exercise
this failure. Their materials include `pme0_head056` (Rodian face and hat),
`pmh0_pelvis102`, `pmh0_legl104`, `pfh0_head121`, and `pfh0_robe187`.
These are already registered tint materials; no NPC appearance changes are
needed.

Run `python SWLOR_Haks/tools/GenerateTintMapAssets.py --check` and the relevant
`TintMapReviewTests` after changes. On Windows, run
`python SWLOR_Haks/tools/TestTintShaderMaterials.py --game-data "<NWN>/data"`
to compile the production shader pairs and exercise the installed engine's
material function on the GPU, including actual compressed NPC texture draws
and negative controls for unsafe DDS/TXI metadata, the missing sampler, and
metallic lighting failures. Rebuild `sw_shader.hak` and load it in a
fresh client session for visual verification. Shader-only changes do not
require changing the module's existing HAK list or regenerating tint maps.

The deployed module must actually list `sw_tint_mtr`, `sw_tint0`, `sw_tint1`,
and `sw_tint2`. Files merely present in the HAK directory are not loaded.
The runtime model registry can still report success because `tintmap.2da`
lives in `sw_2da`, independently of the material and mask HAKs.

After changing the module HAK list, run the CLI with `--pack
".\Star Wars LOR v2.mod" --no-prompt` from `Module` and deploy that rebuilt
module. The normal `DeployBuild` operation copies the existing packed module;
it does not repack changes to `module.ifo.json`. An old module paired with
converted model HAKs can therefore leave custom NPCs without any texture or
material, while stock player parts still render.
