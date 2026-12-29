"""Run with: python -m unittest discover -s tools/tests -p test_weapon_grip_fit.py"""
import importlib.util
import struct
import unittest
from pathlib import Path
from unittest.mock import patch

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("weapon_grip_fit", ROOT / "tools/WeaponGripFit.py")
fit = importlib.util.module_from_spec(spec)
spec.loader.exec_module(fit)

HAKS_READY = all((fit.HAKS / folder).is_dir() for folder in fit.MODEL_FOLDERS)


class CatalogTests(unittest.TestCase):
    def test_reads_body_and_hand_moves_from_the_server_catalog(self):
        bodies, hands = fit.read_catalog()
        self.assertIn("pmz0_handr", bodies)
        self.assertIn("pmo0_handr201", hands)
        self.assertEqual(3, len(bodies["pmz0_handr"]))

    def test_a_hand_takes_its_own_move_then_its_bodys_then_none(self):
        bodies, hands = fit.read_catalog()
        np.testing.assert_allclose(fit.catalog_move("PMO0_HANDR201"), hands["pmo0_handr201"])
        np.testing.assert_allclose(fit.catalog_move("pmz0_handr009"), bodies["pmz0_handr"])
        np.testing.assert_allclose(fit.catalog_move("pmh0_handr001"), np.zeros(3))

    def test_a_rifle_entry_replaces_the_pistol_move_for_rifles_only(self):
        old = [0.002, -0.029, 0.012]
        np.testing.assert_allclose(fit.catalog_move("pmh0_handr204"), [0.002, 0.001, 0.012])
        np.testing.assert_allclose(fit.catalog_rifle_move("PMH0_HANDR204"), fit.rifle_move(old, "pmh0_handr204"))
        np.testing.assert_allclose(fit.catalog_rifle_move("pmo0_handr201"),
                                   fit.rifle_move(fit.catalog_move("pmo0_handr201"), "pmo0_handr201"))

    def test_moves_stay_within_the_limit(self):
        bodies, hands = fit.read_catalog()
        for key, move in {**bodies, **hands}.items():
            self.assertLessEqual(np.linalg.norm(move), fit.MAX_MOVE, key)

    @unittest.skipUnless(HAKS_READY, "needs the hand, weapon and body root hak folders")
    def test_committed_catalog_passes_the_check(self):
        self.assertEqual([], fit.check())

    @unittest.skipUnless(fit.RIFLE_BANKS.is_file(), "needs the SWLOR_Haks tools folder")
    def test_rifle_hold_banks_are_solved_for_the_catalog_moves(self):
        self.assertEqual([], fit.check_rifle_banks())

    def test_a_catalog_entry_is_written_in_millimetre_steps(self):
        self.assertEqual("new(0.008f, 0f, -0.012f)", fit.entry([0.008, 0.0001, -0.0124]))
        self.assertEqual("new(0f, 0f, 0.02f)", fit.entry([-0.0002, 0, 0.02]))


class DerivedMoveTests(unittest.TestCase):
    def test_the_reference_body_is_never_moved(self):
        move, how = fit.derived_move("pmh0_handr009")
        np.testing.assert_allclose(move, np.zeros(3))
        self.assertEqual("reference", how)

    def test_a_reviewed_reference_hand_keeps_its_catalog_move(self):
        move, how = fit.derived_move("pmh0_handr204")
        np.testing.assert_allclose(move, fit.read_catalog()[1]["pmh0_handr204"])
        self.assertEqual("reference", how)

    def test_the_left_anchor_mirrors_the_right(self):
        np.testing.assert_allclose(fit.anchor("l"), fit.anchor("r") * [-1, 1, 1])

    @unittest.skipUnless(HAKS_READY, "needs the hand, weapon and body root hak folders")
    def test_a_scaled_copy_of_a_reference_glove_is_derived_exactly_and_matches_the_catalog(self):
        move, how = fit.derived_move("pmd0_handr003")
        self.assertEqual("exact", how)
        self.assertLessEqual(np.linalg.norm(move - fit.catalog_move("pmd0_handr003")), fit.DERIVED_TOLERANCE)

    @unittest.skipUnless(HAKS_READY, "needs the hand, weapon and body root hak folders")
    def test_laying_surfaces_over_each_other_agrees_with_shared_vertices(self):
        exact = fit.exact_map("pmh0_handr063", "pfh0_handr063")
        registered = fit.registered_map("pmh0_handr063", "pfh0_handr063")
        self.assertIsNotNone(exact)
        self.assertIsNotNone(registered)
        point = np.append(fit.anchor("r"), 1)
        self.assertLess(np.linalg.norm(point @ exact - point @ registered), 0.002)

    @unittest.skipUnless(HAKS_READY, "needs the hand, weapon and body root hak folders")
    def test_a_left_hand_holds_the_handle_where_its_right_hand_does(self):
        # Some left meshes sit elsewhere on their hook than the right ones: the male human, elf, dwarf and half-orc
        # bare hands are 2 to 4 cm higher. The female ones are level or up to 12 mm lower.
        for hand in ("pmh0_handl001", "pfh0_handl001", "pme0_handl001", "pfe0_handl001", "pmd0_handl001",
                     "pfo0_handl001", "pmd0_handl209", "pfd0_handl209", "pmz0_handl001"):
            with self.subTest(hand=hand):
                mirrored = fit.mirrored_move(hand)
                self.assertIsNotNone(mirrored)
                self.assertFalse(fit.exceeds_mirror_tolerance(np.linalg.norm(fit.catalog_move(hand) - mirrored)))

    @unittest.skipUnless(HAKS_READY, "needs the hand, weapon and body root hak folders")
    def test_a_right_hand_has_no_mirrored_move(self):
        self.assertIsNone(fit.mirrored_move("pmh0_handr001"))

    @unittest.skipUnless(HAKS_READY, "needs the hand, weapon and body root hak folders")
    def test_a_hand_with_no_model_on_the_reference_body_is_left_to_the_eye(self):
        self.assertEqual((None, "by eye"), fit.derived_move("pmo0_handr201"))


class MirrorToleranceTests(unittest.TestCase):
    def check_left(self, catalog_mm, mirrored_mm, how="exact", reviewed=False):
        hand = "pfd0_handl209"
        catalog = np.array([catalog_mm, 0, 0]) / 1000
        mirrored = None if mirrored_mm is None else np.array([mirrored_mm, 0, 0]) / 1000
        entries = {hand: catalog} if reviewed else {}
        fit.derived_move.cache_clear()
        self.addCleanup(fit.derived_move.cache_clear)
        with (patch.object(fit, "hands", return_value=[hand]),
              patch.object(fit, "read_catalog", return_value=({}, entries)),
              patch.object(fit, "body_move", return_value=(np.zeros(3), how)),
              patch.object(fit, "mirrored_move", return_value=mirrored),
              patch.object(fit, "catalog_move", return_value=catalog)):
            return fit.check_derived(["pfd0"], ["l"])

    def test_close_to_the_derived_move_can_still_be_too_far_from_the_right_hand(self):
        for how, reviewed in (("exact", False), ("exact", True), ("registered", True), ("reference", True)):
            with self.subTest(how=how, reviewed=reviewed):
                problems = self.check_left(4, -7, how, reviewed)
                self.assertEqual(1, len(problems))
                self.assertIn("11.00 mm from where the right hand", problems[0])

    def test_only_a_hand_no_player_can_show_is_left_out(self):
        self.assertEqual({"pmd0_handr204"}, fit.UNREACHABLE_HANDS)
        with patch.object(fit, "UNREACHABLE_HANDS", {"pfd0_handl209"}):
            self.assertEqual([], self.check_left(4, -7))

    def test_eight_millimetres_is_allowed_including_a_reviewed_nudge(self):
        self.assertEqual([], self.check_left(4, -4))
        self.assertEqual([], self.check_left(8, 0, reviewed=True))
        # In metres 0.017 - 0.009 is a fraction above 0.008 in binary floating point.
        self.assertEqual([], self.check_left(17, 9, reviewed=True))
        self.assertTrue(self.check_left(17.001, 9, reviewed=True))

    def test_over_limit_gap_is_not_displayed_as_eight_millimetres(self):
        problems = self.check_left(4, -4.38, reviewed=True)
        self.assertIn("8.38 mm from where the right hand", problems[0])

    def test_a_missing_mirror_does_not_waive_the_derived_limit(self):
        problems = self.check_left(6, None, reviewed=True)
        self.assertIn("6 mm from the derived move", problems[0])


class WeaponSheetTests(unittest.TestCase):
    @unittest.skipUnless(HAKS_READY, "needs the hand, weapon and body root hak folders")
    def test_every_compiled_cannon_is_drawn_in_the_reference_hand_and_the_rest_are_listed(self):
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            written, skipped = fit.write_weapon_sheets("wbwxh", Path(folder))
            self.assertTrue(written)
            self.assertTrue(all(path.is_file() for path in written))
        self.assertTrue(all(name.startswith("wbwxh_m_") for name in skipped))

    def test_an_uncompiled_model_is_read_with_its_nodes_placed(self):
        text = """node dummy gun
  parent NULL
endnode
node trimesh body
  parent gun
  position 0 0.1 0
  orientation 1 0 0 3.14159265
  verts 3
    0 0 0
    1 0 0
    0 0.5 0
  faces 1
    0 1 2 1 0 0 0 0
endnode
node trimesh empty
  parent gun
  verts 0
  faces 0
endnode
node trimesh hidden
  parent gun
  render 0
  verts 3
    0 0 0
    1 0 0
    0 1 0
  faces 1
    0 1 2 1 0 0 0 0
endnode
endmodelgeom gun
"""
        vertices, faces = fit.ascii_mesh(text)
        self.assertEqual(faces.tolist(), [[0, 1, 2]])
        np.testing.assert_allclose(vertices, [[0, 0.1, 0], [1, 0.1, 0], [0, -0.4, 0]], atol=1e-6)

    def test_an_uncompiled_models_node_scale_is_applied_before_its_position(self):
        text = """node dummy gun
  parent NULL
  position 0 0 1
  scale 0.5
endnode
node trimesh body
  parent gun
  position 0 2 0
  verts 3
    0 0 0
    1 0 0
    0 1 0
  faces 1
    0 1 2 1 0 0 0 0
endnode
endmodelgeom gun
"""
        vertices, _ = fit.ascii_mesh(text)
        np.testing.assert_allclose(vertices, [[0, 1, 1], [0.5, 1, 1], [0, 1.5, 1]], atol=1e-6)


def compiled_triangle(root: dict[int, tuple], child: dict[int, tuple]) -> bytes:
    """A compiled model of a dummy root and one triangle; each argument maps a controller kind to its values."""
    size, nodes, keys = 0x800, (0x100, 0x300), (0x600, 0x700)
    model = bytearray(size)
    struct.pack_into("<I", model, 0x48, nodes[0])
    for node, key, controllers in zip(nodes, keys, (root, child)):
        values = key + 0x40
        struct.pack_into("<II", model, node + 0x54, key, len(controllers))
        struct.pack_into("<I", model, node + 0x60, values)
        start = 0
        for index, (kind, row) in enumerate(controllers.items()):
            struct.pack_into("<IHHHB", model, key + 12 * index, kind, 1, 0, start, len(row))
            struct.pack_into(f"<{len(row)}f", model, values + 4 * start, *row)
            start += len(row)
    struct.pack_into("<II", model, nodes[0] + 0x48, 0x5F0, 1)
    struct.pack_into("<I", model, 0x5F0, nodes[1])
    mesh = nodes[1]
    struct.pack_into("<I", model, mesh + 0x6C, 0x21)
    struct.pack_into("<II", model, mesh + 0x78, 0x5A0, 1)
    struct.pack_into("<I", model, mesh + 0xDC, 1)
    struct.pack_into("<IH", model, mesh + 0x22C, 0, 3)
    struct.pack_into("<3H", model, 0x5A0 + 26, 0, 1, 2)
    raw = struct.pack("<9f", 0, 0, 0, 1, 0, 0, 0, 1, 0)
    return struct.pack("<III", 0, size, len(raw)) + bytes(model) + raw


class CompiledScaleTests(unittest.TestCase):
    def test_a_scaled_root_shrinks_everything_under_it_about_its_own_position(self):
        data = compiled_triangle({8: (0, 0, 1), 36: (0.5,)}, {8: (0, 2, 0)})
        vertices, _ = fit.Model(data).mesh()
        np.testing.assert_allclose(vertices, [[0, 1, 1], [0.5, 1, 1], [0, 1.5, 1]], atol=1e-6)

    def test_nested_scales_multiply_and_an_unscaled_model_keeps_its_size(self):
        vertices, _ = fit.Model(compiled_triangle({36: (0.5,)}, {36: (0.5,)})).mesh()
        np.testing.assert_allclose(vertices[1], [0.25, 0, 0], atol=1e-6)
        vertices, _ = fit.Model(compiled_triangle({8: (0, 0, 1)}, {})).mesh()
        np.testing.assert_allclose(vertices[1], [1, 0, 1], atol=1e-6)


class RifleMoveTests(unittest.TestCase):
    def test_a_move_along_the_turn_axis_is_the_same_in_every_clip(self):
        axis = np.array(fit.RIFLE_READY_TURN[:3])
        axis = axis / np.linalg.norm(axis) * 0.02
        np.testing.assert_allclose(fit.rifle_move(axis, "pmo0_handr201"), axis, atol=1e-5)

    def test_a_rifle_move_is_halfway_between_the_idle_and_ready_moves(self):
        idle = np.array([0.022, -0.005, -0.015])
        rifle = fit.rifle_move(idle, "pmo0_handr201")
        ready = 2 * rifle - idle
        self.assertAlmostEqual(np.linalg.norm(ready), np.linalg.norm(idle), places=5)
        self.assertLess(np.linalg.norm(rifle - idle), np.linalg.norm(idle) / 2)

    def test_the_female_dwarf_and_half_orc_frames_turn_less(self):
        move = np.array([0.0, 0.02, 0.0])
        tall = np.linalg.norm(fit.rifle_move(move, "pfh0_handr001") - move)
        self.assertLess(np.linalg.norm(fit.rifle_move(move, "pfd0_handr001") - move), tall)
        np.testing.assert_allclose(fit.rifle_move(move, "PFO0_handr201"), fit.rifle_move(move, "pfd0_handr001"))


class GeometryTests(unittest.TestCase):
    def test_identity_quaternion_is_no_rotation(self):
        np.testing.assert_allclose(fit.quaternion_matrix((0, 0, 0, 1)), np.eye(3))

    def test_quarter_turn_about_z_moves_x_onto_y(self):
        half = np.sqrt(0.5)
        rotated = fit.quaternion_matrix((0, 0, half, half)) @ np.array([1.0, 0.0, 0.0])
        np.testing.assert_allclose(rotated, [0.0, 1.0, 0.0], atol=1e-12)

    def test_a_plane_cuts_a_triangle_into_one_segment(self):
        vertices = np.array([[0.0, 0.0, -1.0], [1.0, 0.0, 1.0], [-1.0, 0.0, 1.0]])
        segments = fit.cut(vertices, np.array([[0, 1, 2]]), np.zeros(3), np.array([0.0, 0.0, 1.0]))
        self.assertEqual(1, len(segments))
        ends = sorted(point[0] for point in segments[0])
        np.testing.assert_allclose(ends, [-0.5, 0.5])

    def test_a_plane_that_misses_a_triangle_cuts_nothing(self):
        vertices = np.array([[0.0, 0.0, 1.0], [1.0, 0.0, 2.0], [-1.0, 0.0, 2.0]])
        self.assertEqual([], fit.cut(vertices, np.array([[0, 1, 2]]), np.zeros(3), np.array([0.0, 0.0, 1.0])))

    def test_surface_samples_cover_a_triangle_without_leaving_it(self):
        vertices = np.array([[0.0, 0.0, 0.0], [0.01, 0.0, 0.0], [0.0, 0.01, 0.0]])
        points = fit.surface_samples(vertices, np.array([[0, 1, 2]]), 0.002)
        self.assertGreater(len(points), 10)
        self.assertTrue(np.all(points >= -1e-12))
        self.assertTrue(np.all(points[:, 0] + points[:, 1] <= 0.01 + 1e-12))


if __name__ == "__main__":
    unittest.main()
