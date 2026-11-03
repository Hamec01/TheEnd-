"""Image/metadata acceptance tests, independent of any installed game content."""
import base64
import copy
import importlib.util
import io
from pathlib import Path
import unittest
import zipfile
from PIL import Image, ImageDraw

spec = importlib.util.spec_from_file_location("pipeline", Path(__file__).parents[1] / "scripts/sprite_pipeline.py")
pipeline = importlib.util.module_from_spec(spec)
spec.loader.exec_module(pipeline)


def encoded(image):
    return base64.b64encode(pipeline.png_bytes(image)).decode()


class SpritePipelineTests(unittest.TestCase):
    def setUp(self):
        self.image = Image.new("RGBA", (64, 32))
        draw = ImageDraw.Draw(self.image)
        draw.rectangle((2, 3, 12, 20), fill=(255, 30, 20, 255))
        draw.rectangle((40, 5, 50, 25), fill=(20, 255, 30, 255))
        self.request = {"imageBase64": encoded(self.image)}

    def test_auto_real_bounds_and_stable_ids(self):
        first = pipeline.analyze(self.request)
        self.assertEqual([s["sourceRect"] for s in first["manifest"]["sprites"]], [[2, 3, 11, 18], [40, 5, 11, 21]])
        self.assertEqual(first, pipeline.analyze(self.request))

    def test_diagonal_pixels_are_one_component(self):
        image = Image.new("RGBA", (4, 4))
        image.putpixel((0, 0), (255, 0, 0, 255))
        image.putpixel((1, 1), (255, 0, 0, 255))
        result = pipeline.analyze({"imageBase64": encoded(image), "minArea": 1})
        self.assertEqual(result["manifest"]["sprites"][0]["sourceRect"], [0, 0, 2, 2])

    def test_branches_join_and_accumulate_area(self):
        self.assertEqual(pipeline.components(bytes([1, 0, 1, 1, 1, 1]), 3, 2, 5), [[0, 0, 3, 2]])

    def test_grid_keeps_canvas_and_empty_animation_cells(self):
        result = pipeline.analyze({**self.request, "mode": "grid", "cellWidth": 16, "cellHeight": 32, "includeEmpty": True})
        self.assertEqual([s["sourceRect"] for s in result["manifest"]["sprites"]], [[0, 0, 16, 32], [16, 0, 16, 32], [32, 0, 16, 32], [48, 0, 16, 32]])

    def test_grid_spacing_offset_and_incomplete_cells(self):
        result = pipeline.analyze({**self.request, "mode": "grid", "cellWidth": 11, "cellHeight": 20, "offsetX": 2, "offsetY": 3, "spacing": 2, "includeEmpty": True})
        self.assertEqual(result["manifest"]["sprites"][1]["sourceRect"], [15, 3, 11, 20])
        self.assertTrue(result["warnings"])

    def test_empty_image_and_noise(self):
        image = Image.new("RGBA", (4, 4))
        image.putpixel((0, 0), (255, 0, 0, 7))
        self.assertEqual(pipeline.analyze({"imageBase64": encoded(image)})["manifest"]["sprites"], [])

    def test_opaque_image_does_not_pretend_to_remove_background(self):
        result = pipeline.analyze({"imageBase64": encoded(Image.new("RGB", (16, 16), "white"))})
        self.assertEqual(result["manifest"]["sprites"][0]["sourceRect"], [0, 0, 16, 16])
        self.assertIn("непрозрачный", result["warnings"][0])

    def test_export_reimport_preserves_pixels_pivot_ids_and_catalog(self):
        result = pipeline.analyze(self.request)
        sprite = result["manifest"]["sprites"][0]
        sprite["pivot"] = [.25, .75]
        sprite["name"] = "Берёза"
        raw = pipeline.export_package({"imageBase64": result["imageBase64"], "manifest": result["manifest"]})
        imported = pipeline.import_package({"packageBase64": base64.b64encode(raw).decode()})
        self.assertEqual(imported["manifest"], result["manifest"])
        with zipfile.ZipFile(io.BytesIO(raw)) as archive:
            self.assertIn("catalog.json", archive.namelist())
            crop = Image.open(io.BytesIO(archive.read(f"frames/{sprite['id']}.png")))
            self.assertEqual(crop.tobytes(), self.image.crop((2, 3, 13, 21)).tobytes())
            self.assertEqual(Image.open(io.BytesIO(archive.read("source.png"))).tobytes(), self.image.tobytes())

    def test_reject_invalid_metadata_without_partial_export(self):
        original = pipeline.analyze(self.request)["manifest"]
        for patch in ({"sourceRect": [60, 0, 10, 10]}, {"sourceRect": [0, 0, 0, 1]}, {"pivot": [float("nan"), 0]}, {"id": "../escape"}, {"pixelsPerUnit": 0}, {"collision": {"radius": 1}}):
            manifest = copy.deepcopy(original)
            manifest["sprites"][0].update(patch)
            with self.subTest(patch=patch), self.assertRaises(ValueError):
                pipeline.export_package({**self.request, "manifest": manifest})

    def test_reject_duplicate_id_and_wrong_source(self):
        result = pipeline.analyze(self.request)
        result["manifest"]["sprites"][1]["id"] = result["manifest"]["sprites"][0]["id"]
        with self.assertRaises(ValueError):
            pipeline.export_package({**self.request, "manifest": result["manifest"]})
        with self.assertRaises(ValueError):
            pipeline.export_package({"imageBase64": encoded(Image.new("RGBA", (64, 32))), "manifest": pipeline.analyze(self.request)["manifest"]})

    def test_single_mode_and_no_zero_grid(self):
        result = pipeline.analyze({**self.request, "mode": "single"})
        self.assertEqual(result["manifest"]["sprites"][0]["sourceRect"], [0, 0, 64, 32])
        with self.assertRaises(ValueError):
            pipeline.analyze({**self.request, "mode": "grid", "cellWidth": 0, "cellHeight": 10})


if __name__ == "__main__":
    unittest.main()
