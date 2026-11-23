"""Regression checks for Art Factory's Unity registration boundary."""

import io
import unittest
from contextlib import ExitStack, redirect_stderr, redirect_stdout
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

import art_factory as factory


class ArtFactoryTests(unittest.TestCase):
    def setUp(self):
        temp = factory.ROOT / "Temp"
        temp.mkdir(exist_ok=True)
        contexts = ExitStack()
        self.addCleanup(contexts.close)
        scratch = contexts.enter_context(TemporaryDirectory(dir=temp))
        self.project = Path(scratch)
        self.pixel = self.project / "Pixel2D"
        self.balance = self.project / "balance.json"
        self.work = self.project / "reports"
        self.mappings = dict(tavern="tavern")
        self.balance.write_bytes(factory.json_bytes({
            "world3d": {"pixel2d": {"buildingKits": self.mappings}},
            "unrelated": {"keep": True},
        }))
        contexts.enter_context(patch.multiple(factory, PIXEL=self.pixel, WORK=self.work, BALANCE=self.balance))

    def run_factory(self, mode):
        stdout, stderr = io.StringIO(), io.StringIO()
        with patch("sys.argv", ["art_factory", mode, "canteen"]), redirect_stdout(stdout), redirect_stderr(stderr):
            result = factory.main()
        return result, stdout.getvalue() + stderr.getvalue()

    def test_preview_then_register_and_repeat(self):
        status, output = self.run_factory("preview")
        self.assertEqual(0, status, output)
        self.assertFalse(self.pixel.exists())
        self.assertTrue((self.work / "canteen_preview.png").is_file())
        self.assertTrue((self.work / "canteen/Buildings/canteen_lv1/roof.png").is_file())

        status, output = self.run_factory("check")
        self.assertEqual(1, status, output)
        self.assertIn("Out of date:", output)
        status, output = self.run_factory("register")
        self.assertEqual(0, status, output)
        kit = self.pixel / "Buildings/canteen_lv1"
        self.assertTrue((kit / "kit.json").is_file())
        sprite_meta = kit / "roof.png.meta"
        guid = sprite_meta.read_bytes()
        data = factory.read_json(self.balance)
        self.assertEqual({"canteen": "canteen_lv1", **self.mappings}, data["world3d"]["pixel2d"]["buildingKits"])
        self.assertTrue(data["unrelated"]["keep"])
        status, output = self.run_factory("register")
        self.assertEqual(0, status, output)
        self.assertNotIn("Registered:", output)
        self.assertEqual(guid, sprite_meta.read_bytes())
        self.assertEqual(0, self.run_factory("check")[0])
        sprite_meta.write_bytes(guid.replace(b"filterMode: 0", b"filterMode: 1"))
        status, output = self.run_factory("register")
        self.assertEqual(1, status, output)
        self.assertIn("filterMode", output)

    def test_one_pixel_join_error_stops_registration(self):
        recipe = factory.BUILDINGS["canteen"]

        def faulty(kit):
            recipe.generator(kit)
            manifest = kit / "kit.json"
            data = factory.read_json(manifest)
            anchor = next(piece for piece in data["pieces"] if piece["id"] == "foundation_x")
            anchor["ends"][0][0] -= 1
            manifest.write_bytes(factory.json_bytes(data))

        original = self.balance.read_bytes()
        with patch.dict(factory.BUILDINGS, canteen=factory.BuildingRecipe(recipe.folder, recipe.source, faulty)):
            status, output = self.run_factory("register")
        self.assertEqual(1, status, output)
        self.assertIn("expected exact grid joins", output)
        self.assertFalse(self.pixel.exists())
        self.assertEqual(original, self.balance.read_bytes())

    def test_registration_rolls_back_preceding_changes_on_write_failure(self):
        existing = self.project / "existing"
        existing.write_bytes(b"original")
        new = self.project / "new"

        def fail_second(path, content):
            if path == new:
                raise OSError("write failed")
            path.write_bytes(content)

        with patch.object(factory, "atomic_write", side_effect=fail_second), self.assertRaises(OSError):
            factory.register({existing: b"changed", new: b"added"})
        self.assertEqual(b"original", existing.read_bytes())
        self.assertFalse(new.exists())


if __name__ == "__main__":
    unittest.main()
