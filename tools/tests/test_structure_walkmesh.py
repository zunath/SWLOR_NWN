"""Collision for building, wall, gate, column and tower placeables that shipped without a walkmesh.

Run with: python -m unittest discover -s tools/tests -p test_structure_walkmesh.py
These inspect the shipped PWKs; walking into the structures in the client is still required.
"""
import json
import math
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[2]
HAKS = ROOT / "SWLOR_Haks"
NONWALK = 7
STREET_BOTTOM, STREET_TOP = -0.5, 1.1

# Every placeable structure an area places that had no blocking walkmesh, plus the reported unused ones.
WALKMESHES = [
    "sw_plc/c_base_family.pwk",
    "sw_plc/swc_anct_temple1.pwk",
    "sw_plc/swc_bank_nab02.pwk",
    "sw_plc/swc_bank_tat01.pwk",
    "sw_plc/swc_bank_tat02.pwk",
    "sw_plc/swc_base_bldg01.pwk",
    "sw_plc/swc_bldg_b_cor01.pwk",
    "sw_plc/swc_bldg_b_cor02.pwk",
    "sw_plc/swc_bldg_b_cor03.pwk",
    "sw_plc/swc_bldg_b_cor04.pwk",
    "sw_plc/swc_bldg_b_cor05.pwk",
    "sw_plc/swc_bldg_b_cor07.pwk",
    "sw_plc/swc_bldg_b_nab01.pwk",
    "sw_plc/swc_bldg_b_nab02.pwk",
    "sw_plc/swc_bldg_b_nab03.pwk",
    "sw_plc/swc_bldg_b_nab05.pwk",
    "sw_plc/swc_bldg_b_nab07.pwk",
    "sw_plc/swc_bldg_b_nab08.pwk",
    "sw_plc/swc_bldg_b_nab09.pwk",
    "sw_plc/swc_bldg_b_nab10.pwk",
    "sw_plc/swc_bldg_b_nab11.pwk",
    "sw_plc/swc_bldg_b_nab12.pwk",
    "sw_plc/swc_bldg_b_tat01.pwk",
    "sw_plc/swc_bldg_b_tat02.pwk",
    "sw_plc/swc_bldg_b_tat03.pwk",
    "sw_plc/swc_bldg_b_tat04.pwk",
    "sw_plc/swc_bldg_b_tat05.pwk",
    "sw_plc/swc_bldg_b_tat06.pwk",
    "sw_plc/swc_bldg_b_tat07.pwk",
    "sw_plc/swc_bldg_b_tat08.pwk",
    "sw_plc/swc_bldg_b_tat09.pwk",
    "sw_plc/swc_bldg_b_tat10.pwk",
    "sw_plc/swc_bldg_b_tat11.pwk",
    "sw_plc/swc_bldg_b_tat12.pwk",
    "sw_plc/swc_bldg_b_tat13.pwk",
    "sw_plc/swc_bldg_b_tat14.pwk",
    "sw_plc/swc_bldg_b_tat15.pwk",
    "sw_plc/swc_bldg_b_tat16.pwk",
    "sw_plc/swc_cant_nab01.pwk",
    "sw_plc/swc_cant_tat01.pwk",
    "sw_plc/swc_captl_tat02.pwk",
    "sw_plc/swc_col_dath01.pwk",
    "sw_plc/swc_col_exar01.pwk",
    "sw_plc/swc_col_exar02.pwk",
    "sw_plc/swc_corral_imp01.pwk",
    "sw_plc/swc_corral_imp03.pwk",
    "sw_plc/swc_dome_jedi01.pwk",
    "sw_plc/swc_gcmbat_cor01.pwk",
    "sw_plc/swc_gcmbat_nab01.pwk",
    "sw_plc/swc_gcmrce_cor01.pwk",
    "sw_plc/swc_gldhll_gen01.pwk",
    "sw_plc/swc_gldhll_tat01.pwk",
    "sw_plc/swc_gt_con01.pwk",
    "sw_plc/swc_gt_imp01.pwk",
    "sw_plc/swc_gt_rep01.pwk",
    "sw_plc/swc_gt_syn01.pwk",
    "sw_plc/swc_guniv_cor01.pwk",
    "sw_plc/swc_guniv_nab01.pwk",
    "sw_plc/swc_hasty_wall01.pwk",
    "sw_plc/swc_hasty_wall02.pwk",
    "sw_plc/swc_hasty_wall03.pwk",
    "sw_plc/swc_hospit_cor02.pwk",
    "sw_plc/swc_hospit_nab02.pwk",
    "sw_plc/swc_hospit_tat02.pwk",
    "sw_plc/swc_hotel_nab01.pwk",
    "sw_plc/swc_hse_dor_gen3.pwk",
    "sw_plc/swc_hse_dor_tat1.pwk",
    "sw_plc/swc_hse_lrg_nab1.pwk",
    "sw_plc/swc_hse_lrg_tat1.pwk",
    "sw_plc/swc_hse_med_nab1.pwk",
    "sw_plc/swc_hse_med_tat1.pwk",
    "sw_plc/swc_hse_sml_nab1.pwk",
    "sw_plc/swc_hse_sml_nab2.pwk",
    "sw_plc/swc_hse_sml_tat1.pwk",
    "sw_plc/swc_hut_dath01.pwk",
    "sw_plc/swc_jeditmp2.pwk",
    "sw_plc/swc_templ_exar01.pwk",
    "sw_plc/swc_tent_dath01.pwk",
    "sw_plc/swc_tusken_hut.pwk",
    "sw_plc/swc_wall_dant01.pwk",
    "sw_plc/swc_wall_dath01.pwk",
    "sw_plc/swc_wall_dwgate1.pwk",
    "sw_plc/swc_wall_hide01.pwk",
    "sw_plc/swc_wall_jedi01.pwk",
    "sw_plc/swc_wall_jedi02.pwk",
    "sw_plc/swc_wall_jedi03.pwk",
    "sw_plc/swc_wall_nab_01.pwk",
    "sw_plc/swc_wall_nab_02.pwk",
    "sw_plc/swc_wall_nab_06.pwk",
    "sw_plc/swc_wall_nab_07.pwk",
    "sw_plc/swc_wall_nab_10.pwk",
    "sw_plc/swc_wall_nab_13.pwk",
    "sw_plc/swc_wall_nab_14.pwk",
    "sw_plc/swc_wall_nab_15.pwk",
    "sw_plc/swc_wall_nab_16.pwk",
    "sw_plc/swc_wall_nab_17.pwk",
    "sw_plc/swc_wall_nab_cl1.pwk",
    "sw_plc/swc_wall_nab_cl2.pwk",
    "sw_plc/swc_wall_nab_cl3.pwk",
    "sw_plc/swc_wall_nab_cl4.pwk",
    "sw_plc/swc_wall_nab_gt1.pwk",
    "sw_plc/swc_wall_nab_gt2.pwk",
    "sw_plc/swc_wall_nab_gt3.pwk",
    "sw_plc/swc_wall_nab_gt4.pwk",
    "sw_plc/swc_wall_tat_01.pwk",
    "sw_plc/swc_wall_tat_02.pwk",
    "sw_plc/swc_wall_tat_03.pwk",
    "sw_plc/swc_wall_tat_04.pwk",
    "sw_plc/swc_wall_tat_05.pwk",
    "sw_plc/swc_wall_tat_06.pwk",
    "sw_plc/swc_wall_tat_08.pwk",
    "sw_plc/swc_wall_tat_cl1.pwk",
    "sw_plc/swc_wall_tat_cl2.pwk",
    "sw_plc/swc_wall_tat_cl3.pwk",
    "sw_plc/swc_wall_tat_gt1.pwk",
    "sw_plc/swc_wall_tat_gt2.pwk",
    "sw_plc/swc_wall_tat_gt3.pwk",
    "sw_plc/swc_wall_tat_gt4.pwk",
    "sw_plc/swc_wall_tat_gt5.pwk",
    "sw_plc/swc_wall_tat_gt6.pwk",
    "sw_plc/swc_wall_zombie.pwk",
    "sw_plc/swc_wa_med_imp01.pwk",
    "sw_plc/swc_wa_med_imp16.pwk",
    "sw_plc/swc_wa_wk_imp01.pwk",
    "sw_plc/swc_wa_wk_imp16.pwk",
    "sw_plc_mdrn/pkt_tat02.pwk",
    "sw_plc_mdrn/pkt_tat03.pwk",
    "sw_plc_swtor/ASWTOR_034.pwk",
    "sw_plc_swtor/daf_sw202.pwk",
]

# Gate openings (model local XY) that must stay open, crossing the gate at walking height.
GATE_OPENINGS = {
    "swc_wall_tat_gt1": ((-3.9, -0.05), (3.3, -0.05)),
    "swc_wall_tat_gt2": ((-3.6, -0.05), (3.6, -0.05)),
    "swc_wall_tat_gt3": ((-3.9, 0.0), (3.3, 0.0)),
    "swc_wall_tat_gt4": ((-3.9, 0.0), (3.3, 0.0)),
    "swc_wall_tat_gt5": ((-3.9, 0.0), (3.3, 0.0)),
    "swc_wall_tat_gt6": ((-3.6, -0.05), (3.6, -0.05)),
    "swc_wall_nab_gt1": ((-0.05, -3.9), (-0.05, 3.9)),
    "swc_wall_nab_gt2": ((0.0, -3.9), (0.0, 3.9)),
    "swc_wall_nab_gt3": ((0.0, -3.6), (0.0, 3.6)),
    "swc_wall_nab_gt4": ((-0.05, -4.95), (-0.05, 3.6)),
    "swc_wall_dwgate1": ((-0.15, -4.35), (-0.15, 4.35)),
}
# Modelled interiors players enter through a doorway or gate: chairs in the Naboo rotunda, corrals, the witch hut.
OPEN_INTERIORS = ("swc_bldg_b_nab12", "swc_corral_imp01", "swc_corral_imp03", "swc_hut_dath01")
# Hollow single-sided shells: their seam or side opening must not let anyone inside.
SEALED_SHELLS = ("swc_hse_med_tat1", "swc_hse_sml_tat1", "swc_hse_lrg_tat1", "swc_hospit_tat02",
                 "swc_hospit_cor02", "swc_hospit_nab02")


def read_mesh(path):
    """Vertices, faces (a, b, c, material) and use-node names of an ASCII placeable walkmesh."""
    lines = [line.split() for line in path.read_text(encoding="latin-1").splitlines()]
    vi = next(i for i, line in enumerate(lines) if line[:1] == ["verts"])
    fi = next(i for i, line in enumerate(lines) if line[:1] == ["faces"])
    vertices = [tuple(map(float, line[:3])) for line in lines[vi + 1:vi + 1 + int(lines[vi][1])]]
    faces = [tuple(int(v) for v in (line[0], line[1], line[2], line[7])) for line in lines[fi + 1:fi + 1 + int(lines[fi][1])]]
    uses = [line[2] for line in lines if line[:2] == ["node", "dummy"] and "pwk_use" in line[2].lower()]
    return vertices, faces, uses


def subtract(a, b):
    return tuple(x - y for x, y in zip(a, b))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def crossings(vertices, faces, start, end):
    """Triangles a finite segment passes through (Moller-Trumbore)."""
    direction = subtract(end, start)
    hits = 0
    for a, b, c, _ in faces:
        v0, v1, v2 = vertices[a], vertices[b], vertices[c]
        e1, e2 = subtract(v1, v0), subtract(v2, v0)
        p = cross(direction, e2)
        det = dot(e1, p)
        if abs(det) < 1e-12:
            continue
        t_vec = subtract(start, v0)
        u = dot(t_vec, p) / det
        if u < 0 or u > 1:
            continue
        q = cross(t_vec, e1)
        v = dot(direction, q) / det
        if v < 0 or u + v > 1:
            continue
        t = dot(e2, q) / det
        if 0 <= t <= 1:
            hits += 1
    return hits


def mesh(name):
    path = next(HAKS / p for p in WALKMESHES if Path(p).stem.lower() == name.lower())
    return read_mesh(path)


class StructureWalkmeshTests(unittest.TestCase):
    def test_every_structure_ships_a_walkmesh_beside_its_model(self):
        for relative in WALKMESHES:
            with self.subTest(walkmesh=relative):
                path = HAKS / relative
                self.assertTrue(path.exists())
                self.assertTrue(path.with_suffix(".mdl").exists())

    def test_collision_is_closed_nondegenerate_and_nonwalkable(self):
        for relative in WALKMESHES:
            with self.subTest(walkmesh=relative):
                vertices, faces, _ = read_mesh(HAKS / relative)
                self.assertTrue(faces)
                self.assertEqual({material for *_, material in faces}, {NONWALK})
                edges = {}
                for a, b, c, _ in faces:
                    self.assertTrue(all(0 <= i < len(vertices) for i in (a, b, c)))
                    normal = cross(subtract(vertices[b], vertices[a]), subtract(vertices[c], vertices[a]))
                    self.assertGreater(math.sqrt(dot(normal, normal)), 1e-6)
                    for edge in ((a, b), (b, c), (c, a)):
                        key = tuple(sorted(edge))
                        edges[key] = edges.get(key, 0) + 1
                self.assertEqual(set(edges.values()), {2}, "every edge borders exactly two faces")

    def test_collision_spans_the_walking_height_at_the_model_origin(self):
        for relative in WALKMESHES:
            with self.subTest(walkmesh=relative):
                vertices, _, _ = read_mesh(HAKS / relative)
                zs = [z for _, _, z in vertices]
                self.assertLessEqual(min(zs), STREET_BOTTOM)
                self.assertGreaterEqual(max(zs), STREET_TOP)

    def test_existing_use_nodes_are_kept(self):
        for name, count in (("ASWTOR_034", 2), ("pkt_tat02", 1), ("pkt_tat03", 1)):
            with self.subTest(walkmesh=name):
                self.assertEqual(len(mesh(name)[2]), count)

    def test_gate_openings_stay_open(self):
        for name, (a, b) in GATE_OPENINGS.items():
            vertices, faces, _ = mesh(name)
            for z in (0.0, 1.0):
                with self.subTest(gate=name, z=z):
                    self.assertEqual(crossings(vertices, faces, (*a, z), (*b, z)), 0)

    def test_modelled_interiors_stay_reachable(self):
        for name in OPEN_INTERIORS:
            vertices, faces, _ = mesh(name)
            with self.subTest(interior=name):
                # Nothing above or below the centre: it is not inside any collision piece.
                self.assertEqual(crossings(vertices, faces, (0.0, 0.0, -0.4), (0.0, 0.0, 1.5)), 0)
                self.assertEqual(crossings(vertices, faces, (0.0, 0.0, 1.0), (0.0, 0.0, 200.0)), 0)

    def test_hollow_shells_are_solid(self):
        for name in SEALED_SHELLS:
            vertices, faces, _ = mesh(name)
            with self.subTest(shell=name):
                # Odd crossings to a point far outside: the centre at walking height is inside the collision.
                self.assertEqual(crossings(vertices, faces, (0.0, 0.0, 0.5), (300.123, 271.789, 0.5)) % 2, 1)

    def test_mandalorian_pillar_inscriptions_stand_outside_the_pillar_collision(self):
        # Clicking an invisible object walks the player to it; inside a pillar's collision it cannot be reached.
        area = json.loads((ROOT / "Module/git/sol_mandaloriani.git.json").read_text(encoding="cp1252"))
        placeables = area["Placeable List"]["value"]
        pillars = [p for p in placeables if p["Appearance"]["value"] == 30020]
        inscriptions = [p for p in placeables if p["Appearance"]["value"] == 479 and p["Useable"]["value"] == 1
                        and abs(p["Z"]["value"] - 7.0) < 0.01]
        self.assertEqual(len(inscriptions), 6)
        vertices, faces, _ = mesh("swc_col_exar02")
        for obj in inscriptions:
            pillar = min(pillars, key=lambda p: math.hypot(p["X"]["value"] - obj["X"]["value"], p["Y"]["value"] - obj["Y"]["value"]))
            angle = pillar["Bearing"]["value"]
            dx, dy = obj["X"]["value"] - pillar["X"]["value"], obj["Y"]["value"] - pillar["Y"]["value"]
            local = (dx * math.cos(angle) + dy * math.sin(angle), -dx * math.sin(angle) + dy * math.cos(angle))
            with self.subTest(inscription=(obj["X"]["value"], obj["Y"]["value"])):
                self.assertLess(math.hypot(*local), 1.5, "the inscription stays at its pillar")
                self.assertEqual(crossings(vertices, faces, (*local, 0.2), (*local, 100.0)), 0)

    def test_north_district_warehouse_door_sits_at_building_13s_entrance(self):
        area = json.loads((ROOT / "Module/git/tat_anc_northdis.git.json").read_text(encoding="cp1252"))
        door = next(d for d in area["Door List"]["value"] if d["Tag"]["value"] == "anchor_qn_entrepot")
        building = next(p for p in area["Placeable List"]["value"] if p["Appearance"]["value"] == 30228)
        angle = building["Bearing"]["value"]
        dx, dy = door["X"]["value"] - building["X"]["value"], door["Y"]["value"] - building["Y"]["value"]
        local = (dx * math.cos(angle) + dy * math.sin(angle), -dx * math.sin(angle) + dy * math.cos(angle))
        # The model paints its door at local (0, -13.34) on the porch front.
        self.assertLess(math.hypot(local[0], local[1] + 13.34), 0.2)
        self.assertAlmostEqual(door["Bearing"]["value"], angle, places=3)
        vertices, faces, _ = mesh("swc_bldg_b_tat13")
        # A walker coming up to the porch reaches within 0.3 m of the door before the collision stops it.
        self.assertEqual(crossings(vertices, faces, (local[0], local[1] - 3.0, 0.2), (local[0], local[1] - 0.3, 0.2)), 0)


if __name__ == "__main__":
    unittest.main()
