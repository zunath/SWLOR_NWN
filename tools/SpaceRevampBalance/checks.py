"""Runs the space revamp plan's section 19 combat checks on model.py and writes checks.md.

usage: python checks.py [runs]   (writes checks.md next to the simulator work files)

Every pilot is a legal reference build (model.BUILDS, scaled to the tier's SP by model.legal_pilot). Each band names the
build it is judged on. The script exits 1 when any band is not met.
"""
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import model as m  # noqa: E402
import styles  # noqa: E402

TIERS = [5, 15, 25, 35, 45]
RUNS = int(sys.argv[1]) if len(sys.argv) > 1 else 150
out = []
bands = []  # (section, band, result text, met)


def band(section, text, result, met):
    """Records one band's result for the summary and the exit code; returns the 'met' / 'NOT MET' word."""
    bands.append((section, text, result, bool(met)))
    return "met" if met else "NOT MET"


def launcher_fit(fit):
    """The same fit with its Laser Cannons swapped for Missile Launchers (a launcher build's fit)."""
    return {k.replace("Laser Cannon", "Missile Launcher"): v for k, v in fit.items()}


def build_fit(build, fit):
    return launcher_fit(fit) if m.BUILDS[build]["family"] == "Launcher" else fit


def table(head, rows):
    out.append("| " + " | ".join(head) + " |")
    out.append("|" + "---|" * len(head))
    for r in rows:
        out.append("| " + " | ".join(str(c) for c in r) + " |")
    out.append("")
    # A partial copy, so a long run that stops still leaves the sections it finished.
    Path(m.HERE / "checks.partial.md").write_text("\n".join(out))


def fight(players, npcs, passive=False, runs=None):
    return m.run(m.scenario(players, npcs, passive), runs=runs or RUNS)


def cell(r):
    return f"{r['mean']:.0f}s, {r['win']:.0%} win, {r['left']:.0%} left"


def best_rank(size, L):
    return max(L, m.GATE[size])


out.append("## Pilots: legal reference builds\n")
table(["Build", "Damage family"] + [f"T{i + 1} (R{L}, {m.total_sp(L)} SP, {m.attribute_points(L)} points)" for i, L in enumerate(TIERS)],
      [[f"{b}: {v['label']}", v["family"]] + [" / ".join(f"{k.upper()} {m.build_attributes(b, L)[k]}" for k in m.ATTRIBUTES)
                                               for L in TIERS] for b, v in m.BUILDS.items()])
out.append("Every attribute starts at 10. A character holds 15 creation points (at most 6 on one attribute), 1 AP per 10 SP "
           "(40 at 400 SP) and 1 racial point; AP buy an attribute to 26, 27 with the racial point. Total SP is taken as "
           "8 x (rank + 5), so T5 (rank 45) has all 400 SP and 56 points above 10 across six attributes; SOC stays at 10. "
           "Lower tiers keep each build's shape. Space spends no STM: the pilot adds max capacitor 10 + MGT x 1.5 and capacitor "
           "regen (10 + MGT / 4) per 30 s to the ship (no gear), and Piloting abilities pay capacitor. Unless a section "
           "says otherwise its pilot is build A (lasers) or build B (missiles), the dedicated pilots.\n")

# A. Fight length
out.append("## A. Fight length: a matched Fighter vs one same-level Normal of each role\n")
rows, worst, slowest = [], 0, 0
for L in TIERS:
    for build, fit in (("A", "Fighter"), ("B", "Fighter-missile")):
        res = {role: fight([m.player_ship("Fighter", L, m.FIT[fit], build=build)], [m.npc_ship(role, L)]) for role in m.NORMAL_ROLES}
        means = [r["mean"] for r in res.values()]
        spread = max(means) / min(means)
        worst = max(worst, spread)
        slowest = max(slowest, max(means) / m.GROUND_TTK[L])
        rows.append([f"T{TIERS.index(L) + 1} (R{L})", f"{build} ({'lasers' if build == 'A' else 'missiles'})", m.GROUND_TTK[L]]
                    + [f"{r['mean']:.0f}s ({r['left']:.0%})" for r in res.values()]
                    + [f"{max(means) / m.GROUND_TTK[L]:.0%}", f"{spread:.2f}x"])
table(["Tier", "Build", "Ground s"] + m.NORMAL_ROLES + ["Slowest vs ground", "Slowest / fastest"], rows)
out.append(f"Mean time to kill, (hull + shield left). Judged on the worse of build A on 3 Laser Cannons and build B on 3 "
           f"Missile Launchers: the band's pilot is matched (a dedicated pilot of the weapon's family, as the ground run's is "
           f"of its weapon), so builds C and D are judged on the solo target in B instead. The ground baseline itself used "
           f"16 + 0.2 x rank on every attribute (not legal), but its fight-length attributes (damage and accuracy) sit within "
           f"2 of build A's, so its times stand. Targets: every role within the ground time (slowest "
           f"{slowest:.0%}: {band('A', 'every Normal role within the ground time (builds A and B)', f'{slowest:.0%}', slowest <= 1.0)}), "
           f"slowest / fastest <= 1.5x (worst {worst:.2f}x: {band('A', 'slowest / fastest role <= 1.5x (builds A and B)', f'{worst:.2f}x', worst <= 1.5)}).\n")

# B. Hull comparison
out.append("## B. Every hull at each tier, under every legal build with its weapon style (combat fit, modules at the tier's rank)\n")
# Each build's natural weapon style (plan section 5: ranged builds take Ace, melee builds Ordnance).
STYLE = {"A": "Ace", "B": "Ordnance", "C": "Ordnance", "D": "Ace"}
COMBAT_HULLS = ("Fighter", "Interceptor", "Bomber", "Gunship", "Frigate", "Cruiser")
rows, worst_normal, worst_elite, other_elite = [], None, None, {}
for L in TIERS:
    for role in m.ROLES:
        size = m.ROLES[role]["size"]
        if L < m.GATE[size]:
            continue
        for crew in ((0.0, 0.5) if m.ROLES[role].get("stH") else (1.0,)):
            for build in m.BUILDS:
                style = STYLE[build]
                # A droid crew adds its crew bonus share: each station's part times the droids' effectiveness.
                p = styles.apply(style, m.player_ship(role, L, build_fit(build, m.FIT[role]), crew=crew, build=build,
                                                      droids=crew * m.crew_seats(role) if 0 < crew < 1 else 0.0), L)
                a = fight([p], [styles.debuff(style, m.npc_ship("Fighter", L), L)])
                g = fight([p], [styles.debuff(style, m.npc_ship("Gunship", L), L)])
                e = fight([p], [styles.debuff(style, m.npc_ship("Fighter", L, "Elite"), L)])
                pack = pack3 = None
                if build == "A":
                    pack = fight([p], [styles.debuff(style, n, L) for n in (m.npc_ship("Fighter", L), m.npc_ship("Bomber", L, vs_size=size))])
                    pack3 = fight([p], [styles.debuff(style, n, L) for n in (m.npc_ship("Fighter", L, count=2), m.npc_ship("Bomber", L, vs_size=size))])
                label = role if crew == 1.0 else f"{role} ({'solo' if crew == 0 else 'droid crew, 50%'})"
                where = f"T{TIERS.index(L) + 1} {label}, {build} + {style}"
                # The solo target: a solo pilot (Small and Medium hulls, or a Large or Capital hull flown alone).
                if crew in (0.0, 1.0):
                    normal = min(a["win"], g["win"])
                    if worst_normal is None or normal < worst_normal[0]:
                        worst_normal = (normal, where)
                    if role in COMBAT_HULLS and build in ("A", "B"):
                        if worst_elite is None or e["win"] < worst_elite[0]:
                            worst_elite = (e["win"], where)
                    else:
                        key = "non-combat hulls" if role not in COMBAT_HULLS else f"build {build}"
                        if key not in other_elite or e["win"] < other_elite[key][0]:
                            other_elite[key] = (e["win"], where)
                rows.append([f"T{TIERS.index(L) + 1}", label, f"{build} + {style}", round(p["maxHull"] + p["maxShield"]), cell(a), cell(g),
                             cell(pack) if pack else "-", cell(pack3) if pack3 else "-", cell(e)])
table(["Tier", "Hull", "Build + style", "Hull+shield", "vs Normal Fighter", "vs Normal Gunship", "vs Fighter + Bomber",
       "vs 2 Fighters + Bomber", "vs Elite Fighter (Medium)"], rows)
out.append("Fits (`model.FIT`): every High slot a weapon (Laser Cannons, Missile Launchers for the launcher builds B and C; "
           "a Bomber keeps its torpedo; capital hulls carry Turbolasers and Point-Defense, energy for every build), Mid "
           "Shield Booster and Targeting Computer then Shield Booster or Shield Repairer, Low Hull Plating and Thrusters "
           "then Capacitor Regulator or more plating. Non-combat hulls are fitted to fight here; a working fit (mining "
           "lasers, scanners, cloaks, cargo expanders) gives up those slots. Each build flies its weapon style at the "
           "tier's rank (section R: Ace for A and D, Ordnance for B and C). Packs run on build A only. "
           f"Solo target (plan section 4: one weapon style solos all normal content and most elites in any hull the rank "
           f"allows), flown solo (Large and Capital Helm slots only). All normal content, judged on the worst of the four "
           f"builds on every hull: a same-level Normal Fighter and Normal Gunship at least 90% of the time (worst "
           f"{worst_normal[0]:.0%}, {worst_normal[1]}: "
           f"{band('B', 'solo: every hull and build with its style beats a Normal Fighter and Gunship >= 90%', f'{worst_normal[0]:.0%} ({worst_normal[1]})', worst_normal[0] >= 0.9)}). "
           f"Most elites, solo, in combat hulls ({', '.join(COMBAT_HULLS)}; the other eight roles are exempt), judged on "
           f"each style's dedicated build (A + Ace, B + Ordnance): an Elite Fighter at least half the time (worst "
           f"{worst_elite[0]:.0%}, {worst_elite[1]}: "
           f"{band('B', 'most elites, solo, in combat hulls: A + Ace and B + Ordnance beat an Elite Fighter >= 50%', f'{worst_elite[0]:.0%} ({worst_elite[1]})', worst_elite[0] >= 0.5)}). "
           "No band, reported: the worst Elite Fighter result " + "; ".join(f"for {k} {v[0]:.0%} ({v[1]})" for k, v in sorted(other_elite.items()))
           + ". Non-combat hulls have no kill-time band.\n")

# C. Melee vs ranged
out.append("## C. Melee builds on Missile Launchers vs the ranged build on Laser Cannons (Fighter hull)\n")
rows = []
for L in TIERS:
    for target in ("Fighter", "Gunship"):
        rl = fight([m.player_ship("Fighter", L, m.FIT["Fighter"], build="A")], [m.npc_ship(target, L)])
        ml = fight([m.player_ship("Fighter", L, m.FIT["Fighter-missile"], build="B")], [m.npc_ship(target, L)])
        gl = fight([m.player_ship("Fighter", L, m.FIT["Fighter-missile"], build="C")], [m.npc_ship(target, L)])
        rows.append([f"T{TIERS.index(L) + 1}", target, cell(rl), cell(ml), f"{ml['mean'] / rl['mean']:.2f}", cell(gl),
                     f"{gl['mean'] / rl['mean']:.2f}"])
table(["Tier", "Target", "Ranged, build A (lasers)", "Melee, build B (missiles)", "B / A time", "Ground fighter, build C (missiles)",
       "C / A time"], rows)
out.append("Build A: PER and AGI first. Build B: MGT and PER first, AGI 10 (it loses evasion). Build C: a ground melee "
           "fighter (MGT, AGI, VIT) who adds Piloting, PER 16 at T5 for launcher accuracy. No band (plan section 19 asks "
           "for the comparison).\n")

# D. Advanced fighters
out.append("## D. Advanced Fighters (Piloting 10+)\n")
ADV = {
    "Aurek Strikefighter": dict(maker="Republic", extra=m.SIGNATURE["Aurek Strikefighter"], fit=m.FIT["Fighter"]),
    "Sith Fighter": dict(maker="Sith", extra=m.SIGNATURE["Sith Fighter"], fit=m.FIT["Fighter"]),
    "Cutlass": dict(maker="Corellian", extra=m.SIGNATURE["Cutlass"], fit=dict(m.FIT["Fighter"], **{"Shield Booster": 2})),
}
rows, d_worst = [], 9.9
for L in TIERS[1:]:
    scores = {}
    for name, a in ADV.items():
        p = m.player_ship("Fighter", L, a["fit"], maker=a["maker"], advanced=True, extra=a["extra"], name=name)
        pack = fight([p], [m.npc_ship("Fighter", L, count=2)])
        e = fight([p], [m.npc_ship("Fighter", L, "Elite")])
        # Job score: kill speed times survival, on the pair and on the elite.
        scores[name] = sum((1 / r["mean"]) * (0.5 + r["left"]) * r["win"] for r in (pack, e))
        rows.append([f"T{TIERS.index(L) + 1}", name, round(p["maxHull"] + p["maxShield"]), cell(pack), cell(e)])
    top = max(scores.values())
    for r in rows[-3:]:
        r.append(f"{scores[r[1]] / top:.0%}")
    d_worst = min(d_worst, min(scores.values()) / top)
table(["Tier", "Ship", "Hull+shield", "vs 2 Normal Fighters", "vs Elite Fighter", "Job score vs best"], rows)
out.append("Build A pilots every ship. Job score: the sum over both fights of win rate x (0.5 + hull and shield left) / kill "
           f"time. Target: every ship within 10% of the best (worst {d_worst:.0%}: "
           f"{band('D', 'Advanced Fighters within 10% of the best (build A)', f'{d_worst:.0%}', d_worst >= 0.9)}). The Sith "
           "Fighter's +13 Critical Rate is modeled as the signature reads; the server stores ShipStatus.CriticalBonus but "
           "does not read it yet.\n")

# E. Elites, bosses and capitals
out.append("## E. Elites, bosses and capitals vs ground\n")
rows = []
for L in TIERS:
    n = m.PRESETS[(L, "Normal", "Melee")]["hp"]
    for diff, role, size in (("Elite", "Fighter", None), ("Elite", "Gunship", None), ("Boss", "Fighter", "Large"), ("Boss", "Gunship", "Capital")):
        ground_ratio = m.PRESETS[(L, diff, "Melee")]["hp"] / n
        for hull in ("Fighter", "Bomber", "Frigate", "Cruiser"):
            if L < m.GATE[m.ROLES[hull]["size"]]:
                continue
            p = m.player_ship(hull, L, m.FIT[hull], crew=0.0)
            npc = m.npc_ship(role, L, diff, size=size)
            r = fight([p], [npc])
            base = fight([p], [m.npc_ship("Fighter", L)])
            rows.append([f"T{TIERS.index(L) + 1}", f"{diff} {role} ({npc['size']})", hull, cell(r),
                         f"{r['mean'] / base['mean']:.1f}x", f"{ground_ratio:.1f}x"])
table(["Tier", "Enemy", "Player hull", "Result", "Time vs a Normal Fighter", "Ground HP vs Normal"], rows)
out.append("Player hulls fly solo here (Large and Capital Helm slots only). Capitals are the Boss preset at Capital size with 1.5x HP and three weapons. Bosses and capitals are group content: see the boss check in H and the crew checks in G and I.\n")

# F. Size rules
out.append("## F. Size rules: damage per second against each target size (T5, R45)\n")
rows = []
for hull in ("Fighter", "Gunship", "Frigate", "Cruiser"):
    p = m.player_ship(hull, 45, m.FIT[hull], crew=1.0, players=m.crew_seats(hull))
    cells = []
    for size in m.SIZES:
        fight([p], [m.npc_ship("Fighter", 45, size=size, hp_scale=20)], passive=True)
        res = json.loads((m.HERE / "res.json").read_text())
        res = res[0] if isinstance(res, list) else res
        cells.append(f"{res['MedianDamagePerSecond']:.1f}")
    rows.append([hull, round(p["maxHull"] + p["maxShield"])] + cells)
table(["Player hull", "Hull+shield"] + [f"vs {s}" for s in m.SIZES], rows)
out.append(f"Hit penalty {m.T['size_hit_penalty']} points per step a weapon is larger than its target; damage penalty {m.T['size_damage_penalty']:.0%} per step smaller (compounding). Torpedoes ignore both.\n")

# G. Crew
# A full player crew kills a Boss or Capital target in 0.80-0.90 of the time the same players take in separate ships
# (the crew bonus, ShipCrewSeats.FullCrewBonusPercent, approved 2026-12-12): sharing one ship and one death must pay.
CREW_BAND = (0.80, 0.90)


def in_crew_band(ratio):
    return CREW_BAND[0] <= ratio <= CREW_BAND[1]


out.append("## G. Crewed capital vs separate ships (T5)\n")
CR_PLAYERS = m.crew_seats("Cruiser")
cr = m.player_ship("Cruiser", 45, m.FIT["Cruiser"], players=CR_PLAYERS)
cr_nobonus = m.player_ship("Cruiser", 45, m.FIT["Cruiser"])
fi = m.player_ship("Fighter", 45, m.FIT["Fighter"])
G_RUNS = max(300, RUNS)  # the crew bands are 0.10 wide, so they run on 300 seeds
r1 = fight([cr], [m.npc_ship("Gunship", 45, "Boss", size="Capital", hp_scale=1.0)], runs=G_RUNS)
r0 = fight([cr_nobonus], [m.npc_ship("Gunship", 45, "Boss", size="Capital", hp_scale=1.0)], runs=G_RUNS)
r5 = fight([dict(fi, count=5)], [m.npc_ship("Gunship", 45, "Boss", size="Capital")], runs=G_RUNS)
# Crew Morale and Leadership raise crew effectiveness, capped at 105% (the crew update, W8a).
cr_cap = m.player_ship("Cruiser", 45, m.FIT["Cruiser"], crew=m.CREW_CAP, players=CR_PLAYERS)
r_cap = fight([cr_cap], [m.npc_ship("Gunship", 45, "Boss", size="Capital", hp_scale=1.0)], runs=G_RUNS)
table(["Side", "Hull+shield", "vs Boss capital", "Kill time vs 5 Fighters"],
      [[f"1 Cruiser, pilot + {CR_PLAYERS} player crew (100%, crew bonus +{m.FULL_CREW_BONUS}%)", round(cr["maxHull"] + cr["maxShield"]), cell(r1),
        f"{r1['mean'] / r5['mean']:.3f}"],
       [f"1 Cruiser, pilot + {CR_PLAYERS} player crew ({m.CREW_CAP:.0%} cap, crew bonus +{m.FULL_CREW_BONUS}%)",
        round(cr_cap["maxHull"] + cr_cap["maxShield"]), cell(r_cap), f"{r_cap['mean'] / r5['mean']:.3f}"],
       ["1 Cruiser, crewed at 100% with no crew bonus (before 2026-12-12)", round(cr_nobonus["maxHull"] + cr_nobonus["maxShield"]),
        cell(r0), f"{r0['mean'] / r5['mean']:.3f}"],
       ["5 Fighters", 5 * round(fi["maxHull"] + fi["maxShield"]), cell(r5), "1.000"]])
g_ratio = r1["mean"] / r5["mean"]
g_cap = r_cap["mean"] / r5["mean"]
g_text = f"{g_ratio:.3f} ({r1['mean']:.1f} s against {r5['mean']:.1f} s)"
g_cap_text = f"{g_cap:.3f} ({r_cap['mean']:.1f} s against {r5['mean']:.1f} s)"
out.append(f"Each crew station a player holds adds its share of +{m.FULL_CREW_BONUS}% to every weapon's own DMG, max hull and max "
           f"shield ({m.FULL_CREW_BONUS // CR_PLAYERS}% a seat on a Capital hull, {m.FULL_CREW_BONUS // m.CREW_SEATS['Large']}% on a Large one; "
           "a droid at a station adds that share times its base effectiveness; the Helm adds nothing). A crew shares one ship and one death, so a full player crew must kill a Boss or "
           f"Capital target in {CREW_BAND[0]:.2f}-{CREW_BAND[1]:.2f} of the time the same players take in separate ships (build A on every "
           f"ship, {G_RUNS} runs): at 100% the Cruiser's kill time is {g_ratio:.3f} of the 5 Fighters' "
           f"({band('G', 'full player crew Cruiser kills a Boss capital in 0.80-0.90 of 5 Fighters time (100% crew, build A, 300 runs)', g_text, in_crew_band(g_ratio))}), "
           f"and at the {m.CREW_CAP:.0%} cap (Crew Morale and Leadership) {g_cap:.3f} "
           f"({band('G', 'full player crew Cruiser kills a Boss capital in 0.80-0.90 of 5 Fighters time (105% cap, build A, 300 runs)', g_cap_text, in_crew_band(g_cap))}). "
           f"The crewed Cruiser ends with {r1['left']:.0%} of its hull and shield, the Fighters with {r5['left']:.0%}.\n")


def crewed_style(ship, style, rank, weapons):
    """The ship with the style's abilities once per user, each user's on its own weapon: the pilot's and every gunner's
    abilities pay the one capacitor (plan section 5), each with its own cooldown (the user's recast)."""
    styled = styles.apply(style, ship, rank)
    added = styled["abilities"][len(ship.get("abilities", [])):]
    styled["abilities"] = list(ship.get("abilities", [])) + [
        dict(a, name=f"{a['name']} ({i + 1})", weapon=w) for i, w in enumerate(weapons) for a in added]
    return styled


# The pilot fires the Helm Turbolaser, the four gunners their station weapons; every Fighter pilot flies Ace too.
cr_users = ["Turbolaser 1", "Turbolaser 3", "Turbolaser 4", "Turbolaser 5", "Point-Defense Turret 6"]
cr_ace = crewed_style(cr_cap, "Ace", 45, cr_users)  # at the cap, the crew's best
fi_ace = styles.apply("Ace", fi, 45)
r_cap_ace = fight([cr_ace], [styles.debuff("Ace", m.npc_ship("Gunship", 45, "Boss", size="Capital", hp_scale=1.0), 45)], runs=G_RUNS)
r5_ace = fight([dict(fi_ace, count=5)], [styles.debuff("Ace", m.npc_ship("Gunship", 45, "Boss", size="Capital"), 45)], runs=G_RUNS)
g_ace = r_cap_ace["mean"] / r5_ace["mean"]
g_ace_text = f"{g_ace:.3f} ({r_cap_ace['mean']:.1f} s against {r5_ace['mean']:.1f} s)"
out.append(f"With the crew's own abilities on (Piloting abilities pay ship capacitor): the pilot and four gunners each use "
           f"Ace's Disabling Shot IV, Double Shot III and Point Blank Burst II from the Cruiser's one capacitor "
           f"({cr_ace['maxCapacitor']} max, {cr_ace['capacitorRegenPerSecond']:.2f} per s), against five Ace Fighters with one "
           f"each ({fi_ace['maxCapacitor']} max, {fi_ace['capacitorRegenPerSecond']:.2f} per s). The Cruiser takes {cell(r_cap_ace)} "
           f"and idles {r_cap_ace['starved']:.0%} of its weapon cycles for capacitor; the Fighters take {cell(r5_ace)}. Kill time "
           f"{g_ace:.3f} of the Fighters' ({band('G', 'full player crew Cruiser at the cap with every seat using Ace kills a Boss capital in 0.80-0.90 of 5 Ace Fighters time (300 runs)', g_ace_text, in_crew_band(g_ace))}). "
           "The crew bonus raises the weapons' own DMG, not what an ability adds to a shot.\n")

# H. Weapon families
out.append("## H. Weapon families on a Fighter (3 of one family), mean kill time\n")
rows = []
for L in TIERS:
    cells = []
    for fam in ("Laser Cannon", "Ion Cannon", "Beam Cannon", "Missile Launcher"):
        fit = {fam: 3, **{k: v for k, v in m.FIT["Fighter"].items() if k != "Laser Cannon"}}
        p = m.player_ship("Fighter", L, fit, build="B" if fam == "Missile Launcher" else "A")
        a = fight([p], [m.npc_ship("Fighter", L)])
        g = fight([p], [m.npc_ship("Gunship", L)])
        cells.append(f"{a['mean']:.0f}s / {g['mean']:.0f}s")
    fit = dict(m.FIT["Fighter"]); fit["Laser Cannon"] = 2; fit = {"Laser Cannon": 2, "Torpedo Launcher": 1, **{k: v for k, v in fit.items() if k != "Laser Cannon"}}
    p = m.player_ship("Fighter", L, fit)
    big = fight([p], [m.npc_ship("Fighter", L, "Boss")], passive=True)
    p2 = m.player_ship("Fighter", L, m.FIT["Fighter"])
    big2 = fight([p2], [m.npc_ship("Fighter", L, "Boss")], passive=True)
    rows.append([f"T{TIERS.index(L) + 1}"] + cells + [f"{big2['mean']:.0f}s / {big['mean']:.0f}s"])
table(["Tier", "Laser (vs Fighter / Gunship)", "Ion", "Beam", "Missile", "Boss (Large), 3 Lasers / 2 Lasers + Torpedo"], rows)
out.append("Energy families fly build A, missiles build B (the launcher pilot); the torpedo fits fly build A. Beam pays 5 "
           "capacitor per cycle (lasers 3, missiles 2 plus ammo); beams are short range, missiles long range.\n")

# I. Crewed frigate vs separate fighters
out.append("## I. Crewed Frigate (3 players) vs 3 Fighters\n")
rows, i_ratios, i_small = [], [], []
FR_PLAYERS = m.crew_seats("Frigate")
for L in (25, 35, 45):
    fr = m.player_ship("Frigate", L, m.FIT["Frigate"], crew=1.0, players=FR_PLAYERS)
    fr_cap = m.player_ship("Frigate", L, m.FIT["Frigate"], crew=m.CREW_CAP, players=FR_PLAYERS)
    fi = m.player_ship("Fighter", L, m.FIT["Fighter"])
    for enemy, label, boss in ((m.npc_ship("Fighter", L, "Boss"), "Boss (Large)", True),
                               (m.npc_ship("Fighter", L, "Elite", count=3), "3 Elites", False)):
        a = fight([fr], [enemy], runs=G_RUNS); b = fight([dict(fi, count=3)], [enemy], runs=G_RUNS)
        c = fight([fr_cap], [enemy], runs=G_RUNS)
        ra, rc = a["mean"] / b["mean"], c["mean"] / b["mean"]
        (i_ratios if boss else i_small).extend([(ra, f"T{TIERS.index(L) + 1} {label} 100%"), (rc, f"T{TIERS.index(L) + 1} {label} cap")])
        rows.append([f"T{TIERS.index(L) + 1}", label, cell(a), cell(b), cell(c), f"{ra:.3f} / {rc:.3f}"])
table(["Tier", "Enemy", "Crewed Frigate (2 player crew)", "3 Fighters", f"Crewed Frigate ({m.CREW_CAP:.0%} cap)",
       "Kill time vs 3 Fighters (100% / cap)"], rows)
i_low, i_high = min(i_ratios), max(i_ratios)
i_text = f"{i_low[0]:.3f} ({i_low[1]}) to {i_high[0]:.3f} ({i_high[1]})"
out.append(f"Against the Boss the full player crew kills in {i_text} of the 3 Fighters' time "
           f"({band('I', 'full player crew Frigate kills a Large Boss in 0.80-0.90 of 3 Fighters time at T3-T5 (100% and cap, build A, 300 runs)', i_text, in_crew_band(i_low[0]) and in_crew_band(i_high[0]))}). "
           f"Against 3 Elites, small ships that the Frigate's Large weapons hit less often (the size rules, section F), it takes "
           f"{min(i_small)[0]:.2f}-{max(i_small)[0]:.2f} of their time, by design (no band).\n")

# J. Sidegrades: every ship in a combat role, fitted the same way
out.append("## J. Ships in the same role (T3 and T5, each at its own gate or above)\n")
rows = []
FITS = {role: role for role in m.ROLES}
adv_worst = (9.9, "")
for L in (25, 45):
    for role, fitname in FITS.items():
        ships = [sh for sh in m.SHIPS if sh[1] == role]
        scores = {}
        for name, _role, maker, adv, _model, _text, sig in ships:
            if L < m.GATE[m.ROLES[role]["size"]] + (10 if adv else 0):
                continue
            fit = dict(m.FIT[fitname])
            if sig.get("M"):
                fit["Shield Booster#3"] = sig["M"]
            if sig.get("H"):
                first = next(iter(fit))
                fit[first + "#3"] = sig["H"]
            p = m.player_ship(role, L, fit, maker=maker, advanced=adv, extra=sig, name=name, players=m.crew_seats(role))
            pack = fight([p], [m.npc_ship("Fighter", L, count=2)])
            e = fight([p], [m.npc_ship("Fighter", L, "Elite")])
            scores[name] = (sum((1 / r["mean"]) * (0.5 + r["left"]) * r["win"] for r in (pack, e)), adv, p, pack, e)
        if not scores:
            continue
        for tier_adv in (False, True):
            group = {k: v for k, v in scores.items() if v[1] == tier_adv}
            if not group:
                continue
            top = max(v[0] for v in group.values())
            if tier_adv and len(group) > 1:
                low = min(group, key=lambda k: group[k][0])
                ratio = group[low][0] / top if top else 0.0
                if ratio < adv_worst[0]:
                    adv_worst = (ratio, f"T{TIERS.index(L) + 1} {role}: {low}")
            for name, (sc, adv, p, pack, e) in group.items():
                rows.append([f"T{TIERS.index(L) + 1}", role, name, "Advanced" if adv else "Standard", round(p["maxHull"] + p["maxShield"]),
                             cell(pack), cell(e), f"{sc / top:.0%}" if top else "-"])
table(["Tier", "Role", "Ship", "Tier", "Hull+shield", "vs 2 Normal Fighters", "vs Elite Fighter", "Combat score vs best in group"], rows)
out.append("Build A pilots every ship (a same-pilot comparison). Large and Capital ships have a full player crew here (crew bonus +40%). Non-combat "
           "signatures (speed, cargo, scan, range, yield) do not show in this score, so Standard ships carry no band. Advanced "
           f"ships in a role land within 10% of the best Advanced ship of that role (plan section 19; worst {adv_worst[0]:.0%}, "
           f"{adv_worst[1] or 'no role has two'}: "
           f"{band('J', 'Advanced ships in a role within 10% of the best (build A)', f'{adv_worst[0]:.0%} ({adv_worst[1]})', adv_worst[0] >= 0.9)}).\n")

# K. Role behaviors
out.append("## K. Role behaviors: a Fighter (3 Laser Cannons) vs the roles with their behavior modeled\n")


def step(L):
    return min(45, L // 5 * 5)


def gunship(L, hardened):
    n = m.npc_ship("Gunship", L)
    h = 10 + step(L) // 5
    res = n["resistances"]["em"] - round(h * m.HARDENER_SHARE) + (h if hardened else 0)
    n["resistances"] = {k: res for k in n["resistances"]}
    return n


def repaired_fighter(L):
    # The Logistics ship's Hull and Shield Repairers (Medium x1.1) on its partner, always on: the upper bound.
    f = m.npc_ship("Fighter", L)
    rep = m.REPAIR_STEP[step(L)]
    f["repairers"] = [{"name": "Logistics Shield Repairer", "target": "Shield", "amountPerCycle": round(m.SHIELD_REPAIR_STEP[step(L)] * 1.1),
                       "cycleSeconds": 4, "capacitorPerCycle": 0},
                      {"name": "Logistics Hull Repairer", "target": "Hull", "amountPerCycle": round(max(1, round(rep * 0.8)) * 1.1),
                       "cycleSeconds": 4, "capacitorPerCycle": 0}]
    return f


def debuffed(p, accuracy=0.0, defense=0.0):
    # The EW ship's jam (Flash: -8% of the Accuracy rating) or paint (Exposed: -10% Defense), always on: the upper bound.
    p = json.loads(json.dumps(p))
    rating = p["accuracy"] + p["weapons"][0]["accuracy"] + 3 * p["pilot"]["agi"]
    p["accuracy"] -= round(accuracy * rating)
    p["defense"] = round(p["defense"] * (1 - defense))
    return p


def minelayer(L):
    # Every mine hits: one Bomber torpedo per 20 s, shields bypassed, size ignored.
    n = m.npc_ship("Minelayer", L)
    torpedo = next(w for w in m.npc_ship("Bomber", L, vs_size="Large")["weapons"] if w["name"] == "NPC Torpedo")
    n["weapons"].append(dict(torpedo, name="NPC Mine", cycleSeconds=20.0))
    return n


rows = []
for L in TIERS:
    p = m.player_ship("Fighter", L, m.FIT["Fighter"])
    plain = fight([p], [gunship(L, False)])
    hard = fight([p], [gunship(L, True)])
    blend = plain["mean"] * (1 - m.HARDENER_SHARE) + hard["mean"] * m.HARDENER_SHARE
    pair = fight([p], [m.npc_ship("Fighter", L), m.npc_ship("Logistics", L)])
    healed = fight([p], [repaired_fighter(L), m.npc_ship("Logistics", L)])
    jam = fight([debuffed(p, accuracy=0.08)], [m.npc_ship("Fighter", L), m.npc_ship("Electronic Warfare", L)])
    paint = fight([debuffed(p, defense=0.10)], [m.npc_ship("Fighter", L), m.npc_ship("Electronic Warfare", L)])
    mines = fight([p], [minelayer(L)])
    mine_pair = fight([p], [m.npc_ship("Fighter", L), minelayer(L)])
    # The wing fighter comes first: pilots kill it before the carrier. It is out for the whole fight here.
    elite_wing = fight([p], [m.npc_ship("Fighter", L), m.npc_ship("Carrier", L, "Elite")])
    carrier = fight([dict(p, count=3)], [m.npc_ship("Carrier", L, "Boss")])
    wave = fight([dict(p, count=3)], [m.npc_ship("Fighter", L), m.npc_ship("Carrier", L, "Boss")])
    rows.append([f"T{TIERS.index(L) + 1} (R{L})", m.GROUND_TTK[L], f"{plain['mean']:.0f}s / {hard['mean']:.0f}s",
                 f"{blend:.0f}s ({blend / m.GROUND_TTK[L]:.0%})", cell(pair), cell(healed), cell(jam), cell(paint), cell(mines),
                 cell(mine_pair), cell(elite_wing), cell(carrier), cell(wave)])
table(["Tier", "Ground s", "Gunship unhardened / hardened", "Gunship, hardened below half hull", "Fighter + Logistics, no repair",
       "Fighter + Logistics, repairing", "Fighter + EW, jammed", "Fighter + EW, painted", "Minelayer, every mine hits",
       "Fighter + Minelayer, every mine hits", "1 Fighter vs Elite Carrier + 1 wing Fighter (rejected)",
       "3 Fighters vs Boss Carrier", "3 Fighters vs Boss Carrier + 1 wing Fighter"], rows)
out.append("Upper bounds: the Logistics repairs, the jam, the paint and every mine are modeled as always on (in play the EW "
           "ship keeps one of them up 12 s in 18 and a mine needs the ship to fly within 5 m). The Gunship's hardener runs over "
           "the last quarter of its hull + shield, so its fight is about 3/4 of the unhardened time plus 1/4 of the hardened one. "
           "One Fighter cannot beat an Elite carrier once a single wing fighter is out, so the Carrier is a Boss (group content, "
           "spawning rarer than capitals) and launches 1 Fighter every 40 s (4 waves, 2 alive at most); the wing fighter is out "
           "for the whole fight here, an upper bound.\n")

# L. Power routing: a sidegrade, and a full player crew keeps its section G and I standing against N separate ships in every mode
out.append("## L. Engineer power routing (T5, crewed ships)\n")


def job(r):
    return (1 / r["mean"]) * (0.5 + r["left"]) * r["win"]


rows, worst_time, worst_score = [], 0.0, 0.0
fi = m.player_ship("Fighter", 45, m.FIT["Fighter"])
cases = [
    ("Cruiser", lambda: m.npc_ship("Gunship", 45, "Boss", size="Capital", hp_scale=1.0),
     [dict(fi, count=5)], m.npc_ship("Gunship", 45, "Boss", size="Capital"), "Boss capital", "5 Fighters"),
    ("Frigate", lambda: m.npc_ship("Fighter", 45, "Boss"), [dict(fi, count=3)], m.npc_ship("Fighter", 45, "Boss"),
     "Boss (Large)", "3 Fighters"),
    ("Frigate", lambda: m.npc_ship("Fighter", 45, "Elite", count=3), [dict(fi, count=3)],
     m.npc_ship("Fighter", 45, "Elite", count=3), "3 Elites", "3 Fighters"),
]
for role, enemy, separate, separate_enemy, label, separate_label in cases:
    sep = fight(separate, [separate_enemy])
    for crew in (1.0, m.CREW_CAP):
        base = m.player_ship(role, 45, m.FIT[role], crew=crew, players=m.crew_seats(role))
        balanced = fight([m.routed(base, "Balanced")], [enemy()])
        for mode in m.POWER_ROUTING:
            r = balanced if mode == "Balanced" else fight([m.routed(base, mode)], [enemy()])
            worst_time = max(worst_time, balanced["mean"] / r["mean"])
            if mode != "Balanced":
                worst_score = max(worst_score, job(r) / job(balanced))
            rows.append([role, f"{crew:.0%}", label, mode, cell(r), f"{job(r) / job(balanced):.0%}",
                         f"{separate_label}: {sep['mean']:.0f}s ({r['mean'] / sep['mean']:.2f})",
                         "yes" if r["mean"] >= balanced["mean"] - 0.5 else "NO"])
table(["Ship", "Crew", "Enemy", "Routing", "Result", "Job score vs Balanced", "Separate ships (kill time ratio)",
       "Kill no faster than Balanced"], rows)
band("L", "no power routing mode kills faster than Balanced, 0.5 s noise (build A)", f"{worst_time:.2f}", all(r[-1] == "yes" for r in rows))
out.append(f"Weapons: weapons use {-m.POWER_ROUTING['Weapons']['cap']}% less capacitor, shield regen and speed -10%. Shields: shield regen "
           f"+{m.POWER_ROUTING['Shields']['regen']}%, weapon damage -5%, speed -10%. Engines: speed +{m.POWER_ROUTING['Engines']['speed']}%, "
           "weapon damage -5%, shield regen -10%. No mode kills faster than Balanced (worst Balanced / mode kill-time ratio "
           f"{worst_time:.2f}), so in every mode a full player crew keeps the standing sections G and I hold it to at Balanced "
           f"({CREW_BAND[0]:.2f}-{CREW_BAND[1]:.2f} of N separate ships against a Boss, within the 0.5 s noise; these fights run on {RUNS} seeds); the best mode's job score is "
           f"{worst_score:.0%} of Balanced (Shields gains in long fights and pays in kill time). Capacitor and speed, the other "
           "modes' gains, are not measured by these fights.\n")

# M. Named rank-50 modules (the top band, W9b)
import rewards  # noqa: E402

out.append("## M. Named rank-50 modules: a Fighter on named modules vs the top band (levels 45-52)\n")
rows, worst_spread, slowest_ratio, worst_gain, step_ratios = [], 0.0, 0.0, 0.0, []
pilot45 = m.legal_pilot("A", 45)
for L in (45, 50, 52):
    r40 = {role: fight([m.player_ship("Fighter", 40, m.FIT["Fighter"], pilot=pilot45, pilot_rank=45)], [m.npc_ship(role, L)])
           for role in m.NORMAL_ROLES}
    r45 = {role: fight([m.player_ship("Fighter", 45, m.FIT["Fighter"], pilot=pilot45)], [m.npc_ship(role, L)])
           for role in m.NORMAL_ROLES}
    named = {role: fight([m.player_ship("Fighter", 45, m.FIT["Fighter"], pilot=pilot45, named=True)], [m.npc_ship(role, L)])
             for role in m.NORMAL_ROLES}
    step = sum(r40[k]["mean"] for k in r40) / sum(r45[k]["mean"] for k in r45)
    step_ratios.append(step)
    means = [r["mean"] for r in named.values()]
    spread = max(means) / min(means)
    worst_spread = max(worst_spread, spread)
    if L <= 50:  # level 52 is tier 5.5, which has no ground time to compare (plan section 14, named modules)
        slowest_ratio = max(slowest_ratio, max(means) / m.GROUND_TTK[45])
    speedup = sum(r45[k]["mean"] for k in r45) / sum(named[k]["mean"] for k in named)
    worst_gain = max(worst_gain, speedup)
    rows.append([f"L{L}", m.GROUND_TTK[45]] + [f"{named[k]['mean']:.0f}s ({named[k]['left']:.0%}) vs {r45[k]['mean']:.0f}s"
                                               for k in m.NORMAL_ROLES]
                + [f"{max(means) / m.GROUND_TTK[45]:.0%}", f"{spread:.2f}x", f"{step:.2f}x", f"{speedup:.2f}x"])
table(["Enemy level", "Ground T5 s"] + [f"{k}: named vs rank 45" for k in m.NORMAL_ROLES]
      + ["Slowest vs ground T5", "Slowest / fastest", "Rank step (40 -> 45)", "Named speed-up"], rows)
elite_named = fight([m.player_ship("Fighter", 45, m.FIT["Fighter"], pilot=pilot45, named=True)], [m.npc_ship("Fighter", 50, "Elite")])
elite_r45 = fight([m.player_ship("Fighter", 45, m.FIT["Fighter"], pilot=pilot45)], [m.npc_ship("Fighter", 50, "Elite")])
cap = min(rewards.NAMED_GAIN_CAP, min(step_ratios))
out.append(f"Mean time to kill (hull + shield left), every fit on the same rank-45 pilot. The named fit is every module at its "
           f"named numbers: rank 45 plus {rewards.NAMED_STEP_SHARE:.0%} of the rank 40 -> 45 step, at least +1, Attack and "
           f"Accuracy included (weapons {rewards.named_value(90, 80)}). Rank step: a rank-45 fit's kill speed over a rank-40 fit "
           f"({min(step_ratios):.2f}x-{max(step_ratios):.2f}x). Targets: the named speed-up stays at or below the rank step, "
           f"capped at {rewards.NAMED_GAIN_CAP}x ({cap:.2f}x here; worst {worst_gain:.2f}x, "
           f"{band('M', 'named speed-up within the rank step and the cap (build A)', f'{worst_gain:.2f}x', worst_gain <= cap + 0.005)}), "
           f"and the top band keeps the fight-length bands (every role within the ground T5 time, slowest / fastest <= 1.5x): "
           f"worst spread {worst_spread:.2f}x ({band('M', 'top band slowest / fastest <= 1.5x (build A)', f'{worst_spread:.2f}x', worst_spread <= 1.5)}), "
           f"slowest against levels 45 and 50 {slowest_ratio:.0%} of the ground T5 time ({band('M', 'named fit within the ground T5 time against levels 45 and 50 (build A)', f'{slowest_ratio:.0%}', slowest_ratio <= 1.0)}; "
           f"level 52 is tier 5.5, with no ground time to compare). "
           f"Pilot: build A at rank 45 (400 SP). Level-50 Elite Fighter: named {cell(elite_named)}, rank 45 {cell(elite_r45)}.\n")

# N. Wild Space environments (W12c)
import wildspace  # noqa: E402

out.append("## N. Wild Space environments: a named-fit Fighter vs each level 52 Normal role, the environment on both ships\n")
env_base, env_rows = wildspace.environment_rows(RUNS)
worst_env = max(abs(d["worst"]) for d in env_rows.values())
table(["Environment", "Effects"] + m.NORMAL_ROLES + ["Mean change", "Not modeled"],
      [[wildspace.ENVIRONMENT_NAMES[e], wildspace.environment_text(e)] + [f"{d['deltas'][k]:+.1f}%" for k in m.NORMAL_ROLES]
       + [f"{d['mean']:+.1f}%", d["note"]] for e, d in env_rows.items()])
out.append(f"Change in mean time to kill against the same fight with no environment (baseline "
           f"{', '.join(f'{k} {v:.0f}s' for k, v in env_base.items())}). Every ship in a system takes its environment, so a "
           f"change helps and hurts both sides. Target: no environment moves a fight more than about +-{wildspace.FIGHT_BAND}% "
           f"(worst {worst_env:.1f}%, {band('N', 'no environment moves a fight more than about 10% (build A)', f'{worst_env:.1f}%', worst_env <= wildspace.FIGHT_BAND + 0.5)}). Speed, ability damage "
           "and capacitor use do not change an auto-fire fight here: the Black Hole's speed matters for kiting and escape, the "
           "Red Giant's ability damage only for pilots who use abilities (on top of its damage taken: about 5% faster kills for "
           "an Ace or Ordnance pilot), and a laser fit's capacitor does not run dry in these fights. Every environment moves "
           "this fight by about 7-9%, so each system feels different in an ordinary fight.\n")

# O. Incursions and Rift Runs (W15b)
import events  # noqa: E402
import npc_catalog  # noqa: E402


def event_ship(hull, level):
    role, difficulty, size = npc_catalog.HULLS[hull]
    return m.npc_ship(role, level, difficulty, size=None if difficulty == "Normal" else size)


def event_fight(ships, hulls, level, pilot_rank=None, named=False):
    rank = pilot_rank or level
    p = m.player_ship("Fighter", rank, m.FIT["Fighter"], named=named)
    return fight([dict(p, count=ships)], [event_ship(h, level) for h in hulls])


out.append("## O. Incursions and Rift Runs: matched Fighters (3 Laser Cannons) against each composition, all of it at once\n")
rows, incursion_worst = [], {}
for L in TIERS:
    t = TIERS.index(L) + 1
    wave2 = event_fight(2, events.wave_hulls(t), L)
    wave3 = event_fight(3, events.wave_hulls(t), L)
    block2 = event_fight(2, events.BLOCKADE_HULLS, L)
    block3 = event_fight(3, events.BLOCKADE_HULLS, L)
    command5 = event_fight(5, ["capital"] + events.COMMAND_ESCORTS, L)
    command6 = event_fight(6, ["capital"] + events.COMMAND_ESCORTS, L)
    best_wave = wave2 if wave2["win"] >= 0.95 else wave3
    incursion_worst[t] = (best_wave["win"], max(block2["win"], block3["win"]), command6["win"])
    rows.append([f"T{t}", "+".join(events.wave_hulls(t)), cell(wave2), cell(wave3), cell(block2), cell(block3), cell(command5), cell(command6)])
table(["Tier", "Wave", "Wave, 2 ships", "Wave, 3 ships", "Blockade, 2 ships", "Blockade, 3 ships", "Command, 5 ships", "Command, 6 ships"], rows)
out.append("Incursions are group content: a wave (the W12a combat site squad) for 2 matched pilots (3 at T5, where it adds a gunship), "
           f"a blockade ({' + '.join(events.BLOCKADE_HULLS)}) for 2-3, a command group (the tier's capital + "
           f"{' + '.join(events.COMMAND_ESCORTS)}) for about 6. In the game ships engage as they notice a pilot, so these "
           "all-at-once fights are the hard case. Tier 6 (Korriban's region) is above the simulator's ranks and not modeled.\n")

rows, solo_worst, group_worst = [], 1.0, 1.0
for tenths, resref, _ in events.KEYS:
    level, rank, named = (wildspace.RIFT_RAIDER_LEVEL, 45, True) if tenths == 55 else (TIERS[tenths // 10 - 1], None, False)
    solo_time, cells = 0.0, []
    for room in range(len(events.ROOMS)):
        for ships in (1, 2, 3):
            for wave in events.room_waves(tenths, room, ships):
                r = event_fight(ships, wave, level, rank, named)
                if ships == 1:
                    solo_time += r["mean"]
                    solo_worst = min(solo_worst, r["win"])
                    cells.append(f"{'+'.join(wave)}: {cell(r)}")
                else:
                    group_worst = min(group_worst, r["win"])
    rows.append([f"{events.key_label(tenths)} ({resref})", "; ".join(cells), f"{solo_time / 60:.1f} min"])
table(["Key", "Solo waves (mean time, win, hull + shield left)", "Solo fight time"], rows)
out.append(f"Each wave of each chamber, solo and with the 2- and 3-ship extras. Worst solo win {solo_worst:.0%}, worst party win "
           f"{group_worst:.0%}. Target: a matched solo pilot (build A) wins every wave (at least 90%: "
           f"{band('O', 'a matched solo pilot wins every Rift Run wave >= 90% (build A)', f'{solo_worst:.0%}', solo_worst >= 0.9)}) "
           f"and a party at least as often ({band('O', 'a party wins every Rift Run wave >= 90% (build A)', f'{group_worst:.0%}', group_worst >= 0.9)}). The solo fight "
           f"time sits inside the {events.TIMER_SECONDS // 60}-minute timer with room for the waves' delays, shield regeneration "
           "between waves and the chamber pulls. Tier 5.5: a named-fit rank 45 Fighter against the level 52 Rift Raiders.\n")

# P. Player E-War modules (W11k)
out.append("## P. Player E-War modules (W11k): the Fighter's Targeting Computer swapped for a Jammer or a Target Painter\n")


def ewar_target(n, accuracy=0, paint=0):
    # The Jammer takes flat Accuracy from the target; the paint adds to its damage taken (applied after resistance, as
    # Space.RollWeaponShot does). Both modeled as always on: the upper bound.
    n = json.loads(json.dumps(n))
    n["accuracy"] += accuracy
    n["damageTakenPercent"] = n.get("damageTakenPercent", 0) + paint
    return n


def ewar_job(r):
    return (1 / r["mean"]) * (0.5 + r["left"]) * r["win"]


import catalog  # noqa: E402  (the module line: the Target Painter starts at catalog.FIRST_RANK)
PAINTER_FIRST_RANK = catalog.FIRST_RANK["TargetPainter"]


def painter_paint(r):
    """The Target Painter's paint at a module rank, or None below the line's first rank (no item to fit)."""
    return 5 + r // 9 if r >= PAINTER_FIRST_RANK else None


rows, ewar_slowest, ewar_low, ewar_high, party_high = [], 0.0, 9.9, 0.0, 0.0
no_tc = {k: v for k, v in m.FIT["Fighter"].items() if k != "Targeting Computer"}
for L in TIERS:
    r = min(45, L // 5 * 5)  # the tier's module rank (section K's step; "step" is rebound by section M)
    jam, paint = -(4 + round(0.4 * r)), painter_paint(r)
    standard = m.player_ship("Fighter", L, m.FIT["Fighter"])
    swapped = m.player_ship("Fighter", L, no_tc)
    cells = []
    for role in m.NORMAL_ROLES:
        npc = m.npc_ship(role, L)
        base = fight([standard], [npc])
        with_jam = fight([swapped], [ewar_target(npc, accuracy=jam)])
        with_paint = fight([swapped], [ewar_target(npc, paint=paint)]) if paint is not None else None
        for res in (with_jam, with_paint):
            if res is None:
                continue
            ewar_slowest = max(ewar_slowest, res["mean"] / m.GROUND_TTK[L])
            ratio = ewar_job(res) / ewar_job(base)
            ewar_low, ewar_high = min(ewar_low, ratio), max(ewar_high, ratio)
        paint_cell = (f"paint {with_paint['mean']:.0f}s ({ewar_job(with_paint) / ewar_job(base):.0%})" if with_paint
                      else f"no painter below rank {PAINTER_FIRST_RANK}")
        cells.append(f"{role}: {base['mean']:.0f}s / jam {with_jam['mean']:.0f}s ({ewar_job(with_jam) / ewar_job(base):.0%}) / "
                     + paint_cell)
    # A party: three matched Fighters against a Boss, one of them swapping its Targeting Computer. The jam and the paint
    # help the whole party (the stronger one counts, so a second painter adds nothing).
    boss = m.npc_ship("Fighter", L, "Boss")
    party = fight([dict(standard, count=3)], [boss])
    party_cells = []
    for label, kw in (("jam", dict(accuracy=jam)), ("paint", dict(paint=paint))):
        if kw.get("paint", 0) is None:
            continue
        res = fight([dict(standard, count=2), swapped], [ewar_target(boss, **kw)])
        party_high = max(party_high, ewar_job(res) / ewar_job(party))
        party_cells.append(f"{label} {res['mean']:.0f}s ({ewar_job(res) / ewar_job(party):.0%})")
    rows.append([f"T{TIERS.index(L) + 1} (R{L})", m.GROUND_TTK[L], f"{jam} / " + (f"+{paint}%" if paint is not None else "-"),
                 "; ".join(cells),
                 f"{party['mean']:.0f}s / " + " / ".join(party_cells)])
table(["Tier", "Ground s", "Jam / paint at the tier's rank", "Targeting Computer fit / Jammer fit (job vs TC) / Target Painter fit (job vs TC)",
       "3 Fighters vs a Boss: all TC / one Jammer / one Painter (job vs all TC)"], rows)
out.append(f"A matched Fighter keeps its Targeting Computer, or swaps it for a Jammer (target Accuracy -4 - 0.4 x rank) or a Target "
           f"Painter (target damage taken +5% + rank / 9, from rank {PAINTER_FIRST_RANK}: tier 1 has no painter, since the "
           f"round-up made any paint +1 damage on its small hits), against every Normal role. Job score = kill speed x (0.5 + hull and "
           f"shield left) x win rate, against the Targeting Computer fit. Bands: every fight stays within the ground time "
           f"(slowest {ewar_slowest:.0%}: {band('P', 'E-War swap fits within the ground time (build A)', f'{ewar_slowest:.0%}', ewar_slowest <= 1.0)}); "
           f"solo, no swap beats the Targeting Computer by more than 10% (the Advanced-ship band; range {ewar_low:.0%}-{ewar_high:.0%}: "
           f"{band('P', 'no E-War swap beats the Targeting Computer by more than 10% solo (build A)', f'{ewar_high:.0%}', ewar_high <= 1.1)}), so a Mid slot's E-War module is a support pick, not an upgrade. In a "
           f"party the one module helps every ship: up to {party_high:.0%} of the all-Targeting-Computer party's job (no band; "
           "the stronger jam or paint counts, so a second one adds nothing). Budget: the jam matches the Targeting Computer's Accuracy step "
           "(-22 against +20 at rank 45) and the paint the Damage Amplifier's (+10%, every type). The Ion Web, Interdictor and "
           "Afterburner change speed and escape only; the simulator has no movement, so they are not fights.\n")

# Q. Seat-skill rank bonuses (W11n): Engineering and Espionage at rank 50
out.append("## Q. Seat-skill rank bonuses (W11n): Engineering and Espionage at rank 50\n")
SK = m.SEAT_SKILL
eng_support, eng_routing, esp_ewar = (m.seat_skill_percent(50, SK[k]) for k in ("support", "routing", "ewar"))


def engineered(ship, mode="Balanced", rank=50):
    """A player ship whose repairs come from an Engineering rank, routed with that rank's stronger gain."""
    q = m.routed(ship, mode, m.seat_skill_percent(rank, SK["routing"]))
    bonus = m.seat_skill_percent(rank, SK["support"])
    q["repairers"] = [dict(r, amountPerCycle=m.scale_percent(r["amountPerCycle"], bonus)) for r in ship["repairers"]]
    return q


# Q1. The Engineer at Engineering 50: routing gain +25% and repairs +10%, crewed ships against Balanced with no rank and
# against the same number of separate ships (section L's fights).
rows, q_fastest, q_score = [], 0.0, 0.0
for role, enemy, separate, separate_enemy, label, separate_label in cases:
    sep = fight(separate, [separate_enemy])
    for crew in (1.0, m.CREW_CAP):
        base = m.player_ship(role, 45, m.FIT[role], crew=crew, players=m.crew_seats(role))
        plain = fight([m.routed(base, "Balanced")], [enemy()])
        for mode in m.POWER_ROUTING:
            r = fight([engineered(base, mode)], [enemy()])
            q_fastest = max(q_fastest, plain["mean"] / r["mean"])
            q_score = max(q_score, job(r) / job(plain))
            rows.append([role, f"{crew:.0%}", label, mode, cell(r), f"{job(r) / job(plain):.0%}",
                         f"{separate_label}: {sep['mean']:.0f}s", "yes" if r["mean"] >= plain["mean"] - 0.5 else "NO"])
table(["Ship", "Crew", "Enemy", "Routing (Engineering 50)", "Result", "Job score vs Balanced, no rank", "Separate ships",
       "Kill no faster than Balanced, no rank"], rows)
w, s_, e_ = (m.routing_gain(mode, eng_routing) for mode in ("Weapons", "Shields", "Engines"))
out.append(f"Engineering 50 makes the routing's gain {eng_routing}% larger (Weapons: weapons use {-w['cap']}% less capacitor; "
           f"Shields: shield regen +{s_['regen']}%; Engines: speed +{e_['speed']}%), its penalties unchanged, and repairs "
           f"{eng_support}% larger. No crewed fight kills faster than Balanced with no rank, so section L's standing against "
           f"the separate ships holds (fastest Balanced / Engineering kill-time ratio {q_fastest:.2f}: {band('Q', 'Engineering 50 crewed fights kill no faster than Balanced (build A)', f'{q_fastest:.2f}', q_fastest <= 1.01)}); the best "
           f"job score is {q_score:.0%} of Balanced with no rank (repairs and regen add staying power, never kill speed).\n")

# Q2. A solo pilot with Engineering 50: the Gunship's Helm Shield Repairer repairs 10% more.
rows, solo_high, solo_slowest = [], 0.0, 0.0
for L in TIERS:
    g = m.player_ship("Gunship", best_rank("Medium", L), m.FIT["Gunship"])
    cells = []
    for role in m.NORMAL_ROLES:
        npc = m.npc_ship(role, L)
        a, b = fight([g], [npc]), fight([engineered(g)], [npc])
        solo_high = max(solo_high, job(b) / job(a))
        solo_slowest = max(solo_slowest, b["mean"] / m.GROUND_TTK[L])
        cells.append(f"{role}: {a['mean']:.0f}s / {b['mean']:.0f}s ({job(b) / job(a):.0%})")
    rows.append([f"T{TIERS.index(L) + 1} (R{L})", "; ".join(cells)])
table(["Tier", "Gunship vs each Normal role: no rank / Engineering 50 (job vs no rank)"], rows)
out.append(f"A solo Gunship's Helm Shield Repairer at Engineering 50 gives at most {solo_high:.0%} of the job of the same pilot with "
           f"no Engineering (the Advanced-ship band is 110%: {band('Q', 'solo Gunship at Engineering 50 <= 110% job (build A)', f'{solo_high:.0%}', solo_high <= 1.1)}).\n")

# Q3. Espionage 50: jams and paints 10% stronger (section P's fits).
rows, esp_low, esp_high, esp_party = [], 9.9, 0.0, 0.0
for L in TIERS:
    r = min(45, L // 5 * 5)
    jam, paint = -(4 + round(0.4 * r)), painter_paint(r)
    jam_e = m.scale_percent(jam, esp_ewar)
    paint_e = m.scale_percent(paint, esp_ewar) if paint is not None else None
    standard = m.player_ship("Fighter", L, m.FIT["Fighter"])
    swapped = m.player_ship("Fighter", L, no_tc)
    cells = []
    for role in m.NORMAL_ROLES:
        npc = m.npc_ship(role, L)
        base = fight([standard], [npc])
        with_jam = fight([swapped], [ewar_target(npc, accuracy=jam_e)])
        with_paint = fight([swapped], [ewar_target(npc, paint=paint_e)]) if paint_e is not None else None
        for res in (with_jam, with_paint):
            if res is None:
                continue
            ratio = ewar_job(res) / ewar_job(base)
            esp_low, esp_high = min(esp_low, ratio), max(esp_high, ratio)
        cells.append(f"{role}: jam {ewar_job(with_jam) / ewar_job(base):.0%} / "
                     + (f"paint {ewar_job(with_paint) / ewar_job(base):.0%}" if with_paint else "no painter"))
    boss = m.npc_ship("Fighter", L, "Boss")
    party = fight([dict(standard, count=3)], [boss])
    party_cells = []
    for lbl, kw in (("jam", dict(accuracy=jam_e)), ("paint", dict(paint=paint_e))):
        if kw.get("paint", 0) is None:
            continue
        res = fight([dict(standard, count=2), swapped], [ewar_target(boss, **kw)])
        esp_party = max(esp_party, ewar_job(res) / ewar_job(party))
        party_cells.append(f"{lbl} {ewar_job(res) / ewar_job(party):.0%}")
    rows.append([f"T{TIERS.index(L) + 1} (R{L})", f"{jam_e} / " + (f"+{paint_e}%" if paint_e is not None else "-"), "; ".join(cells),
                 " / ".join(party_cells)])
table(["Tier", "Jam / paint at Espionage 50", "Jammer fit / Target Painter fit (job vs Targeting Computer)",
       "3 Fighters vs a Boss, one Jammer / one Painter (job vs all TC)"], rows)
out.append(f"Espionage 50 makes a Jammer's Accuracy penalty and a Target Painter's damage taken {esp_ewar}% stronger. Solo, no swap "
           f"beats the Targeting Computer by more than 10% (range {esp_low:.0%}-{esp_high:.0%}: "
           f"{band('Q', 'Espionage 50 swap within 110% of the Targeting Computer solo (build A)', f'{esp_high:.0%}', esp_high <= 1.1)}); in a party one module gives up to {esp_party:.0%} of the all-Targeting-"
           "Computer party's job.\n")

# Q4. A fully crewed Cruiser at the cap with a Target Painter at the Sensors seat (in place of its Shield Repairer) against
# 5 Fighters, one of them swapping its Targeting Computer for a Target Painter, both routed Balanced: first with no seat
# skills, then with Engineering 50 at the Engineer seat and Espionage 50 at the Sensors seat (and on the painting Fighter).
paint45 = 5 + 45 // 9
cr_fit = {k: v for k, v in m.FIT["Cruiser"].items() if k != "Shield Repairer"}
cr_cap_ship = m.player_ship("Cruiser", 45, cr_fit, crew=m.CREW_CAP, players=m.crew_seats("Cruiser"))
fi45 = m.player_ship("Fighter", 45, m.FIT["Fighter"])
fi45_p = m.player_ship("Fighter", 45, no_tc)
q4_rows, q4_ratio = [], {}
for label, rank in (("no seat skills", 0), ("Engineering 50 and Espionage 50", 50)):
    paint = m.scale_percent(paint45, m.seat_skill_percent(rank, SK["ewar"]))
    cr_q = engineered(cr_cap_ship, "Balanced", rank)
    crewed = fight([cr_q], [ewar_target(m.npc_ship("Gunship", 45, "Boss", size="Capital", hp_scale=1.0),
                                        paint=m.round_half_away(paint * m.CREW_CAP))])
    separate5 = fight([dict(fi45, count=4), fi45_p], [ewar_target(m.npc_ship("Gunship", 45, "Boss", size="Capital"), paint=paint)])
    q4_ratio[rank] = crewed["mean"] / separate5["mean"]
    q4_rows.append([label, cell(crewed), cell(separate5), f"{q4_ratio[rank]:.2f}"])
table(["Seat skills", "Cruiser at the 105% cap with a Target Painter", "5 Fighters, one with a Target Painter",
       "Cruiser / Fighters kill time"], q4_rows)
q4_met = q4_ratio[50] >= q4_ratio[0] - 0.02
out.append(f"Rank 50 seat skills move the crewed Cruiser's kill time against the 5 separate Fighters from {q4_ratio[0]:.2f} to "
           f"{q4_ratio[50]:.2f} of theirs ({band('Q', 'rank 50 seat skills add no crewed Cruiser gain beyond noise (build A)', f'{q4_ratio[0]:.2f} -> {q4_ratio[50]:.2f}', q4_met)}): both sides bring the same painter, "
           "Engineering adds staying power only, and the full player crew stays where section G holds it against N separate ships. The seat "
           "skills sit outside the crew cap (they are the crew member's own, as perks are) and add no weapon damage.\n")

# R. Piloting styles (plan section 6, Appendix A): each style's main damage abilities on a matched Fighter

out.append("## R. Piloting styles: the main damage abilities, with their real capacitor costs and cooldowns, on a matched Fighter\n")
rows = []
for L in TIERS:
    t = TIERS.index(L) + 1
    for style, build, fit in (("Ace", "A", "Fighter"), ("Ordnance", "B", "Fighter-missile"), ("Bulwark", "A", "Fighter"),
                              ("Command", "A", "Fighter")):
        plain = m.player_ship("Fighter", L, m.FIT[fit], build=build)
        styled = styles.apply(style, plain, L)
        cells = []
        for role in m.NORMAL_ROLES:
            npc = m.npc_ship(role, L)
            a, b = fight([plain], [npc]), fight([styled], [styles.debuff(style, npc, L)])
            cells.append(f"{role}: {a['mean']:.0f}s -> {b['mean']:.0f}s")
        ea = fight([plain], [m.npc_ship("Fighter", L, "Elite")])
        eb = fight([styled], [styles.debuff(style, m.npc_ship("Fighter", L, "Elite"), L)])
        rows.append([f"T{t} (R{L})", style, build, styles.describe(style, L), "; ".join(cells), f"{cell(ea)} -> {cell(eb)}"])
table(["Tier", "Style", "Build", "Modeled at this rank", "Normal roles: no style -> style (mean kill time)",
       "Elite Fighter: no style -> style"], rows)
out.append("Each style at the tier's Piloting rank, with every row it has by then (Appendix A unlock ranks); abilities fire "
           "whenever they are off cooldown and the ship's capacitor pays (it also feeds the weapons; the pilot's MGT adds to "
           "it), in the listed order. Modeled: "
           "Ace's Disabling Shot (its Attack penalty on the target as always on: 30 s on an 18 s cooldown), Double Shot (two "
           "shots), Point Blank Burst (on the target only) and Sustained Fire (each weapon's own stacks, shared as "
           "SpaceRepeatedHits.GetShare does); Ordnance's Volley with its Burn (2-3 + MGT modifier x 2 every 6 s) and "
           "Shrapnel Warheads fragmentation (3 / 5 / 7 every 3 s), Flare Missile with its 15 s Blind (half the target's "
           "landed shots miss), Concussion Barrage (on the target only, with fragmentation), Proximity Warheads (15% of "
           "launcher cycle hits add 8 damage) and Saturation Fire (the second area launcher hit within 30 s leaves the "
           "target Exposed, -15% Defense, for 30 s); Bulwark's Bulwark trait (+Defense %); Command's Focus Fire (+damage "
           "dealt, 30 s on a 36 s cooldown, 45 s at rank III, 4 s longer with Command Presence from rank 35, so averaged over its "
           "uptime, its capacitor cost taken off the regen). Not modeled, so style output there is unvalidated: area hits on "
           "other ships, Cluster Warheads, Dazed, Point Blank Burst's Evasion, Double Shot's crit capacitor refund, High Noon, "
           "the stances, "
           "Evasive Reload, Mobile Footwork, Bombardier's Rhythm, Defiance and Shield Ram riders, Critical Ward, "
           "Unbreakable, Invincible, goads and threat, Focus Fire III's Accuracy, Emergency Repair, Mark Target, Break Formation, Formation and the "
           "capstones.\n")

# R2. Ace against the other styles at T5 on the three Small combat hulls (the review's Sustained Fire band)
out.append("### R2. Style kill speed at T5 on the Small combat hulls (mean Normal kill time over the eight roles)\n")
rows, ace_worst, ace_slower = [], 0.0, []
for hull in ("Fighter", "Interceptor", "Bomber"):
    times = {}
    for style, build in (("Ace", "A"), ("Ordnance", "B"), ("Bulwark", "A"), ("Command", "A")):
        ship = styles.apply(style, m.player_ship(hull, 45, build_fit(build, m.FIT[hull]), build=build), 45)
        times[style] = sum(fight([ship], [styles.debuff(style, m.npc_ship(role, 45), 45)])["mean"] for role in m.NORMAL_ROLES) / len(m.NORMAL_ROLES)
    others = {k: v for k, v in times.items() if k != "Ace"}
    nearest = min(others, key=others.get)
    gap = abs(times["Ace"] / others[nearest] - 1)
    ace_worst = max(ace_worst, gap)
    if times["Ace"] > max(others.values()):
        ace_slower.append(hull)
    rows.append([hull] + [f"{times[k]:.1f}s" for k in ("Ace", "Ordnance", "Bulwark", "Command")]
                + [f"{nearest} {times['Ace'] / others[nearest] - 1:+.0%}"])
table(["Hull", "Ace (A)", "Ordnance (B)", "Bulwark (A)", "Command (A)", "Ace against the fastest other style"], rows)
out.append(f"Sustained Fire stacks belong to each weapon, and a ship firing three or more energy weapons gives each its "
           f"stacks' DMG x 2 / that number (SpaceRepeatedHits.GetShare). Band (review decision): Ace within 15% of the "
           f"fastest other style on each hull (worst {ace_worst:.0%}: "
           f"{band('R', 'Ace within 15% of the fastest other style at T5 (Fighter, Interceptor, Bomber)', f'{ace_worst:.0%}', ace_worst <= 0.15)}) "
           f"and never the slowest style ({band('R', 'Ace is not the slowest style at T5', ', '.join(ace_slower) or 'none slower', not ace_slower)}).\n")

# R3. Capacitor under a style rotation: Piloting abilities and weapons share the ship's capacitor (plan section 5).
out.append("### R3. Capacitor on a style rotation: weapon cycles idled for capacitor on a T5 named Fighter\n")
rows, starved_worst, starved_where = [], 0.0, "none"
for style, build, fit in (("Ace", "A", "Fighter"), ("Ordnance", "B", "Fighter-missile"), ("Bulwark", "A", "Fighter"),
                          ("Command", "A", "Fighter")):
    ship = styles.apply(style, m.player_ship("Fighter", 45, m.FIT[fit], build=build, named=True), 45)
    cells = []
    for role, difficulty in [(r, "Normal") for r in m.NORMAL_ROLES] + [("Fighter", "Elite")]:
        result = fight([ship], [styles.debuff(style, m.npc_ship(role, 45, difficulty), 45)])
        cells.append(result["starved"])
        if result["starved"] > starved_worst:
            starved_worst, starved_where = result["starved"], f"{style} vs {difficulty} {role}"
    rows.append([style, build, ship["maxCapacitor"], f"{ship['capacitorRegenPerSecond']:.2f}", f"{max(cells[:-1]):.1%}",
                 f"{cells[-1]:.1%}"])
table(["Style", "Build", "Max capacitor", "Regen per s", "Worst Normal role", "Elite Fighter"], rows)
starved_text = f"{starved_worst:.1%} ({starved_where})"
out.append(f"Median share of the weapon cycles skipped because the capacitor could not pay, with every modeled ability fired "
           f"on cooldown (section R) and the named rank-50 fit. Band (2026-12-11 capacitor review): at most 5% "
           f"({band('R', 'a T5 named Fighter on its style rotation idles at most 5% of its weapon cycles for capacitor', starved_text, starved_worst <= 0.05)}).\n")

# S. The astromech socket: a pilot and an astromech in one Small or Medium combat hull against two of that hull
# (Readmes/AstromechPlayableSpeciesPlan.md, Ship role). The socket adds no slot and no weapon: the astromech routes power
# and works the hull's repair modules on its own Engineering, here rank 50 at the crew cap, the most it can ever add.
out.append("## S. Astromech socket: pilot plus astromech vs two separate ships\n")
SOCKET_ROLES = ("Fighter", "Interceptor", "Bomber", "Gunship")


def socketed(ship, mode):
    """The hull with an astromech in its socket: Engineering 50 routing and repairs, the repairs at the crew cap."""
    q = engineered(ship, mode)
    q["repairers"] = [dict(r, amountPerCycle=round_cap(r["amountPerCycle"])) for r in q["repairers"]]
    return q


def round_cap(amount):
    return max(1, int(amount * m.CREW_CAP + 0.5)) if amount else 0


def repair_fit(role):
    """The role's standard fit with its Shield Booster traded for a Shield Repairer, so every socket hull has a repair
    module for the astromech to work (the Gunship's standard fit already carries one)."""
    fit = dict(m.FIT[role])
    if "Shield Repairer" not in fit and "Shield Booster" in fit:
        fit = {("Shield Repairer" if k == "Shield Booster" else k): v for k, v in fit.items()}
    return fit


rows, socket_fastest, socket_job = [], 0.0, 0.0
for L in (15, 35, 45):
    for role in SOCKET_ROLES:
        rank = best_rank("Medium" if role == "Gunship" else "Small", L)
        for fit_label, fit in (("standard", m.FIT[role]), ("repairer", repair_fit(role))):
            if fit_label == "repairer" and fit == m.FIT[role]:
                continue
            ship = m.player_ship(role, rank, fit)
            for enemy, label in ((lambda: m.npc_ship("Fighter", L, "Elite"), "Elite"), (lambda: m.npc_ship("Fighter", L, "Boss"), "Boss (Large)")):
                two = fight([dict(ship, count=2)], [enemy()])
                best = None
                for mode in m.POWER_ROUTING:
                    r = fight([socketed(ship, mode)], [enemy()])
                    if best is None or job(r) > job(best[1]):
                        best = (mode, r)
                    if r["win"] > 0 and two["win"] > 0:
                        socket_fastest = max(socket_fastest, two["mean"] / r["mean"])
                mode, r = best
                ratio = job(r) / job(two) if job(two) > 0 else 0.0
                socket_job = max(socket_job, ratio)
                rows.append([f"R{L}", role, fit_label, label, f"{mode}: {cell(r)}", cell(two), f"{ratio:.0%}"])
table(["Rank", "Hull", "Fit", "Enemy", "Pilot + astromech (best routing)", "Two ships", "Job score vs two ships"], rows)
out.append(f"A pilot with an astromech in the socket never kills as fast as two of the same hull (fastest two-ship / socket "
           f"kill-time ratio {socket_fastest:.2f}: "
           f"{band('S', 'pilot + astromech kills no faster than two separate ships', f'{socket_fastest:.2f}', socket_fastest <= 1.0)}) "
           f"and its best routing does at most {socket_job:.0%} of the two ships' job "
           f"({band('S', 'pilot + astromech job score <= two separate ships', f'{socket_job:.0%}', socket_job <= 1.0)}). The socket "
           "adds staying power and capacitor, never a weapon, and it is no crew station, so it adds no crew bonus: the second "
           "player is always worth more in a second ship; what the socket buys is a seat for a player who would rather crew than fly.\n")

Path(m.HERE / "checks.md").write_text("\n".join(out))
print("\n".join(out))

failed = [b for b in bands if not b[3]]
print(f"\n## Summary: {len(bands) - len(failed)} of {len(bands)} bands met\n")
for section, text, result, met in bands:
    print(f"- {section}: {text}: {result} ({'met' if met else 'NOT MET'})")
summary = ["", f"## Summary: {len(bands) - len(failed)} of {len(bands)} bands met", ""] + \
          [f"- {section}: {text}: {result} ({'met' if met else 'NOT MET'})" for section, text, result, met in bands]
Path(m.HERE / "checks.md").write_text("\n".join(out + summary))
sys.exit(1 if failed else 0)
