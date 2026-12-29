# Weapon hand fit

How a held pistol or rifle is seated in each playable hand, and how to change it. Players never adjust this themselves.

## How it works

- Pistols and rifles are fitted to one body, the male human (`pmh0`). Fit a weapon model to that body only (see [BlasterModelImport.md](BlasterModelImport.md), "Hand fit", and [RifleModelImport.md](RifleModelImport.md)).
- Every other body carries the weapon hook in a hand of another size and place, so the same weapon sits beside, above or below the hand. `WeaponHandFitCatalog.cs` records how far to move the weapon, in metres, in weapon space (barrel -Z, grip -Y, +X toward the right palm):
  - `Bodies`: one move per body and side, keyed like `pfd0_handr`. A hand style without its own entry takes it.
  - `Hands`: a move for one hand model, keyed like `pfh0_handr204`. It replaces the body's move.
  - `RifleHands`: a right hand whose rifles and cannons must not follow its pistol move. `RifleMove` is applied to this value instead. Only the male Mon Calamari hand has one: its pistol move would lift a rifle off the support palm.
- `WeaponHandFit` applies the move to pistols held in either hand and to a held rifle or cannon whenever the creature's appearance is refreshed (equip, spawn, area entry, appearance edits). It looks up the hand model the creature shows, so a glove that replaces the natural hand is used. An unequipped weapon carries no move. The move is added to the item's base transform and tracked on the item, so a transform something else set on the item survives.
- The move depends on the hand and on whether it holds a pistol or a long gun, never on the individual weapon. Do not add per-weapon or per-player moves. A weapon that sits wrong on the male human is a model fault; fix the model.

Playable bodies: `h` human frame (most species), `e` elf frame (Bothan, Rodian, Wookiee), `d` dwarf frame (Ugnaught, Ewok), `o` half-orc frame (Cathar), `z` droid frame; `m` and `f`; normal phenotype only. A species' natural hand is the first entry of its `RightHand` list in `Feature/AppearanceDefinition/RacialAppearance`.

## Where the moves come from

The standard is the same hand style on the male human: wherever the handle rests on `pmh0_handr009`, it should rest on every other body's hand 009. A male human hand normally has no move. The exceptions are hands that hold the handle badly on the male human itself (the Mon Calamari hand needs the gun 12 mm further back, toward the web of the thumb, and the bare left hand sits 27 mm higher on its hook than the bare right one): each carries a reviewed `Hands` entry, and every model derived from it inherits that.

- **Derived.** Almost every hand model on another body is the male human's model, scaled and shifted for that body. `tools/WeaponGripFit.py` finds that scale and shift (exactly when both models share their vertices, otherwise by laying one surface over the other, which it trusts while the surfaces stay within 4 mm on average) and carries one point across it: the place where the back of the handle rests against the heel of the hand. The move is how far that point travels. Female and non-human models that cannot be tied to the male human directly are tied to it through their own human-frame model.
- **Body move.** `Bodies` holds the median derived move of a body and side. Hands whose derived move is more than 3 mm from it get a `Hands` entry.
- **By eye.** A hand with no model on the male human to compare with (the Cathar, Wookiee and droid hands, and a few odd parts) cannot be derived. It takes its body's move unless the client shows it needs its own. The entries judged this way are commented in the catalog. Judge them in the client, not on a sheet: a drawing resolves about a centimetre and several of these were off by two or three.
- **Which wins.** A move derived from shared vertices is exact; the check holds the catalog to it within 5 mm. The exception is a left hand with its own `Hands` entry and a right hand of the same style to compare with: only the left-hand limit below applies to it, even when its derived move is exact. A move found by laying surfaces over each other is an estimate, so an entry reviewed in the client outranks it (the Mon Calamari female hand is one).
- **Left hands** are derived on their own, then compared with the same body's right hand of that style. The left and right hooks mirror each other, but some left hand models sit elsewhere on theirs: the male human, elf, dwarf and half-orc bare hands (001) sit 27, 18, 34 and 41 mm higher. The female human, elf and half-orc ones sit about 5, 12 and 10 mm lower, and the female dwarf and droid ones are level (all measured between the middles of the two hands' bounds). Their entries replace moves that had put the handle too low, or through the back of the hand. A left hand whose derived move is more than 8 mm from where the right hand holds the handle takes the right hand's hold, and may then be nudged up to 8 mm to rest the handle on the palm instead of inside it. `check --derived` reports any left hand more than 8 mm off; exactly 8 mm passes.
- **What no move can fix.** The hands are rigid. On a gun with a neck thicker than the closed index finger, the fingertip still passes through the neck behind the trigger. Do not loosen the whole grip to clear it. Gloves that are solid blocks, such as 100, always swallow the handle. These moves apply to pistols only; rifles use the right-hand entries.

Most glove styles have open fingers, and several hand parts are mittens, claws or stubs. They cannot close around a handle and are not meant to. For them the handle lies in the palm in the same place as on the male human. Do not add entries to chase finger contact.

## Rifles

A held item takes one fixed move, but the rifle clips do not hold the weapon one way: the idle clip (`xbowr`) leaves the weapon hook at rest, and the ready and attack clips (`xbowrdy`, `xbowshot`) turn it about 54 degrees against the hand (about 43 on the female dwarf and half-orc frames). So the same hand needs a different rifle move in each. `WeaponHandFit.RifleMove` uses the midpoint: the part of the move along the turn's axis is exact in every clip, and the rest is off by less than half of what it was (at most 9 mm).

The support hand must follow the rifle. `SWLOR_Haks/tools/GenerateRifleHoldAnimations.py` solves each body's support arm for the rifle move of that body's `Bodies` entry (`WEAPON_MOVES` in the generator). A hand with its own `Hands` entry moves the rifle a little differently, so its support palm sits off by that difference. When a pistol move would carry the rifle visibly off that palm, give the hand a `RifleHands` entry instead of changing the banks. Keying the weapon hook in those banks is not an option: it would split the shared robe `rhand` joint.

When a right-hand `Bodies` entry changes, update `WEAPON_MOVES` and regenerate the banks; `check` fails while the two disagree. The steps, from `SWLOR_Haks/tools` with a full haks checkout:

```powershell
python GenerateRifleHoldAnimations.py --game-data "<NWN>\data"                 # writes the banks as ASCII
python CompileModels.py --model a_rfl_pfh0 ... --game-data "<NWN>\data" --apply # one --model per bank
python GenerateRifleHoldAnimations.py --game-data "<NWN>\data" --finalize
python GenerateRifleHoldAnimations.py --game-data "<NWN>\data" --update-robe-banks --baseline <revision> --apply
python -m unittest TestRifleHoldAnimations TestAnimationBankSources
python ExtendRobeAnimations.py --check --game-data "<NWN>\data"
python GenerateRobeRgbModels.py --check --game-data "<NWN>\data"
```

`--baseline` is the git revision whose rifle banks the robe banks hold now (normally `HEAD` before the change is committed). Bodies whose move did not change come out byte for byte the same.

## Reviewing and changing a move

`tools/WeaponGripFit.py` works from the compiled models, without the client. It needs numpy, scipy and Pillow, and the hak folders `sw_pt_rhand sw_pt_lhand sw_weapon sw_pt_root tools` (`git -C SWLOR_Haks sparse-checkout add ...`). Without `tools`, `check` cannot compare the rifle bank table and says so.

```powershell
python tools/WeaponGripFit.py derive --body pfd0                               # derived catalog lines for a body, both sides
python tools/WeaponGripFit.py check                                            # names, limits, rifle banks
python tools/WeaponGripFit.py check --derived                                  # also every hand against its derived move (minutes)
python tools/WeaponGripFit.py sheet --output C:\Temp\grip                      # default hand of every body
python tools/WeaponGripFit.py sheet --hand pfd0_handr209 --output C:\Temp\grip # one hand
python tools/WeaponGripFit.py sheet --hand pfd0_handr209 --move 15 0 0 --output C:\Temp\grip   # try a move (mm)
python tools/WeaponGripFit.py weapons --class wbwxl --output C:\Temp\grip                    # every rifle model in the reference hand
```

The moves assume each weapon is fitted to the male human. `weapons` draws every model of a class (`wbwsh` pistols, `wbwxl` rifles, `wbwxh` cannons) in that hand, so a model whose grip is not in the fist stands out. Run it when weapon models are added. A tile is small: before calling a model wrong, draw it large with `sheet --weapon`. A straight stock, a wire stock or a wide tube that passes through the fist is held correctly even though no grip shows, and so is a grip wider than the fist. A model is wrong when its grip or stock lies in front of, behind, above or beside the fist; fix it by moving the model's root or the nodes under it, never with a catalog entry and never by resizing the gun. Then look at that model in the client, before and after: offline drawings are not evidence. Switch the held weapon's parts the way the appearance editor does (`EquippedItemAppearance.Set` for the colour, then the model, then `Refresh`); a combined part number through `CopyItemAndModify` does not work. A blueprint's `ModelPart` value is model * 10 + colour. Part 0 (`_m_000`) is drawn only on an item whose blueprint carries it: the appearance calls cannot set colour 0, and the game then shows the base item's default model instead. To see a part-0 model, spawn an item whose blueprint has that part. Some pistol sets (131 to 133) keep the handle in the bottom part, so check a blueprint's whole combination, not only its middle part.

A sheet tile shows the side view, the view from below, and two cuts across the handle (hand outline in brown, pistol in blue), once without a move and once with it. In the cuts, +X is to the right and the barrel side is up. A drawing resolves about a centimetre; use it to catch a weapon that sits outside the hand, not to tune a derived move.

1. A new or changed hand model: run `derive` for its body. Copy the lines that differ from the catalog. `check --derived` must list nothing new. It allows 5 mm from the derived move, or up to and including 8 mm from the right hand's hold for a left hand with its own entry (see **Which wins**).
2. A hand listed under `by eye`: draw it with `sheet --hand`. If the handle lies in the palm or the fist's opening, change nothing. Otherwise try moves with `--move` and add a commented `Hands` entry for both sides.
3. Run `check`, rebuild (`dotnet build SWLOR.Game.Server.Tests -p:RunPostBuildEvent=Never -v q -clp:ErrorsOnly`), then `dotnet test SWLOR.Game.Server.Tests --no-build --filter "FullyQualifiedName~WeaponHandFitTests"`. The tests read the built catalog, so an edit is not tested until it is rebuilt. The engine test category `WeaponHandFit` covers applying and removing the moves in the server.
4. Confirm in the client for each body you changed (see [InEngineVisualVerification.md](InEngineVisualVerification.md), "Server behavior"): the offline drawing shows the rest pose only.

## Not covered

- **Melee weapons and Power Gloves.** Power Gloves have their own fit (`PowerGloveFit`).
- **Wide (large phenotype) bodies.** They are not playable and get no move.
