# Item appearance rules

Read this before creating or changing an item blueprint, appearance catalog, generator,
or migration that assigns item models.

Wearable mesh, skinning and animation edits also follow
[GarmentModelRules.md](GarmentModelRules.md), including baseline preservation,
clipping checks and dependent robe/part-skin regeneration.

- Choose an existing model appropriate to the item's base type and confirm its actual
  appearance in the NWN client. A model number or an item's display name does not prove
  what it looks like. Use the relevant appearance definition under
  `Feature/AppearanceDefinition/ItemAppearance/` as the catalog of player choices.
- **Armor torsos 240 and 341-348 belong to astromech Chassis Plating.** 240 is the plating's own number: it has an
  inventory icon (`ip?_chest240.plt`) and no model on any body. A client that has to load a model for 240 draws no
  barrel, so the server sends a worn plating to clients as 340 plus the wearer's barrel design
  (`AstromechBody.GetWornTorso`, `AstromechPlatingProjection`). 341-348 are the eight barrels under those numbers,
  with the plating icon, written by `tools/AstromechPlatingTorsos.py` (run it after a barrel model or the plating
  icon changes). Never add a chest model numbered 240 or 341-348 for any other body, never offer these numbers in an
  armor catalog, and never put 341-348 on an item (`AstromechBody.PlatingTorso`, `BlasterModelImport.md`).
- **The other astromech modules own four model numbers each, for their inventory icons** (`MODULE_ICONS` in
  `tools/GenerateAstromechModules.py`): helmet 200-203, gloves 200-203, bracer 200-203, boots 200-203 (all three
  parts), belt 200-203, amulet 140-143, ring 240-243 and cloak rows 200-203. A module keeps the humanoid piece's
  base item, so the number is all that makes it show a droid part. Never give one of these numbers to a humanoid
  item, a model or an appearance catalog, and never put a humanoid icon under one
  (`AstromechModuleIconContentTests`, `tools/BuildAstromechModuleIcons.py`). A helmet or cloak icon must be a
  palette texture (PLT): the client draws nothing for a helmet icon of any other kind and a stock cape for a cloak.
  So a Sensor Package and a Deflector Emitter also wear the two dyes their icon was drawn in (first metal, first
  cloth); changing those dyes tints the icon.
- **Helmet model 223 (`helm_223`) is Darth Revan's mask and hood. Never use it for
  dungeon loot, crafted gear, quest rewards, store stock, generic NPC gear, or migration
  fallbacks.** The existing `Module/uti/revan_mask.uti.json` is an NPC-only prop marked
  `NO_ECONOMY`; it is the sole reserved use. Do not copy its model onto other items or
  add it to player appearance choices. Standard visor model 110, already used by
  `scav_visor` and `cox_visor`, is the replacement for the affected crafted visors.
- For helmets (`BaseItem` 17), keep `ModelPart1` and `xModelPart1` consistent. The
  extended word field takes precedence when present; changing only the byte field can
  leave the old appearance active. Models above 255 require the extended field and the
  byte fallback used by existing blueprints; never truncate an extended model to a byte.
- Every armor part the catalog offers must have a model for each playable body (`h`, `e`,
  `o`, `d` for both genders; `z` uses the droid catalog). The editor hides a part whose
  model is missing for the wearer, so a gap silently removes the choice for that species.
  `SWLOR_Haks/tools/GenerateRacialPartVariants.py` refits missing variants from the human
  donor the native palette lookup already selects (manifest `RacialPartVariants.json`);
  run it with `--apply`, then the tint, part-skin, neck, robe RGB and robe cloak generators,
  and keep `--check` green. Racial body parts (201-214, 251) stay species-only. A style
  with no model on any body does not belong in the catalog; `ArmorPartCoverageTests`
  requires both the model and the tint row for every other style.
- A body's own part model that borrows another model's texture must share that model's UV
  layout; a mesh laid out for a different texture renders white, black or scrambled patches.
  Replace such a variant by listing it in `RacialPartVariants.json`, which refits the donor.
  Stock bodies draw the human part's texture, so a body left on the stock mesh after the human
  part gets a new design shows this; `SWLOR_Haks/tools/RacialPartCoverage.py --check` (stock
  art required, `TestRacialPartCoverage.py`) fails on any such part not in its known-gaps list.
- Armor styles 0, 1 and 2 all display the wearer's own body part on every slot; the engine never
  draws models 001 or 002 for them, whatever a preview picture shows. Those models appear only as
  a creature's body part (armor 1 on body part 2 shows model 002). Players have no shoulder or belt
  body part, so those slots show nothing at 1 or 2: the catalog omits both styles there, and
  `ArmorPartAppearance` repairs saved armor to 0 when it is worn. Other slots show the bare body.
- Styles 1 and 2 add no armor part on any body (human, elf, half-orc, dwarf and droid models), so per
  Xisifer's rules every armor part list offers 0 ("None") for every playable species and gender, and
  none offers 1 or 2 (`ArmorPartCoverageTests.EveryPlayableBodyOffersNoneOnEveryArmorPart`). Saved
  armor and blueprints keep 1 and 2 and are not moved: SWLOR binds dyes to the material named by the armor part number, so moving them would recolor
  the pelvis (cloth dye on the underwear), the female human chest and droid parts (metal dye on
  chrome), and body part 2 on human necks, hands and feet. The editor accepts a saved 1 or 2 on these
  slots (`ArmorAppearanceCatalog.AcceptsSavedStyle`) and shows it as "None", which shows the same body
  part; the item keeps its value until the player picks a
  part. Body-part lists (Appearance tab) still offer 1 and 2, so their names stay.
- `RetiredAppearances` lists the armor parts, heads, helmets and cloaks removed from the haks to shrink
  them (none was used by a player, NPC, blueprint or DM template in the 2026-11-13 production data).
  Their parts 2DA and `cloakmodel.2da` rows are retired in place; never offer them again or reuse
  their numbers for new art (`RetiredAppearanceGuardTests`). Player migration 26 (retired) moved
  anything still on one to the bare option, the race's first head, helmet 1 or the Plain cloak.
- `RetiredWeaponParts` lists weapon parts removed from the haks because another part had the same
  geometry and textures (greatsword middle 42, Disc Guard, and top 104, Saw Blade). Server migration 32
  and player migration 27 (retired) moved saved weapons, and the part the editor remembered as a weapon's
  own, to the part each duplicated; blueprints use that part. Never offer the retired numbers again or
  reuse them for new art (`RetiredAppearanceGuardTests`).
- Every catalog part needs a `tintmap.2da` row so palette and exact RGB colors reach it.
  Stock parts are imported with their stock PLT and converted like hak parts; a part that
  only has fixed artwork gets an authored palette from
  `SWLOR_Haks/tools/GenerateAuthoredPartPalettes.py` before `--generate-preserving`.
- Quarterstaff parts 62 (model 6, color 2; editor part 206) in every role are the Tusken Gaderffii,
  used by the Tusken weapons and the Sandstorm Gaderffii loot. A weapon revamp must keep that look in
  those slots rather than replace them with a copy of a generic part (`GaderffiiAppearanceTests`).
- Check embedded item instances in creature equipment, stores, containers, and area
  JSON as well as standalone `Module/uti` blueprints. Update any generator or migration
  fallback that could recreate a prohibited appearance. Preserve stats and item identity.
- Moving a player blueprint to another appearance changes only new copies. Add the old and
  new parts to `ItemAppearanceCatalogMigration.Revisions` so owned copies follow in the
  release's combined item visit. A copy converts only while every part the blueprint changed
  still holds its old value.
- Run `HelmetAppearanceTests` and, when changing its fallback catalog,
  `HeadgearSlotMigrationTests`. Follow `InEngineVisualVerification.md` for actual client
  screenshots. Migration behavior also requires the engine coverage in `EngineTesting.md`.

Blueprint corrections require a module repack and deployment. Migration changes also require
a C# server deployment. Player migration 23 and server migration 28 repaired model 223 on the
affected visors during their combined artwork, type and loot-stat visit, including the Foundry
correction and saved root icons, the appearance editor catalog moves and the Arkanian Dragon
Breastplate revision. Production has run both; server migrations through 29 are retired, and characters
not yet upgraded receive migration 23 at the next boot. Saved DM creatures receive the model
correction within their existing artwork visit, retaining authored stats and equipment slots.
Valid custom models and the reserved NPC prop remain untouched. Keep the appearance, type and
stat corrections in one combined visit per release rather than adding another pass; a later
stored-item correction goes into the next release's stored-item sweep (`Migrations.md`). Player migration 26
and server migration 31 gave owned Sandstorm Gaderffii staffs their look back in their enzyme and
building-icon visit; production has run both, and both are retired.
