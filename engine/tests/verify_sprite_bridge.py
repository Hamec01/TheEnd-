"""Integration check against a running loopback EditorBridge; outputs ignored artifacts."""
import base64
import io
import json
from pathlib import Path
import urllib.request
import urllib.error
import zipfile
from PIL import Image, ImageDraw

root = Path(__file__).parents[1]
output = root / "output" / "sprite-smoke"
output.mkdir(parents=True, exist_ok=True)
image = Image.new("RGBA", (128, 64))
draw = ImageDraw.Draw(image)
draw.ellipse((10, 8, 44, 38), fill=(58, 136, 55, 255))
draw.rectangle((25, 30, 31, 55), fill=(130, 85, 42, 255))
draw.polygon(((78, 50), (92, 13), (112, 50)), fill=(100, 125, 145, 255))
image.save(output / "test-sheet.png")


def post(operation, payload):
    request = urllib.request.Request(f"http://127.0.0.1:5387/api/editor/sprites/{operation}",
                                     data=json.dumps(payload).encode(), headers={"Content-Type": "application/json", "Origin": "http://127.0.0.1:5173"})
    with urllib.request.urlopen(request, timeout=55) as response:
        assert response.headers["Access-Control-Allow-Origin"] == "http://127.0.0.1:5173"
        return response.read()


result = json.loads(post("analyze", {"imageBase64": base64.b64encode((output / "test-sheet.png").read_bytes()).decode()}))
assert len(result["manifest"]["sprites"]) == 2
result["manifest"]["sprites"][0]["pivot"] = [.5, .9]
package = post("export", result)
(output / "test-sprites.zip").write_bytes(package)
restored = json.loads(post("import", {"packageBase64": base64.b64encode(package).decode()}))
assert result["manifest"] == restored["manifest"]
with zipfile.ZipFile(io.BytesIO(package)) as archive:
    for name in ("catalog.json", "source.png"):
        (output / name).write_bytes(archive.read(name))
result["manifest"]["sprites"][0]["sourceRect"] = [0, 0, 9999, 1]
try:
    post("export", result)
    raise AssertionError("Invalid bounds accepted")
except urllib.error.HTTPError as error:
    assert error.code == 400
    assert json.load(error)["error"]
print("PASS HTTP+CORS: analyze 2 sprites, edit pivot, ZIP export/reimport equality, invalid bounds rejected.")
print(f"Runtime catalog and UI fixtures: {output}")
