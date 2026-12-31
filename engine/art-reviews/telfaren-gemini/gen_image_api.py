"""Generate images via official Gemini Interactions API with a hard $20 budget cap.

Reads API key from C:/Users/Ham_h/.gemini/gemini_api_key.txt (or GEMINI_API_KEY env var).
Never prints or logs the API key.
"""
from __future__ import annotations

import argparse
import base64
import json
import mimetypes
import os
import time
import urllib.error
import urllib.request
from pathlib import Path

KEY_FILE = Path(r"C:\Users\Ham_h\.gemini\gemini_api_key.txt")
SPEND_LOG = Path(r"C:\theend\engine\art-reviews\telfaren-gemini\api_spend_log.json")
ENDPOINT = "https://generativelanguage.googleapis.com/v1beta/interactions"
API_REVISION = "2026-05-20"
MAX_BUDGET_USD = 100.00

EST_COST_USD = {
    "1K": 0.034,
    "2K": 0.051,
    "4K": 0.115,
}


def load_key() -> str:
    if KEY_FILE.exists():
        k = KEY_FILE.read_text("utf-8").strip()
        if k:
            return k
    k = os.environ.get("GEMINI_API_KEY", "").strip()
    if k:
        return k
    raise RuntimeError("No API key found in gemini_api_key.txt or GEMINI_API_KEY")


def load_spend() -> dict:
    if SPEND_LOG.exists():
        return json.loads(SPEND_LOG.read_text("utf-8"))
    return {"maxBudgetUsd": MAX_BUDGET_USD, "totalSpentUsd": 0.0, "calls": []}


def save_spend(data: dict) -> None:
    SPEND_LOG.parent.mkdir(parents=True, exist_ok=True)
    SPEND_LOG.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def generate_image(
    prompt: str,
    out_path: Path,
    ref_paths: list[Path] | None = None,
    model: str = "gemini-nano-banana-2.1",
    aspect_ratio: str = "16:9",
    image_size: str = "2K",
    retries: int = 3,
) -> Path:
    spend = load_spend()
    est = EST_COST_USD.get(image_size, 0.055)
    if spend["totalSpentUsd"] + est > spend.get("maxBudgetUsd", MAX_BUDGET_USD):
        raise RuntimeError(
            f"BUDGET CAP REACHED: spent ${spend['totalSpentUsd']:.3f} + est ${est:.3f} > ${spend['maxBudgetUsd']:.2f}"
        )

    api_key = load_key()
    inputs: list[dict] = [{"type": "text", "text": prompt}]
    for rp in (ref_paths or []):
        mime, _ = mimetypes.guess_type(str(rp))
        mime = mime or "image/png"
        inputs.append({
            "type": "image",
            "mime_type": mime,
            "data": base64.b64encode(rp.read_bytes()).decode("ascii"),
        })

    body = {
        "model": model,
        "input": inputs if ref_paths else prompt,
        "response_format": {
            "type": "image",
            "aspect_ratio": aspect_ratio,
            "image_size": image_size,
        },
    }
    raw_body = json.dumps(body).encode("utf-8")

    last_err = None
    for attempt in range(1, retries + 1):
        req = urllib.request.Request(
            ENDPOINT,
            data=raw_body,
            headers={
                "Content-Type": "application/json",
                "x-goog-api-key": api_key,
                "Api-Revision": API_REVISION,
            },
            method="POST",
        )
        try:
            with urllib.request.urlopen(req, timeout=180) as resp:
                data = json.loads(resp.read().decode("utf-8"))
            break
        except urllib.error.HTTPError as e:
            err_txt = e.read().decode("utf-8", errors="replace")[:500]
            last_err = f"HTTP {e.code}: {err_txt}"
            if e.code in (429, 500, 502, 503, 504) and attempt < retries:
                time.sleep(5 * attempt)
                continue
            raise RuntimeError(last_err) from e
    else:
        raise RuntimeError(last_err or "Unknown API error")

    # Extract image bytes from Interactions response (supports output_image or outputs/steps list)
    img_b64 = None
    if isinstance(data.get("output_image"), dict) and data["output_image"].get("data"):
        img_b64 = data["output_image"]["data"]
    if not img_b64:
        for container_key in ("outputs", "steps"):
            for item in data.get(container_key, []) or []:
                if isinstance(item, dict):
                    if item.get("type") == "image" and item.get("data"):
                        img_b64 = item["data"]
                        break
                    for c in item.get("content", []) or []:
                        if isinstance(c, dict) and c.get("type") == "image" and c.get("data"):
                            img_b64 = c["data"]
                            break
                if img_b64:
                    break
            if img_b64:
                break

    if not img_b64:
        raise RuntimeError(f"No image returned in response keys: {list(data.keys())}")

    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_bytes(base64.b64decode(img_b64))

    spend["totalSpentUsd"] = round(spend["totalSpentUsd"] + est, 4)
    spend["calls"].append({
        "ts": time.strftime("%Y-%m-%dT%H:%M:%S"),
        "model": model,
        "size": image_size,
        "aspect": aspect_ratio,
        "estUsd": est,
        "out": str(out_path),
    })
    save_spend(spend)
    print(f"SAVED {out_path} | est=${est:.3f} | total=${spend['totalSpentUsd']:.3f} / ${spend['maxBudgetUsd']:.2f}")
    return out_path


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--prompt", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--ref", action="append", default=[])
    ap.add_argument("--model", default="gemini-nano-banana-2.1")
    ap.add_argument("--aspect", default="16:9")
    ap.add_argument("--size", default="2K")
    args = ap.parse_args()
    generate_image(
        prompt=args.prompt,
        out_path=Path(args.out),
        ref_paths=[Path(r) for r in args.ref],
        model=args.model,
        aspect_ratio=args.aspect,
        image_size=args.size,
    )


if __name__ == "__main__":
    main()
