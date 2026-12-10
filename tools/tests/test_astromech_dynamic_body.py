"""The astromech's dynamic body: the skeleton, the animation names, the part cut and the held tools."""
import importlib
import math
import re
import sys
import unittest
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS))
body = importlib.import_module("AstromechDynamicBody")

CHASSIS = """beginmodelgeom c_astro_01
node dummy c_astro_01
  parent NULL
endnode
node dummy rootdummy
  parent c_astro_01
  position 0 0 0
endnode
node dummy torso
  parent rootdummy
  position 0 0.004 0.559
endnode
node trimesh body
  parent torso
  position 0 0 0.1
  bitmap c_astro_01
  verts 2
    0 0 0
    1 2 3
  faces 0
endnode
node dummy toolr_socket
  parent torso
  position 0.065 0.586 0.049
endnode
node trimesh toolr
  parent toolr_socket
  position 0 0 0
  bitmap c_astro_prod
  verts 2
    0 0 0
    0 -0.4 0
  faces 0
endnode
node dummy tooll_socket
  parent torso
  position -0.065 0.486 0.049
endnode
node trimesh tooll
  parent tooll_socket
  position 0 0 0
  bitmap c_astro_blast
  verts 1
    0 0 0
  faces 0
endnode
endmodelgeom c_astro_01
"""


class SkeletonTests(unittest.TestCase):
    def test_the_skeleton_has_the_part_nodes_a_dynamic_body_is_drawn_on(self):
        names = [name for name, _, _ in body.SKELETON]
        self.assertEqual(len(names), len(set(names)))
        for needed in ("rootdummy", "torso_g", "neck_g", "head_g", "lthigh_g", "rthigh_g", "rhand", "lhand",
                       "pelvis_g", "belt_g", "cloak_g", "impact", "handconjure", "headconjure"):
            self.assertIn(needed, names)
        parents = {name: parent for name, parent, _ in body.SKELETON}
        for name, parent in parents.items():
            self.assertTrue(parent is None or parent in parents, name)

    def test_both_hands_rest_on_one_point_at_the_face_of_the_barrel(self):
        places = {}
        for name, parent, position in body.SKELETON:
            origin = places.get(parent, (0.0, 0.0, 0.0))
            places[name] = tuple(origin[axis] + position[axis] for axis in range(3))
        for hand in ("rhand", "lhand"):
            for axis in range(3):
                self.assertAlmostEqual(places[hand][axis], body.HAND[axis], places=6)

    def test_both_genders_share_one_skeleton_and_animation_bank(self):
        self.assertEqual(body.ROOTS, ("pmr0", "pfr0"))
        text = "\n".join(body.skeleton_model("pmr0", body.BANK))
        self.assertIn(f"setsupermodel pmr0 {body.BANK}", text)
        self.assertNotIn("trimesh", text)


class AnimationTests(unittest.TestCase):
    def test_every_native_name_plays_a_chassis_clip(self):
        self.assertEqual(len(body.NATIVE_ANIMATIONS), len(set(body.NATIVE_ANIMATIONS)))
        for name in body.NATIVE_ANIMATIONS:
            self.assertRegex(body.source_clip(name), r"^c[a-z0-9]+$", name)
        self.assertEqual(body.source_clip("walk"), "cwalk")
        self.assertEqual(body.source_clip("run_swordr"), "crun")
        self.assertEqual(body.source_clip("1hslashl"), "ca1slashl")
        self.assertEqual(body.source_clip("getmidlp"), "cgetmidlp")
        self.assertEqual(body.source_clip("kdbckdie"), "ckdbckdie")
        self.assertEqual(body.source_clip("sitcross"), "cpause1", "a motion the chassis lacks stands still")

    def test_ranged_and_ability_names_slide_the_blaster_out_and_the_rest_the_prod(self):
        for name in ("bowshot", "xbowshot", "throwr", "castout", "castselflp"):
            self.assertEqual(body.hand_track(name), body.RANGED_TRACK, name)
        for name in ("1hslashr", "2wstab", "pause1", "getmid"):
            self.assertEqual(body.hand_track(name), body.MELEE_TRACK, name)

    def test_a_clip_moves_the_hands_as_it_moved_the_tool(self):
        clip = {"length": 1.0, "transtime": 0.25, "events": [], "nodes": {
            "torso": {"orientationkey": [[0.0, 1.0, 0.0, 0.0, 0.1]]},
            "toolr": {"positionkey": [[0.0, 0.0, -0.42, 0.0], [1.0, 0.0, 0.0, 0.0]]},
            "tooll": {"positionkey": [[0.0, 0.0, -0.30, 0.0]]}}}
        nodes = body.convert_clip(clip, body.MELEE_TRACK, fishing=False)
        rest = body.relative(body.HAND, body.TORSO)
        self.assertEqual(nodes["torso_g"], clip["nodes"]["torso"])
        for hand in body.HAND_NODES:
            keys = nodes[hand]["positionkey"]
            self.assertAlmostEqual(keys[0][2], rest[1] - 0.42)
            self.assertAlmostEqual(keys[1][2], rest[1])
        self.assertNotIn("toolr", nodes)

    def test_a_fishing_clip_holds_the_hand_out_and_swings_it_as_the_rod_swung(self):
        swing = [[0.0, 1.0, 0.0, 0.0, 0.5], [1.0, 1.0, 0.0, 0.0, 1.0]]
        clip = {"length": 1.0, "transtime": 0.25, "events": [], "nodes": {
            "toolr": {"positionkey": [[0.0, 0.0, -0.42, 0.0]]}, "rod": {"orientationkey": swing}}}
        nodes = body.convert_clip(clip, body.MELEE_TRACK, fishing=True)
        rest = body.relative(body.HAND, body.TORSO)
        self.assertEqual(nodes["rhand_g"]["orientationkey"], swing)
        for row in nodes["rbicep_g"]["positionkey"]:
            self.assertAlmostEqual(row[2], rest[1])
        self.assertEqual(len(body.FISHING_CLIPS), 8)


class PartTests(unittest.TestCase):
    def test_a_part_is_moved_to_the_skeleton_joint_and_keeps_its_material(self):
        nodes = body.read_nodes(CHASSIS)
        place = body.world_position(nodes, "body")
        self.assertEqual(tuple(round(value, 3) for value in place), (0.0, 0.004, 0.659))
        shift = body.CHASSIS_SHIFT[1]
        offset = tuple(place[axis] + shift[axis] - body.TORSO[axis] for axis in range(3))
        text = body.part_model("pmr0_chest001", nodes["body"]["block"], offset)
        self.assertIn("newmodel pmr0_chest001", text)
        self.assertIn("parent pmr0_chest001", text)
        self.assertNotRegex(text, r"(?m)^\s*position\s")
        self.assertIn("bitmap c_astro_01", text)
        rows = re.search(r"verts 2\n(.*)\n(.*)\n", text)
        self.assertEqual([round(float(value), 3) for value in rows[1].split()], [0.0, 0.0, 0.1])
        self.assertEqual([round(float(value), 3) for value in rows[2].split()], [1.0, 2.0, 3.1])

    def test_every_chassis_is_cut_into_a_dome_a_barrel_and_two_legs(self):
        self.assertEqual(sorted(body.PARTS), ["chest", "head", "legl", "legr"])
        self.assertEqual({folder for _, _, folder in body.PARTS.values()},
                         {"sw_pt_head", "sw_pt_chest", "sw_pt_lthigh", "sw_pt_rthigh"})
        self.assertEqual(body.CHASSIS_COUNT, 8)


MESH = """node trimesh {node}
  parent torso
  bitmap c_astro_01
  materialname c_astro_01
  verts 3
    {a}
    {b}
    {c}
  faces 1
    0 1 2 0 0 1 2 0
  tverts 3
    0 0 0
    1 0 0
    0 1 0
  normals 3
    0 0 1
    0 0 1
    1 0 0
  tangents 3
    1 0 0 1
    1 0 0 1
    0 0 1 -1
endnode"""


def mesh_lists(block):
    """Per-vertex and face lists of an ASCII mesh: key -> rows of floats."""
    lists = {}
    for match in re.finditer(r"(?m)^\s*(verts|faces|tverts|normals|tangents)\s+(\d+)\s*$", block):
        rows = block[match.end():].strip().splitlines()[:int(match[2])]
        lists[match[1]] = [[float(value) for value in row.split()] for row in rows]
    return lists


class AttachmentTests(unittest.TestCase):
    """A dome and a leg have to meet every design's barrel, not only their own."""

    def test_a_cylinder_is_closed_faces_outward_and_is_painted_from_its_patch(self):
        patch = (0.2, 0.4, 0.3, 0.5)
        piece = body.cylinder(0.05, -0.1, 0.2, patch)
        for position, normal, tangent, texture in piece["rows"]:
            self.assertAlmostEqual(math.hypot(*position[:2]) if abs(normal[2]) < 0.5 else 0.05, 0.05, places=6)
            self.assertIn(position[2], (-0.1, 0.2))
            self.assertAlmostEqual(sum(value * value for value in normal), 1.0, places=6)
            self.assertAlmostEqual(sum(a * b for a, b in zip(normal, tangent[:3])), 0.0, places=6)
            self.assertTrue(patch[0] - 1e-9 <= texture[0] <= patch[2] + 1e-9 and
                            patch[1] - 1e-9 <= texture[1] <= patch[3] + 1e-9, texture)
        edges = {}
        for face in piece["faces"]:
            corners = [piece["rows"][index][0] for index in face]
            side = [[corners[i][axis] - corners[0][axis] for axis in range(3)] for i in (1, 2)]
            facing = (side[0][1] * side[1][2] - side[0][2] * side[1][1], side[0][2] * side[1][0] - side[0][0] * side[1][2],
                      side[0][0] * side[1][1] - side[0][1] * side[1][0])
            for index in face:
                self.assertGreater(sum(a * b for a, b in zip(facing, piece["rows"][index][1])), 0.0, "winding")
            for i in range(3):
                edge = tuple(sorted((tuple(round(v, 6) for v in corners[i]), tuple(round(v, 6) for v in corners[i - 1]))))
                edges[edge] = edges.get(edge, 0) + 1
        self.assertEqual(set(edges.values()), {2}, "every edge is shared by two faces: no hole")

    def test_added_geometry_keeps_every_vertex_list_in_step(self):
        block = MESH.format(node="head", a="0 0 0", b="1 0 0", c="0 1 0")
        piece = body.cylinder(0.05, 0.0, 0.1, (0.0, 0.0, 0.1, 0.1))
        lists = mesh_lists(body.append_geometry(block, [piece, piece]))
        added = 2 * len(piece["rows"])
        for key in ("verts", "tverts", "normals", "tangents"):
            self.assertEqual(len(lists[key]), 3 + added, key)
        self.assertEqual(len(lists["faces"]), 1 + 2 * len(piece["faces"]))
        self.assertEqual(lists["faces"][0][:3], [0, 1, 2], "the mesh's own faces are untouched")
        for face in lists["faces"][1:]:
            self.assertEqual(face[:3], face[4:7], "a vertex and its texture vertex share one number")
            self.assertTrue(all(3 <= index < 3 + added for index in face[:3]))
        second = lists["faces"][1 + len(piece["faces"])]
        self.assertEqual(min(second[:3]), 3 + len(piece["rows"]), "the second piece numbers on from the first")

    def test_an_exported_ascii_mesh_without_tangents_is_refitted_and_extended(self):
        # AstromechCreatureExport.py writes verts, normals, tverts and faces; the compiler derives the tangents.
        bare = MESH[:MESH.index("  tangents 3")] + "endnode"
        refit = body.LEG_REFITS[1]
        low, high = refit["strut"]
        joint = body.PARTS["legr"][1]
        middle = (low + high) / 2 - joint[2]
        leg = body.refit_leg(bare.format(node="legr", a=f"0.1 0 {middle}", b=f"0.12 0 {middle}", c=f"0.1 0 {middle}"),
                             refit, joint)
        piece = body.cylinder(0.05, 0.0, 0.1, (0.0, 0.0, 0.1, 0.1))
        lists = mesh_lists(body.append_geometry(leg, [piece]))
        self.assertNotIn("tangents", lists)
        for key in ("verts", "tverts", "normals"):
            self.assertEqual(len(lists[key]), 3 + len(piece["rows"]), key)
        self.assertNotEqual(lists["normals"][2], [1.0, 0.0, 0.0], "the strut's normals still turn")

    def test_the_survey_dome_stands_on_a_neck_that_reaches_into_every_barrel(self):
        self.assertEqual(sorted(body.DOME_NECKS), [3], "the other domes sit on a flat base of their own")
        post, collar = body.dome_neck(3)
        self.assertEqual(body.dome_neck(1), [])
        heights = [row[0][2] for row in post["rows"]]
        # Seated over another barrel, the lowest barrel top under the dome's axis is 0.101 m below the head joint.
        self.assertLessEqual(min(heights), -0.101 - 0.01)
        self.assertGreater(max(heights), 0.061, "the post runs up into the dome's own underside")
        self.assertLess(max(heights), 0.08, "and stops inside the sensor housing")
        self.assertGreater(max(math.hypot(*row[0][:2]) for row in collar["rows"]),
                           max(math.hypot(*row[0][:2]) for row in post["rows"]))
        for piece in (post, collar):
            wall = {round(math.hypot(*row[0][:2]), 6) for row in piece["rows"] if abs(row[1][2]) < 0.5}
            self.assertEqual(len(wall), 1, "a round post on the axis the dome turns on")

    def test_the_classic_leg_is_refitted_to_the_shoulder_the_other_legs_share(self):
        self.assertEqual(sorted(body.LEG_REFITS), [1])
        refit = body.LEG_REFITS[1]
        low, high = refit["strut"]
        for stem, side in (("legl", -1.0), ("legr", 1.0)):
            joint = body.PARTS[stem][1]
            # A foot vertex, one halfway up the strut and one on the hub, in metres from the joint.
            block = MESH.format(node=stem, a=f"{side * 0.2} 0 {0.05 - joint[2]}",
                                b=f"{side * 0.1} 0 {(low + high) / 2 - joint[2]}", c=f"{side * -0.04} 0 {0.70 - joint[2]}")
            lists = mesh_lists(body.refit_leg(block, refit, joint))
            foot, strut, hub = lists["verts"]
            self.assertEqual([round(value, 6) for value in foot], [side * 0.2, 0.0, round(0.05 - joint[2], 6)], "the foot stays")
            self.assertAlmostEqual(hub[2] + joint[2], 0.70 - refit["drop"], places=6)
            self.assertAlmostEqual(hub[0], side * (-0.04 - refit["inset"]), places=6, msg="the hub moves toward the barrel")
            self.assertAlmostEqual(strut[2] + joint[2], (low + high) / 2 - refit["drop"] / 2, places=6)
            self.assertAlmostEqual(strut[0], side * (0.1 - refit["inset"] / 2), places=6)
            self.assertEqual(lists["normals"][0], [0.0, 0.0, 1.0])
            self.assertEqual(lists["normals"][2], [1.0, 0.0, 0.0], "the hub moves without turning")
            self.assertEqual(lists["tangents"][2], [0.0, 0.0, 1.0, -1.0])
            for key in ("normals", "tangents"):
                self.assertAlmostEqual(sum(value * value for value in lists[key][1][:3]), 1.0, places=5)
            normal, tangent = lists["normals"][1], lists["tangents"][1]
            self.assertAlmostEqual(sum(a * b for a, b in zip(normal, tangent[:3])), 0.0, places=5,
                                   msg="a strut face's normal stays square to it")

            (drum,) = body.leg_drum(refit, joint)
            reach = sorted(side * (row[0][0] + joint[0]) for row in drum["rows"])
            self.assertAlmostEqual(reach[0], min(refit["drum"]["reach"]), places=6)
            self.assertAlmostEqual(reach[-1], max(refit["drum"]["reach"]), places=6)
            # The narrowest barrel is 0.150 m from the centre line at the shared shoulder; the hub's inner rim is 0.192.
            self.assertLess(reach[0], 0.150 - 0.01, "the drum ends inside every barrel")
            self.assertGreater(reach[-1], 0.217 - refit["inset"], "and starts inside the hub")
            for row in drum["rows"]:
                if abs(row[1][0]) < 0.5:
                    self.assertAlmostEqual(math.hypot(row[0][1] + joint[1] - refit["drum"]["axis"][0],
                                                      row[0][2] + joint[2] - refit["drum"]["axis"][1]),
                                           refit["drum"]["radius"], places=6)
        # The hub's top (0.773 m as built) has to end under the lowest barrel top it stands beside, 0.645 m,
        # give or take the other legs' own tops (0.658 m).
        self.assertLessEqual(0.773 - refit["drop"], 0.658 + 1e-9)

    def test_a_vertex_on_the_struts_end_turns_with_the_strut_faces_it_belongs_to(self):
        refit = body.LEG_REFITS[1]
        low, high = refit["strut"]
        joint = body.PARTS["legr"][1]
        middle = (low + high) / 2 - joint[2]

        def refitted(a, b, c):
            return mesh_lists(body.refit_leg(MESH.format(node="legr", a=a, b=b, c=c), refit, joint))

        inside = refitted(f"0.1 0 {middle}", f"0.12 0 {middle}", f"0.1 0 {middle}")
        for end, beyond in ((high, 0.70), (low, 0.05)):
            # The third vertex stands exactly on the strut's end, first on a strut face, then on one beyond it.
            on_end = f"0.1 0 {end - joint[2]}"
            strut = refitted(f"0.1 0 {middle}", f"0.12 0 {middle}", on_end)
            other = refitted(f"0.1 0 {beyond - joint[2]}", f"0.12 0 {beyond - joint[2]}", on_end)
            self.assertEqual(strut["verts"][2], other["verts"][2], "the vertex moves the same either way")
            self.assertEqual(other["normals"][2], [1.0, 0.0, 0.0], "a face beyond the strut moves without turning")
            self.assertEqual(other["tangents"][2], [0.0, 0.0, 1.0, -1.0])
            self.assertNotEqual(strut["normals"][2], [1.0, 0.0, 0.0], "a strut face turns its end vertices too")
            for key in ("normals", "tangents"):
                self.assertEqual(strut[key][2], inside[key][2], "by as much as a vertex inside the strut")

    def test_the_classic_barrel_draws_its_leg_sockets_at_the_shoulder_the_legs_share(self):
        self.assertEqual(sorted(body.BARREL_SOCKETS), [1])
        sockets = body.BARREL_SOCKETS[1]
        self.assertEqual(sockets["drop"], body.LEG_REFITS[1]["drop"], "the socket follows the classic leg's hub down")
        joint = body.PARTS["chest"][1]
        low, high, drop = sockets["socket"][0], sockets["socket"][1], sockets["drop"]
        # A barrel of two flat side panels, each two faces painted from their own patch, and a lid face. The
        # panel runs from 0.30 to 0.76 m over the ground; a vertex is (x, y, height) and (u, v).
        corners = ((-0.1, 0.30), (0.1, 0.30), (0.1, 0.76), (-0.1, 0.76))
        verts, textures, faces = [], [], []
        paints = {}
        for side in (-1.0, 1.0):
            for patch, pick in enumerate(((0, 1, 2), (0, 2, 3))):
                paint = (lambda y, z, side=side, patch=patch:
                         (0.5 + side * 0.1 + patch * 0.2 + 0.3 * y, 0.1 + patch * 0.4 + 0.5 * (z - 0.30)))
                first = len(verts)
                for corner in pick:
                    y, z = corners[corner]
                    verts.append((side * 0.222, y - joint[1], z - joint[2]))
                    textures.append(paint(y, z))
                faces.append((first, first + 1, first + 2) if side > 0 else (first, first + 2, first + 1))
                paints[side, patch] = paint
        lid = len(verts)
        verts += [(0.218, -0.1 - joint[1], 0.762 - joint[2]), (0.218, 0.1 - joint[1], 0.762 - joint[2]),
                  (0.221, 0.1 - joint[1], 0.7585 - joint[2])]
        textures += [(0.9, 0.9), (0.95, 0.9), (0.9, 0.95)]
        faces.append((lid, lid + 1, lid + 2))
        rows = lambda table: "\n".join("    " + " ".join(f"{value:.6f}" for value in row) for row in table)
        block = "\n".join([
            "node trimesh body", "  parent torso", "  bitmap c_astro_01", "  materialname c_astro_01",
            f"  verts {len(verts)}", rows(verts),
            f"  faces {len(faces)}", "\n".join(f"    {a} {b} {c} 0 {a} {b} {c} 0" for a, b, c in faces),
            f"  tverts {len(textures)}", rows([(u, v, 0.0) for u, v in textures]),
            f"  normals {len(verts)}", rows([((1.0 if x > 0 else -1.0), 0.0, 0.0) for x, _, _ in verts]),
            f"  tangents {len(verts)}", rows([(0.0, 1.0, 0.0, 1.0)] * len(verts)), "endnode"])

        lists = mesh_lists(body.lower_sockets(block, sockets, joint))
        for key in ("tverts", "normals", "tangents"):
            self.assertEqual(len(lists[key]), len(lists["verts"]), key)
        kept = [[int(value) for value in face[:3]] for face in lists["faces"] if max(face[:3]) < len(verts)]
        self.assertEqual(kept, [[lid, lid + 1, lid + 2]], "only the side panels are cut")
        self.assertEqual(lists["verts"][:len(verts)], [[round(value, 6) for value in row] for row in verts])

        def patch_of(y, z):
            # The panel's faces meet on the diagonal from its low front corner to its high back one.
            return 0 if (z - 0.30) / 0.46 <= (y + 0.1) / 0.2 else 1

        area = {-1.0: 0.0, 1.0: 0.0}
        for face in lists["faces"]:
            picked = [int(value) for value in face[:3]]
            if max(picked) < len(verts):
                continue
            self.assertEqual(face[:3], face[4:7])
            points = [lists["verts"][index] for index in picked]
            side = 1.0 if points[0][0] > 0 else -1.0
            for point in points:
                self.assertAlmostEqual(point[0], side * 0.222, places=6, msg="the panel keeps its shape")
            flat = [(point[1] + joint[1], point[2] + joint[2]) for point in points]
            twice = ((flat[1][0] - flat[0][0]) * (flat[2][1] - flat[0][1])
                     - (flat[2][0] - flat[0][0]) * (flat[1][1] - flat[0][1]))
            self.assertGreater(twice * side, 0.0, "a cut face still faces outward")
            area[side] += abs(twice) / 2
            y, z = (sum(point[axis] for point in flat) / 3 for axis in range(2))
            # The paint a height shows: the socket band from `drop` higher, and the plain band it replaced above it.
            source = z + drop if low - drop < z < high - drop else z - (high - low) if high - drop < z < high else z
            drawn = [sum(lists["tverts"][index][axis] for index in picked) / 3 for axis in range(2)]
            for got, wanted in zip(drawn, paints[side, patch_of(y, source)](y, source)):
                self.assertAlmostEqual(got, wanted, places=5, msg=f"height {z:.3f} on side {side:+.0f}")
            for index in picked:
                self.assertEqual(lists["normals"][index], [side, 0.0, 0.0])
        for side in (-1.0, 1.0):
            self.assertAlmostEqual(area[side], 0.2 * 0.46, places=6, msg="the cut faces cover the whole panel once")
        # The classic hub (radius 0.082 m on the shared shoulder's 0.551 m) lies inside the lowered socket band.
        centre = (low + high) / 2 - drop
        self.assertAlmostEqual(centre, body.LEG_REFITS[1]["drum"]["axis"][1], delta=0.01)

        with self.assertRaises(SystemExit):
            body.lower_sockets(block.replace("0.222", "0.150"), sockets, joint)

    def test_a_refitted_part_carries_its_neck_or_drum_in_the_part_model(self):
        head = MESH.format(node="head", a="0 0 0", b="1 0 0", c="0 1 0")
        text = body.part_model("pmr0_head003", head, (0.0, 0.0, 0.0), body.dome_neck(3))
        added = sum(len(piece["rows"]) for piece in body.dome_neck(3))
        self.assertIn(f"verts {3 + added}", text)
        self.assertEqual(text.count("node trimesh"), 1, "one mesh, so the dome keeps its one material")
        self.assertIn("materialname c_astro_01", text)

    def test_a_model_rebuilt_alone_keeps_the_material_its_installed_copy_is_bound_to(self):
        rebuilt = MESH.format(node="legl", a="0 0 0", b="1 0 0", c="0 1 0")
        installed = rebuilt.replace("materialname c_astro_01", "materialname c_astr_lt_9d01c7")
        text = body.with_installed_materials("pmr0_legl001", rebuilt, installed)
        self.assertIn("materialname c_astr_lt_9d01c7", text)
        self.assertNotIn("materialname c_astro_01", text)
        self.assertIn("bitmap c_astro_01", text)
        with self.assertRaises(SystemExit):
            body.with_installed_materials("pmr0_legl001", rebuilt, installed.replace("trimesh legl", "trimesh other"))


class HeldToolTests(unittest.TestCase):
    def test_every_tool_blueprint_is_a_prod_or_a_blaster_with_parts_to_build(self):
        used = body.tool_part_numbers()
        self.assertEqual(sorted(used), [545, 546])
        for base, slots in used.items():
            for slot in ("b", "m", "t"):
                self.assertTrue(slots[slot], f"base item {base} part {slot}")

    def test_the_tool_is_the_bottom_part_held_on_its_axis_and_the_other_parts_are_empty(self):
        models = body.tool_models(CHASSIS)
        prods = sorted(name for name in models if name.startswith("wampr_b_"))
        self.assertTrue(prods)
        text = models[prods[0]]
        self.assertIn("bitmap c_astro_prod", text)
        rows = re.search(r"verts 2\n(.*)\n(.*)\n", text)
        tip = [round(float(value), 3) for value in rows[1].split()]
        base = [round(float(value), 3) for value in rows[2].split()]
        # The tool tip is 0.59 ahead in chassis 1, which is built 0.047 behind the shared frame; the hand is 0.30 ahead.
        self.assertEqual(tip, [0.0, 0.337, 0.0])
        self.assertEqual(base, [0.0, -0.063, 0.0])
        for name, text in models.items():
            if "_m_" in name or "_t_" in name:
                self.assertNotIn("trimesh", text, name)

    def test_names_fit_a_resource_name(self):
        for item_class, _ in body.TOOL_ITEMS.values():
            self.assertLessEqual(len(f"i{item_class}_b_000"), 16)
            self.assertRegex(item_class, r"^w[a-z]{4}$", "FixWeaponInventoryIcons.py audits icons of this shape")


if __name__ == "__main__":
    unittest.main()
