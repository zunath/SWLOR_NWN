"""Space revamp balance model (plan W0): every number the Bible draft lists comes from here, and the checks run it through
SWLOR.CombatSim's space mode.

Rules (plan sections 5, 7, 8, 9, 11):
- Piloting rank adds no Attack, Accuracy or Defense. The ground 8 + 2*rank terms live on gear: the hull carries the
  flat 8 and each weapon step carries Attack 2r and Accuracy 2r. Defense's 1.8r (ground armor 1.2r plus armor gear)
  and Evasion's 2r are split: the hull holds 4/5 of each at the pilot's Piloting rank (built_in_defense,
  built_in_evasion) and Hull Plating and Thrusters carry the other 1/5. Rank also sets the hull's built-in third of hull
  and shield (built_in_hp).
- Accuracy and Evasion add AGI x 3 (launchers: PER x 3 for accuracy). Attack adds the damage attribute
  (PER energy, MGT launcher). Defense adds VIT.
- NPC ships are the ground Enemy Stat Presets at the same level and difficulty, converted by role.
"""
import io
import json
import math
import os
import re
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
# Scenario and result files for the simulator runs; override with SPACE_BALANCE_WORK.
HERE = Path(os.environ.get("SPACE_BALANCE_WORK", tempfile.gettempdir())) / "space-revamp-balance"
HERE.mkdir(parents=True, exist_ok=True)
# Build first: dotnet build SWLOR.CombatSim -c Release. Override with SWLOR_COMBATSIM.
SIM = Path(os.environ.get("SWLOR_COMBATSIM", REPO / "SWLOR.CombatSim" / "bin" / "Release" / "net10.0" / "SWLOR.CombatSim.exe"))
STEPS = list(range(0, 50, 5))
SIZES = ["Small", "Medium", "Large", "Capital"]
SIZE_INDEX = {s: i for i, s in enumerate(SIZES)}

# ---------------------------------------------------------------------------------------------------------------
# Ground anchors
# ---------------------------------------------------------------------------------------------------------------
# Ground longsword DMG by required rank (Bible, Equipment - Weapons).
GROUND_DMG = {0: 5, 5: 7, 10: 10, 15: 11, 20: 14, 25: 15, 30: 18, 35: 19, 40: 22, 45: 23, 50: 24}
# Ground fight length, a longsword autoattacking a same-level Normal Melee enemy (plan section 19).
GROUND_TTK = {5: 18, 15: 34, 25: 47, 35: 47, 45: 51}


def load_presets():
    raw = subprocess.run(["git", "-C", str(REPO), "show", "HEAD:design/bible/SWLOR Design Bible.xlsx"],
                         capture_output=True).stdout
    z = zipfile.ZipFile(io.BytesIO(raw))
    wb = z.read("xl/workbook.xml").decode()
    rels = z.read("xl/_rels/workbook.xml.rels").decode()
    ss = [re.sub(r"<[^>]+>", "", s) for s in re.findall(r"<si>(.*?)</si>", z.read("xl/sharedStrings.xml").decode(), re.S)]
    names = {re.search(r'name="([^"]+)"', t)[1]: re.search(r'r:id="([^"]+)"', t)[1] for t in re.findall(r"<sheet\b[^>]*>", wb)}
    target = dict(re.findall(r'Id="(rId\d+)"[^>]*Target="([^"]+)"', rels))
    x = z.read("xl/" + target[names["Enemy Stat Presets"]].replace("/xl/", "").lstrip("/")).decode()
    rows = []
    for r in re.findall(r"<row[^>]*>(.*?)</row>", x, re.S):
        cells = {}
        for c in re.finditer(r'<c r="([A-Z]+)\d+"([^>]*?)(?:/>|>(.*?)</c>)', r, re.S):
            v = re.search(r"<v>(.*?)</v>", c[3] or "")
            cells[c[1]] = ss[int(v[1])] if (v and 't="s"' in c[2]) else (v[1] if v else "")
        rows.append(cells)
    head = rows[0]
    cols = {v: k for k, v in head.items()}
    out = {}
    for r in rows[1:]:
        if not r.get("A") or "|" not in r["A"]:
            continue
        g = lambda n: float(r[cols[n]])
        out[(int(g("Level")), r[cols["Difficulty"]], r[cols["Role"]])] = dict(
            mgt=g("MGT"), per=g("PER"), wil=g("WIL"), vit=g("VIT"), agi=g("AGI"), hp=g("HP"), stm=g("STM"),
            dmg=g("DMG"), atk=g("Attack"), eva=g("Evasion"), pdef=g("Physical Defense"), delay=g("Delay"))
    return out


PRESETS = load_presets()

# ---------------------------------------------------------------------------------------------------------------
# Tunables (the values the Bible draft publishes)
# ---------------------------------------------------------------------------------------------------------------
T = dict(
    # Size rules
    size_hit_penalty=10, size_damage_penalty=0.12,
    # Weapon output by the hull it is fitted to (Light, Medium, Heavy) and capital weapons.
    weapon_size_mult={"Small": 1.0, "Medium": 1.1, "Large": 1.35, "Capital": 1.35},
    capital_weapon_mult=2.0,
    # HP, repair and capacitor module output by hull size.
    module_size_mult={"Small": 1.0, "Medium": 1.1, "Large": 1.1, "Capital": 1.1},
    # Pilot pools
    cap_per_wil=2, cap_regen_per_wil=0.05,
    shield_regen_pct={"Small": 0.005, "Medium": 0.0055, "Large": 0.006, "Capital": 0.0065},
    shield_regen_wil=0.02,  # +2% of the base rate per WIL above 10
    # NPC conversion
    npc_hp_mult={5: 1.55, 15: 1.4},
    npc_dmg_mult={5: 1.15, 15: 0.58, 25: 0.45},
    # Elites and bosses: extra HP and damage factors on top of the Normal conversion, by level.
    elite_hp={5: 0.65, 15: 0.74, 25: 0.65, 35: 0.55, 45: 0.38}, elite_dmg={5: 0.8, 15: 0.95, 25: 0.87, 35: 0.64, 45: 0.6},
    boss_hp={5: 0.54, 15: 0.55, 25: 0.48, 35: 0.4, 45: 0.28}, boss_dmg={5: 1.7, 15: 2.2, 25: 2.07, 35: 1.7, 45: 1.5}, capital_hp=1.5, npc_shield_share=0.5, npc_shield_regen_pct=0.005,
)


def curve(name, level):
    c = {int(k): v for k, v in T[name].items()}
    keys = sorted(c)
    if level <= keys[0]:
        return c[keys[0]]
    if level >= keys[-1]:
        return c[keys[-1]]
    for a, b in zip(keys, keys[1:]):
        if a <= level <= b:
            f = (level - a) / (b - a)
            return c[a] * (1 - f) + c[b] * f


def npc_hp_mult(level):
    return curve("npc_hp_mult", level)


# ---------------------------------------------------------------------------------------------------------------
# Modules (Small-hull values; size multipliers apply on bigger hulls)
# ---------------------------------------------------------------------------------------------------------------
# HP per step for Hull Plating (hull) and Shield Booster (shield); the shape follows ground Normal HP by level.
HP_STEP = {0: 10, 5: 40, 10: 95, 15: 150, 20: 200, 25: 250, 30: 290, 35: 325, 40: 360, 45: 395}
# Hull Plating and Shield Booster give 2/3 of the HP step. The hull holds the other third built in, at the pilot's Piloting
# rank (built_in_hp), so a standard fit keeps its total while a bare or refitted hull keeps a third of it (2026-12-11:
# modules gave about 93% of a T5 ship's hull and shield, so swapping one out cost a third of the ship).
MODULE_HP_STEP = {r: round(v * 2 / 3) for r, v in HP_STEP.items()}
BUILT_IN_HP_MAXIMUM_RANK = 45  # the built-in pool stops at the rank 45 step; named rank-50 modules stay module-only
# Hull Repairer (80% of this) and the Repair Field repair 3% of the HP step per 4 s cycle. The Shield Repairer repairs
# 2.5%: at 3% it beat the Shield Booster it replaces in every fight once the Booster gave 2/3.
REPAIR_STEP = {r: max(2, round(0.03 * v)) for r, v in HP_STEP.items()}  # per 4 s cycle
SHIELD_REPAIR_STEP = {r: max(2, round(0.025 * v)) for r, v in HP_STEP.items()}  # per 4 s cycle
# Evasion step 2r (the ground's 2 x skill rank). Thrusters give 1/5 of it, as much as a Targeting Computer's Accuracy;
# the hull holds the other 4/5 at the pilot's Piloting rank (built_in_evasion), so a standard fit (one Thrusters in
# every role's FIT) keeps its total (2026-12-11: Thrusters carried all 2r, so NPCs hit a ship without them at the 95%
# cap from tier 3 up).
THRUSTER_EVASION = {r: round(2 * r / 5) for r in STEPS}
BUILT_IN_EVASION = {r: 2 * r - THRUSTER_EVASION[r] for r in STEPS}
# Defense step 1.8r, split the same way (2026-12-11, after the Evasion split): Hull Plating carried all of it, so a ship
# that fit Resist or Adaptive Plating instead lost all its Defense. Hull Plating (and the capital Reinforced Plating)
# give 1/5; the hull holds the other 4/5 at the pilot's Piloting rank (built_in_defense). Every role's FIT carries a
# Hull Plating, so a standard fit keeps its total.
PLATING_DEFENSE = {r: round(1.8 * r / 5) for r in STEPS}
BUILT_IN_DEFENSE = {r: round(1.8 * r) - PLATING_DEFENSE[r] for r in STEPS}
CAP_STEP = {0: 10, 5: 15, 10: 20, 15: 25, 20: 30, 25: 35, 30: 40, 35: 45, 40: 50, 45: 55}
CAP_REGEN_STEP = {r: round(0.3 + 0.03 * r, 2) for r in STEPS}

WEAPONS = {
    # family: (attack family, damage type, DMG mult, cycle s, capacitor per cycle, shield mult, flags)
    "Laser Cannon": dict(family="Energy", type="Thermal", dmg=1.0, cycle=3.0, cap=3, shield=1.0),
    "Ion Cannon": dict(family="Energy", type="EM", dmg=0.85, cycle=3.0, cap=3, shield=1.5),
    "Beam Cannon": dict(family="Energy", type="Thermal", dmg=1.1, cycle=3.0, cap=5, shield=1.0),
    "Missile Launcher": dict(family="Launcher", type="Explosive", dmg=1.0, cycle=3.0, cap=2, shield=1.0),
    "Torpedo Launcher": dict(family="Launcher", type="Explosive", dmg=5.0, cycle=18.0, cap=10, shield=1.0,
                             bypass=True, ignore_size=True),
    "Point-Defense Turret": dict(family="Energy", type="Thermal", dmg=0.85, cycle=2.5, cap=2, shield=1.0,
                                 fixed_size="Small"),
    "Turbolaser": dict(family="Energy", type="Thermal", dmg=1.0, cycle=4.0, cap=6, shield=1.0, capital=True),
    "Quad Laser": dict(family="Energy", type="Thermal", dmg=0.55, cycle=2.0, cap=3, shield=1.0, capital=True),
    "Storm Cannon": dict(family="Energy", type="EM", dmg=0.8, cycle=4.0, cap=6, shield=1.5, capital=True),
}


def named_value(rank45, rank40):
    """A number on a named rank-50 module (rewards.named_value): rank 45 plus a share of the rank 40 -> 45 step."""
    import rewards  # imported here: rewards.py sits beside this file and holds the named-module rule
    return rewards.named_value(rank45, rank40)


def weapon(name, rank, hull_size, pilot, label=None, named=False, crew_mult=1.0):
    """A weapon step; named is the family's named rank-50 module (rewards.named_value on DMG, Attack and Accuracy).
    crew_mult: the crew bonus multiplier, applied with the size multiplier before the one rounding, half away from zero,
    as ShipShotBuilder.Build does."""
    w = WEAPONS[name]
    if w.get("capital"):
        mult, size = T["capital_weapon_mult"], "Capital"
    elif w.get("fixed_size"):
        mult, size = 1.0, w["fixed_size"]
    else:
        mult, size = T["weapon_size_mult"][hull_size], hull_size
    attr = pilot["per"] if w["family"] == "Energy" else pilot["mgt"]
    cm = T["capital_weapon_mult"] if w.get("capital") else 1.0
    if named:
        base = named_value(max(1, round(GROUND_DMG[45] * w["dmg"] * cm)), max(1, round(GROUND_DMG[40] * w["dmg"] * cm)))
        dmg = max(1, round_half_away(base * (1.0 if w.get("capital") else mult) * crew_mult))
        gear = named_value(2 * 45, 2 * 40)
        rank = 50
    else:
        dmg = max(1, round_half_away(GROUND_DMG[rank] * w["dmg"] * mult * crew_mult))
        gear = 2 * rank
    return {"name": label or f"{name} r{rank}", "family": w["family"], "damageType": w["type"],
            "dmg": dmg, "rank": rank, "cycleSeconds": w["cycle"],
            "capacitorPerCycle": w["cap"], "attack": gear + attr, "accuracy": gear, "size": size,
            "shieldBypass": w.get("bypass", False), "ignoreSizePenalty": w.get("ignore_size", False),
            "shieldDamageMultiplier": w["shield"]}


# ---------------------------------------------------------------------------------------------------------------
# Hulls: role baselines (Standard, before manufacturer)
# ---------------------------------------------------------------------------------------------------------------
# slots H/M/L, hull, shield, capacitor, cap regen, speed, Attack/Accuracy/Defense/Evasion base, cargo, structures,
# repair multiplier, crew stations, built-in bonus
ROLES = {
    "Fighter": dict(size="Small", H=3, M=3, L=2, hull=30, shield=30, cap=60, capr=2.5, speed=1.00, atk=8, acc=8, df=8, ev=12,
                    cargo=10, interior=10, repair=1.0, crew="Pilot", bonus="+15% weapon damage", dmg=15),
    "Interceptor": dict(size="Small", H=3, M=3, L=2, hull=25, shield=25, cap=60, capr=2.5, speed=1.25, atk=8, acc=8, df=8, ev=18,
                        cargo=10, interior=10, repair=1.0, crew="Pilot", bonus="Ion Web and Interdictor strength +25% and range +50%"),
    "Bomber": dict(size="Small", H=3, M=3, L=2, hull=35, shield=30, cap=70, capr=2.5, speed=0.95, atk=8, acc=8, df=9, ev=10,
                   cargo=10, interior=10, repair=1.0, crew="Pilot", bonuses={"TorpedoDamagePercent": 20}, bonus="+20% torpedo damage"),
    "Explorer": dict(size="Small", H=1, M=3, L=2, hull=30, shield=30, cap=80, capr=3.0, speed=1.15, atk=8, acc=8, df=8, ev=14,
                     cargo=20, interior=15, repair=1.0, crew="Pilot", bonus="+25% scan strength; can fit a Cloaking Device"),
    "Gunship": dict(size="Medium", H=3, M=3, L=3, hull=60, shield=60, cap=90, capr=3.5, speed=0.90, atk=8, acc=8, df=12, ev=6,
                    cargo=40, interior=25, repair=1.5, crew="Pilot", bonuses={"ThreatPercent": 25}, bonus="+10 to all resistances; +25% threat", res=10),
    "Logistics": dict(size="Medium", H=2, M=4, L=3, hull=50, shield=60, cap=110, capr=4.5, speed=0.95, atk=8, acc=8, df=10, ev=8,
                      cargo=40, interior=25, repair=1.5, crew="Pilot", bonuses={"RemoteRepairPercent": 25, "RepairRangePercent": 50}, bonus="Remote repair +25% amount and +50% range"),
    "Mining Barge": dict(size="Medium", H=3, M=2, L=3, hull=55, shield=50, cap=90, capr=3.5, speed=0.85, atk=8, acc=8, df=10, ev=6,
                         cargo=150, interior=25, repair=1.5, crew="Pilot", bonus="+20% mining and gas yield"),
    "Light Freighter": dict(size="Medium", H=2, M=2, L=3, hull=60, shield=50, cap=80, capr=3.0, speed=0.90, atk=8, acc=8, df=10, ev=6,
                            cargo=400, interior=60, repair=1.5, crew="Pilot", bonus="Large interior and hold; carries passengers"),
    "Blockade Runner": dict(size="Medium", H=2, M=3, L=2, hull=45, shield=45, cap=80, capr=3.0, speed=1.15, atk=8, acc=8, df=9, ev=10,
                            cargo=200, interior=30, repair=1.5, crew="Pilot", bonus="Cloaks with cargo aboard; customs scan chance -25%"),
    "Frigate": dict(size="Large", H=4, M=4, L=4, stH=2, stM=2, stL=2, hull=120, shield=120, cap=140, capr=5.0, speed=0.80, atk=8, acc=8, df=16, ev=-6,
                    cargo=100, interior=60, repair=2.5, crew="Pilot, Gunner, Engineer", bonus="+10% weapon damage and +10% max hull", dmg=10, hullpct=10),
    "Industrial": dict(size="Large", H=3, M=3, L=4, stH=1, stM=1, stL=2, hull=130, shield=110, cap=130, capr=4.5, speed=0.70, atk=8, acc=8, df=14, ev=-6,
                       cargo=600, interior=60, repair=2.5, crew="Pilot, Gunner, Engineer", bonus="Can fit Strip Miners and Salvagers; +20% salvage yield"),
    "Heavy Freighter": dict(size="Large", H=2, M=3, L=4, stH=1, stM=1, stL=2, hull=140, shield=110, cap=120, capr=4.0, speed=0.70, atk=8, acc=8, df=14, ev=-6,
                            cargo=1200, interior=120, repair=2.5, crew="Pilot, Gunner, Engineer", bonus="Largest non-capital interior and hold"),
    "Cruiser": dict(size="Capital", H=6, M=5, L=5, stH=4, stM=3, stL=3, hull=340, shield=340, cap=250, capr=8.0, speed=0.60, atk=8, acc=8, df=20, ev=-12,
                    cargo=600, interior=150, repair=4.0, crew="Pilot, 2 Gunners, Engineer, Sensors", bonus="Can fit capital weapons; +8% weapon damage", dmg=8),
    "Command Ship": dict(size="Capital", H=5, M=6, L=5, stH=3, stM=4, stL=3, hull=320, shield=380, cap=280, capr=9.0, speed=0.60, atk=8, acc=8, df=18, ev=-12,
                         cargo=600, interior=150, repair=4.0, crew="Pilot, 2 Gunners, Engineer, Sensors", bonuses={"CommandRangePercent": 50, "AuraStrengthPercent": 20}, bonus="Command aura range +50% and strength +20%"),
}

GATE = {"Small": 0, "Medium": 10, "Large": 25, "Capital": 40}

# Manufacturer themes: percent changes to hull/shield/cap/speed/cargo, flat Accuracy/Evasion, damage %, shield regen %.
MAKERS = {
    "Republic": dict(theme="Shields, repairs, support", shield=10, shieldregen=10, repair=10, hull=-10),
    "Corellian": dict(theme="Speed, evasion, flexible fittings", speed=10, ev=4, hull=-5, shield=-5),
    "Sith": dict(theme="Damage and critical hits", dmg=5, crit=3, shield=-10),
    "Czerka": dict(theme="Industry: mining, salvage, cargo", cargo=25, yieldpct=10, acc=-2, ev=-2),
    "Mandalorian": dict(theme="Hull toughness, explosive weapons", hull=10, explosive=5, shield=-10, speed=-5),
    "Hutt": dict(theme="Heavy hulls, big holds, contraband", hull=15, cargo=25, speed=-10, ev=-4),
    "Chiss": dict(theme="Sensors, accuracy, range, scanning", acc=4, range=10, scan=15, hull=-10),
    "Rift Raider": dict(theme="Pirate refits (Advanced only, Wild Space)", dmg=5, speed=5, shield=-10),
}
# Advanced hull: +10% hull, shield and capacitor and +2 Attack/Accuracy/Defense/Evasion, plus the Appendix C extra.
ADVANCED = dict(pool=10, flat=2)


# ---------------------------------------------------------------------------------------------------------------
# Legal pilot builds
# ---------------------------------------------------------------------------------------------------------------
# Every attribute starts at 10. Character creation spends 15 points, at most 6 on one attribute
# (CharacterFullRebuildViewModel.MaxAbilityIncreases); 1 AP comes with every 10 SP, 40 at the 400 SP cap
# (Skill.ApplyAbilityPoint, Skill.APCap); one racial point (Stat.GetPlayerAttributeScore). AP buy an attribute up to 26,
# 27 with the racial point (CharacterSheetViewModel.MaxPurchasedAttributeScore). SOC is the sixth attribute and gets
# nothing here. So a 400 SP character has 56 points above 10 across all six attributes.
CREATION_POINTS = 15
CREATION_MAX = 6
AP_CAP = 40
RACIAL_POINTS = 1
PURCHASED_CAP = 26
ATTRIBUTES = ("per", "agi", "vit", "wil", "mgt")


def total_sp(rank):
    """A pilot's total SP at a tier rank: 8 per rank, the pace that reaches 400 at the top of T5 (rank 45 + 5), so T5
    pilots carry every AP. The rank is the module rank the tier flies; ground skills fill the rest of the SP."""
    return min(400, 8 * (rank + 5))


def attribute_points(rank):
    """Points above 10 a character at this rank can hold: creation + AP + the racial point."""
    return CREATION_POINTS + min(AP_CAP, total_sp(rank) // 10) + RACIAL_POINTS


# Reference builds at 400 SP (56 points above 10). Lower tiers keep each build's shape, scaled to their points.
BUILDS = {
    "A": dict(label="dedicated energy pilot", family="Energy", per=17, agi=16, vit=12, wil=11, mgt=0),
    "B": dict(label="dedicated launcher pilot", family="Launcher", mgt=17, per=16, vit=12, wil=11, agi=0),
    "C": dict(label="ground fighter adding Piloting", family="Launcher", mgt=17, agi=15, vit=12, per=6, wil=6),
    "D": dict(label="even spread", family="Energy", mgt=12, per=11, agi=11, vit=11, wil=11),
}


def build_attributes(build, rank):
    """The build's attributes at this rank: its 400 SP shape scaled to the rank's points, largest remainder."""
    shape = BUILDS[build]
    full = sum(shape[a] for a in ATTRIBUTES)
    points = attribute_points(rank)
    exact = {a: shape[a] * points / full for a in ATTRIBUTES}
    out = {a: int(exact[a]) for a in ATTRIBUTES}
    for a in sorted(ATTRIBUTES, key=lambda a: (-(exact[a] - out[a]), ATTRIBUTES.index(a)))[:points - sum(out.values())]:
        out[a] += 1
    return {a: 10 + v for a, v in out.items()}


def check_legal(attributes, rank):
    """Raises if the attributes cannot be bought at this rank."""
    above = {a: attributes[a] - 10 for a in ATTRIBUTES}
    points = attribute_points(rank)
    if sum(above.values()) > points:
        raise ValueError(f"{attributes}: {sum(above.values())} points above 10, {points} at rank {rank}")
    if min(above.values()) < 0:
        raise ValueError(f"{attributes}: an attribute below 10")
    capped = [a for a, v in above.items() if v > PURCHASED_CAP - 10]
    if any(above[a] > PURCHASED_CAP - 10 + RACIAL_POINTS for a in capped) or len(capped) > RACIAL_POINTS:
        raise ValueError(f"{attributes}: above {PURCHASED_CAP} (only the racial point goes past it)")
    ap = min(AP_CAP, total_sp(rank) // 10)
    # Creation points go first (at most 6 an attribute); AP and the racial point cover the rest.
    creation = min(CREATION_POINTS, sum(min(CREATION_MAX, v) for v in above.values()))
    if sum(above.values()) - creation > ap + RACIAL_POINTS:
        raise ValueError(f"{attributes}: needs more than {ap} AP at rank {rank}")


def legal_pilot(build, rank):
    """A legal pilot for the simulator: the build's attributes at this rank. Space spends no STM: the pilot's base STM
    budget moves into the ship's capacitor (pilot_capacitor), which pays the Piloting abilities."""
    a = build_attributes(build, rank)
    check_legal(a, rank)
    return dict(a)


def pilot_capacitor(mgt):
    """What the pilot adds to the ship (ShipAbilityCapacitorRules): max capacitor 10 + MGT x 3 / 2 (Stat.GetMaxStamina,
    no gear), after the hull's percent, and capacitor regen (10 + MGT / 4) per 30 s (NaturalRegeneration, no gear)."""
    return 10 + mgt * 3 // 2, (10 + max(0, mgt) // 4) / 30


def build_label(build, rank=45):
    a = build_attributes(build, rank)
    return f"{build}, {BUILDS[build]['label']} (" + " / ".join(f"{k.upper()} {a[k]}" for k in ATTRIBUTES) + ")"


def hull_stats(role, maker=None, advanced=False, extra=None):
    """Base hull numbers plus the percent changes (manufacturer, Advanced, signature) that apply to the ship's totals."""
    b = dict(ROLES[role])
    m = MAKERS.get(maker, {}) if maker else {}
    e = extra or {}
    pct = {k: m.get(k, 0) + e.get(k, 0) + (ADVANCED["pool"] if advanced and k in ("hull", "shield", "cap") else 0)
           for k in ("hull", "shield", "cap", "speed", "cargo", "shieldregen")}
    pct["hull"] += b.get("hullpct", 0)
    flat = ADVANCED["flat"] if advanced else 0
    return dict(size=b["size"], H=b["H"] + e.get("H", 0), M=b["M"] + e.get("M", 0), L=b["L"] + e.get("L", 0),
                hull=b["hull"], shield=b["shield"], cap=b["cap"], capr=b["capr"],
                speed=round(b["speed"] * (1 + pct["speed"] / 100), 2), cargo=round(b["cargo"] * (1 + pct["cargo"] / 100)),
                atk=b["atk"] + flat, acc=b["acc"] + flat + m.get("acc", 0) + e.get("acc", 0),
                df=b["df"] + flat + e.get("df", 0), ev=b["ev"] + flat + m.get("ev", 0) + e.get("ev", 0),
                dmg=b.get("dmg", 0) + m.get("dmg", 0) + e.get("dmg", 0), explosive=m.get("explosive", 0) + e.get("explosive", 0),
                res=b.get("res", 0) + e.get("res", 0), crit=m.get("crit", 0) + e.get("crit", 0), pct=pct)


MID = {"Shield Booster", "Targeting Computer", "Shield Repairer", "Shield Hardener", "Capacitor Battery"}
LOW = {"Hull Plating", "Thrusters", "Hull Repairer", "Capacitor Regulator", "Resist Plating"}


def module_row(mod):
    return "H" if mod in WEAPONS else "M" if mod in MID else "L" if mod in LOW else None


# The most a crew seat works at after Crew Morale and Leadership (ShipCrewSeats.MaximumSeatEffectiveness).
CREW_CAP = 1.05

# Crew bonus (ShipCrewSeats.FullCrewBonusPercent, approved 2026-12-12): each crew station a player holds adds its share
# of +40% to weapon damage, max hull and max shield, and a droid at a station adds that share times its base
# effectiveness (ShipCrewSeats.GetDroidCrewShare); the Helm adds nothing. Crew stations per hull size
# (ShipCrewSeats.GetStationSeats): Large has a Gunner and the Engineer, Capital two Gunners, the Engineer and Sensors.
FULL_CREW_BONUS = 40
CREW_SEATS = {"Large": 2, "Capital": 4}


def crew_seats(role):
    """The crew stations of a role's hull (0 for Small and Medium): every one held by a player is a full player crew."""
    return CREW_SEATS.get(ROLES[role]["size"], 0)


def crew_bonus_percent(size, share):
    """ShipCrewSeats.GetCrewBonusPercent: the crew bonus of a hull size whose stations are worked by a crew share of
    `share` (1 a player, a droid its base effectiveness), rounded down."""
    seats = CREW_SEATS.get(size, 0)
    return int(math.floor(FULL_CREW_BONUS * min(share, seats) / seats + 1e-9)) if seats and share > 0 else 0

# Engineer power routing (PowerRoutingRules): percent changes to weapon capacitor use, weapon damage, shield regen
# and speed. Speed is not modelled in fights.
POWER_ROUTING = {
    "Balanced": dict(cap=0, dmg=0, regen=0, speed=0),
    "Weapons": dict(cap=-25, dmg=0, regen=-10, speed=-10),
    "Shields": dict(cap=0, dmg=-5, regen=15, speed=-10),
    "Engines": dict(cap=0, dmg=-5, regen=-10, speed=20),
}


# Ground skills with a space job (ShipSeatSkillRules, W11n): the most each bonus adds at rank 50, growing evenly per rank.
# support: Shield, Hull and Repair Field repairs and the Hypermatter Injector (Engineering); routing: the power routing's
# gain (Engineering; penalties unchanged); ewar: Jammer, E-War Array and Target Painter strength (Espionage).
SEAT_SKILL = dict(support=10, routing=25, ewar=10)


def round_half_away(x):
    return int(abs(x) + 0.5) * (1 if x >= 0 else -1)


def scale_percent(value, percent):
    """SpaceCombatMath.ScaleByPercent: value x (1 + percent / 100), rounded half away from zero."""
    return value if not percent else round_half_away(value * (1 + percent / 100))


def seat_skill_percent(rank, maximum):
    """ShipSeatSkillRules: maximum x rank / 50, rounded half away from zero, rank capped at 50."""
    return round_half_away(max(0, min(50, rank)) * maximum / 50)


def routing_gain(mode, bonus=0):
    """A routing mode's percent changes with the Engineer's Engineering bonus: only the gain grows."""
    r = dict(POWER_ROUTING[mode])
    if r["cap"] < 0:
        r["cap"] = -scale_percent(-r["cap"], bonus)
    for key in ("regen", "speed"):
        if r[key] > 0:
            r[key] = scale_percent(r[key], bonus)
    return r


def routed(ship, mode, bonus=0):
    """A player ship with the Engineer's power routing applied (its weapon damage % joins the ship's damage bonus, as
    PowerRoutingRules.WeaponDamagePercent does in Space.RollWeaponShot).
    bonus: the Engineer's Engineering bonus to the routing's gain (seat_skill_percent(rank, SEAT_SKILL["routing"]))."""
    r = routing_gain(mode, bonus)
    q = dict(ship)
    q["damageBonusPercent"] = {k: v + r["dmg"] for k, v in ship["damageBonusPercent"].items()}
    q["shieldRegenPerSecond"] = round(ship["shieldRegenPerSecond"] * (1 + r["regen"] / 100), 2)
    q["weapons"] = [dict(w, capacitorPerCycle=max(1, int(w["capacitorPerCycle"] * (1 + r["cap"] / 100) + 0.5)) if w["capacitorPerCycle"] else 0)
                    for w in ship["weapons"]]
    q["name"] = f"{ship['name']} ({mode})"
    return q


def built_in_thirds(role):
    """A hull's built-in hull and shield in thirds of an HP step: one third for each Hull Plating and Shield Booster in its
    role's standard fit (FIT), the share those modules gave up, so the standard fit keeps its total. Keyed by role, not
    size: the Explorer, Heavy Freighter and Command Ship fit a different mix than the combat hulls of their size."""
    count = lambda family: sum(v for k, v in FIT[role].items() if k.split("#")[0] == family)  # noqa: E731
    return count("Hull Plating"), count("Shield Booster")


def built_in_step_rank(pilot_rank):
    """The HP step rank a pilot's Piloting rank gives the hull's built-in pool: rounded down to 5, at most 45."""
    return min(BUILT_IN_HP_MAXIMUM_RANK, max(0, pilot_rank // 5 * 5))


def built_in_hp(role, pilot_rank, size_mult):
    """The hull and shield a role's hull has built in under a pilot of this Piloting rank (ShipBuiltInHpRules), before
    the hull's percent bonuses."""
    thirds_hull, thirds_shield = built_in_thirds(role)
    step = HP_STEP[built_in_step_rank(pilot_rank)]
    return round(step * thirds_hull / 3 * size_mult), round(step * thirds_shield / 3 * size_mult)


def built_in_defense(pilot_rank):
    """The Defense a hull holds under a pilot of this Piloting rank (ShipBuiltInHpRules.Defense): 4/5 of the Defense step at
    the built-in step rank. The same on every hull; the sizes differ only in the hull's own Defense."""
    return BUILT_IN_DEFENSE[built_in_step_rank(pilot_rank)]


def built_in_evasion(pilot_rank):
    """The Evasion a hull holds under a pilot of this Piloting rank (ShipBuiltInHpRules.Evasion): 4/5 of the Evasion step at
    the built-in step rank. The same on every hull; the sizes differ only in the hull's own Evasion."""
    return BUILT_IN_EVASION[built_in_step_rank(pilot_rank)]


def player_ship(role, rank, fit, maker=None, advanced=False, extra=None, name=None, pilot=None, crew=1.0, named=False, build="A",
                pilot_rank=None, players=0, droids=0.0):
    """fit: dict of module family -> count. Weapons go in High, the rest as listed. Every module at `rank`; with named,
    every module is its family's named rank-50 module (rank 45 plus a share of the rank 40 -> 45 step, rewards.py).
    crew: effectiveness of the station seats (1 = players at matching rank, 0.75 = the best droid, 0 = solo pilot).
    Weapons fill Helm High slots first; the rest sit in Gunner slots. build: the legal reference build (BUILDS) flying it,
    unless pilot gives the attributes. pilot_rank: the pilot's Piloting rank, which sets the built-in hull, shield,
    Defense and Evasion (default: the module rank). players: the crew stations players hold (crew_seats(role) for a full
    player crew), which set the crew bonus on max hull, max shield and every shot (crew_bonus_percent). droids: the
    droid crew's share, each station droid's base effectiveness summed (0.5 x crew_seats(role) for a droid crew at 50%);
    a solo pilot leaves both 0."""
    h = hull_stats(role, maker, advanced, extra)
    p = pilot or legal_pilot(build, rank)
    size = h["size"]
    ms = T["module_size_mult"][size]
    r = min(45, (rank // 5) * 5) if named else (rank // 5) * 5
    nv = named_value if named else (lambda v45, v40: v45)
    r40 = r - 5
    # Player crew bonus (ShipStatCalculator.Calculate, ShipShotBuilder.Build): every weapon's own DMG, max hull and max shield.
    crew_pct = crew_bonus_percent(size, players + droids)
    crew_mult = 1 + crew_pct / 100
    hull, shield, cap, capr, df, ev, acc = h["hull"], h["shield"], h["cap"] + T["cap_per_wil"] * p["wil"], \
        h["capr"] + T["cap_regen_per_wil"] * p["wil"], h["df"] + p["vit"], h["ev"], h["acc"]  # the simulator adds AGI x 3
    weapons, repairers, res = [], [], h["res"]
    # Defense (Hull Plating), Evasion (Thrusters) and Accuracy (Targeting Computer) don't stack: the best one counts.
    best = {"df": 0, "ev": 0, "acc": 0}
    used = {"H": 0, "M": 0, "L": 0}
    for key, count in fit.items():
        mod = key.split("#")[0]  # "Shield Booster#2" is a second group of the same module, later in the row
        for i in range(count):
            row = module_row(mod)
            used[row] += 1
            if used[row] > h[row]:
                raise ValueError(f"{role}: too many {row} modules")
            # Helm slots fill first; the rest of the row is crew-station slots (Gunner, Engineer, Sensors), which
            # work only while the seat is crewed, at the crew's effectiveness.
            e = crew if used[row] > h[row] - ROLES[role].get("st" + row, 0) else 1.0
            if e <= 0:
                continue
            if mod in WEAPONS:
                w = weapon(mod, r, size, p, f"{mod} {len(weapons) + 1}", named=named, crew_mult=crew_mult)
                w["dmg"] = max(1, round(w["dmg"] * e))
                weapons.append(w)
            elif mod == "Hull Plating":
                hull += round(nv(MODULE_HP_STEP[r], MODULE_HP_STEP.get(r40, 0)) * ms * e)
                best["df"] = max(best["df"], nv(PLATING_DEFENSE[r], PLATING_DEFENSE.get(r40, 0)))
            elif mod == "Shield Booster":
                shield += round(nv(MODULE_HP_STEP[r], MODULE_HP_STEP.get(r40, 0)) * ms * e)
            elif mod == "Thrusters":
                best["ev"] = max(best["ev"], nv(THRUSTER_EVASION[r], THRUSTER_EVASION.get(r40, 0)))
            elif mod == "Targeting Computer":
                best["acc"] = max(best["acc"], nv(2 + round(0.4 * r), 2 + round(0.4 * r40)))
            elif mod == "Capacitor Battery":
                cap += round(nv(CAP_STEP[r], CAP_STEP.get(r40, 0)) * ms * e)
            elif mod == "Capacitor Regulator":
                capr += nv(CAP_REGEN_STEP[r], CAP_REGEN_STEP.get(r40, 0)) * ms * e
            elif mod in ("Shield Repairer", "Hull Repairer"):
                if named:  # the catalog's named Repair (hull repairers 80%), as rewards.named_value makes it
                    amount = (nv(SHIELD_REPAIR_STEP[r], SHIELD_REPAIR_STEP[r40]) if mod == "Shield Repairer" else
                              nv(max(1, round(REPAIR_STEP[r] * 0.8)), max(1, round(REPAIR_STEP[r40] * 0.8)))) * ms * e
                else:
                    amount = (SHIELD_REPAIR_STEP[r] if mod == "Shield Repairer" else REPAIR_STEP[r] * 0.8) * ms * e
                repairers.append({"name": f"{mod} {len(repairers) + 1}", "target": "Shield" if mod == "Shield Repairer" else "Hull",
                                  "amountPerCycle": max(1, round(amount)), "cycleSeconds": 4, "capacitorPerCycle": 4})
            elif mod == "Shield Hardener":
                res += nv(10 + r // 5, 10 + r40 // 5)  # toggle: models as always on
            elif mod == "Resist Plating":
                res += nv(6 + r // 6, 6 + r40 // 6)
            else:
                raise ValueError(mod)
    pr = rank if pilot_rank is None else pilot_rank
    df, ev, acc = df + best["df"] + built_in_defense(pr), ev + best["ev"] + built_in_evasion(pr), acc + best["acc"]
    built_hull, built_shield = built_in_hp(role, pr, ms)
    hull, shield = hull + built_hull, shield + built_shield
    # ShipStatCalculator.Calculate: the crew bonus multiplies max hull and shield after the hull's percent bonuses.
    hull = round(hull * (1 + h["pct"]["hull"] / 100) * crew_mult)
    shield = round(shield * (1 + h["pct"]["shield"] / 100) * crew_mult)
    pilot_cap, pilot_capr = pilot_capacitor(p["mgt"])
    cap = round(cap * (1 + h["pct"]["cap"] / 100)) + pilot_cap
    capr += pilot_capr
    regen_pct = T["shield_regen_pct"][size] * (1 + T["shield_regen_wil"] * (p["wil"] - 10)) * (1 + h["pct"]["shieldregen"] / 100)
    return {"name": name or f"{role} R{rank}", "size": size, "maxHull": hull, "maxShield": shield, "maxCapacitor": cap,
            "shieldRegenPerSecond": round(shield * regen_pct, 2), "capacitorRegenPerSecond": round(capr, 2),
            "attack": h["atk"], "accuracy": acc, "defense": df, "evasion": ev,
            "resistances": {"em": res, "thermal": res, "explosive": res},
            "pilot": p, "weapons": weapons, "repairers": repairers,
            # ShipStatCalculator: the hull's damage percent on every type, its explosive percent on top.
            "damageBonusPercent": {"em": h["dmg"], "thermal": h["dmg"], "explosive": h["dmg"] + h["explosive"]},
            # The hull's critical bonus (ShipHullEntry.CriticalBonus) as Critical Rate. The server stores it on ShipStatus
            # but does not read it yet; this models the published signature.
            "criticalRatePercent": h["crit"]}


# ---------------------------------------------------------------------------------------------------------------
# NPC space roles
# ---------------------------------------------------------------------------------------------------------------
# ground role the stats come from, size per difficulty, HP x, Defense +, Evasion +, resist, weapon, damage x
# Role behaviors (plan section 11) run in Space.ProcessSpaceNPCAI; their numbers are ShipNpcRoleTuning's, and the ai
# texts below repeat them for the Bible. Carriers are Bosses only, so the Normal checks skip them.
NPC_ROLES = {
    "Fighter": dict(ground="Ranged", size="Small", hp=1.0, df=0, ev=0, res=0, weapon="Laser Cannon", dmg=1.0,
                    ai="Attacks its target"),
    "Interceptor": dict(ground="Ranged", size="Small", hp=0.9, df=0, ev=8, res=0, weapon="Laser Cannon", dmg=0.9,
                        ai="Webs ships that flee: a player moving away below half hull or beyond its weapon range gets "
                           "Hamstring (-20% speed) for 6 s, every 9 s, and is chased"),
    "Bomber": dict(ground="Melee", size="Small", hp=1.05, df=1, ev=-2, res=0, weapon="Missile Launcher", dmg=1.0,
                   ai="Hunts the biggest hull in its weapon range; torpedoes Large and Capital targets"),
    "Sniper": dict(ground="Ranged", size="Small", hp=0.9, df=0, ev=0, res=0, weapon="Beam Cannon", dmg=1.1,
                   ai="Kites at 90% of its longest weapon range"),
    "Electronic Warfare": dict(ground="Ranged", size="Small", hp=0.9, df=0, ev=2, res=0, weapon="Ion Cannon", dmg=0.85,
                               ai="Jams (Flash, -8% Accuracy) or paints (Exposed, -10% Defense) the top-threat player "
                                  "for 12 s, every 18 s"),
    "Gunship": dict(ground="Ranged", size="Medium", hp=0.8, df=3, ev=0, res=10, weapon="Laser Cannon", dmg=1.0,
                    ai="Tank: holds threat by turning on the player doing the most damage to its squad (every 12 s) and "
                       "switches on its Shield Hardener below half hull"),
    "Logistics": dict(ground="Ranged", size="Medium", hp=0.85, df=0, ev=0, res=0, weapon="Ion Cannon", dmg=0.8,
                      ai="Repairs allies: its Hull and Shield Repairers lock onto the most damaged ally in range once a "
                         "quarter of its hull or shield is missing. Cargo haulers use this row but carry no repairers"),
    "Carrier": dict(ground="Ranged", size="Large", hp=1.0, df=3, ev=0, res=10, weapon="Laser Cannon", dmg=0.8, boss_only=True,
                    ai="Boss only (group content: one Fighter cannot beat an Elite carrier with a wing fighter out). "
                       "Launches 1 Normal Fighter of its faction every 40 s (4 waves, 2 alive at most); its fighters "
                       "leave with it and drop no loot"),
    "Minelayer": dict(ground="Melee", size="Small", hp=1.0, df=0, ev=0, res=0, weapon="Missile Launcher", dmg=0.8,
                      ai="Drops a mine every 20 s (Mine 10110, 3 at most, 60 s each): Bomber torpedo DMG to the first "
                         "ship within 5 m"),
}
# Roles a Normal can be (the fight-length checks run these).
NORMAL_ROLES = [k for k, v in NPC_ROLES.items() if not v.get("boss_only")]
# A Gunship's Shield Hardener runs below half hull, the last quarter of its hull + shield (split 50/50), so its preset
# resist gives up a quarter of the hardener's: the fight averages the role's resist (tools/SpaceRevampBalance checks K).
HARDENER_SHARE = 0.25
DIFFICULTY_SIZE = {"Normal": None, "Tough": None, "Elite": "Medium", "Boss": "Large"}
# Space elites and bosses keep the ground HP but hit softer, so one pilot solos most elites (plan section 19).
DIFFICULTY_DMG = {"Normal": 1.0, "Tough": 0.9, "Elite": 0.8, "Boss": 0.8}


def npc_ship(role, level, difficulty="Normal", count=1, size=None, hp_scale=1.0, vs_size="Small"):
    nr = NPC_ROLES[role]
    p = PRESETS[(level, difficulty, nr["ground"])]
    sz = size or DIFFICULTY_SIZE[difficulty] or nr["size"]
    if SIZE_INDEX[sz] < SIZE_INDEX[nr["size"]]:
        sz = nr["size"]
    extra_hp = curve("elite_hp", level) if difficulty == "Elite" else curve("boss_hp", level) if difficulty == "Boss" else 1.0
    extra_dmg = curve("elite_dmg", level) if difficulty == "Elite" else curve("boss_dmg", level) if difficulty == "Boss" else 1.0
    hp = p["hp"] * npc_hp_mult(level) * nr["hp"] * hp_scale * extra_hp * (T["capital_hp"] if sz == "Capital" else 1.0)
    shield = round(hp * T["npc_shield_share"])
    w = WEAPONS[nr["weapon"]]
    attr_dmg = p["per"] if w["family"] == "Energy" else p["mgt"]
    cycle = round(p["delay"] / 110.0, 2)  # ground delay 230 = 2.08 s
    wspec = {"name": f"NPC {nr['weapon']}", "family": w["family"], "damageType": w["type"],
             "dmg": max(1, round(p["dmg"] * nr["dmg"] * DIFFICULTY_DMG[difficulty] * curve("npc_dmg_mult", level) * extra_dmg)), "rank": min(level, 50), "cycleSeconds": cycle,
             "capacitorPerCycle": 0, "attack": 2 * level + round(p["atk"]) + round(attr_dmg), "accuracy": 2 * level,
             "size": sz if not w.get("fixed_size") else "Small", "shieldDamageMultiplier": w["shield"]}
    return {"name": f"{difficulty} {role} L{level}", "count": count, "size": sz, "maxHull": round(hp) - shield,
            "maxShield": shield, "maxCapacitor": 100, "shieldRegenPerSecond": round(shield * T["npc_shield_regen_pct"], 2),
            "capacitorRegenPerSecond": 5, "attack": 8, "accuracy": 8,
            "defense": round(8 + 1.2 * level + p["vit"] + p["pdef"] + nr["df"]),
            "evasion": round(8 + 2 * level + p["eva"] + nr["ev"]),  # + AGI x 3 in the simulator
            "resistances": {"em": nr["res"], "thermal": nr["res"], "explosive": nr["res"]},
            "pilot": {"agi": round(p["agi"]), "per": round(p["per"]), "vit": round(p["vit"]), "wil": round(p["wil"]), "mgt": round(p["mgt"])},
            "weapons": ([dict(wspec, name="NPC Turbolaser 1", cycleSeconds=4.0), dict(wspec, name="NPC Turbolaser 2", cycleSeconds=4.0),
                         dict(wspec, name="NPC Point-Defense", dmg=max(1, round(wspec["dmg"] * 0.6)), size="Small")]
                        if sz == "Capital" else [wspec]) + ([dict(wspec, name="NPC Torpedo", dmg=wspec["dmg"] * 4, cycleSeconds=18.0, shieldBypass=True,
                                        ignoreSizePenalty=True, damageType="Explosive")]
                                  if role == "Bomber" and SIZE_INDEX[vs_size] >= 2 else []),
            "repairers": []}


def clean(ship):
    return {k: v for k, v in ship.items() if not k.startswith("_")}


def scenario(players, npcs, passive=False, duration=900):
    """Each ship carries its own outgoing damage, critical and damage-taken stats; the simulator applies them per shot
    in Space.RollWeaponShot's order."""
    return {"name": "W0", "description": "W0 draft", "durationSeconds": duration, "timeStepSeconds": 0.1,
            "sizeHitPenaltyPerStep": T["size_hit_penalty"], "sizeDamagePenaltyPerStep": T["size_damage_penalty"],
            "attackers": {"name": "Player", "ships": [clean(p) for p in players]},
            "defenders": {"name": "NPC", "passive": passive, "ships": [clean(n) for n in npcs]}}


def run(s, runs=200, seed=1):
    path = HERE / "scn.json"
    path.write_text(json.dumps(s))
    res = HERE / "res.json"
    out = subprocess.run([str(SIM), "space", str(path), "--runs", str(runs), "--seed", str(seed), "--json", str(res)],
                         capture_output=True, text=True)
    if out.returncode:
        sys.exit(out.stdout + out.stderr)
    r = json.loads(res.read_text())
    r = r[0] if isinstance(r, list) else r
    left = (r["MedianAttackerHullRemaining"] + r["MedianAttackerShieldRemaining"]) / max(1, r["AttackerMaxHull"] + r["AttackerMaxShield"])
    tt = r["TimesToKill"]
    return dict(mean=round(sum(tt) / len(tt), 1) if tt else 999, ttk=r["MedianTimeToKill"], win=r["AttackerWinRate"], left=round(left, 2),
                starved=round(r.get("MedianAttackerWeaponCyclesSkippedShare") or 0, 3))


# Standard fits used by the checks
FIT = {
    # Small combat hulls carry three Mid slots (2026-12-10 duel review): the third holds a second Shield Booster.
    "Fighter": {"Laser Cannon": 3, "Shield Booster": 1, "Targeting Computer": 1, "Shield Booster#2": 1, "Hull Plating": 1, "Thrusters": 1},
    "Fighter-missile": {"Missile Launcher": 3, "Shield Booster": 1, "Targeting Computer": 1, "Shield Booster#2": 1, "Hull Plating": 1,
                        "Thrusters": 1},
    "Interceptor": {"Laser Cannon": 3, "Shield Booster": 1, "Targeting Computer": 1, "Shield Booster#2": 1, "Hull Plating": 1,
                    "Thrusters": 1},
    "Bomber": {"Laser Cannon": 2, "Torpedo Launcher": 1, "Shield Booster": 1, "Targeting Computer": 1, "Shield Booster#2": 1,
               "Hull Plating": 1, "Thrusters": 1},
    "Gunship": {"Laser Cannon": 3, "Shield Booster": 1, "Targeting Computer": 1, "Shield Repairer": 1, "Hull Plating": 1, "Thrusters": 1,
                "Capacitor Regulator": 1},
    # Dicts keep order: within a row the first modules take the Helm slots, the rest the crew-station slots.
    "Frigate": {"Laser Cannon": 4, "Shield Booster": 1, "Targeting Computer": 1, "Shield Booster#2": 1, "Shield Repairer": 1,
                "Hull Plating": 1, "Thrusters": 1, "Hull Plating#2": 1, "Capacitor Regulator": 1},
    "Cruiser": {"Turbolaser": 1, "Point-Defense Turret": 1, "Turbolaser#2": 3, "Point-Defense Turret#2": 1,
                "Shield Booster": 1, "Targeting Computer": 1, "Shield Booster#2": 2, "Shield Repairer": 1,
                "Hull Plating": 1, "Thrusters": 1, "Hull Plating#2": 2, "Capacitor Regulator": 1},
    # Non-combat roles fitted to fight (checks B and J): every High slot a weapon, the rest as the combat hulls. A working
    # fit (mining lasers, scanners, a cloak, cargo expanders) gives these slots up.
    "Explorer": {"Laser Cannon": 1, "Shield Booster": 1, "Targeting Computer": 1, "Shield Repairer": 1, "Hull Plating": 1,
                 "Thrusters": 1},
    "Logistics": {"Laser Cannon": 2, "Shield Booster": 1, "Targeting Computer": 1, "Shield Repairer": 1, "Shield Booster#2": 1,
                  "Hull Plating": 1, "Thrusters": 1, "Capacitor Regulator": 1},
    "Mining Barge": {"Laser Cannon": 3, "Shield Booster": 1, "Targeting Computer": 1, "Hull Plating": 1, "Thrusters": 1,
                     "Capacitor Regulator": 1},
    "Light Freighter": {"Laser Cannon": 2, "Shield Booster": 1, "Targeting Computer": 1, "Hull Plating": 1, "Thrusters": 1,
                        "Capacitor Regulator": 1},
    "Blockade Runner": {"Laser Cannon": 2, "Shield Booster": 1, "Targeting Computer": 1, "Shield Repairer": 1, "Hull Plating": 1,
                        "Thrusters": 1},
    "Industrial": {"Laser Cannon": 3, "Shield Booster": 1, "Targeting Computer": 1, "Shield Booster#2": 1,
                   "Hull Plating": 1, "Thrusters": 1, "Hull Plating#2": 1, "Capacitor Regulator": 1},
    "Heavy Freighter": {"Laser Cannon": 2, "Shield Booster": 1, "Targeting Computer": 1, "Shield Repairer": 1,
                        "Hull Plating": 1, "Thrusters": 1, "Hull Plating#2": 1, "Capacitor Regulator": 1},
    "Command Ship": {"Turbolaser": 1, "Point-Defense Turret": 1, "Turbolaser#2": 2, "Point-Defense Turret#2": 1,
                     "Shield Booster": 1, "Targeting Computer": 1, "Shield Booster#2": 3, "Shield Repairer": 1,
                     "Hull Plating": 1, "Thrusters": 1, "Hull Plating#2": 2, "Capacitor Regulator": 1},
}

# ---------------------------------------------------------------------------------------------------------------
# The 50 ships (Appendix C): name, role, maker, Advanced, model, signature text, signature stats
# ---------------------------------------------------------------------------------------------------------------
SHIPS = [
    ("Striker", "Fighter", "Corellian", False, 10057, "Weapon cycles 5% faster.", {"dmg": 5}),
    ("Republic Striker", "Fighter", "Republic", False, 10071, "+15% shield regen.", {"shieldregen": 15}),
    ("Davaab", "Fighter", "Mandalorian", False, 10155, "+10% max hull and +5% missile damage.", {"hull": 10, "explosive": 5}),
    ("Aurek Strikefighter", "Fighter", "Republic", True, 10074, "+25% max shield and +20% shield regen; Point-Defense fires as Medium.", {"shield": 25, "shieldregen": 20, "bonuses": {"PointDefenseSize": "Medium"}}),
    ("Sith Fighter", "Fighter", "Sith", True, 10092, "+10% Critical Rate and +10% weapon damage; critical hits restore 1 capacitor.", {"crit": 10, "dmg": 10, "bonuses": {"CriticalCapacitor": 1}}),
    # +15% max shield beside its Advanced pool (2026-12-11): its extra Mid slot holds a Shield Booster, which gives 2/3 of
    # an HP step since the hull took the other third, so without it the Cutlass fell to 87-89% of the best advanced Fighter.
    ("Cutlass", "Fighter", "Corellian", True, 10161, "+1 Mid slot and +15% max shield.", {"M": 1, "shield": 15}),
    ("Condor", "Interceptor", "Corellian", False, 10055, "+10% speed.", {"speed": 10}),
    ("Republic Scout", "Interceptor", "Republic", False, 10068, "Ion Web range +20%.", {}),
    ("Sith Scout", "Interceptor", "Sith", False, 10086, "+10% damage to webbed targets.", {"bonuses": {"WebbedTargetDamagePercent": 10}}),
    ("Eclipse Interceptor", "Interceptor", "Sith", True, 2006, "+15% speed; webs also lower the target's evasion by 10.", {"speed": 15, "bonuses": {"WebEvasionPenalty": 10}}),
    ("Republic Bomber", "Bomber", "Republic", False, 10058, "Torpedo hits also remove shield equal to 10% of the torpedo's damage.", {"bonuses": {"TorpedoShieldStripPercent": 10}}),
    ("Sith Bomber", "Bomber", "Sith", False, 10077, "+10% torpedo damage and +5% torpedo Critical Rate.", {"bonuses": {"TorpedoDamagePercent": 10, "TorpedoCriticalBonus": 5}}),
    ("Chela Bomber", "Bomber", "Republic", True, 10149, "Torpedoes ignore 25% of the target's resistances.", {"bonuses": {"TorpedoResistanceIgnorePercent": 25}}),
    ("Sith Infiltrator", "Explorer", "Sith", False, 10083, "Sensor Sweep reveals ships 50% farther away.", {"bonuses": {"SweepRangePercent": 50}}),
    ("Chiss Hyperion", "Explorer", "Chiss", False, 10230, "+25% scan strength; signatures show their tier from 25%.", {}),
    ("Raider Prowler", "Explorer", "Rift Raider", True, 10195, "Scans Wild Space 50% faster and ignores environment penalties.", {}),
    ("Republic Gunship", "Gunship", "Republic", False, 10061, "+10% shield resistances.", {"bonuses": {"ShieldResistance": 10}}),
    ("Sith Gunship", "Gunship", "Sith", False, 10080, "+10% threat generation and +5% damage.", {"dmg": 5, "bonuses": {"ThreatPercent": 10}}),
    ("Hutt Gunship", "Gunship", "Hutt", False, 10107, "+20% max hull, -10% speed.", {"hull": 20, "speed": -10}),
    ("Basilisk War Droid", "Gunship", "Mandalorian", True, 10120, "+5 hull resistances and +10% explosive damage.", {"res": 5, "explosive": 10}),
    ("Czerka Repair Tender", "Logistics", "Czerka", False, 10182, "+15% remote hull repair.", {"bonuses": {"RemoteHullRepairPercent": 15}}),
    ("Chiss Caretaker", "Logistics", "Chiss", False, 10103, "Remote repair range +25%.", {"bonuses": {"RepairRangePercent": 25}}),
    ("Jedi Transport", "Logistics", "Republic", True, 10119, "Repairs 30% stronger; repairs also remove one slow.", {"bonuses": {"RepairPercent": 30, "CleanseRepairSlow": True}}),
    ("Y8 Miner", "Mining Barge", "Czerka", False, 10152, "+15% ore yield.", {}),
    ("Gas Skimmer", "Mining Barge", "Corellian", False, 10185, "+15% gas yield.", {}),
    ("XS Freighter", "Light Freighter", "Corellian", False, 10146, "+20% cargo.", {"cargo": 20}),
    ("Hutt Hauler", "Light Freighter", "Hutt", False, 10186, "Comes with a built-in Smuggling Compartment.", {}),
    ("Lambda Shuttle", "Light Freighter", "Republic", True, 2002, "+30% cargo and +15% max shield.", {"cargo": 30, "shield": 15}),
    ("Pirate Freighter", "Blockade Runner", "Corellian", False, 10184, "Cloaks in 2 seconds and +10% cargo.", {"cargo": 10}),
    ("Barracuda", "Blockade Runner", "Corellian", True, 10113, "Immune to Ion Webs; ships must be within 5 m to reveal it.", {}),
    ("Republic Foray", "Frigate", "Republic", False, 10075, "Point-Defense deals +20% damage.", {"bonuses": {"PointDefenseDamagePercent": 20}}),
    ("Sith Foray", "Frigate", "Sith", False, 10137, "+5% Critical Rate.", {"crit": 5}),
    ("Mandalorian Raider", "Frigate", "Mandalorian", False, 10121, "+15% max hull and +10% missile damage.", {"hull": 15, "explosive": 10}),
    ("Raider Marauder", "Frigate", "Rift Raider", True, 10196, "Shield regen doubles while no weapon is firing; +10% weapon damage.", {"dmg": 10, "bonuses": {"IdleShieldRegenPercent": 100}}),
    ("Heavy Lifter", "Industrial", "Czerka", False, 10188, "+20% strip-mining yield.", {}),
    ("Czerka Salvager", "Industrial", "Czerka", False, 10197, "+20% salvage yield.", {}),
    ("Freight Train", "Heavy Freighter", "Czerka", False, 10189, "+30% cargo.", {"cargo": 30}),
    ("Republic Quartermaster", "Heavy Freighter", "Republic", False, 10130, "+15% max shield; allied ships within 30 m take 5% less damage.", {"shield": 15, "bonuses": {"AllyDamageReductionPercent": 5, "AllyAuraRange": 30}}),
    ("Hutt Grand Barge", "Heavy Freighter", "Hutt", True, 10109, "+40% cargo; Jump Beacon jumps cost 50% less fuel.", {"cargo": 40}),
    ("Neutral Thranta", "Cruiser", "Corellian", False, 10135, "+1 High slot (Gunner); -10% max hull and shield.", {"H": 1, "hull": -10, "shield": -10}),
    ("Republic Thranta", "Cruiser", "Republic", False, 10123, "+10% max shield.", {"shield": 10}),
    ("Sith Thranta", "Cruiser", "Sith", False, 10139, "+10% damage.", {"dmg": 10}),
    ("Hutt Corvette", "Cruiser", "Hutt", False, 10108, "+20% max hull and +50% cargo.", {"hull": 20, "cargo": 50}),
    ("Jehavey'ir", "Cruiser", "Mandalorian", False, 10154, "+15% max hull and +10% explosive damage.", {"hull": 15, "explosive": 10}),
    ("Chiss Trireme", "Cruiser", "Chiss", False, 10162, "+15% weapon range.", {"bonuses": {"WeaponRangePercent": 15}}),
    ("Corellian Gunboat", "Cruiser", "Corellian", False, 10145, "+10% speed and +4 evasion.", {"speed": 10, "ev": 4}),
    ("Czerka Armored Transport", "Command Ship", "Czerka", False, 10218, "Crew stations +10% effective; droid crew +20%.", {}),
    ("Terminus Corsair", "Command Ship", "Corellian", False, 10207, "Allied ships within command range +5% speed.", {"bonuses": {"AllySpeedPercent": 5}}),
    ("Crusader Corvette", "Command Ship", "Mandalorian", False, 10260, "+15% max hull; allies within command range +5% explosive damage.", {"hull": 15, "bonuses": {"AllyExplosivePercent": 5}}),
    ("Republic Hammerhead", "Command Ship", "Republic", True, 10076, "Command range +20 m; orders last 25% longer.", {"bonuses": {"CommandRangeMeters": 20, "OrderDurationPercent": 25}}),
]
SIGNATURE = {s[0]: s[6] for s in SHIPS}
