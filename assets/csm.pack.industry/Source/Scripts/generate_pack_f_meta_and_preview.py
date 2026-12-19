"""
Writes mod.json, 7 CSM prop item Source/<item>.json definitions, and composites
a crisp title header/footer onto a Blender-rendered 1024x1024 preview.png (< 1 MB).
Author: KooshaPari | License: CC0-1.0
"""

import json
import os
import sys
from PIL import Image, ImageDraw, ImageFont

MOD_ID = "c6f60001e4b84d92a31c7f8e2b6f0001"

ITEMS = [
    "concrete_plant",
    "brickworks",
    "steel_mill",
    "timber_yard",
    "grain_silo",
    "rail_freight_terminal",
    "district_heating_plant",
]


def load_font(size: int):
    for cand in [
        "/System/Library/Fonts/Supplemental/Arial Bold.ttf",
        "/System/Library/Fonts/Supplemental/Arial.ttf",
        "/System/Library/Fonts/Helvetica.ttc",
        "/Library/Fonts/Arial Bold.ttf",
    ]:
        if os.path.exists(cand):
            try:
                return ImageFont.truetype(cand, size)
            except Exception:
                pass
    return ImageFont.load_default()


def main():
    mod_root = sys.argv[1]
    raw_render = sys.argv[2]
    source_dir = os.path.join(mod_root, "Source")
    os.makedirs(source_dir, exist_ok=True)

    mod_json = {
        "id": MOD_ID,
        "title": "CSM: World Styles & Civic Variety — Pack F (Supply Chains & Heavy Industry)",
        "description": (
            "Seven clean-room original industrial and supply-chain props for Citystate Metropolis: "
            "Concrete Plant, Brickworks, Steel Mill, Timber Yard, Grain Silo, Rail Freight Terminal, "
            "and District Heating Plant. Includes LOD1 far models. CC0-1.0 by KooshaPari."
        ),
        "author": "KooshaPari",
        "version": "1.0",
        "workshopId": "",
        "visibility": "private",
        "dependencies": [],
    }
    with open(os.path.join(mod_root, "mod.json"), "w", encoding="utf-8") as f:
        json.dump(mod_json, f, indent=2)

    for item in ITEMS:
        item_def = {
            "name": item,
            "category": "prop",
            "values": [
                {"key": "mesh", "value": f"Meshes/{item}.fbx"},
                {"key": "far", "value": f"Meshes/{item}_far.fbx"},
                {"key": "size", "value": "6"},
                {"key": "noShadows", "value": "false"},
                {"key": "placeable", "value": "true"},
            ],
        }
        with open(os.path.join(source_dir, f"{item}.json"), "w", encoding="utf-8") as f:
            json.dump(item_def, f, indent=2)

    img = Image.open(raw_render).convert("RGBA")
    if img.size != (1024, 1024):
        img = img.resize((1024, 1024), Image.Resampling.LANCZOS)

    overlay = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    draw.rectangle([0, 0, 1024, 138], fill=(20, 24, 28, 220))
    draw.rectangle([0, 134, 1024, 138], fill=(200, 120, 40, 255))
    draw.rectangle([0, 944, 1024, 1024], fill=(20, 24, 28, 220))
    draw.rectangle([0, 944, 1024, 947], fill=(200, 120, 40, 255))
    img = Image.alpha_composite(img, overlay).convert("RGB")
    draw = ImageDraw.Draw(img)

    f_title = load_font(38)
    f_sub = load_font(22)
    f_foot = load_font(18)

    draw.text((36, 26), "CSM: WORLD STYLES & CIVIC VARIETY", fill=(245, 247, 250), font=f_title)
    draw.text((38, 82), "PACK F  |  SUPPLY CHAINS & HEAVY INDUSTRY  (7 PROPS + LOD1)", fill=(235, 170, 90), font=f_sub)
    draw.text(
        (28, 970),
        "Concrete Plant · Brickworks · Steel Mill · Timber Yard · Grain Silo · Rail Freight Terminal · District Heating Plant  |  CC0-1.0 KooshaPari",
        fill=(210, 220, 232),
        font=f_foot,
    )

    preview_path = os.path.join(mod_root, "preview.png")
    img.save(preview_path, format="PNG", optimize=True)
    sz = os.path.getsize(preview_path)
    if sz >= 1000000:
        img_q = img.quantize(colors=256, method=Image.Quantize.MEDIANCUT)
        img_q.save(preview_path, format="PNG", optimize=True)
        sz = os.path.getsize(preview_path)
    if sz >= 1048576:
        # fallback jpeg-then-png not ideal; resize/compress harder
        img.save(preview_path, format="PNG", optimize=True, compress_level=9)
        sz = os.path.getsize(preview_path)
    print(f"META_AND_PREVIEW_OK preview_bytes={sz}")
    if sz >= 1048576:
        raise SystemExit(f"preview.png too large: {sz}")


if __name__ == "__main__":
    main()
