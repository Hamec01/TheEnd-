"""Offline sprite compiler. JSON stdin; JSON or ZIP stdout. No source file writes.

Coordinates: pixels from top left; pivots normalized within the untrimmed frame.
Pillow is an editor/build dependency, never a game-runtime dependency.
"""
import base64
import hashlib
import io
import json
import math
import re
import sys
import zipfile

from PIL import Image

MAX_PIXELS = 16_777_216
MAX_FRAMES = 2048
Image.MAX_IMAGE_PIXELS = MAX_PIXELS


def integer(value, low, high, field):
    if type(value) is not int or not low <= value <= high:
        raise ValueError(f"{field}: требуется целое число {low}..{high}")
    return value


def decode_image(encoded):
    raw = base64.b64decode(encoded, validate=True)
    if len(raw) > 5 * 1024 * 1024:
        raise ValueError("Изображение больше 5 МиБ")
    with Image.open(io.BytesIO(raw)) as source:
        if source.format not in ("PNG", "JPEG", "WEBP") or getattr(source, "n_frames", 1) != 1:
            raise ValueError("Нужен статический PNG, JPEG или WebP")
        if source.width * source.height > MAX_PIXELS or max(source.size) > 8192:
            raise ValueError("Изображение превышает 16 млн пикселей или 8192 по стороне")
        image = source.convert("RGBA")
    return image


def png_bytes(image):
    output = io.BytesIO()
    image.save(output, format="PNG")
    return output.getvalue()


def source_digest(image):
    # Stable across PNG compression settings and Pillow versions.
    return hashlib.sha256(image.width.to_bytes(4, "big") + image.height.to_bytes(4, "big") + image.tobytes()).hexdigest()


def components(mask, width, height, minimum):
    """8-connected alpha islands, run-length rows + union/find (no pixel objects)."""
    parents, boxes, areas = [], [], []

    def root(index):
        while parents[index] != index:
            parents[index] = parents[parents[index]]
            index = parents[index]
        return index

    previous = []
    for y in range(height):
        row = mask[y * width:(y + 1) * width]
        current, start = [], 0
        for match in re.finditer(b"\x01+", row):
            left, right = match.start(), match.end()
            index = len(parents)
            # Checkerboard/noisy photos should not allocate millions of components.
            if index >= 200_000:
                raise ValueError("Слишком много отдельных пикселей: используйте сетку или увеличьте порог alpha")
            parents.append(index)
            boxes.append([left, y, right, y + 1])
            areas.append(right - left)
            while start < len(previous) and previous[start][1] < left:
                start += 1
            scan = start
            while scan < len(previous) and previous[scan][0] <= right:
                other = root(previous[scan][2])
                own = root(index)
                if own != other:
                    parents[other] = own
                    a, b = boxes[own], boxes[other]
                    boxes[own] = [min(a[0], b[0]), min(a[1], b[1]), max(a[2], b[2]), max(a[3], b[3])]
                    areas[own] += areas[other]
                scan += 1
            current.append((left, right, index))
        previous = current
    result = []
    for index, parent in enumerate(parents):
        if index == parent and areas[index] >= minimum:
            x, y, r, b = boxes[index]
            result.append([x, y, r - x, b - y])
    return sorted(result, key=lambda rect: (rect[1], rect[0]))


def analyze(request):
    image = decode_image(request["imageBase64"])
    width, height = image.size
    threshold = integer(request.get("alphaThreshold", 8), 0, 254, "alphaThreshold")
    minimum = integer(request.get("minArea", 4), 1, MAX_PIXELS, "minArea")
    mode = request.get("mode", "auto")
    alpha = image.getchannel("A")
    mask = alpha.point(lambda value: 1 if value > threshold else 0).tobytes()
    warnings = []
    if mode in ("auto", "components"):
        rects = components(mask, width, height, minimum)
        if alpha.getextrema()[0] > threshold:
            warnings.append("Фон непрозрачный: границы объектов не определяются по alpha. Задайте сетку или рамки вручную; фон не удалён.")
        else:
            warnings.append("Каждый связный остров alpha — кандидат. Отдельные тени, оружие и части персонажа могут требовать объединения рамок. Порядок анимации не определяется автоматически.")
    elif mode == "grid":
        cw = integer(request.get("cellWidth"), 1, width, "cellWidth")
        ch = integer(request.get("cellHeight"), 1, height, "cellHeight")
        ox = integer(request.get("offsetX", 0), 0, width - 1, "offsetX")
        oy = integer(request.get("offsetY", 0), 0, height - 1, "offsetY")
        gap = integer(request.get("spacing", 0), 0, 1024, "spacing")
        rects = []
        for y in range(oy, height - ch + 1, ch + gap):
            for x in range(ox, width - cw + 1, cw + gap):
                if request.get("includeEmpty", False) or alpha.crop((x, y, x + cw, y + ch)).getextrema()[1] > threshold:
                    rects.append([x, y, cw, ch])
                if len(rects) > MAX_FRAMES:
                    raise ValueError("Больше 2048 кадров: увеличьте размер клетки")
        if (width - ox + gap) % (cw + gap) or (height - oy + gap) % (ch + gap):
            warnings.append("Неполные клетки у края не включены. Проверьте отступ и шаг сетки.")
    elif mode == "single":
        rects = [[0, 0, width, height]]
    else:
        raise ValueError("Неизвестный режим нарезки")
    if len(rects) > MAX_FRAMES:
        raise ValueError("Больше 2048 кандидатов: измените alpha/minArea или используйте сетку")
    if not rects:
        warnings.append("Подходящих кадров нет: проверьте прозрачность и минимальную площадь.")
    source = png_bytes(image)
    if len(source) > 5 * 1024 * 1024:
        raise ValueError("Нормализованный PNG больше 5 МиБ: разделите исходный лист на несколько пакетов")
    digest = source_digest(image)
    manifest = {"schemaVersion": 1, "kind": "theend.sprite-package", "coordinateSystem": "top-left-y-down",
                "source": {"file": "source.png", "pixelSha256": digest, "width": width, "height": height},
                "sprites": [{"id": "sprite-" + hashlib.sha256(f"{digest}:{rect}".encode()).hexdigest()[:24],
                             "name": f"sprite_{index + 1:04d}", "sourceRect": rect, "pivot": [0.5, 1.0],
                             "pixelsPerUnit": 32, "role": "prop", "collision": None}
                            for index, rect in enumerate(rects)]}
    return {"manifest": manifest, "warnings": warnings, "imageBase64": base64.b64encode(source).decode()}


def validate_manifest(manifest, image):
    if manifest.get("schemaVersion") != 1 or manifest.get("kind") != "theend.sprite-package" or manifest.get("coordinateSystem") != "top-left-y-down":
        raise ValueError("Неизвестный формат пакета спрайтов")
    expected = {"file": "source.png", "pixelSha256": source_digest(image), "width": image.width, "height": image.height}
    if manifest.get("source") != expected:
        raise ValueError("Исходное изображение не совпадает с manifest (размеры/hash)")
    sprites = manifest.get("sprites")
    if not isinstance(sprites, list) or not 1 <= len(sprites) <= MAX_FRAMES:
        raise ValueError("Нужно 1..2048 кадров")
    ids = set()
    for sprite in sprites:
        sid = sprite.get("id", "")
        if not isinstance(sid, str) or not re.fullmatch(r"[a-zA-Z0-9_-]{1,80}", sid) or sid in ids:
            raise ValueError("Некорректный или повторный ID кадра")
        ids.add(sid)
        if not isinstance(sprite.get("name"), str) or not 1 <= len(sprite["name"]) <= 128:
            raise ValueError("Нужно имя кадра длиной 1..128")
        rect = sprite.get("sourceRect")
        if not isinstance(rect, list) or len(rect) != 4:
            raise ValueError("sourceRect должен содержать x, y, width, height")
        x, y, w, h = [integer(v, 0 if i < 2 else 1, 8192, "sourceRect") for i, v in enumerate(rect)]
        if x + w > image.width or y + h > image.height:
            raise ValueError("Рамка выходит за границы изображения")
        pivot = sprite.get("pivot")
        if not isinstance(pivot, list) or len(pivot) != 2 or any(type(v) not in (int, float) or not math.isfinite(v) or not 0 <= v <= 1 for v in pivot):
            raise ValueError("Pivot должен быть в диапазоне 0..1")
        ppu = sprite.get("pixelsPerUnit")
        if type(ppu) not in (int, float) or not math.isfinite(ppu) or ppu <= 0 or w / ppu > 32:
            raise ValueError("pixelsPerUnit должен быть >0, ширина в мире — не больше 32")
        if sprite.get("role") not in ("prop", "surface") or sprite.get("collision") is not None:
            raise ValueError("Неизвестный тип ассета или неподдерживаемая коллизия; геометрия коллизий ещё не реализована")
    return manifest


def export_package(request):
    image = decode_image(request["imageBase64"])
    manifest = validate_manifest(request["manifest"], image)
    # Keep the original frame rectangle and pivot: no animation jitter from destructive trim.
    catalog = {"schemaVersion": 1, "assets": []}
    buffer = io.BytesIO()
    with zipfile.ZipFile(buffer, "w", zipfile.ZIP_DEFLATED) as archive:
        archive.writestr("source.png", png_bytes(image))
        archive.writestr("manifest.json", json.dumps(manifest, ensure_ascii=False, indent=2))
        total_pixels = 0
        for sprite in manifest["sprites"]:
            x, y, w, h = sprite["sourceRect"]
            total_pixels += w * h
            if total_pixels > MAX_PIXELS * 4:
                raise ValueError("Суммарная площадь кадров слишком велика (возможно, много перекрывающихся рамок)")
            archive.writestr(f"frames/{sprite['id']}.png", png_bytes(image.crop((x, y, x + w, y + h))))
            catalog["assets"].append({"id": sprite["id"], "name": sprite["name"], "role": sprite["role"], "file": "source.png",
                                      "imageWidth": image.width, "imageHeight": image.height, "sourceRect": sprite["sourceRect"],
                                      "pivot": sprite["pivot"], "worldWidth": w / sprite["pixelsPerUnit"], "materialTileSpan": 1,
                                      "propKind": "rock", "collisionRadius": 0})
        archive.writestr("catalog.json", json.dumps(catalog, ensure_ascii=False, indent=2))
    if buffer.tell() > 48 * 1024 * 1024:
        raise ValueError("Пакет превышает 48 МиБ")
    return buffer.getvalue()


def import_package(request):
    raw = base64.b64decode(request["packageBase64"], validate=True)
    if len(raw) > 48 * 1024 * 1024:
        raise ValueError("Пакет должен быть не больше 48 МиБ")
    with zipfile.ZipFile(io.BytesIO(raw)) as archive:
        # Read only known members; never extract paths from an archive.
        for name, limit in (("manifest.json", 2 * 1024 * 1024), ("source.png", 5 * 1024 * 1024)):
            if len([entry for entry in archive.infolist() if entry.filename == name]) != 1 or archive.getinfo(name).file_size > limit:
                raise ValueError("Нет обязательного файла, повтор имени или слишком большой файл в ZIP")
        image = decode_image(base64.b64encode(archive.read("source.png")))
        manifest = validate_manifest(json.loads(archive.read("manifest.json")), image)
    return {"manifest": manifest, "warnings": [], "imageBase64": base64.b64encode(png_bytes(image)).decode()}


def main():
    try:
        request = json.loads(sys.stdin.buffer.read(70 * 1024 * 1024 + 1))
        operation = sys.argv[1] if len(sys.argv) > 1 else "analyze"
        if operation == "export":
            sys.stdout.buffer.write(export_package(request))
        elif operation in ("analyze", "import"):
            result = analyze(request) if operation == "analyze" else import_package(request)
            sys.stdout.buffer.write(json.dumps(result, ensure_ascii=False).encode("utf-8"))
        else:
            raise ValueError("Неизвестная операция")
    except (ValueError, KeyError, TypeError, OSError, Image.DecompressionBombError, zipfile.BadZipFile) as error:
        sys.stderr.buffer.write(str(error).encode("utf-8"))
        sys.exit(2)


if __name__ == "__main__":
    main()
