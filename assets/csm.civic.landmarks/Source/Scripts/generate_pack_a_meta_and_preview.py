"""
Writes mod.json, 8 CSM prop item Source/<item>.json definitions, and composites
a crisp title header/footer onto the Blender-rendered 1024x1024 preview.png (< 1 MB).
Author: KooshaPari | License: CC0-1.0
"""

import json
import os
import sys
from PIL import Image, ImageDraw, ImageFont

MOD_ID = "c5a70001e4b84d92a31c7f8e2b6d904a"

ITEMS = [
    "civic_city_hall",
    "civic_courthouse",
    "civic_central_bank",
    "civic_market_hall",
    "civic_logistics_hub",
    "civic_clinic",
    "civic_wte_plant",
    "defense_radar_pad",
]


def load_font(size: int):
    for cand in [
        r"C:\Windows\Fonts\segoeuib.ttf",
        r"C:\Windows\Fonts\segoeui.ttf",
        r"C:\Windows\Fonts\arialbd.ttf",
        r"C:\Windows\Fonts\arial.ttf",
    ]:
        if os.path.exists(cand):
            return ImageFont.truetype(cand, size)
    return ImageFont.load_default()


def main():
    mod_root = sys.argv[1]
    raw_render = sys.argv[2]

    source_dir = os.path.join(mod_root, "Source")
    os.makedirs(source_dir, exist_ok=True)

    # 1. Write mod.json
    mod_json = {
        "id": MOD_ID,
        "title": "CSM: World Styles & Civic Variety — Pack A (Civic, Statecraft & Defense Landmarks)",
        "description": (
            "Eight clean-room original civic, statecraft, infrastructure, and defense landmark props "
            "for Citystate Metropolis: City Hall, Courthouse, Central Bank, Covered Farmers' Market, "
            "Logistics Hub, Neighborhood Clinic, Clean Waste-to-Energy Plant, and Combined-Arms Radar "
            "& Air-Defense Pad. Includes LOD1 far models. CC0-1.0 by KooshaPari."
        ),
        "author": "KooshaPari",
        "version": "1.0",
        "workshopId": "",
        "visibility": "private",
        "dependencies": [],
    }
    with open(os.path.join(mod_root, "mod.json"), "w", encoding="utf-8") as f:
        json.dump(mod_json, f, indent=2)

    # 2. Write 8 Source/<item>.json item definitions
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

    # 3. Overlay crisp architectural banner on 1024x1024 Blender render -> preview.png (< 1 MB)
    img = Image.open(raw_render).convert("RGBA")
    if img.size != (1024, 1024):
        img = img.resize((1024, 1024), Image.Resampling.LANCZOS)

    overlay = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    # Top banner
    draw.rectangle([0, 0, 1024, 138], fill=(14, 22, 34, 218))
    draw.rectangle([0, 134, 1024, 138], fill=(214, 168, 78, 255))
    # Bottom strip
    draw.rectangle([0, 944, 1024, 1024], fill=(14, 22, 34, 218))
    draw.rectangle([0, 944, 1024, 947], fill=(214, 168, 78, 255))

    img = Image.alpha_composite(img, overlay).convert("RGB")
    draw = ImageDraw.Draw(img)

    f_title = load_font(38)
    f_sub = load_font(22)
    f_foot = load_font(19)

    draw.text((36, 26), "CSM: WORLD STYLES & CIVIC VARIETY", fill=(245, 247, 250), font=f_title)
    draw.text((38, 82), "PACK A  |  CIVIC, STATECRAFT & DEFENSE LANDMARKS  (8 PROPS + LOD1)", fill=(214, 178, 102), font=f_sub)
    draw.text(
        (36, 970),
        "City Hall · Courthouse · Central Bank · Market Hall · Logistics Hub · Clinic · WtE Plant · Radar Pad   |   CC0-1.0 KooshaPari",
        fill=(210, 220, 232),
        font=f_foot,
    )

    preview_path = os.path.join(mod_root, "preview.png")
    img.save(preview_path, format="PNG", optimize=True)
    sz = os.path.getsize(preview_path)
    # Ensure strictly under 1 MB (1,048,576 bytes) per CSM AGENTS.md
    if sz >= 1000000:
        img = img.quantize(colors=256, method=Image.Quantize.MEDIANCUT)
        img.save(preview_path, format="PNG", optimize=True)
        sz = os.path.getsize(preview_path)
    assert sz < 1048576, f"preview.png too large: {sz} bytes"
    print(f"META_AND_PREVIEW_OK preview_bytes={sz}")


if __name__ == "__main__":
    main()
