"""Space revamp PvP duels: one player ship against another under the PvP rules, for the feedback that Small hulls
cannot fight a Gunship one on one and that some Gunships outclass the other Medium ships (2026-12-10).

usage: python duels.py [runs]   (writes duels.md next to the simulator work files)

No approved PvP target exists (plan section 19's bands are all PvE), so this reports and sets no band.

- Pilots: both ships fly the same legal reference build at the same rank with its weapon style (model.BUILDS,
  styles.py): A + Ace on Laser Cannons, B + Ordnance on Missile Launchers. Each pilot's Disabling Shot lowers the other
  ship's Attack, as styles.debuff does for an NPC.
- Ships: every ship of the role (model.SHIPS) with its maker, Advanced numbers and signature, on the role's standard
  combat fit (model.FIT), as check J fits them. "Named" is every module at its named rank-50 numbers on a rank-45 pilot,
  the fully fitted endgame.
- PvP rules: the simulator's pvp flag (the damage ramp from 180 s and Blind halved). Ship repairs are not heals, so the
  PvP healing cut does not apply.
- Fairness: the simulator's attacking side acts first in each step, so every duel runs both ways and averages them.
- Not modeled: movement (speed, range, kiting, webs, cloaks), the Republic Gunship's +10% shield resistances (the
  simulator has no shield-only resistance) and the torpedo-only and web signatures other than torpedo damage.
"""
import json
import subprocess
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import model as m  # noqa: E402
import styles  # noqa: E402

RUNS = int(sys.argv[1]) if len(sys.argv) > 1 else 200
# The PvP damage ramp ends every fight well before this; a draw is a fight neither ship finished.
DURATION = 600
PAIRS = {"A": "Ace", "B": "Ordnance"}
SMALL_COMBAT = ("Fighter", "Interceptor", "Bomber")
MEDIUM_OTHER = ("Logistics", "Mining Barge", "Light Freighter", "Blockade Runner")
out = []


def table(head, rows):
    out.append("| " + " | ".join(head) + " |")
    out.append("|" + "---|" * len(head))
    for r in rows:
        out.append("| " + " | ".join(str(c) for c in r) + " |")
    out.append("")
    Path(m.HERE / "duels.partial.md").write_text("\n".join(out))


def ships_of(role, rank):
    """(name, role, maker, Advanced, signature) for every ship of the role the rank can fly."""
    gate = m.GATE[m.ROLES[role]["size"]]
    return [(s[0], s[1], s[2], s[3], s[6]) for s in m.SHIPS if s[1] == role and rank >= gate + (10 if s[3] else 0)]


def ship(entry, rank, build, named=False):
    """A player ship on its role's combat fit with its signature, flown by the build with its weapon style."""
    name, role, maker, adv, sig = entry
    fit = dict(m.FIT[role])
    if sig.get("M"):
        fit["Shield Booster#3"] = sig["M"]
    if sig.get("H"):
        fit[next(iter(fit)) + "#3"] = sig["H"]
    if m.BUILDS[build]["family"] == "Launcher":
        fit = {k.replace("Laser Cannon", "Missile Launcher"): v for k, v in fit.items()}
    p = m.player_ship(role, rank, fit, maker=maker, advanced=adv, extra=sig, name=name, build=build, named=named)
    # The Bomber role's +20% torpedo damage and torpedo signatures, on the torpedo's DMG.
    torpedo = m.ROLES[role].get("bonuses", {}).get("TorpedoDamagePercent", 0) + sig.get("bonuses", {}).get("TorpedoDamagePercent", 0)
    if torpedo:
        p["weapons"] = [dict(w, dmg=round(w["dmg"] * (1 + torpedo / 100))) if w["name"].startswith("Torpedo") else w
                        for w in p["weapons"]]
    return styles.apply(PAIRS[build], p, min(rank, 50))


def run_once(first, second, rank, build):
    """One batch with first on the attacking side. Within a simulator step the attacking side acts first, so it lands
    Blind and its opening burst first; duel() runs both orders to cancel that."""
    style = PAIRS[build]
    s = m.scenario([styles.debuff(style, first, rank)], [styles.debuff(style, second, rank)], duration=DURATION)
    s["pvp"] = True
    path = m.HERE / "duel.json"
    path.write_text(json.dumps(s))
    res = m.HERE / "duel-res.json"
    run = subprocess.run([str(m.SIM), "space", str(path), "--runs", str(RUNS), "--seed", "1", "--json", str(res)],
                         capture_output=True, text=True)
    if run.returncode:
        sys.exit(run.stdout + run.stderr)
    return json.loads(res.read_text())


def duel(a, b, rank, build):
    """a against b, each debuffed by the other's style, run with each ship on the attacking side and averaged (a coin
    flip for who acts first). Returns a's and b's win rates, draws (both destroyed, or neither) and the median kill time
    of each side's wins (draws left out)."""
    one, two = run_once(a, b, rank, build), run_once(b, a, rank, build)
    a_win = (one["AttackerWinRate"] + two["DefenderWinRate"]) / 2
    b_win = (one["DefenderWinRate"] + two["AttackerWinRate"]) / 2

    def median(*lists):
        values = sorted(v for v in lists for v in v)
        return values[len(values) // 2] if values else None

    return dict(a=a_win, b=b_win, draw=1 - a_win - b_win,
                a_ttk=median(one["AttackerWinTimes"], two["DefenderTimesToKill"]),
                b_ttk=median(one["DefenderTimesToKill"], two["AttackerWinTimes"]))


def cell(r):
    """The row ship's wins against the column ship, with the winner's median kill time."""
    t = r["a_ttk"] if r["a"] >= r["b"] else r["b_ttk"]
    draw = f", {r['draw']:.0%} draw" if r["draw"] >= 0.01 else ""
    return f"{r['a']:.0%} ({t:.0f}s{draw})" if t is not None else f"{r['a']:.0%}{draw}"


TIERS = (("T3", 25, False), ("T5", 45, False), ("Named", 45, True))

out.append("# PvP duels\n")
out.append(f"{RUNS} seeded runs per duel, PvP rules on (damage ramp from 180 s, Blind halved). Each cell is the row "
           "ship's win rate against the column ship, with the winner's median kill time. Both pilots fly the same build "
           "and style at the same rank. Movement is not modeled, so speed, range and webs do not count.\n")

# 1. Small combat ships against every Gunship
gunship_wins = {}
for build in PAIRS:
    for label, rank, named in TIERS:
        guns = [(g, ship(g, rank, build, named)) for g in ships_of("Gunship", rank)]
        rows = []
        for role in SMALL_COMBAT:
            for entry in ships_of(role, rank):
                a = ship(entry, rank, build, named)
                row = [entry[0], role, round(a["maxHull"] + a["maxShield"])]
                for _g, gs in guns:
                    r = duel(a, gs, rank, build)
                    gunship_wins.setdefault((build, label), []).append(r["b"])
                    row.append(cell(r))
                rows.append(row)
        out.append(f"## Small combat ships vs Gunships: {label} (rank {rank}{', named modules' if named else ''}), "
                   f"build {build} + {PAIRS[build]}\n")
        table(["Small ship", "Role", "Hull+shield"] + [f"vs {g[0]} ({round(gs['maxHull'] + gs['maxShield'])})" for g, gs in guns], rows)

summary = [f"{b} + {PAIRS[b]} {t}: the Gunship wins {sum(v) / len(v):.0%} on average, {min(v):.0%} in its worst pairing"
           for (b, t), v in gunship_wins.items()]
out.append("Gunship win rate across every Small ship and Gunship pair: " + "; ".join(summary) + ".\n")

# 2. Gunships against each other and against the other Medium roles fitted to fight
for build in PAIRS:
    for label, rank, named in TIERS[1:]:
        guns = [(g, ship(g, rank, build, named)) for g in ships_of("Gunship", rank)]
        others = [e for role in ("Gunship",) + MEDIUM_OTHER for e in ships_of(role, rank)]
        rows = []
        for entry in others:
            a = ship(entry, rank, build, named)
            rows.append([entry[0], entry[1], round(a["maxHull"] + a["maxShield"])]
                        + [cell(duel(a, gs, rank, build)) for _g, gs in guns])
        out.append(f"## Medium ships vs Gunships: {label} (rank {rank}{', named modules' if named else ''}), "
                   f"build {build} + {PAIRS[build]}\n")
        table(["Medium ship", "Role", "Hull+shield"] + [f"vs {g[0]}" for g, _gs in guns], rows)
out.append("The non-combat Medium roles carry their check-J combat fits (every High slot a weapon); a working fit gives "
           "those slots up. A Gunship against itself is the mirror, about even.\n")

Path(m.HERE / "duels.md").write_text("\n".join(out))
print("\n".join(out))
