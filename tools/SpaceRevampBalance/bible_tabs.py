"""Write the W0 space revamp tabs into the Design Bible at the zip/XML level.

usage: python bible_tabs.py           (run checks.py first; it writes the Space Balance tab from checks.md; trade.py --check too)
       python bible_tabs.py --check   (exit 1 when a tab differs from the workbook; writes nothing)
       python bible_tabs.py --income  (prints the W11e income summary as Markdown; reads no workbook)
Every untouched zip entry is copied byte for byte. Re-running replaces the six tabs in place.
"""
import html
import json
import re
import shutil
import sys
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import cloak  # noqa: E402
import model as m  # noqa: E402

WORKBOOK = m.REPO / "design" / "bible" / "SWLOR Design Bible.xlsx"
LAYOUT = m.REPO / "tools" / "CombatUpgradeBibleWorkbookLayout.json"
CHECKS = m.HERE / "checks.md"
HEAD, BODY = 369, 370
NS = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
REL_NS = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
STATUS = "Dev Status: Proposed (space revamp W0 draft). Replaces the live tab at release; values are simulator-checked on Space Balance (Revamp)."


def col(i):
    s = ""
    i += 1
    while i:
        i, r = divmod(i - 1, 26)
        s = chr(65 + r) + s
    return s


class Sheet:
    def __init__(self, name, widths):
        self.name, self.widths, self.rows, self.n, self.merges = name, widths, [], 0, []

    def row(self, values, style=BODY):
        self.n += 1
        cells = []
        for i, v in enumerate(values):
            if v is None or v == "":
                continue
            ref = f"{col(i)}{self.n}"
            if isinstance(v, bool):
                v = "Yes" if v else "No"
            if isinstance(v, (int, float)):
                v = round(v, 3)
                cells.append(f'<c r="{ref}" s="{style}"><v>{v}</v></c>')
            else:
                cells.append(f'<c r="{ref}" s="{style}" t="inlineStr"><is><t xml:space="preserve">{html.escape(str(v), quote=False)}</t></is></c>')
        self.rows.append(f'<row r="{self.n}">{"".join(cells)}</row>')

    def title(self, text, style=HEAD):
        self.row([text], style)
        self.merges.append(f"A{self.n}:{col(len(self.widths) - 1)}{self.n}")

    def note(self, text):
        self.title(text, BODY)

    def blank(self):
        self.n += 1
        self.rows.append(f'<row r="{self.n}"/>')

    def table(self, headers, rows):
        self.row(headers, HEAD)
        for r in rows:
            self.row(r)
        self.blank()

    def xml(self):
        cols = "".join(f'<col min="{i + 1}" max="{i + 1}" width="{w}" customWidth="1"/>' for i, w in enumerate(self.widths))
        merges = (f'<mergeCells count="{len(self.merges)}">' + "".join(f'<mergeCell ref="{r}"/>' for r in self.merges)
                  + "</mergeCells>") if self.merges else ""
        return ('<?xml version="1.0" encoding="utf-8" standalone="yes"?>'
                f'<worksheet xmlns="{NS}" xmlns:r="{REL_NS}"><sheetPr><pageSetUpPr/></sheetPr>'
                f'<dimension ref="A1:{col(len(self.widths) - 1)}{self.n}"/>'
                '<sheetViews><sheetView showGridLines="0" workbookViewId="0">'
                '<pane ySplit="2" topLeftCell="A3" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>'
                '<sheetFormatPr defaultColWidth="12.63" defaultRowHeight="15"/>'
                f'<cols>{cols}</cols><sheetData>{"".join(self.rows)}</sheetData>{merges}'
                '<pageMargins left="0.3" right="0.3" top="0.5" bottom="0.5" header="0.2" footer="0.2"/></worksheet>')

    def layout(self):
        return [{"min": i + 1, "max": i + 1, "width": w} for i, w in enumerate(self.widths)]


def pct_text(d):
    names = {"hull": "max hull", "shield": "max shield", "cap": "max capacitor", "speed": "speed", "cargo": "cargo",
             "shieldregen": "shield regen", "dmg": "weapon damage", "explosive": "explosive damage", "crit": "Critical Rate",
             "repair": "repair amount", "yieldpct": "mining and salvage yield", "range": "weapon range", "scan": "scan strength"}
    out = []
    for k, v in d.items():
        if k in names and v:
            out.append(f"{'+' if v > 0 else ''}{v}% {names[k]}")
        elif k in ("acc", "ev", "df", "res") and v:
            out.append(f"{'+' if v > 0 else ''}{v} {dict(acc='Accuracy', ev='Evasion', df='Defense', res='all resistances')[k]}")
    return ", ".join(out)


def thirds(n):
    """Thirds of an HP step as text: 1/3, 2/3, 1, 4/3."""
    return str(n // 3) if n % 3 == 0 else f"{n}/3"


# -----------------------------------------------------------------------------------------------------------------
def starships():
    s = Sheet("Starships (Revamp)", [24, 11, 12, 12, 7, 7, 7, 12, 8, 8, 10, 9, 8, 8, 8, 9, 9, 8, 9, 9, 26, 60])
    s.title("Starships (Revamp): hulls, roles, manufacturers and the 50 player ships")
    s.note(STATUS)
    s.blank()
    s.title("Ship stat rules")
    T = m.T
    s.table(["Rule", "Value", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "", "Notes"], [
        ["Piloting rank", "Gates hulls and modules; sets built-in hull, shield, Defense and Evasion", *[""] * 19, "Piloting gates hulls and modules through RequiresSkill item properties, and the pilot's rank sets the hull's built-in hull, shield, Defense and Evasion (next rows). Every other ship stat comes from the hull, modules, attributes and perks."],
        ["Built-in hull and shield", f"HP step at the pilot's Piloting rank (rounded down to 5, at most {m.BUILT_IN_HP_MAXIMUM_RANK}) x module output x built-in steps", *[""] * 19,
         "Hull Plating and Shield Booster give 2/3 of the HP step; the hull holds the other third for each Hull Plating and Shield Booster in its role's standard fit "
         "(Built-in steps column below), so a standard fit keeps its total and a bare or refitted hull keeps a third of it. Added before the hull's percent bonuses. "
         "Recalculated at launch, on a helm change, after a ship is destroyed and when modules are fitted; the current hull and shield never exceed the new maximums. "
         f"Named rank-50 modules add to the modules' 2/3 only: the built-in pool stops at rank {m.BUILT_IN_HP_MAXIMUM_RANK}. NPC ships take their hull and shield from their catalog."],
        ["Built-in Evasion", f"4/5 of the Evasion step (2 x the pilot's Piloting rank, rounded down to 5, at most {m.BUILT_IN_HP_MAXIMUM_RANK}): {m.BUILT_IN_EVASION[m.BUILT_IN_HP_MAXIMUM_RANK]} at rank {m.BUILT_IN_HP_MAXIMUM_RANK}", *[""] * 19,
         "Thrusters give the other 1/5, so a fit with Thrusters keeps the full 2 x rank (the ground's skill rank term) and a ship without them loses "
         f"{m.THRUSTER_EVASION[m.BUILT_IN_HP_MAXIMUM_RANK]} Evasion, about {m.THRUSTER_EVASION[m.BUILT_IN_HP_MAXIMUM_RANK] // 2}% hit chance, instead of all of it (before 2026-12-11 NPCs hit a ship without Thrusters "
         "at the 95% cap from tier 3 up). The same on every hull; recalculated with the built-in hull and shield."],
        ["Built-in Defense", f"4/5 of the Defense step (1.8 x the pilot's Piloting rank, rounded down to 5, at most {m.BUILT_IN_HP_MAXIMUM_RANK}): {m.BUILT_IN_DEFENSE[m.BUILT_IN_HP_MAXIMUM_RANK]} at rank {m.BUILT_IN_HP_MAXIMUM_RANK}", *[""] * 19,
         "Hull Plating (and the capital Reinforced Plating) give the other 1/5, so a fit with Hull Plating keeps the full step and a ship that fits Resist or Adaptive Plating instead loses "
         f"{m.PLATING_DEFENSE[m.BUILT_IN_HP_MAXIMUM_RANK]} Defense instead of all {m.PLATING_DEFENSE[m.BUILT_IN_HP_MAXIMUM_RANK] + m.BUILT_IN_DEFENSE[m.BUILT_IN_HP_MAXIMUM_RANK]} (decision 2026-12-11, with built-in Evasion). "
         "The same on every hull, before the hull's Defense trait percent; recalculated with the built-in hull and shield."],
        ["Hull gate", "Small 0, Medium 10, Large 25, Capital 40", *[""] * 19, "Advanced ships add 10: Small 10, Medium 20, Large 35, Capital 50."],
        ["Ship formula", "Role baseline, then manufacturer, Advanced and signature", *[""] * 19, "Percent changes apply to the ship's totals with modules fitted. Flat changes (Attack, Accuracy, Defense, Evasion, resistances) add to the hull."],
        ["Advanced", f"+{m.ADVANCED['pool']}% max hull, shield and capacitor; +{m.ADVANCED['flat']} Attack, Accuracy, Defense and Evasion", *[""] * 19, "Plus its signature bonus. No Advanced ship gets an extra High slot; the Cutlass's signature is an extra Mid slot and +15% max shield."],
        ["Accuracy", "Hull + weapon step + best Targeting Computer + AGI x 3 (energy) or PER x 3 (launcher)", *[""] * 19, ""],
        ["Evasion", "Hull + built-in Evasion + best Thrusters + AGI x 3", *[""] * 19, "Mirrors the ground 8 + 2 x rank + AGI x 3: the hull carries the 8 and 4/5 of the 2 x rank, Thrusters the rest."],
        ["Attack", "Hull + weapon step + PER (energy) or MGT (launcher)", *[""] * 19, "Mirrors the ground 8 + 2 x rank + attribute: the hull carries the 8, each weapon step its 2 x rank."],
        ["Defense", "Hull + built-in Defense + best Hull Plating + VIT", *[""] * 19, "Mirrors the ground 8 + 1.2 x armor rank + VIT + armor gear: the hull carries the 8 and 4/5 of the 1.8 x rank, Hull Plating the rest."],
        ["Hit chance", "Combat.CalculateHitRate(Accuracy, Evasion) less the size penalty", *[""] * 19, "20-95% as on the ground."],
        ["Damage", "Combat.CalculateDamageRange(Attack, DMG, attribute, Defense, target VIT)", *[""] * 19, "The firing module's rank sets the delta cap. Shield takes damage first; the rest goes to hull."],
        ["Critical hits", "Ground formula: 5 + module rank / 10 + (PER - target VIT) / 5 (0-3)", *[""] * 19, "5-50% limits. A critical hit adds 25% to the damage range."],
        ["Non-stacking", "Only the best Hull Plating Defense, Thrusters Evasion and Targeting Computer Accuracy count", *[""] * 19, "Their hull, shield and speed parts stack. Same rule as ground armor."],
        ["Max capacitor", f"Hull + {T['cap_per_wil']} x WIL + Capacitor Batteries", *[""] * 19, ""],
        ["Capacitor regen", f"Hull per second + {T['cap_regen_per_wil']} x WIL + Capacitor Regulators", *[""] * 19, ""],
        ["Shield regen", "Max shield x size rate per second x (1 + 2% per WIL above 10)", *[""] * 19, "Size rates: " + ", ".join(f"{k} {v * 100:.2f}%" for k, v in T["shield_regen_pct"].items()) + ". Always on."],
        ["Crew-station slots", "Work only while their seat is crewed", *[""] * 19, "Each Large and Capital role tags some slots Gunner, Engineer or Sensors (Station column below). Helm slots fill first. "
         "Large: Pilot, Gunner (High station slots), Engineer (Mid and Low station slots). Capital: Pilot, Gunner (first half "
         "of the High station slots, rounded up), Second Gunner (the rest), Engineer (Mid and Low station slots except the "
         "last Mid), Sensors (last Mid station slot). Seat skills: Gunners Piloting, Engineer Engineering, Sensors Espionage. "
         "A station slot, passive or active, works only while its seat is crewed, at its crew's effectiveness: a player at "
         "the module's rank 100%; droid crew by tier (best droid 50% at a Gunner seat, 75% at Engineer and Sensors; tier-1 "
         "combat droid 25%). A solo pilot runs only Helm slots. Crew Morale (+10%) and the captain's Leadership (+1% per 10 "
         "ranks, up to +5%) raise crew effectiveness, capped at 105%."],
        ["Crew bonus", f"Each crew station a player holds: +{m.FULL_CREW_BONUS}% / the hull's crew stations to weapon damage, max hull and max shield; a droid: that times its effectiveness", *[""] * 19,
         f"A full player crew adds +{m.FULL_CREW_BONUS}%: {m.FULL_CREW_BONUS // m.CREW_SEATS['Capital']}% a seat on a Capital hull (2 Gunners, Engineer, Sensors), "
         f"{m.FULL_CREW_BONUS // m.CREW_SEATS['Large']}% on a Large hull (Gunner, Engineer). A droid at a station adds that station's share times its base effectiveness "
         "from Industry (a 40% droid adds 8% on a Large hull; Crew Morale, Leadership and hull signatures never raise it). The Helm and the astromech "
         "socket add nothing, so a solo pilot and every Small and Medium hull have none. It raises every weapon's own DMG (the Helm's included; not what an ability, "
         "a rider or Sustained Fire adds) and multiplies max hull and max shield after every other bonus. It is separate from crew "
         "effectiveness and the 105% seat cap. It follows the seats live: when a player or droid takes or leaves a station, current hull and shield "
         "keep their share of the new maximum, so a full ship stays full and a seat cannot be left and retaken to heal. A crew shares one ship "
         "and one death, so a full player crew kills a Boss or Capital target in 0.80-0.90 of the time the same players take in separate ships "
         "(Space Balance sections G and I; approved 2026-12-12)."],
        ["Droid crew", "Effectiveness 25% + (best - 25%) x (tier - 1) / 4", *[""] * 19, "Best is 75% at the Engineer and Sensors seats and 50% at Gunner seats: Gunner tiers 1-5 work at 25 / 31.25 / 37.5 / 43.75 / 50%, "
         "Engineer and Sensors at 25 / 37.5 / 50 / 62.5 / 75%. Crew Morale and the captain's Leadership then apply, capped at 105%. A droid of tier N works modules up to rank N x 10 - 5 "
         "(5, 15, 25, 35, 45). Droid attributes are 16 + 0.2 x level. A player who takes a droid's seat bumps the droid back to its owner."],
        ["Power routing", "Engineer seat, player only; the mode can change once per 6 s", *[""] * 19, "Weapons: -25% weapon capacitor use, -10% shield regen, -10% speed. "
         "Shields: +15% shield regen, -5% weapon damage, -10% speed. Engines: +20% speed, -5% weapon damage, -10% shield regen. Balanced: no change. "
         "No mode raises weapon damage, so none kills faster than Balanced. The Engineer's Engineering rank makes the gain larger: +0.5% per rank, "
         "up to +25% at 50 (Weapons 31% less capacitor, Shields +19% shield regen, Engines +25% speed); the penalties never change (Space Balance section Q)."],
        ["Seat skills", "Engineering, Espionage and Leadership ranks (whoever works the module: the crew member at its seat, otherwise the pilot)", *[""] * 19,
         "Engineering: Shield, Hull and Repair Field repairs and the Hypermatter Injector +0.2% per rank (up to +10% at 50), power routing gain "
         "+0.5% per rank (up to +25%). Espionage: Jammer, E-War Array and Target Painter strength +0.2% per rank (up to +10%), Probe Launcher "
         "scan strength +1% per rank (up to +50%), the range at which the ship sees through a cloak +1% per rank (up to +50%; the better of the "
         "pilot's and the Sensors officer's rank). Leadership: Command orders, auras and range +0.5% per rank (up to +25%), crew effectiveness "
         "+1% per 10 ranks (up to +5%). Droids and NPC ships have no rank. Only Leadership's crew bonus counts toward the 105% seat cap; the others "
         "are the crew member's own, as perks are, and add no weapon damage (Space Balance section Q)."],
        ["PvP", "Ground rules", *[""] * 19, "A player's ship attacks another player's ship only when the ground hostility check allows it "
         "(the engine's reputation, area and server PvP setting and the attacker's hostile mark in the player list). Remote repair, capacitor transfer and Command orders skip a hostile player. The PvP damage ramp and the halved hard crowd control apply."],
        ["Ship destruction", "Escape pods", *[""] * 19, "Everyone aboard (pilot, station crew, viewport watchers, passengers) is ejected alive to the dock the ship is towed to and takes the normal ground XP debt. "
         "Modules drop (65% each) only when another player destroys the ship in Wild Space; everywhere else they stay installed. The wreck is left at 1 hull. Droids return to their owners."],
        ["Repair bill", "50 per missing shield point + 100 per missing hull point, then x the Repair x column", *[""] * 19, "Small x1.0, Medium x1.5, Large x2.5, Capital x4.0, after the starport (5% per level) and Social (2% per point over 10, up to 20%) discounts; 90% off at most."],
    ])
    s.title("Size rules")
    s.table(["Size", "Gate", "Advanced", "Weapon output", "", "", "", "Module output", "Shield regen", "", "", "", "", "", "", "", "", "", "", "", "", "Notes"], [
        [sz, m.GATE[sz], m.GATE[sz] + 10, f"x{T['weapon_size_mult'][sz]}" + (" (capital weapons x%s)" % T["capital_weapon_mult"] if sz == "Capital" else ""),
         "", "", "", f"x{T['module_size_mult'][sz]}", f"{T['shield_regen_pct'][sz] * 100:.2f}%/s", *[""] * 12,
         {"Small": "Light weapons. Every NPC dock and zone admits Small hulls.",
          "Medium": "Medium weapons.",
          "Large": "Heavy weapons. Crew: Pilot, Gunner, Engineer. Every NPC dock takes Large and smaller.",
          "Capital": "Capital weapons on capital hulls only. Crew: Pilot, 2 Gunners, Engineer, Sensors. Docks at Veles, Mon Cala, Anchorhead, Smuggler's Moon Station, Korriban, and player starports at upgrade level 2."}[sz]]
        for sz in m.SIZES] + [
        ["Hit penalty", "", "", f"-{T['size_hit_penalty']} hit chance per size step a weapon is larger than its target", *[""] * 17, "Applied before the 20-95% limits."],
        ["Damage penalty", "", "", f"x{1 - T['size_damage_penalty']:.2f} damage per size step a weapon is smaller than its target", *[""] * 17, "Compounds per step: a Light weapon does x0.68 to a Capital hull."],
        ["Exceptions", "", "", "Torpedoes ignore both penalties; Point-Defense always fires as Light; capital weapons fire as Capital", *[""] * 17, ""],
    ])
    s.title("Role baselines (Standard hull, before manufacturer and signature)")
    rows = []
    for role, r in m.ROLES.items():
        st = "/".join(str(r.get(k, 0)) for k in ("stH", "stM", "stL"))
        th, ts = m.built_in_thirds(role)
        rows.append([role, r["size"], m.GATE[r["size"]], r["H"], r["M"], r["L"], st if st != "0/0/0" else "-", r["hull"], r["shield"], r["cap"],
                     r["capr"], r["speed"], r["atk"], r["acc"], r["df"], r["ev"], r["cargo"], r["interior"], r["repair"],
                     f"{thirds(th)} / {thirds(ts)}", r["crew"], r["bonus"]])
    s.table(["Role", "Size", "Piloting", "High", "Mid", "Low", "Station H/M/L", "Hull", "Shield", "Capacitor", "Cap regen/s", "Speed",
             "Attack", "Accuracy", "Defense", "Evasion", "Cargo", "Interior", "Repair x", "Built-in steps (hull / shield)", "Crew stations", "Built-in bonus"], rows)
    s.note("Hull and Shield are the bare hull before its built-in steps. Built-in steps: HP steps the hull holds at the pilot's Piloting rank, a third for each "
           "Hull Plating and Shield Booster in the role's standard fit. Interior is the structure limit. Repair x multiplies the repair bill (SOC and "
           "starport discounts still apply). Station H/M/L counts the slots in each row tagged to a crew seat.")
    s.blank()
    s.title("Manufacturers")
    counts = {}
    for sh in m.SHIPS:
        counts[sh[2]] = counts.get(sh[2], 0) + 1
    s.table(["Manufacturer", "Ships", "", "Modifiers", *[""] * 17, "Theme"],
            [[k, counts.get(k, 0), "", pct_text({kk: vv for kk, vv in v.items() if kk != "theme"}), *[""] * 17, v["theme"]] for k, v in m.MAKERS.items()])
    s.title("The 50 player ships")
    rows = []
    for i, (name, role, maker, adv, model_row, text, sig) in enumerate(m.SHIPS, 1):
        h = m.hull_stats(role, maker, adv, sig)
        r = m.ROLES[role]
        built = dict(zip(("hull", "shield"), m.built_in_hp(role, m.BUILT_IN_HP_MAXIMUM_RANK, m.T["module_size_mult"][h["size"]])))
        f = lambda k: round((r[k] + built.get(k, 0)) * (1 + h["pct"][k] / 100))
        mods = pct_text({**{k: v for k, v in m.MAKERS[maker].items() if k != "theme"}})
        rows.append([name, h["size"], role, maker, "Advanced" if adv else "Standard", m.GATE[h["size"]] + (10 if adv else 0), model_row,
                     h["H"], h["M"], h["L"], f("hull"), f("shield"), f("cap"), r["capr"], h["speed"], h["atk"], h["acc"], h["df"], h["ev"],
                     h["cargo"], mods + ("; Advanced" if adv else ""), text])
    s.table(["Ship", "Size", "Role", "Manufacturer", "Tier", "Piloting", "Model", "High", "Mid", "Low", "Hull", "Shield", "Capacitor",
             "Cap regen/s", "Speed", "Attack", "Accuracy", "Defense", "Evasion", "Cargo", "Manufacturer modifiers", "Signature bonus"], rows)
    s.note(f"Hull and shield show the bare hull with its built-in steps at Piloting rank {m.BUILT_IN_HP_MAXIMUM_RANK} and its percent changes; capacitor the bare hull "
           "with its percent changes. In play those percentages apply to the totals with modules fitted. Launch skins and model scales are in the plan's Appendix C and W3.")
    s.blank()
    s.title("Reference fits at rank 45 (all modules rank 45, build A: PER 27, AGI 26, VIT 22, WIL 21, MGT 10)")
    rows = []
    for role, fitname in (("Fighter", "Fighter"), ("Interceptor", "Interceptor"), ("Bomber", "Bomber"), ("Gunship", "Gunship"),
                          ("Frigate", "Frigate"), ("Cruiser", "Cruiser")):
        for crew in ((1.0, 0.0) if m.ROLES[role].get("stH") else (1.0,)):
            p = m.player_ship(role, 45, m.FIT[fitname], crew=crew, players=m.crew_seats(role) if crew else 0)
            fit = ", ".join(f"{k.split('#')[0]} x{v}" for k, v in m.FIT[fitname].items())
            rows.append([role + (" (solo)" if crew == 0 else " (full player crew)" if m.ROLES[role].get("stH") else ""), p["size"], "", "", "", "", "", "", "", "",
                         p["maxHull"], p["maxShield"], p["maxCapacitor"], p["capacitorRegenPerSecond"], "", p["attack"], p["accuracy"], p["defense"],
                         p["evasion"], len(p["weapons"]), "", fit])
    s.table(["Fit", "Size", "", "", "", "", "", "", "", "", "Hull", "Shield", "Capacitor", "Cap regen/s", "", "Attack", "Accuracy", "Defense",
             "Evasion", "Weapons firing", "", "Modules (Helm slots first)"], rows)
    s.note("Accuracy and Evasion here exclude AGI x 3; Attack excludes the weapon step and attribute. A full player crew's hull and shield include "
           f"the crew bonus (+{m.FULL_CREW_BONUS}%).")
    return s


# -----------------------------------------------------------------------------------------------------------------
UTILITY = {
    "Shield Hardener": lambda r: f"+{10 + r // 5} all resistances",
    "Resist Plating": lambda r: f"+{10 + r // 3} one type, or +{6 + r // 6} all (-4 Evasion)",
    "Damage Amplifier": lambda r: f"+{5 + r // 9}% one damage type",
    "Ion Web": lambda r: f"target speed -{20 + r // 3}%",
    "Jammer": lambda r: f"target Accuracy -{4 + round(0.4 * r)}",
    "Target Painter": lambda r: f"target takes +{5 + r // 9}% damage" if r >= 10 else "- (starts at rank 10)",
    "Interdictor": lambda r: f"{15 + r // 5} m",
    "Afterburner": lambda r: f"+{25 + r // 3}% speed",
    "Cloaking Device": lambda r: f"reveal range {cloak.reveal_range(r)} m",
    "Hypermatter Injector": lambda r: f"+{30 + r} capacitor",
    "Cargo Expander": lambda r: f"+{20 + r // 3}% cargo",
    "Smuggling Compartment": lambda r: f"scan chance -{15 + r // 3}%",
    "Probe Launcher": lambda r: f"scan strength {10 + 2 * r}",
    "Mining Laser": lambda r: f"tier {r // 10 + 1}",
}


def modules():
    s = Sheet("Ship Modules (Revamp)", [26, 8, 18, 10, 9, 10, 12, 12, 12, 12, 12, 12, 12, 70])
    s.title("Ship Modules (Revamp): families, rank steps and size scaling")
    s.note(STATUS)
    s.blank()
    fam = [
        ["Laser Cannon", "High", "Piloting (Gunner)", "Toggle", 3.0, 3, "Weapon", "Thermal; energy (AGI accuracy, PER damage)."],
        ["Ion Cannon", "High", "Piloting (Gunner)", "Toggle", 3.0, 3, "Weapon", f"EM; x{m.WEAPONS['Ion Cannon']['shield']} damage to shields; hull hits slow the target (Mobility)."],
        ["Beam Cannon", "High", "Piloting (Gunner)", "Toggle", 3.0, 5, "Weapon", "Thermal over 3 ticks; short range (15 m)."],
        ["Missile Launcher", "High", "Piloting (Gunner)", "Toggle", 3.0, 2, "Weapon", "Explosive; launcher (PER accuracy, MGT damage); long range; 1 missile per cycle; +20% damage to a target with no shield. Ion, incendiary and seeker ammo."],
        ["Torpedo Launcher", "High", "Piloting (Gunner)", "One press", 18.0, 10, "Weapon", "Explosive; bypasses shields; ignores both size penalties; 1 torpedo per use."],
        ["Point-Defense Turret", "High", "Piloting (Gunner)", "Toggle", 2.5, 2, "Always Light", "Thermal; +20% damage to Small hulls."],
        ["Turbolaser", "High", "Piloting (Gunner)", "Toggle", 4.0, 6, "Capital", "Capital hulls only; ranks 40 and 45."],
        ["Quad Laser", "High", "Piloting (Gunner)", "Toggle", 2.0, 3, "Capital", "Capital hulls only."],
        ["Storm Cannon", "High", "Piloting (Gunner)", "Toggle", 4.0, 6, "Capital", "Capital ion cannon: EM, x1.5 to shields, slows."],
        ["Laser Battery", "High", "Piloting (Gunner)", "One press", 24.0, 20, "Capital", "Area volley: Turbolaser DMG x2 to up to 5 enemies within 15 m of the target."],
        ["Assault Concussion Missile", "High", "Piloting (Gunner)", "One press", 30.0, 15, "Capital", "Turbolaser DMG x6, bypasses shields; uses rare ammo."],
        ["Mining Laser", "High", "Gathering (Helm)", "Toggle", 6.0, 3, "Module", "Mines asteroids up to its tier (rank / 10 + 1). Yield in W6."],
        ["Strip Miner", "High", "Gathering (Helm)", "Toggle", 10.0, 8, "Module", "Large and Capital hulls; strips a whole asteroid and roots the ship."],
        ["Salvager", "High", "Gathering (Helm)", "Toggle", 6.0, 3, "Module", "Salvages wrecks up to its tier."],
        ["Gas Harvester", "High", "Gathering (Helm)", "Toggle", 6.0, 3, "Module", "Harvests gas clouds up to its tier."],
        ["Shield Booster", "Mid", "Piloting (Helm)", "Passive", "", "", "Module", "+ max shield (table)."],
        ["Shield Repairer", "Mid", "Piloting (Engineer)", "Toggle", 4.0, 4, "Module", "Repairs its locked target's shield, or your own. Engineering adds +0.2% per rank (up to +10% at 50) for whoever runs it."],
        ["Shield Hardener", "Mid", "Piloting (Engineer)", "Toggle", 4.0, 4, "None", "+ all resistances while on."],
        ["Capacitor Battery", "Mid", "Piloting (Helm)", "Passive", "", "", "Module", "+ max capacitor."],
        ["Hypermatter Injector", "Mid", "Piloting (Engineer)", "One press", 30.0, 0, "Module", "Restores capacitor; uses a capsule. Engineering adds +0.2% per rank (up to +10% at 50) for whoever runs it."],
        ["Ion Web", "Mid", "Piloting (Sensors)", "Toggle", 3.0, 3, "None", "Slows the target (Mobility); 20 m. Interceptors +25% strength and +50% range (the Republic Scout +20% more range); the Barracuda is immune. A web breaks a cloak."],
        ["Interdictor", "Mid", "Piloting (Sensors)", "Toggle", 4.0, 5, "None", "While held the target can't jump a starlane or to a signature, dock, board, cross a rift, open a Rift Run or cloak, and its Afterburner shuts down; range in the table (+50% on Interceptors). A hold breaks a cloak."],
        ["Jammer", "Mid", "Piloting (Sensors)", "Toggle", 4.0, 4, "None", "Target Accuracy down; 30 m (the E-War Array's range). The stronger jam or E-War Array penalty counts. Espionage adds +0.2% per rank (up to +10% at 50) to its strength for whoever runs it."],
        ["Target Painter", "Mid", "Piloting (Sensors)", "Toggle", 4.0, 4, "None", "Target takes more damage from every weapon and ability; 30 m. The stronger paint counts. Espionage adds +0.2% per rank (up to +10% at 50) to its strength for whoever runs it."],
        ["Afterburner", "Mid", "Piloting (Helm)", "Toggle", 2.0, 3, "None", "+ speed while on (multiplies with routing and the cloak); an Interdictor's hold shuts it down."],
        ["Cloaking Device", "Mid", "Piloting (Helm)", "Toggle", cloak.CYCLE_SECONDS, cloak.CAPACITOR, "None",
         f"Small hulls and Blockade Runners; cloak time {cloak.ENGAGE_SECONDS:g} s ({cloak.ROLE_ENGAGE_SECONDS:g} s on Interceptors, Bombers and Explorers); speed -{cloak.SPEED_PERCENT}% "
         f"(-{100 - cloak.ROLE_SPEED_PERCENT}% on them); no module or ability use while cloaked; weapons locked {cloak.DECLOAK_LOCK_SECONDS} s after decloaking (Cloaking (Revamp))."],
        ["Probe Launcher", "Mid", "Piloting (Sensors)", "Toggle", 10.0, 4, "None", "Adds signal to every hidden signature in the system; its Sensor Sweep pulse lists ships in range (Scanning (Revamp))."],
        ["Data Analyzer", "Mid", "Espionage (Sensors)", "One press", 20.0, 5, "None", "No rank ladder; the Slicing perk gates targets."],
        ["Targeting Computer", "Mid", "Piloting (Helm)", "Passive", "", "", "None", "+ Accuracy; the best one counts."],
        ["Hull Plating", "Low", "Piloting (Helm)", "Passive", "", "", "Module", "+ max hull and + Defense; only the best Defense counts."],
        ["Hull Repairer", "Low", "Piloting (Engineer)", "Toggle", 4.0, 4, "Module", "Repairs its locked target's hull, or your own (80% of the shield amount). Engineering adds +0.2% per rank (up to +10% at 50) for whoever runs it."],
        ["Resist Plating", "Low", "Piloting (Helm)", "Passive", "", "", "None", "One resistance, or all at a cost to Evasion."],
        ["Capacitor Regulator", "Low", "Piloting (Engineer)", "Passive", "", "", "Module", "+ capacitor regen."],
        ["Thrusters", "Low", "Piloting (Helm)", "Passive", "", "", "None", "+ Evasion (best one counts) and +5% speed (stacks)."],
        ["Damage Amplifier", "Low", "Piloting (Helm)", "Passive", "", "", "None", "+ one damage type (EM, Thermal or Explosive)."],
        ["Cargo Expander", "Low", "Piloting (Helm)", "Passive", "", "", "None", "+ cargo (a share of the hull's cargo) and -5% speed; both stack."],
        ["Smuggling Compartment", "Low", "Piloting (Helm)", "Passive", "", "", "None", "Lowers the customs scan chance."],
    ]
    s.table(["Family", "Row", "Skill (seat)", "Use", "Cycle s", "Capacitor", "Size scaling", "", "", "", "", "", "", "Notes"],
            [[a, b, c, d, e, f, g, "", "", "", "", "", "", n] for a, b, c, d, e, f, g, n in fam])
    s.note("Every family has an item every 5 ranks (0-45; rank N needs rank N in the skill); capital families have ranks 40 and 45; rank 50 is reserved for named boss modules. Weapon scaling: Light (Small hull) x1.0, Medium x"
           f"{m.T['weapon_size_mult']['Medium']}, Heavy (Large and Capital hulls) x{m.T['weapon_size_mult']['Large']}, capital weapons x{m.T['capital_weapon_mult']}. Module scaling (hull, shield, repair, capacitor): Small x1.0, Medium, Large and Capital x{m.T['module_size_mult']['Medium']}. "
           "Module Bonus: each point (a crafted Module Enhancement or an extraction head's Yield trait) adds 1% to every number "
           "of the module's own (damage, Attack, accuracy, hull, shield, capacitor, regen, repair, Defense, resistances, auras, "
           "Evasion, speed, web, interdict range, jam, paint, afterburner, probe strength and sweep, cargo share and customs cut; "
           "a cloak's reveal range shrinks 1%; never capacitor use or penalties), added to its traits' percents, before the size "
           "scaling.")
    s.blank()
    s.title("Weapon steps (Light DMG; multiply by the size scaling)")
    rows = []
    for r in m.STEPS:
        d = m.GROUND_DMG[r]
        cap = (lambda k: round(d * m.WEAPONS[k]["dmg"] * m.T["capital_weapon_mult"])) if r >= 40 else (lambda k: "")
        rows.append([f"Rank {r}", r, 2 * r, 2 * r, round(d * m.WEAPONS["Laser Cannon"]["dmg"]), round(d * m.WEAPONS["Ion Cannon"]["dmg"]),
                     round(d * m.WEAPONS["Beam Cannon"]["dmg"]), round(d * m.WEAPONS["Missile Launcher"]["dmg"]),
                     round(d * m.WEAPONS["Torpedo Launcher"]["dmg"]), round(d * m.WEAPONS["Point-Defense Turret"]["dmg"]),
                     cap("Turbolaser"), cap("Quad Laser"), cap("Storm Cannon"),
                     "DMG follows the ground longsword table by required rank." if r == 0 else ""])
    s.table(["Step", "Rank", "Attack", "Accuracy", "Laser DMG", "Ion DMG", "Beam DMG", "Missile DMG", "Torpedo DMG", "Point-Defense DMG",
             "Turbolaser DMG", "Quad Laser DMG", "Storm Cannon DMG", "Notes"], rows)
    s.title("Defensive and capacitor steps (Small hull; multiply HP, repair and capacitor by the module scaling)")
    rows = []
    for r in m.STEPS:
        rows.append([f"Rank {r}", r, m.MODULE_HP_STEP[r], m.PLATING_DEFENSE[r], m.MODULE_HP_STEP[r], m.SHIELD_REPAIR_STEP[r], max(1, round(m.REPAIR_STEP[r] * 0.8)),
                     m.THRUSTER_EVASION[r], 2 + round(0.4 * r), m.CAP_STEP[r], m.CAP_REGEN_STEP[r], 10 + r // 5, "",
                     "Repairers: amount per 4 s cycle for 4 capacitor. Hull Plating and Shield Booster give 2/3 of the HP step "
                     "(the hull holds the rest, Starships (Revamp)), and Hull Plating and Thrusters 1/5 of the Defense and Evasion steps (the hull holds 4/5); the Shield Repairer repairs 2.5% of the HP step, the Hull Repairer "
                     "80% of 3%." if r == 0 else ""])
    s.table(["Step", "Rank", "Hull Plating hull", "Hull Plating Defense", "Shield Booster shield", "Shield Repairer / cycle",
             "Hull Repairer / cycle", "Thrusters Evasion", "Targeting Computer Accuracy", "Capacitor Battery", "Capacitor Regulator /s",
             "Shield Hardener resist", "", "Notes"], rows)
    s.title("Utility steps")
    keys = list(UTILITY)
    for chunk in (keys[:7], keys[7:]):
        s.table(["Step", "Rank"] + chunk + [""] * (11 - len(chunk)) + [""],
                [[f"Rank {r}", r] + [UTILITY[k](r) for k in chunk] + [""] * (11 - len(chunk)) + [""] for r in m.STEPS])
    s.title("Capital modules (Capital hulls only; ranks 40 and 45)")
    s.table(["Module", "Row", "Use", "Rank 40", "Rank 45", "", "", "", "", "", "", "", "", "Notes"], [
        ["Bulwark Shield Generator", "Mid", "Toggle", "+15% max shield to allies within 30 m", "+20%", *[""] * 8, "Engineer seat; 8 capacitor per 4 s."],
        ["Repair Field", "Mid", "Toggle", f"{round(m.REPAIR_STEP[40] * 1.1)} shield per 4 s to allies within 30 m", f"{round(m.REPAIR_STEP[45] * 1.1)}", *[""] * 8, "Engineer seat; 10 capacitor per 4 s; never the capital itself. Engineering adds +0.2% per rank (up to +10% at 50) for whoever runs it."],
        ["E-War Array", "Mid", "Toggle", "-12 Accuracy to enemies within 30 m", "-14", *[""] * 8, "Sensors seat; 8 capacitor per 4 s. Espionage adds +0.2% per rank (up to +10% at 50) to its strength for whoever runs it."],
        ["Advanced Thrusters", "Low", "Passive", f"+{m.THRUSTER_EVASION[40]} Evasion, +10% speed", f"+{m.THRUSTER_EVASION[45]}, +10%", *[""] * 8, "Counts as Thrusters for the best-one rule. Like Thrusters it gives 1/5 of the Evasion step; the hull holds the rest."],
        ["Redundant Shield Generator", "Low", "Passive", f"+{round(m.HP_STEP[40] * 1.1)} max shield", f"+{round(m.HP_STEP[45] * 1.1)}", *[""] * 8, "1.5x a Shield Booster: the full HP step. Like the Booster it gives 2/3 of what it gave before the hull took a built-in third, so its edge over a Booster shrinks by a third."],
        ["Reinforced Plating", "Low", "Passive", f"+{round(m.HP_STEP[40] * 1.1)} max hull, +{m.PLATING_DEFENSE[40]} Defense", f"+{round(m.HP_STEP[45] * 1.1)}, +{m.PLATING_DEFENSE[45]}", *[""] * 8, "1.5x a Hull Plating's hull: the full HP step. Like Plating it gives 2/3 of what it gave before the hull took a built-in third, so its edge over Plating shrinks by a third. Like Plating it gives 1/5 of the Defense step; the hull holds the rest. Counts as Hull Plating for the best-one rule."],
        ["Targeting Array", "Low", "Passive", "+22 Accuracy", "+24", *[""] * 8, "Counts as a Targeting Computer for the best-one rule."],
        ["Weapons Computer", "Low", "Passive", "+8% weapon damage", "+10%", *[""] * 8, ""],
        ["Power Diverter", "Low", "Passive", f"+{round(m.CAP_REGEN_STEP[40] * 2, 2)} capacitor regen/s", f"+{round(m.CAP_REGEN_STEP[45] * 2, 2)}", *[""] * 8, ""],
    ])
    return s


# -----------------------------------------------------------------------------------------------------------------
def enemies():
    s = Sheet("Space Enemies (Revamp)", [26, 8, 11, 18, 10, 9, 9, 10, 9, 9, 9, 9, 8, 8, 16, 9, 60])
    s.title("Space Enemies (Revamp): NPC ship presets from the ground Enemy Stat Presets")
    s.note(STATUS)
    s.blank()
    T = m.T
    s.title("Conversion rules")
    rule = lambda a, b, n="": [a, b, *[""] * 14, n]
    s.table(["Rule", "Value", *[""] * 14, "Notes"], [
        rule("Base row", "Enemy Stat Presets at the same level and difficulty", "Each space role names the ground role its stats come from (table below)."),
        rule("HP", "Ground HP x 1.55 at level 5 and below, sliding to x1.4 at level 15 and above, x role HP x difficulty factor",
             "Split 50% hull, 50% shield. Capital NPCs x" + str(T["capital_hp"]) + ". Keep every pool under the 16-bit limit (NpcHitPoints.md)."),
        rule("Shield regen", f"{T['npc_shield_regen_pct'] * 100:.1f}% of max shield per second"),
        rule("Damage", "Ground DMG x role damage x level factor x difficulty factor",
             "Level factor: " + ", ".join(f"L{k} x{v}" for k, v in T["npc_dmg_mult"].items()) + " (linear between, flat after)."),
        rule("Weapon cycle", "Ground Delay / 110 seconds", "Delay 280 = 2.55 s. One weapon per Small/Medium/Large NPC; capitals carry 2 turbolasers (4 s) and a Point-Defense turret."),
        rule("Attack", "8 + 2 x level + preset Attack + PER (energy) or MGT (launcher)"),
        rule("Accuracy", "8 + 2 x level + AGI x 3 (energy) or PER x 3 (launcher)"),
        rule("Evasion", "8 + 2 x level + preset Evasion + role Evasion + AGI x 3"),
        rule("Defense", "8 + 1.2 x level + VIT + Physical Defense + role Defense"),
        rule("Size", "Role size for Normal and Tough; Elite Medium or larger; Boss Large or larger", "Faction capitals (Harrower, Kandosii and the rest) are Boss presets at Capital size."),
        rule("Bomber torpedoes", "Bombers fire a torpedo (DMG x4, 18 s, bypasses shields, ignores size) at Large and Capital targets"),
    ])
    s.title("Roles")
    s.table(["Role", "Size", "Ground role", "Weapon", "HP x", "Defense +", "Evasion +", "Resist", "Damage x", *[""] * 7, "Behavior"],
            [[k, v["size"], v["ground"], v["weapon"], v["hp"], v["df"], v["ev"], v["res"], v["dmg"], *[""] * 7, v["ai"]] for k, v in m.NPC_ROLES.items()])
    s.note("Role behaviors run on the one second ship AI tick (ShipNpcRoleTuning holds the numbers). A Gunship's preset resist "
           f"gives up {m.HARDENER_SHARE:.0%} of its Shield Hardener's (the hardener runs over the last quarter of hull + shield), "
           "so its fight averages the role resist. Players cannot be goaded, so the tank holds threat by targeting. Every "
           "faction tier has every role: tN + fighter, interceptor, bomber, sniper, ewar, gunship, logistics, minelayer, "
           "carrier (cargo haulers use the Logistics row with no repairers).")
    s.title("Difficulty factors by level (on top of the Normal conversion)")
    lv = [5, 15, 25, 35, 45]
    s.table(["Difficulty", "Size", "Damage x", "", *[f"L{L} HP x" for L in lv], *[f"L{L} DMG x" for L in lv][:5], "", "", "Notes"][:17],
            [["Normal", "Role", 1.0, "", *[1.0] * 5, *[1.0] * 5, "", "", "Solo: a matched Fighter kills one in 75-85% of the ground time and beats two at once."],
             ["Tough", "Role", m.DIFFICULTY_DMG["Tough"], "", *[1.0] * 5, *[1.0] * 5, "", "", "Ground Tough HP as is."],
             ["Elite", "Medium+", m.DIFFICULTY_DMG["Elite"], "", *[m.curve("elite_hp", L) for L in lv], *[m.curve("elite_dmg", L) for L in lv], "", "",
              "A matched Fighter solos one in about 3.5x a Normal's time with about 25% hull and shield left."],
             ["Boss", "Large+", m.DIFFICULTY_DMG["Boss"], "", *[m.curve("boss_hp", L) for L in lv], *[m.curve("boss_dmg", L) for L in lv], "", "",
              "Takes one Fighter 10x a Normal's time; three Fighters beat it with about half their hull and shield left."]])
    s.title("Preset table")
    rows = []
    for L in [1, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50]:
        for diff, roles in (("Normal", m.NORMAL_ROLES), ("Elite", ["Fighter", "Gunship"]), ("Boss", ["Fighter", "Gunship", "Carrier"])):
            for role in roles:
                if (L, diff, m.NPC_ROLES[role]["ground"]) not in m.PRESETS:
                    continue
                n = m.npc_ship(role, L, diff)
                w = n["weapons"][0]
                rows.append([f"{L}|{diff}|{role}", L, diff, role, n["size"], n["maxHull"], n["maxShield"], n["shieldRegenPerSecond"],
                             8 + w["attack"], 8 + w["accuracy"], n["defense"], n["evasion"], w["dmg"], w["cycleSeconds"], w["name"].replace("NPC ", ""),
                             n["resistances"]["em"], f"AGI {n['pilot']['agi']}, PER {n['pilot']['per']}, VIT {n['pilot']['vit']}, MGT {n['pilot']['mgt']}"])
        cap = m.npc_ship("Gunship", L, "Boss", size="Capital") if (L, "Boss", "Ranged") in m.PRESETS else None
        if cap:
            w = cap["weapons"][0]
            rows.append([f"{L}|Boss|Capital", L, "Boss", "Capital", "Capital", cap["maxHull"], cap["maxShield"], cap["shieldRegenPerSecond"],
                         8 + w["attack"], 8 + w["accuracy"], cap["defense"], cap["evasion"], w["dmg"], w["cycleSeconds"], "2 Turbolasers + Point-Defense",
                         cap["resistances"]["em"], f"AGI {cap['pilot']['agi']}, PER {cap['pilot']['per']}, VIT {cap['pilot']['vit']}, MGT {cap['pilot']['mgt']}"])
    s.table(["Preset Key", "Level", "Difficulty", "Role", "Size", "Hull", "Shield", "Shield regen/s", "Attack", "Accuracy", "Defense",
             "Evasion", "DMG", "Cycle s", "Weapon", "Resist", "Attributes"], rows)
    s.note("Accuracy and Evasion exclude AGI x 3 (or PER x 3), which the game adds from the attributes column.")
    s.blank()
    s.title("NPC ship roster (every space NPC creature; level from its skin)")
    import re as _re
    import npc_catalog
    source = (m.REPO / "SWLOR.Game.Server/Feature/SpaceObjectDefinition/NPCSpaceObjectDefinition.cs").read_text(encoding="utf-8")
    import rewards as rw
    aces = {a["tag"]: (a["role"], rw.ace_level(a), a["name"]) for a in rw.ACES}
    rows = []
    for e in npc_catalog.entries(m.REPO, _re.findall(r'_builder\.Create\("([^"]+)"\)', source) + list(aces), aces):
        weapons = ", ".join(f"{t} DMG {d}" for t, d, _a, _acc, _r in e["Weapons"])
        rows.append([e["CreatureTag"], e["Level"], e["Difficulty"], e["Role"], e["Size"], e["Hull"], e["Shield"],
                     e["ShieldRegenPerSecond"], e["Attack"], e["Accuracy"], e["Defense"], e["Evasion"], "", "", "",
                     e["ResistAll"], f"AGI {e['Agility']}, PER {e['Perception']}, VIT {e['Vitality']}, MGT {e['Might']}; {weapons}"])
    s.table(["Creature", "Level", "Difficulty", "Role", "Size", "Hull", "Shield", "Shield regen/s", "Attack", "Accuracy",
             "Defense", "Evasion", "", "", "", "Resist", "Attributes and weapons (DMG per module cycle)"], rows)
    s.note("Defense here excludes VIT, which the game adds. Faction capitals (sithcap, mandocap) are all level 65 and keep their "
           "old size ladder: HP x1 to x10 of the Thranta Corvette, DMG x1 to x2. Weapon DMG is per module cycle "
           "(lasers 3 s, turbolasers 4 s, Point-Defense 2.5 s, torpedoes 18 s, fired only at Large and Capital targets).")
    return s


# -----------------------------------------------------------------------------------------------------------------
def balance():
    s = Sheet("Space Balance (Revamp)", [12] + [24] * 10)
    s.title("Space Balance (Revamp): SWLOR.CombatSim space-mode results for the plan's verification targets")
    s.note("Generated by tools/SpaceRevampBalance from the Starships, Ship Modules and Space Enemies (Revamp) values. Players are legal reference builds (A-D, model.BUILDS, named in each section), every module at the tier's rank, 150 seeded runs per cell; style abilities only in sections B and R.")
    s.blank()
    lines = CHECKS.read_text().splitlines()
    i = 0
    while i < len(lines):
        line = lines[i]
        if line.startswith("## "):
            s.title(line[3:])
        elif line.startswith("|"):
            header = [c.strip() for c in line.strip("|").split("|")]
            body = []
            i += 2
            while i < len(lines) and lines[i].startswith("|"):
                body.append([c.strip() for c in lines[i].strip("|").split("|")])
                i += 1
            s.table(header, body)
            continue
        elif line.strip():
            s.note(line.strip())
        i += 1
    zones(s)
    balance_summary(s)
    return s


ZONES = [
    # Zone, area, tier, reached from, resource nodes, enemy ships, resources, enemies, salvage
    ["Viscara Asteroid Belt", "space_viscbelt", "T1-2", "Viscara Orbit (dock corner)", 75, 56,
     "SPACE_RESOURCES_VISCARA_BELT: Durelium asteroids T1 30 / T2 20 (Durelium 30 beside the tier ore 10), Tilarium 15, "
     "Currian 12, Idailia 3. Durelium asteroids are 62% of nodes; Viscara Orbit has none (its Tilarium drops Durelium at weight 4 of 37).",
     "SPACE_VISCARA_BELT: T1 and T2 ships at the open-orbit weights, every W5b role; no Sith/Mandalorian capitals.",
     "Kills only (default 4% Aurodium needs a T5+ wreck)."],
    ["Mid Rim Nebula", "space_midrimneb", "T3-4", "Hutlar Orbit (beside the Mon Cala arrival; W11e, was Mid Rim 1)", 75, 56,
     "SPACE_RESOURCES_MIDRIM_NEBULA_ZONE: Tibanna Gas clouds T3 30 / T4 30, Idailia 10, Barinium 10. Clouds are 75% of "
     "nodes (Mid Rim 1's nebula table: 43%), about 56 clouds against about 22.",
     "SPACE_MIDRIM_NEBULA: T3 and T4 ships at the open-orbit weights, every W5b role; no Sith/Mandalorian capitals.",
     "Kills only."],
    ["Korriban Debris Field", "space_korrdebris", "T5", "Korriban Orbit (beside the Mid Rim 2 arrival)", 75, 56,
     "SPACE_RESOURCES_KORRIBAN_DEBRIS: Idailia, Barinium and Gostian 25 each, Ardanium 4 (W11e, mining.py; 5% of nodes "
     "against Korriban Orbit's 4%).",
     "SPACE_KORRIBAN_DEBRIS: T5 ships at the open-orbit weights, minelayers x2 (3840), derelict turrets t5derturret1/2 "
     "2400 each (turret rows 2153/2154 on the t5platform preset), Sith/Mandalorian capitals as in the T5 orbits.",
     "SALVAGE_AURODIUM_PERCENT 15 (default 4): 3.75x the Aurodium per salvage cycle on T5-T6 wrecks."],
]


def zones(s):
    s.title("Space zones (Revamp): the Small/Medium-only zones (plan section 12, W6c)")
    s.note("Each zone sets MAX_SHIP_SIZE 2 (Small and Medium hulls only), is one starlane from its parent orbit with a lane "
           "back, and pays better than open orbit: RESOURCE_SPAWN_COUNT 75 and CREATURE_SPAWN_COUNT 56 against the 50 nodes "
           "and 45 ships of an open 32x32 orbit (1.5x nodes, 1.25x ships), from richer tables. Units per node are unchanged "
           "(1d4 + 2), so a zone yields about 1.5x an orbit per respawn before the richer mix.")
    s.table(["Tier", "Zone", "Area", "Reached from", "Nodes", "Ships", "Resources", "Enemies", "Salvage"],
            [[z[2], z[0], z[1], z[3], z[4], z[5], z[6], z[7], z[8]] for z in ZONES])
    return s


# -----------------------------------------------------------------------------------------------------------------
# Balance summary (W11e): credits per hour of every space activity by tier, from each generator's own model
# -----------------------------------------------------------------------------------------------------------------
SUMMARY_TIERS = ["T1", "T2", "T3", "T4", "T5", "T6", "T5.5"]
ACTIVE_BAND = (100, 140)       # of the tier's combat rate: every active activity
CONTRABAND_BAND = (150, 200)   # contraband trade after customs and pirates
MINING_BAND = (88, 107)        # "about 90-100%": a no-perk miner (W11e), level with the strip miner
STORE_EXPLORE_MAX = 120        # exploring with schematics and Prototype Tech at their store price
PASSIVE_CAP_MINUTES = 90       # passive income per account a day, in minutes of the tier's combat rate


def income_rows():
    """
    The whole-game income table (plan section 19, "Balance summary (W11e)"): one row per activity with a (credits per
    hour, percent of the tier's combat) cell per tier it has, its band and its source. Combat is the tier's space combat
    with the space lockboxes normal kills drop (scanning.combat_rate; T5.5 is Wild Space), and every percent is of that
    row. Trade is one galaxy-wide loop, measured against T3 combat as trade.py measures it.
    """
    import agents
    import derelicts
    import events
    import mining
    import scanning
    import slicing
    import trade
    import wildspace

    combat = {f"T{t}": scanning.combat_rate(t) for t in range(1, 7)}
    combat["T5.5"] = wildspace.combat_rate()[2]

    def cells(values):
        return {k: (v, 100 * v / combat[k]) for k, v in values.items()}

    def tiers(fn, wild=None):
        out = {f"T{t}": fn(t) for t in range(1, 7)}
        if wild is not None:
            out["T5.5"] = wild
        return out

    def slicing_rate(t):
        """Slicing is done at sites: the data sites and locked caches, their slicing, cache and share of the overhead."""
        w = {k: v for k, v in scanning.mix(t).items() if k in ("DataSite", "LockedCache")}
        value = sum(v * scanning.site_value(k, t) for k, v in w.items())
        minutes = sum(v * (scanning.site_minutes(k, t) + scanning.overhead_minutes(t)) for k, v in w.items())
        return value / minutes * 60

    def store_explore(t):
        saved = slicing.SCHEMATICS_AT_STORE_PRICE
        slicing.SCHEMATICS_AT_STORE_PRICE = True
        try:
            return scanning.explore_rate(t)
        finally:
            slicing.SCHEMATICS_AT_STORE_PRICE = saved

    def rift(tenths):
        return events.run_value(tenths, events.fraction_left(tenths)) / events.run_minutes(tenths) * 60

    def incursion(hours):
        return lambda t: events.incursion_percent(t, hours) / 100 * events.combat_rate(t * 10)

    risk = trade.outcome()
    exalted = trade.standing_outcome_cached()["Tiers"][-1]
    t3 = combat["T3"]
    expanders = [sum(trade.simulate(trade.expanded_hold(hold, (45, 45, 45, 45)), lawful=True)) / 4
                 for _name, hold in trade.HULLS if hold >= 480]

    def galaxy(value):
        return {"T3": (value, 100 * value / t3)}

    w = derelicts.WILD_SPACE_INDEX
    team = derelicts.SALVAGE_REFERENCE_INDUSTRY

    def best_area(key):
        """The best area of each tier for a mining row (a miner goes where the rocks pay most)."""
        out = {}
        for r in mining.rows():
            label = "T5.5" if r["tier"] == mining.WILD_SPACE_TIER else f"T{r['tier']}"
            if r[key] > 0:
                out[label] = max(out.get(label, 0.0), r[key])
        return out

    return [
        ("Combat (normal kills, 60 an hour, space lockboxes)", cells(combat), "baseline", "trade.py, slicing.py"),
        ("Wild Space combat (Rift Raiders, stolen cargo)", cells({"T5.5": combat["T5.5"]}), "100-140%", "wildspace.py"),
        ("Trade, legal goods after risk (freighters, 4-hour average)", galaxy(risk["LegalPerHour"]), "100-140%", "trade.py"),
        ("Trade, legal goods at Exalted standing", galaxy(exalted["LegalPerHour"]), "100-140%", "trade.py"),
        ("Trade, legal goods, freighter with four Cargo Expanders Mk X (best hull)", galaxy(max(expanders)), "100-140%",
         "trade.py (W11d; speed loss not modelled)"),
        ("Trade, every good after customs and pirates", galaxy(risk["ContrabandPerHour"]), "150-200%", "trade.py"),
        ("Trade, every good at Exalted standing", galaxy(exalted["ContrabandPerHour"]), "150-200%", "trade.py"),
        ("Freight contracts (no cargo bought, deposit only)", galaxy(risk["FreightPerHour"]), "75% (W7b)", "trade.py"),
        ("Exploring (schematics valued as components)", cells(tiers(scanning.explore_rate)), "100-140%", "scanning.py"),
        ("Exploring (schematics and Prototype Tech at store price)", cells(tiers(store_explore)), "at most 120%",
         "scanning.py --store-price"),
        ("Exploring, droid-run (best droid at the Sensors seat, Survey Protocol II, every crew bonus)",
         cells(tiers(lambda t: scanning.explore_rate(t, scanning.DROID_CREWS[-1][1]))), "100-140%",
         "scanning.py (review fix 2026-10-30)"),
        ("Slicing sites (data sites and locked caches, with their caches)", cells(tiers(slicing_rate)), "100-140%",
         "slicing.py, scanning.py"),
        ("Faction agent missions (credits)", cells(tiers(agents.tier_rate)), "100-140%", "agents.py"),
        ("Faction agent missions (tokens at 100 credits)", cells(tiers(lambda t: agents.tier_rate(t, with_tokens=True))),
         "100-140%", "agents.py"),
        ("Derelict boarding", cells(tiers(derelicts.board_rate, derelicts.board_rate(w))), "100-140%", "derelicts.py"),
        ("Contested derelict (one boarder, one defender; per player)",
         cells(tiers(lambda t: derelicts.contested_rates(t)[3], derelicts.contested_rates(w)[3])), "100-140%",
         "derelicts.py"),
        ("Derelict salvage team (solo pilot, Industry 80 droids)",
         cells(tiers(lambda t: derelicts.salvage_rate(t, team), derelicts.salvage_rate(w, team))),
         "60-70% of boarding (W15c)", "derelicts.py"),
        ("Incursion (4 active hours)", cells(tiers(incursion(events.ACTIVE_HOURS))), "100-140%", "events.py"),
        ("Incursion (2 active hours)", cells(tiers(incursion(2))), "100-140%", "events.py"),
        ("Rift Run (solo, typical pace)", cells({**{f"T{t}": rift(10 * t) for t in range(1, 6)}, "T5.5": rift(55)}),
         "100-140%", "events.py"),
        ("Mining, three Mining Lasers, no perks (best area of the tier)", cells(best_area("credits")), "about 90-100%",
         "mining.py"),
        ("Strip mining, Industrial, no perks (best area of the tier)", cells(best_area("strip")), "about 90-100%", "mining.py"),
        ("Mining with Asteroid Miner III and Rapid Extraction II", cells(best_area("perks")), "at most 140%", "mining.py"),
        ("Strip mining with Asteroid Miner III and Rapid Extraction II", cells(best_area("perk_strip")), "at most 140%", "mining.py"),
        ("Mining, best pilot build (also Deep Core II, a +5 rare-find module, Prospecting Protocol II)", cells(best_area("rare")),
         "at most 140%", "mining.py (review fix 2026-10-30)"),
        ("Strip mining, best pilot build (also Deep Core II, a +5 rare-find module, Prospecting Protocol II)",
         cells(best_area("rare_strip")), "at most 140%", "mining.py (review fix 2026-10-30)"),
        ("Mining, best pilot build and a best bay droid's ore (Industry 100, Efficiency Protocol II)", cells(best_area("best")),
         "on top of the band (droid)", "mining.py"),
    ]


def passive_rows():
    """Passive income a day in minutes of the tier's combat rate: three holdings per account (holdings.py) and a
    station's Asteroid Drill (stations.py; the city's ore, not a character's)."""
    import holdings
    import scanning
    import stations
    import wildspace

    rows = holdings.income_rows()

    def average(key):
        return 3 * sum(r[key] for r in rows) / len(rows)

    best = sorted(rows, key=lambda r: -r["l3_plant"])[:3]
    top = best[0]
    out = [
        ("Three holdings, level 1 (average type)", f"{average('l1'):.0f} min"),
        ("Three holdings, level 3, best droid, Processing Plant (average type)", f"{average('l3_plant'):.0f} min"),
        ("Three holdings at their best, the three best types",
         f"{sum(r['l3_plant'] for r in best):.0f} min ({sum(r['l3_plant'] * r['events'] for r in best):.0f} after events, "
         f"{sum(r['l3_plant'] * r['defended'] for r in best):.0f} with every raid driven off)"),
        (f"Three holdings at their best, three of the best type ({top['name']})",
         f"{3 * top['l3_plant']:.0f} min ({3 * top['l3_plant'] * top['events']:.0f} after events)"),
    ]
    ratios = []
    for d in stations.drill_income():
        rate = wildspace.combat_rate()[2] if d["area"].startswith("space_ws") else scanning.combat_rate(d["tier"])
        ratios.append((d["day"] / rate * 60, d["best"] / rate * 60))
    out.append(("Asteroid Drill, per city (no droid / best droid)",
                f"{min(r[0] for r in ratios):.0f}-{max(r[0] for r in ratios):.0f} / "
                f"{min(r[1] for r in ratios):.0f}-{max(r[1] for r in ratios):.0f} min, before the city's 5,000 credits a "
                "day of upkeep"))
    return out


def summary_flags(rows):
    """The cells outside their band (active 100-140%, contraband 150-200%, store-valued exploring at most 120%)."""
    bands = {"100-140%": ACTIVE_BAND, "150-200%": CONTRABAND_BAND, "at most 120%": (0, STORE_EXPLORE_MAX),
             "about 90-100%": MINING_BAND, "at most 140%": (0, ACTIVE_BAND[1])}
    out = []
    for name, data, band, _src in rows:
        if band in bands:
            lo, hi = bands[band]
            out += [f"{name} {k} {pct:.1f}%" for k, (_v, pct) in data.items() if not lo <= round(pct, 1) <= hi]
    return out


def summary_cell(data, key):
    return f"{data[key][0]:,.0f} ({data[key][1]:.0f}%)" if key in data else "-"


def balance_summary(s):
    """The Balance summary (W11e) tables on the Space Balance tab."""
    rows = income_rows()
    s.title("Balance summary (W11e): credits per hour of every space activity, and its share of the tier's combat rate")
    s.note("From each generator's --sim model. Combat counts the space lockboxes normal kills drop; T5.5 is Wild Space. "
           "Trade is one galaxy-wide loop measured against T3 combat. Bands: active activities 100-140% of the tier's "
           "combat, contraband after risk 150-200%, passive income at most 90 minutes of the tier's combat a day per "
           "character. Freight contracts and salvage teams have their own lower targets (no cargo bought; a droid team "
           "does the work). Short incursion stints and fast Rift Runs pay more per hour by design (fixed rewards).")
    s.table(["Activity"] + SUMMARY_TIERS + ["Band", "Source"],
            [[name] + [summary_cell(data, k) for k in SUMMARY_TIERS] + [band, src] for name, data, band, src in rows])
    flags = summary_flags(rows)
    s.note("Outside band: " + ("; ".join(flags) if flags else "none."))
    s.title("Passive income a day (minutes of the tier's combat rate)")
    s.table(["Source", "Per day", "", "", "", "", "", "", "", ""],
            [[name, value, "", "", "", "", "", "", "", ""] for name, value in passive_rows()])
    return s


def print_summary():
    """bible_tabs.py --income: the summary as Markdown, for the plan; reads no workbook."""
    rows = income_rows()
    print("| Activity | " + " | ".join(SUMMARY_TIERS) + " | Band |")
    print("|---" * (len(SUMMARY_TIERS) + 2) + "|")
    for name, data, band, _src in rows:
        print(f"| {name} | " + " | ".join(summary_cell(data, k) for k in SUMMARY_TIERS) + f" | {band} |")
    print("\nOutside band: " + ("; ".join(summary_flags(rows)) or "none"))
    print()
    for name, value in passive_rows():
        print(f"- {name}: {value}")


# -----------------------------------------------------------------------------------------------------------------
def components_tab():
    """The component layer (plan section 14, Appendix D; W9a): components, traits, salvage odds and recipe costs."""
    import catalog as c
    import components as comp

    s = Sheet("Ship Components (Revamp)", [26, 14, 30, 30, 30, 30, 30, 60])
    s.title("Ship Components (Revamp): the component layer that module and hull recipes consume (plan section 14, Appendix D)")
    s.note("Generated by tools/SpaceRevampBalance/components.py and catalog.py. Dev Status: Implemented (W9a). Draft numbers, "
           "tune in testing. The rare components, named rank-50 modules, research blueprint traits, schematics and ammo "
           "variants are on Ship Rewards (Revamp) (W9b); manufacturer components, hull traits and hull research are there "
           "too (W9c). W11o: Advanced hulls take a rare-traited part (a Capital Advanced hull its maker's rare component), "
           "and Capital hulls take the capital parts (top band); both are below.")
    s.blank()

    s.title("Components: one item per family and tier (resref sc_<family>_<tier>, ESS9, one per inventory slot)")
    s.note("Each component costs two material units (one base, one signature material) and stands in for two units of the "
           "module or hull bill it joins. Recipe levels 2 / 10 / 20 / 30 / 40 for tiers 1-5 (required rank = level - 3). "
           "Every family also comes from salvage; a salvaged Life Support System comes plain, since only crafting makes its variants.")
    used_by = {}
    for fam, target in comp.MODULE_COMPONENT.items():
        used_by.setdefault(target, []).append(fam)
    hulls_by = {}
    for role, fams in comp.ROLE_COMPONENTS.items():
        for f in fams:
            hulls_by.setdefault(f, []).append(role)
    rows = []
    for (short, enum, name, skill, model, _b, _s, desc) in comp.FAMILIES:
        tiers = [", ".join(f"{r} {q}" for r, q in comp.components_for_recipe(enum, t)) for t in comp.TIERS]
        if enum in ("HullFrame", "ShipReactor", "ThrusterAssembly"):
            hull_text = "Every hull" + (" (two thrusters for Interceptors and Blockade Runners)" if enum == "ThrusterAssembly" else
                                        " (1 / 2 / 3 / 4 by size)" if enum == "HullFrame" else "")
        else:
            hull_text = ", ".join(hulls_by.get(enum, [])) or "-"
        modules = ", ".join(used_by.get(enum, [])) or "-"
        rows.append([f"{name} (sc_{short})", skill, *tiers, f"{desc} Modules: {modules}. Hulls: {hull_text}."])
    s.table(["Component", "Crafted by", "Tier 1", "Tier 2", "Tier 3", "Tier 4", "Tier 5", "Used by"], rows)

    s.title("Recipe bills: how module and hull recipes take components")
    s.table(["Recipe", "Before (W3)", "After (W9a)", "", "", "", "", "Notes"], [
        ["High module", "3 refined ore + 2 electronics", "1 component + 2 refined ore + 1 electronics", "", "", "", "",
         "Tier of the rank (rank / 10 + 1, max 5). Capital modules take two of everything."],
        ["Mid or Low module", "2 refined ore + 1 electronics", "1 component + 1 refined ore", "", "", "", "", ""],
        ["Ship deed", "Refined ore x (8 / 12 / 18 / 30 by size) + electronics x half", "Hull Frames (1 / 2 / 3 / 4) + Ship Reactor + "
         "Thruster Assembly (2 for Interceptor, Blockade Runner) + role components; the rest of the units as refined ore and "
         "electronics, two to one", "", "", "", "", "Tier of the Piloting gate. Same unit count as before."],
    ])

    s.title("Material cost per module rank, before and after (one module; units, and the materials' item value in credits)")
    s.note("Units count every material, a component as its two inputs. Value sums the materials' item Cost (Module/uti). "
           "After values range over the families that use the row; the unit count is flat by design.")
    cost_rows = []
    for r in m.STEPS:
        for row, capital in (("High", False), ("Mid/Low", False), ("High", True), ("Mid/Low", True)):
            if capital and r < 40:
                continue
            before = c.legacy_module_bill(r, "High" if row == "High" else "Low", capital)
            afters = []
            for fam in comp.MODULE_COMPONENT:
                afters.append(c.expand_bill(c.module_bill(fam, r, "High" if row == "High" else "Low", capital)))
            values = sorted({c.bill_value(a) for a in afters})
            cost_rows.append([r, row + (" capital" if capital else ""), c.bill_units(before), c.bill_value(before),
                              c.bill_units(afters[0]), f"{values[0]}-{values[-1]}" if len(values) > 1 else values[0], "", ""])
    s.table(["Rank", "Row", "Units before", "Value before", "Units after", "Value after", "", ""], cost_rows)

    s.title("Material cost per ship deed, before and after")
    hull_rows = []
    for role, info in m.ROLES.items():
        for adv in (False, True):
            before = c.legacy_hull_bill(role, adv)
            after = c.expand_bill(c.hull_bill(role, adv))
            hull_rows.append([role + (" (Advanced)" if adv else ""), info["size"], c.bill_units(before), c.bill_value(before),
                              c.bill_units(after), c.bill_value(after), "",
                              ", ".join(f"{q}x {res}" for res, q in c.hull_bill(role, adv))])
    s.table(["Role", "Size", "Units before", "Value before", "Units after", "Value after", "", "After bill"], hull_rows)
    s.note("Advanced rows leave out the rare part (next table). Capital rows count the capital parts by their materials: "
           "their Refined Ardanium replaces the hull's Refined Gostian at the same value (W11o).")

    s.title("Rare parts in Advanced hull recipes (W11o, Appendix D), within the W11e cost band (at most 1.27x pre-revamp)")
    s.note("Small, Medium and Large Advanced hulls have a rare-trait slot: one more component of the hull's tier, of a family "
           "the recipe already takes, carrying a rare trait (a salvaged part; section 14's fourth rare component). The "
           "crafted rare components (650-2,063) do not fit these hulls' budgets. A Capital Advanced hull takes its maker's "
           "crafted rare component in place of the part it is built on and its electronics (Thorilide Core for the Capital "
           "Class Reactor); a tier 5 component of any salvage family with a rare trait stands in for it. The slot's or "
           "stand-in's rare trait becomes a hull trait at half value. Values: material credits; the slot or stand-in from "
           "the cheapest to the dearest qualifying component.")
    rows = []
    for r in c.advanced_cost_rows(c.full_catalog()[1]):
        rows.append([r["Name"], r["Size"], r["Pre"], r["WithRare"] or "-",
                     f"{r['WithRare'] / r['Pre']:.2f}x" if r["WithRare"] else "-", f"{r['Cheapest']}-{r['Worst']}",
                     f"{r['Cheapest'] / r['Pre']:.2f}-{r['Worst'] / r['Pre']:.2f}x",
                     (r["Rare"] or "rare-trait slot") + "; families: "
                     + ", ".join(comp.family(f)[2] for f in c.stand_in_families(next(h for h in c.full_catalog()[1] if h["Name"] == r["Name"])))])
    s.table(["Advanced hull", "Size", "Pre-revamp", "With rare", "Ratio", "With slot or stand-in", "Ratio", "Rare part"], rows)

    s.title("Capital parts: the top band of Capital hull recipes (W11o, plan section 14)")
    s.note("Three legacy capital construction parts stand above tier 5 for the families every hull takes. A Capital hull "
           "takes 2 Structural Components, a Reactor and Thrusters instead of its 4 Hull Frames, Ship Reactor and Thruster "
           "Assembly, and five fewer Refined Gostian per part, so it keeps its material value (4,825-5,025). Recipe level "
           f"{comp.CAPITAL_PART_LEVEL} (category Capital Construction); the legacy level 52 recipes for these three are "
           "retired. A part keeps its tier 5 components' traits and passes them on to the hull.")
    s.table(["Part", "Resref", "Crafted by", "Level", "RecipeType", "Value", "Per Capital hull", "Inputs"],
            [[x["Name"], x["Resref"], x["Skill"], x["RecipeLevel"], x["RecipeType"], c.material_cost(x["Resref"]),
              next(p[6] for p in comp.CAPITAL_PARTS if p[1] == x["Resref"]),
              ", ".join(f"{q}x {r}" for r, q in x["Components"])] for x in c.capital_part_recipes()])

    s.title("Component traits: a module crafted from components inherits every trait they carry")
    s.note("Percent effects change the module's own numbers (DMG, Accuracy, capacitor use, hull, shield, repair amount, "
           "capacitor, capacitor regen, Defense, resistances), rounded half away from zero. Evasion adds to the ship's "
           "Evasion, speed adds percent points of ship speed, Module Bonus adds to a gathering module's Module Bonus, "
           "rare-find chance adds points to the mining rare-metal roll and to an elite or boss wreck's rare-find roll. "
           "Crafted variants are trade-offs; salvaged common traits are one small bonus; rare traits come only from salvage. "
           "Items store traits in the SHIP_COMPONENT_TRAITS local and show them in brackets after the name and on examine. "
           f"A ship deed inherits its components' traits too, and its ship applies {comp.HULL_TRAIT_SHARE}% of them as "
           "hull traits (Ship Rewards (Revamp), W9c). Manufacturer traits come only on manufacturer components.")
    s.table(["Trait", "Kind", "Families", "Effects", "", "", "", "Id"],
            [[name, kind, ", ".join(fams), comp.effect_text(eff), "", "", "", tid] for (tid, _e, name, kind, fams, eff) in comp.TRAITS])

    s.title("Salvaged components (Salvager on a wreck)")
    s.note("Each salvage cycle rolls once for a salvaged component of the wreck's tier (tier 6 gives tier 5) and a random "
           "generic family. It carries a trait: rare at the rare-trait chance, else one of the family's common traits; a "
           "Life Support System has neither and comes plain. Trait Hunter I / II (Gathering 20 / 40) add 10 / 20 points to "
           "the rare-trait chance. Data sites give only components with a trait, so never life support.")
    s.table(["Wreck", "Component per cycle", "Rare trait", "With Trait Hunter I", "With Trait Hunter II", "", "", ""],
            [[d, f"{comp.SALVAGED_COMPONENT_PERCENT[d]}%", f"{comp.RARE_TRAIT_PERCENT[d]}%",
              f"{comp.RARE_TRAIT_PERCENT[d] + comp.TRAIT_HUNTER[0]}%", f"{comp.RARE_TRAIT_PERCENT[d] + comp.TRAIT_HUNTER[1]}%",
              "", "", ""] for d in ("Normal", "Elite", "Boss")])
    return s


def rewards_tab():
    """The space rewards (plan sections 7, 8 and 14; W9b): named modules, rare components, schematics, designs, ammo."""
    import catalog as c
    import components as comp
    import rewards as rw

    s = Sheet("Ship Rewards (Revamp)", [30, 16, 16, 16, 16, 16, 16, 70])
    s.title("Ship Rewards (Revamp): named rank-50 modules, rare components, schematics, Hull Designs, ammo variants, research")
    s.note("Generated by tools/SpaceRevampBalance/rewards.py, components.py and catalog.py. Dev Status: Implemented (W9b, "
           "W9c). Draft numbers, tune in testing. Wild Space and slicing add more sources later (W12b, W12c).")
    s.blank()

    steps, hulls, components = c.full_catalog()
    by_tag = {x["Tag"]: x for x in steps}
    s.title(f"Named rank-50 modules: each rank-45 number plus {rw.NAMED_STEP_SHARE:.0%} of its rank 40 -> 45 step "
            "(at least +1), Attack and Accuracy included; penalties unchanged")
    s.note(f"Recipe level {rw.NAMED_RECIPE_LEVEL} (Engineering {rw.NAMED_RECIPE_LEVEL - 3}), unlocked by a Module Schematic, "
           f"{rw.NAMED_ENHANCEMENT_SLOTS} enhancement slots, research cost +{rw.NAMED_RESEARCH_COST_MODIFIER:.0%}, Piloting 50 to "
           "fit; droids work rank 45 at most. Bill: twice the rank-45 bill plus a Thorilide Core and an Aurodium Plating. "
           "Module Schematics drop from SPACE_BOSS_T5 (weight 1 each beside x150) and SPACE_BOSS_T6 (beside x10), about 5% "
           "of boss rolls for any schematic, and from those tables' salvage rare finds. A full rank step is worth about "
           f"1.3x kill speed (Space Balance section M), so the share keeps a full named fit within {rw.NAMED_GAIN_CAP}x of "
           "a rank-45 fit.")
    keys = ["Dmg", "Attack", "Accuracy", "Shield", "Hull", "Repair", "MaxCapacitor", "CapacitorRegen", "ModuleAccuracy", "ModuleDefense",
            "ModuleEvasion", "ResistAll"]
    rows = []
    for x in [s_ for s_ in steps if s_.get("Named")]:
        base = by_tag[x["Tag"][:-2] + "45"]
        nums = "; ".join(f"{k} {base[k]} -> {x[k]}" for k in keys if base.get(k))
        rows.append([x["Name"], x["Family"], x["Tag"], rw.unlock_resref(x["Tag"][:x["Tag"].rindex("_")]), x["RecipeType"],
                     x["RecipeLevel"], "", f"{nums}. Bill: " + ", ".join(f"{q}x {r}" for r, q in x["Components"])])
    s.table(["Module", "Family", "Tag", "Module Schematic", "RecipeType", "Level", "", "Numbers (rank 45 -> named) and bill"], rows)

    s.title("Rare components (top band, tier 5)")
    s.note("Used by the named modules and by Capital Advanced hull recipes (W11o; a rare-traited tier 5 component "
           "stands in; smaller Advanced hulls take a rare-traited part instead, Ship Components (Revamp)). Prototype Tech drops from space slicing (locked caches and "
           "data cores, W12b) and Wild Space (W12c).")
    s.table(["Component", "Resref", "Crafted by", "Level", "RecipeType", "", "", "Inputs"],
            [[x["Name"], x["Resref"], x["Skill"], x["RecipeLevel"], x["RecipeType"], "", "",
              ", ".join(f"{q}x {r}" for r, q in x["Components"])] for x in components if x["Family"] in
             {f[1] for f in comp.RARE_FAMILIES}])

    s.title("Ship Schematics: recipe unlocks for the Advanced ships' deeds")
    s.note("Every Advanced deed recipe needs its Ship Schematic. Sources now: elite and boss wreck salvage rare finds "
           "(ships of the wreck's tier or lower). Rift Raider schematics come only from Wild Space (W12c).")
    s.table(["Ship", "Schematic", "Tier", "Wild Space only", "", "", "", "Recipe"],
            [[x["ShipName"], x["Resref"], x["Tier"], x["WildSpaceOnly"], "", "", "", x["RecipeName"]] for x in c.ship_schematics(hulls)])

    s.title("Hull Designs: the Appendix C launch skins, each unlocked by its Design Schematic")
    s.note("Every ship keeps its Standard design. A Design Schematic (dsgn_<appearance>) unlocks one design for the "
           "character (Player.UnlockedHullDesigns); Ship Management's Refit Design changes a ship to a design unlocked for "
           "its model while it is docked at the starport, for the fee below. Designs do not change a ship's stats.")
    s.table(["Size", "Refit fee", "Transfer fee", "", "", "", "", ""],
            [[k, v, rw.TRANSFER_FEE[k], "", "", "", "", ""] for k, v in rw.REFIT_FEE.items()])
    s.note("Transfer fee: a direct ship transfer (Ship Management's Transfer Ship, plan section 7) costs the giver this; a "
           "player market sale pays the market tax instead. Hull Designs never change hands.")
    design_rows = {}
    for d in c.designs(hulls):
        design_rows.setdefault(d["ShipName"], []).append(f"{d['Name']} ({d['Appearance']})")
    s.table(["Ship", "Designs", "", "", "", "", "", "Patterns (appearance)"],
            [[k, len(v), "", "", "", "", "", ", ".join(v)] for k, v in design_rows.items()])

    s.title("Salvage rare finds: the share of an elite or boss wreck's rare finds that is a reward instead of the table item")
    s.table(["Wreck", "Design Schematic", "Ship Schematic", "Rare torpedoes", "Table item", "", "", "Notes"],
            [[k, f"{v['design']}%", f"{v['ship']}%", f"{v['torpedo']}%", f"{100 - v['design'] - v['ship'] - v['torpedo']}%",
              "", "", f"Rare finds are 10% (elite) / 20% (boss) of salvage cycles; torpedoes come {rw.RARE_TORPEDO_QUANTITY} at a time."]
             for k, v in rw.RARE_FIND_REWARDS.items()])

    s.title("Ammo variants: a launcher fires the loaded variant (use the item), else plain ammo, else any variant carried")
    s.table(["Ammo", "Resref", "Launcher", "Damage type", "DMG", "Accuracy", "Rider", "Description"],
            [[a["name"], a["resref"], a["family"], a["damage"], f"{a['dmg']}%", f"+{a['accuracy']}",
              a["rider"] if a["rider"] == "None" else f"{a['rider']} {a['rider_percent']}% / {a['rider_seconds']} s",
              a["description"] + ("" if a["signature"] else " Boss wreck salvage only.")] for a in rw.AMMO])
    s.table(["Recipe", "RecipeType", "Tier", "Level", "Quantity", "", "", "Components"],
            [[x["RecipeName"], x["RecipeType"], x["Tier"], x["RecipeLevel"], x["Quantity"], "", "",
              ", ".join(f"{q}x {r}" for r, q in x["Components"])] for x in c.ammo_recipes()])

    s.title("Research blueprints for ship modules")
    s.note("Every revamp module recipe researches into a blueprint as on the ground (levels 1-10: item bonuses, licensed "
           "runs, credit and time reductions, an enhancement slot). Its item bonuses and guaranteed bonuses are blueprint "
           "traits stamped on the crafted module, rolled from the module's component family; the nth item bonus is tier n, "
           "capped at 1 for recipe levels up to 20 and 2 for 21-40. Spending a Prototype Tech when a job starts adds a "
           f"guaranteed tier {rw.PROTOTYPE_TECH_BONUS_TIER} trait. Ship deed recipes research the same way (W9c): their "
           f"blueprint traits are the hull-side stats ({', '.join(comp.HULL_BLUEPRINT_STATS)}), stamped on the deed, and "
           f"the ship applies {comp.HULL_TRAIT_SHARE}% of them as hull traits.")
    s.table(["Trait", "Tier", "Families", "Effects", "", "", "", "Id"],
            [[name, tier, ", ".join(fams), comp.effect_text(eff), "", "", "", tid]
             for (tid, _e, name, _k, fams, eff, tier) in comp.blueprint_traits()])

    s.title("Hull traits: a ship deed inherits the traits of the components it is crafted from (W9c)")
    s.note(f"A registered ship keeps its deed's traits and applies {comp.HULL_TRAIT_SHARE}% of each stat's summed value, "
           "rounded half away from zero: hull, shield and capacitor as percent points of the hull's percent bonus; capacitor "
           "regen, Accuracy, Defense and resistances as a percent of the ship's total; DMG as percent points of weapon "
           "damage; Evasion as points; speed as percent points. Capacitor use, repair amount, Module Bonus and rare-find "
           "chance are module numbers and do nothing on a hull. A Small hull built from four rare-traited components gains "
           "about 3% on a handful of stats, about a tenth of a rank step (1.3x kill speed). "
           f"A Capital hull's bill is {comp.CAPITAL_BILL_SCALE}x (capital construction), so its deed keeps one copy of each "
           f"trait per {comp.CAPITAL_BILL_SCALE} units of its scaled components that carried it, rounded half away from zero; its rare "
           "component's traits pass on whole.")
    s.table(["Trait", "Kind", "On a component or module", "On a hull", "", "", "", "Id"],
            [[name, kind, comp.effect_text(eff), hull_effect_text(eff), "", "", "", tid]
             for (tid, _e, name, kind, fams, eff) in comp.TRAITS if kind in ("Rare", "Manufacturer")])

    s.title("Manufacturer components (Appendix D): a tier 5 component carrying its maker's trait (W9c)")
    s.note("Each is its family's tier 5 item (sc_<family>_5) with the maker's trait, so every tier 5 recipe of the family "
           "takes it and the trait reaches the module or hull built from it. Never crafted. Sources now: aces (weight "
           f"{rw.ACE_LOOT_WEIGHTS['maker_component']} of {sum(rw.ACE_LOOT_WEIGHTS.values())} in each ace table) and salvage of the maker's NPC ships: "
           + ", ".join(f"{k} {v}%" for k, v in comp.MANUFACTURER_SALVAGE_PERCENT.items()) + " per salvage cycle. Wreck "
           "makers: Republic and Czerka customs their own; Sith customs, the Imperial fleet (tier 6) and the Sith capitals "
           "Sith; Clan Zel Arun (tier 4) and the Mandalorian capitals Mandalorian; pirate raiders and the other faction "
           "tiers Corellian; an ace its own maker. Chiss come from aces and the black-market stores, Hutt from aces until the Hutt "
           "enforcers, Rift Raider from Wild Space (W12c). Faction agent stores (W15a) sell their maker's component for 25 "
           "tokens at Honored, and the Smugglers and the Hutt Cartel also sell the Chiss Sensor Array (the black markets, "
           "W11o).")
    s.table(["Component", "Maker", "Family", "Item", "", "", "", "Trait effects"],
            [[name, maker, fam, f"sc_{comp.family(fam)[0]}_{comp.MANUFACTURER_TIER}", "", "", "", comp.effect_text(eff)]
             for (_tid, _e, name, maker, fam, eff) in comp.MANUFACTURERS])

    aces = c.ace_rows(hulls)
    s.title("Aces (plan section 11): one named rare-spawn pilot per orbit and per Small/Medium zone (W9c)")
    s.note(f"Each is an {rw.ACE_DIFFICULTY} of its area's top faction level (tier x {rw.ACE_LEVEL_PER_TIER}) in a role ship, "
           "converted by the Space Enemies (Revamp) rules like every NPC ship (Elite: Medium hull class and the Elite HP and "
           f"damage curves). Spawn weight {rw.ACE_SPAWN_WEIGHT} in an orbit table (75,456 in all at tier 1-4, before the Hutt "
           f"enforcers at Hutlar and the Smuggler's Moon: {rw.ACE_SPAWN_WEIGHT / 75456:.2%} of spawn rolls; 75,648 at tier "
           f"5-6, which add the faction capitals: "
           f"{rw.ACE_SPAWN_WEIGHT / 75648:.2%}; the 0.8% share of a ground rare at weight 1 beside about 120), "
           f"{2 * rw.ACE_SPAWN_WEIGHT} in a two-tier zone, marked "
           "rare so one at a time per area. Loot: the tier's elite table (66%, 5 rolls) and its own table SPACE_ACE_<KEY> "
           f"(IsRare, every entry rare) at 100% and {rw.ACE_SECOND_ROLL}% (one roll each): Design Schematic "
           f"{rw.ACE_LOOT_WEIGHTS['design']}, Module Schematic {rw.ACE_LOOT_WEIGHTS['module']}, trophy "
           f"{rw.ACE_LOOT_WEIGHTS['trophy']}, a component of its tier with a rare trait {rw.ACE_LOOT_WEIGHTS['rare_component']}, "
           f"its maker's manufacturer component {rw.ACE_LOOT_WEIGHTS['maker_component']}, the Rift Key of its tier "
           f"{rw.ACE_LOOT_WEIGHTS['rift_key']} (W15b; tier 6 aces the tier 5.5 key). Its wreck carries a data core (the "
           f"SPACE_ACE creature local) and yields its maker's component in salvage.")
    by_tag = {e["CreatureTag"]: e for e in __import__("npc_catalog").entries(
        m.REPO, [a["tag"] for a in aces], {a["tag"]: (a["role"], a["Level"], a["name"]) for a in aces})}
    s.table(["Ace", "Area", "Tier / level", "Role", "Hull / shield", "Hull Design", "Maker", "Loot"],
            [[f"{a['name']} ({a['tag']})", f"{a['area_text']} ({a['table']})", f"T{a['tier']} / L{a['Level']}", a["role"],
              f"{by_tag[a['tag']]['Hull']} / {by_tag[a['tag']]['Shield']}",
              f"{a['Design']['ShipName']} {a['Design']['Name']} ({a['design']})", a["maker"],
              f"{a['LootTable']}: {a['Design']['Resref']}, {a['ModuleSchematic']}, {a['TrophyResref']} ({a['TrophyName']}), "
              f"{a['RareResref']} [{a['RareTrait']}], {a['MakerResref']} [{a['MakerTrait']}]"] for a in aces])

    s.title("Trophies: property structures the aces drop (W9c)")
    s.note("Structure items (structure_04NN, model 202 like every structure) that place an existing placeable no other "
           "structure uses, in homes, city buildings and starship interiors. Named for the piece, not the pilot.")
    s.table(["Trophy", "Item", "StructureType", "Placeable", "", "", "", "Description"],
            [[a["TrophyName"], a["TrophyResref"], a["TrophyId"], a["TrophyPlaceable"], "", "", "", a["TrophyText"]] for a in aces])

    s.title("Space decor: Fabrication furniture (W11o)")
    s.note("Crafted structures (structure_50NN after the station buildings) for homes, city buildings, stations and starship "
           "interiors, each an existing placeable no other structure uses, at the bill and level of the Electronics furniture "
           "recipe named. Rows on the Fabrication Recipes tab.")
    s.table(["Decor", "Item", "StructureType", "Placeable", "Recipe", "Level", "Copies", "Description"],
            [[d["Name"], d["Resref"], d["StructureId"], d["Placeable"], d["RecipeId"], d["Level"], d["Copies"], d["Text"]]
             for d in rw.decor_rows()])

    s.title("Space achievements (W9c; W11o added the Fighter, Corvette and Basilisk interiors and the crewed kill)")
    s.table(["Achievement", "Id", "Enum", "", "", "", "", "Description"],
            [[name, aid, enum, "", "", "", "", text] for (aid, enum, name, text) in rw.achievements()])
    return s


def hull_effect_text(effects):
    """A trait's effects on a hull: HULL_TRAIT_SHARE percent of each hull stat, rounded half away from zero."""
    import components as comp
    parts = []
    for stat, value in effects:
        if stat not in comp.HULL_TRAIT_STATS:
            continue
        scaled = value * comp.HULL_TRAIT_SHARE / 100
        hull_value = int(scaled + (0.5 if scaled > 0 else -0.5))
        if hull_value:
            parts.append(comp.effect_text([(stat, hull_value)]))
    return ", ".join(parts) or "no effect on a hull"


def check(sheets):
    """Exit 1 when a generated tab differs from the workbook's copy (--check); writes nothing."""
    zin = zipfile.ZipFile(WORKBOOK)
    wb = zin.read("xl/workbook.xml").decode()
    targets = dict(re.findall(r'Id="(rId\d+)"[^>]*Target="([^"]+)"', zin.read("xl/_rels/workbook.xml.rels").decode()))
    stale = []
    for sh in sheets:
        mm = re.search(r'<sheet [^>]*name="%s"[^>]*r:id="(rId\d+)"' % re.escape(html.escape(sh.name)), wb)
        path = "xl/" + targets[mm[1]].lstrip("/").replace("xl/", "") if mm else None
        if path is None or zin.read(path).decode("utf-8") != sh.xml():
            stale.append(sh.name)
    print("Bible tabs " + ("out of date: " + ", ".join(stale) if stale else "current"))
    if stale:
        sys.exit(1)


# -----------------------------------------------------------------------------------------------------------------
def write(sheets):
    tmp = WORKBOOK.with_suffix(".tmp.xlsx")
    zin = zipfile.ZipFile(WORKBOOK)
    wb = zin.read("xl/workbook.xml").decode()
    rels = zin.read("xl/_rels/workbook.xml.rels").decode()
    ct = zin.read("[Content_Types].xml").decode()
    targets = dict(re.findall(r'Id="(rId\d+)"[^>]*Target="([^"]+)"', rels))
    next_id = max(int(x) for x in re.findall(r'sheetId="(\d+)"', wb)) + 1
    next_rid = max(int(x) for x in re.findall(r'Id="rId(\d+)"', rels)) + 1
    next_file = max(int(re.search(r"sheet(\d+)\.xml", n)[1]) for n in zin.namelist() if re.match(r"xl/worksheets/sheet\d+\.xml$", n)) + 1
    payload = {}
    for sh in sheets:
        esc = html.escape(sh.name)
        mm = re.search(r'<sheet [^>]*name="%s"[^>]*r:id="(rId\d+)"' % re.escape(esc), wb)
        if mm:
            path = "xl/" + targets[mm[1]].lstrip("/").replace("xl/", "")
        else:
            path = f"xl/worksheets/sheet{next_file}.xml"
            wb = wb.replace("</sheets>", f'<sheet name="{esc}" sheetId="{next_id}" r:id="rId{next_rid}"/></sheets>')
            rels = rels.replace("</Relationships>", f'<Relationship Id="rId{next_rid}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{next_file}.xml"/></Relationships>')
            ct = ct.replace("</Types>", f'<Override PartName="/{path}" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>')
            next_id, next_rid, next_file = next_id + 1, next_rid + 1, next_file + 1
        payload[path] = sh.xml().encode("utf-8")
    payload["xl/workbook.xml"] = wb.encode("utf-8")
    payload["xl/_rels/workbook.xml.rels"] = rels.encode("utf-8")
    payload["[Content_Types].xml"] = ct.encode("utf-8")
    with zipfile.ZipFile(tmp, "w") as zout:
        for item in zin.infolist():
            if item.filename in payload:
                zout.writestr(item, payload.pop(item.filename), compress_type=zipfile.ZIP_DEFLATED)
            else:
                zout.writestr(item, zin.read(item.filename))
        for path, data in payload.items():
            zout.writestr(path, data, compress_type=zipfile.ZIP_DEFLATED)
    zin.close()
    shutil.move(tmp, WORKBOOK)
    lay = json.loads(LAYOUT.read_text(encoding="utf-8"))
    for sh in sheets:
        lay["columnsBySheet"][sh.name] = sh.layout()
    LAYOUT.write_text(json.dumps(lay, separators=(",", ":"), ensure_ascii=False), encoding="utf-8")


if __name__ == "__main__":
    if "--income" in sys.argv:
        print_summary()
        sys.exit(0)
    import agents
    import derelicts
    import droids
    import events
    import holdings
    import scanning
    import slicing
    import stations
    import trade
    import wildspace
    tabs = [starships(), modules(), enemies(), balance(), trade.trade_tab(Sheet), components_tab(),
            scanning.scanning_tab(Sheet), rewards_tab(), slicing.slicing_tab(Sheet), wildspace.wildspace_tab(Sheet),
            cloak.cloak_tab(Sheet), stations.stations_tab(Sheet), droids.droids_tab(Sheet),
            holdings.holdings_tab(Sheet), agents.agents_tab(Sheet), derelicts.derelicts_tab(Sheet),
            events.events_tab(Sheet)]
    if "--check" in sys.argv:
        check(tabs)
        sys.exit(0)
    write(tabs)
    print({t.name: t.n for t in tabs})
