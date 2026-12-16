#!/usr/bin/env python3
"""
Reproducible generator for Workshop-ready 1024x1024 preview.png thumbnails
for all 6 owned code mods in CSM Optimality Suite.

Clean-room original geometric vector/emblem artwork rendered at 2x (2048x2048)
and downsampled with LANCZOS for crisp anti-aliasing, saved as optimized PNG (< 1 MB).
"""

from __future__ import annotations

import math
import os
from pathlib import Path
from typing import Callable, Tuple

from PIL import Image, ImageDraw, ImageFilter, ImageFont

# Canvas dimensions (2x supersampling -> final 1024x1024)
FINAL_SIZE = 1024
SCALE = 2
W = FINAL_SIZE * SCALE
H = FINAL_SIZE * SCALE


def load_font(candidates: list[str], size: int) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    font_dirs = [
        Path(r"C:\Windows\Fonts"),
        Path("/usr/share/fonts/truetype/dejavu"),
        Path("/usr/share/fonts/truetype/liberation"),
        Path("/System/Library/Fonts"),
    ]
    for name in candidates:
        for d in font_dirs:
            p = d / name
            if p.is_file():
                return ImageFont.truetype(str(p), size=size)
    return ImageFont.load_default()


def hex_to_rgba(h: str, alpha: int = 255) -> Tuple[int, int, int, int]:
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), alpha)


def draw_background(accent_hex: str, accent_light_hex: str) -> Image.Image:
    # Dark slate gradient background
    bg = Image.new("RGBA", (W, H), (10, 14, 24, 255))
    px = bg.load()
    top_r, top_g, top_b = 11, 16, 28
    bot_r, bot_g, bot_b = 17, 24, 39
    for y in range(H):
        t = y / (H - 1)
        r = int(top_r + (bot_r - top_r) * t)
        g = int(top_g + (bot_g - top_g) * t)
        b = int(top_b + (bot_b - top_b) * t)
        for x in range(W):
            px[x, y] = (r, g, b, 255)

    # Radial glow behind emblem
    glow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gdraw = ImageDraw.Draw(glow)
    cx, cy = W // 2, int(H * 0.43)
    ar, ag, ab, _ = hex_to_rgba(accent_hex)
    for radius, alpha in [(680, 18), (520, 28), (380, 42), (240, 56)]:
        gdraw.ellipse((cx - radius, cy - radius, cx + radius, cy + radius), fill=(ar, ag, ab, alpha))
    glow = glow.filter(ImageFilter.GaussianBlur(radius=90))
    bg = Image.alpha_composite(bg, glow)

    # Subtle architectural grid
    grid = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    draw = ImageDraw.Draw(grid)
    step = 128
    for x in range(step, W, step):
        draw.line([(x, 0), (x, H)], fill=(148, 163, 184, 16), width=2)
    for y in range(step, H, step):
        draw.line([(0, y), (W, y)], fill=(148, 163, 184, 16), width=2)

    # Subtle diagonal corner accents
    draw.line([(0, 260), (260, 0)], fill=hex_to_rgba(accent_hex, 36), width=3)
    draw.line([(W - 260, H), (W, H - 260)], fill=hex_to_rgba(accent_hex, 36), width=3)

    # Outer frame border
    pad = 44
    draw.rounded_rectangle(
        (pad, pad, W - pad, H - pad),
        radius=48,
        outline=hex_to_rgba(accent_light_hex, 64),
        width=4,
    )
    return Image.alpha_composite(bg, grid)


def draw_statecraft_emblem(draw: ImageDraw.ImageDraw, cx: int, cy: int, accent: str, light: str) -> None:
    c_main = hex_to_rgba(accent, 255)
    c_light = hex_to_rgba(light, 255)
    c_soft = hex_to_rgba(accent, 75)
    c_fill = hex_to_rgba(accent, 30)

    # Political compass outer ring + 4 quadrants
    r = 320
    draw.ellipse((cx - r, cy - r, cx + r, cy + r), fill=c_fill, outline=c_main, width=10)
    draw.ellipse((cx - r + 38, cy - r + 38, cx + r - 38, cy + r - 38), outline=c_soft, width=4)

    # Quadrant axes
    draw.line([(cx - r - 36, cy), (cx + r + 36, cy)], fill=c_soft, width=6)
    draw.line([(cx, cy - r - 36), (cx, cy + r + 36)], fill=c_soft, width=6)

    # Classical civic pediment + 4 columns (Statecraft / Central Bank)
    roof = [(cx, cy - 175), (cx - 195, cy - 75), (cx + 195, cy - 75)]
    draw.polygon(roof, fill=hex_to_rgba(accent, 55), outline=c_light, width=8)
    draw.rounded_rectangle((cx - 210, cy + 125, cx + 210, cy + 165), radius=10, fill=c_main)
    draw.rounded_rectangle((cx - 185, cy - 75, cx + 185, cy - 50), radius=6, fill=c_light)

    for dx in (-135, -45, 45, 135):
        draw.rounded_rectangle(
            (cx + dx - 18, cy - 45, cx + dx + 18, cy + 122),
            radius=6,
            fill=hex_to_rgba(light, 210),
            outline=c_main,
            width=4,
        )

    # Central compass diamond emblem on pediment
    d = 34
    draw.polygon([(cx, cy - 125 - d), (cx + d, cy - 125), (cx, cy - 125 + d), (cx - d, cy - 125)], fill=c_light)


def draw_civicpulse_emblem(draw: ImageDraw.ImageDraw, cx: int, cy: int, accent: str, light: str) -> None:
    c_main = hex_to_rgba(accent, 255)
    c_light = hex_to_rgba(light, 255)
    c_soft = hex_to_rgba(accent, 85)
    c_fill = hex_to_rgba(accent, 28)

    # Hexagonal telemetry frame
    r = 335
    hex_pts = [(cx + r * math.cos(math.radians(60 * i - 30)), cy + r * math.sin(math.radians(60 * i - 30))) for i in range(6)]
    draw.polygon(hex_pts, fill=c_fill, outline=c_main, width=10)
    r2 = 275
    hex_inner = [(cx + r2 * math.cos(math.radians(60 * i - 30)), cy + r2 * math.sin(math.radians(60 * i - 30))) for i in range(6)]
    draw.polygon(hex_inner, outline=c_soft, width=4)

    # Telemetry ECG pulse line
    wave = [
        (cx - 245, cy + 20),
        (cx - 145, cy + 20),
        (cx - 95, cy - 95),
        (cx - 40, cy + 135),
        (cx + 30, cy - 155),
        (cx + 95, cy + 85),
        (cx + 145, cy + 20),
        (cx + 245, cy + 20),
    ]
    draw.line(wave, fill=c_main, width=22, joint="curve")
    draw.line(wave, fill=c_light, width=10, joint="curve")

    # Causal graph nodes (3 nodes around top/bottom)
    nodes = [(cx - 165, cy - 145), (cx + 165, cy - 145), (cx, cy + 185)]
    draw.line([nodes[0], nodes[1]], fill=c_soft, width=5)
    draw.line([nodes[0], nodes[2]], fill=c_soft, width=5)
    draw.line([nodes[1], nodes[2]], fill=c_soft, width=5)
    for nx, ny in nodes:
        draw.ellipse((nx - 24, ny - 24, nx + 24, ny + 24), fill=(11, 16, 28, 255), outline=c_light, width=8)
        draw.ellipse((nx - 8, ny - 8, nx + 8, ny + 8), fill=c_light)


def draw_iso_box(
    draw: ImageDraw.ImageDraw,
    bx: float,
    by: float,
    w: float,
    d: float,
    h: float,
    top_c: Tuple[int, int, int, int],
    left_c: Tuple[int, int, int, int],
    right_c: Tuple[int, int, int, int],
    edge_c: Tuple[int, int, int, int],
) -> None:
    # Isometric projection helpers (30 deg)
    dx = w * 0.866
    dy = w * 0.5
    ex = d * 0.866
    ey = d * 0.5

    p_top = (bx, by - h)
    p_right = (bx + dx, by + dy - h)
    p_front = (bx + dx - ex, by + dy + ey - h)
    p_left = (bx - ex, by + ey - h)

    b_right = (bx + dx, by + dy)
    b_front = (bx + dx - ex, by + dy + ey)
    b_left = (bx - ex, by + ey)

    draw.polygon([p_top, p_right, p_front, p_left], fill=top_c, outline=edge_c, width=5)
    draw.polygon([p_left, p_front, b_front, b_left], fill=left_c, outline=edge_c, width=5)
    draw.polygon([p_right, p_front, b_front, b_right], fill=right_c, outline=edge_c, width=5)


def draw_livingblocks_emblem(draw: ImageDraw.ImageDraw, cx: int, cy: int, accent: str, light: str) -> None:
    c_main = hex_to_rgba(accent, 255)
    c_light = hex_to_rgba(light, 255)
    c_mid = hex_to_rgba(accent, 175)
    c_dark = hex_to_rgba(accent, 95)

    # Outer subtle circle
    r = 340
    draw.ellipse((cx - r, cy - r, cx + r, cy + r), fill=hex_to_rgba(accent, 22), outline=hex_to_rgba(accent, 90), width=6)

    # 5 ascending isometric city blocks (5-Cat Maturity)
    blocks = [
        (cx - 110, cy - 35, 95, 95, 110),
        (cx + 105, cy - 20, 95, 95, 165),
        (cx, cy - 90, 105, 105, 225),
        (cx - 105, cy + 95, 100, 100, 130),
        (cx + 95, cy + 105, 100, 100, 95),
    ]
    # Draw back-to-front by base y
    for bx, by, bw, bd, bh in sorted(blocks, key=lambda b: b[1]):
        draw_iso_box(draw, bx, by + 55, bw, bd, bh, c_light, c_mid, c_dark, c_main)


def draw_realeconomy_emblem(draw: ImageDraw.ImageDraw, cx: int, cy: int, accent: str, light: str) -> None:
    c_main = hex_to_rgba(accent, 255)
    c_light = hex_to_rgba(light, 255)
    c_soft = hex_to_rgba(accent, 100)

    # Outer supply-chain ring
    r = 255
    draw.ellipse((cx - r, cy - r, cx + r, cy + r), outline=c_soft, width=10)
    draw.ellipse((cx - r - 60, cy - r - 60, cx + r + 60, cy + r + 60), outline=hex_to_rgba(accent, 45), width=4)

    # 6 commodity nodes around hexagon
    pts = []
    for i in range(6):
        ang = math.radians(60 * i - 90)
        px = cx + r * math.cos(ang)
        py = cy + r * math.sin(ang)
        pts.append((px, py))

    # Spokes to center
    for px, py in pts:
        draw.line([(cx, cy), (px, py)], fill=c_soft, width=6)

    # Hexagon links
    draw.polygon(pts, outline=c_main, width=10)

    # Central logistics hub cube
    draw_iso_box(
        draw,
        cx,
        cy + 45,
        92,
        92,
        96,
        c_light,
        hex_to_rgba(accent, 200),
        hex_to_rgba(accent, 120),
        (11, 16, 28, 255),
    )

    # 6 commodity circles
    for px, py in pts:
        draw.ellipse((px - 42, py - 42, px + 42, py + 42), fill=(11, 16, 28, 255), outline=c_light, width=10)
        draw.ellipse((px - 16, py - 16, px + 16, py + 16), fill=c_main)


def draw_signalcontrol_emblem(draw: ImageDraw.ImageDraw, cx: int, cy: int, accent: str, light: str) -> None:
    c_main = hex_to_rgba(accent, 255)
    c_light = hex_to_rgba(light, 255)
    c_soft = hex_to_rgba(accent, 75)

    # Stylized road intersection cross
    road_w = 130
    draw.rounded_rectangle((cx - 330, cy - road_w // 2, cx + 330, cy + road_w // 2), radius=24, fill=(24, 34, 52, 255), outline=c_soft, width=5)
    draw.rounded_rectangle((cx - road_w // 2, cy - 330, cx + road_w // 2, cy + 330), radius=24, fill=(24, 34, 52, 255), outline=c_soft, width=5)

    # Synchronized green-wave concentric arcs left & right
    for rad in (165, 225, 285):
        draw.arc((cx - rad, cy - rad, cx + rad, cy + rad), start=-38, end=38, fill=c_main, width=10)
        draw.arc((cx - rad, cy - rad, cx + rad, cy + rad), start=142, end=218, fill=c_main, width=10)

    # Central vertical 3-light traffic signal housing
    draw.rounded_rectangle((cx - 76, cy - 205, cx + 76, cy + 205), radius=42, fill=(13, 19, 32, 255), outline=c_light, width=10)

    # Top (red-dim), Middle (amber-dim), Bottom (active green wave!)
    draw.ellipse((cx - 42, cy - 162, cx + 42, cy - 78), fill=(239, 68, 68, 120), outline=(239, 68, 68, 210), width=5)
    draw.ellipse((cx - 42, cy - 42, cx + 42, cy + 42), fill=(245, 158, 11, 130), outline=(245, 158, 11, 220), width=5)
    draw.ellipse((cx - 46, cy + 74, cx + 46, cy + 166), fill=c_main, outline=c_light, width=8)
    draw.ellipse((cx - 20, cy + 100, cx + 20, cy + 140), fill=c_light)


def draw_dynamicworld_emblem(draw: ImageDraw.ImageDraw, cx: int, cy: int, accent: str, light: str) -> None:
    c_main = hex_to_rgba(accent, 255)
    c_light = hex_to_rgba(light, 255)
    c_soft = hex_to_rgba(accent, 85)

    # 24h orbital dial
    r_outer = 325
    r_inner = 235
    draw.ellipse((cx - r_outer, cy - r_outer, cx + r_outer, cy + r_outer), fill=hex_to_rgba(accent, 26), outline=c_main, width=10)
    draw.ellipse((cx - r_inner, cy - r_inner, cx + r_inner, cy + r_inner), outline=c_soft, width=5)

    # 24 radial hour ticks
    for i in range(24):
        ang = math.radians(i * 15 - 90)
        is_cardinal = (i % 6 == 0)
        r0 = r_outer - (52 if is_cardinal else 28)
        r1 = r_outer - 8
        draw.line(
            [(cx + r0 * math.cos(ang), cy + r0 * math.sin(ang)), (cx + r1 * math.cos(ang), cy + r1 * math.sin(ang))],
            fill=c_light if is_cardinal else c_soft,
            width=12 if is_cardinal else 5,
        )

    # Day (amber sun arc) vs Night (violet crescent arc)
    draw.arc((cx - 190, cy - 190, cx + 190, cy + 190), start=195, end=345, fill=(251, 191, 36, 240), width=18)
    draw.arc((cx - 190, cy - 190, cx + 190, cy + 190), start=15, end=165, fill=c_light, width=18)

    # Central sun-and-crescent geometric icon
    draw.ellipse((cx - 95, cy - 95, cx + 95, cy + 95), fill=c_main, outline=c_light, width=8)
    draw.ellipse((cx - 32, cy - 108, cx + 112, cy + 36), fill=(13, 19, 32, 255))
    # 4 seasonal sparkle diamonds at diagonals
    for deg in (45, 135, 225, 315):
        ang = math.radians(deg)
        sx = cx + 278 * math.cos(ang)
        sy = cy + 278 * math.sin(ang)
        d = 18
        draw.polygon([(sx, sy - d), (sx + d, sy), (sx, sy + d), (sx - d, sy)], fill=c_light)


def draw_civismetropolis_emblem(draw: ImageDraw.ImageDraw, cx: int, cy: int, accent: str, light: str) -> None:
    c_main = hex_to_rgba(accent, 255)
    c_light = hex_to_rgba(light, 255)
    c_soft = hex_to_rgba(accent, 90)

    # Tactical targeting rings
    for rad, w in [(330, 8), (240, 5), (145, 4)]:
        draw.ellipse((cx - rad, cy - rad, cx + rad, cy + rad), outline=c_soft if rad != 330 else c_main, width=w)

    # Crosshair ticks
    for ang_deg in (0, 90, 180, 270):
        ang = math.radians(ang_deg)
        draw.line(
            [(cx + 215 * math.cos(ang), cy + 215 * math.sin(ang)), (cx + 365 * math.cos(ang), cy + 365 * math.sin(ang))],
            fill=c_light,
            width=10,
        )

    # Tactical armored shield
    shield = [
        (cx, cy - 215),
        (cx + 185, cy - 140),
        (cx + 165, cy + 70),
        (cx, cy + 225),
        (cx - 165, cy + 70),
        (cx - 185, cy - 140),
    ]
    draw.polygon(shield, fill=hex_to_rgba(accent, 42), outline=c_main, width=12)

    # Combined-arms double chevron inside shield
    for y_off in (-35, 45):
        chev = [
            (cx - 105, cy + y_off + 35),
            (cx, cy + y_off - 55),
            (cx + 105, cy + y_off + 35),
            (cx + 105, cy + y_off + 72),
            (cx, cy + y_off - 18),
            (cx - 105, cy + y_off + 72),
        ]
        draw.polygon(chev, fill=c_light)


MODS: list[dict] = [
    {
        "project": "Csm.Statecraft.Mod",
        "title": "CSM: STATECRAFT",
        "subtitle": "Politics \u00b7 36 Policies \u00b7 Elections \u00b7 Central Bank",
        "hotkey": "Ctrl+Shift+1",
        "accent": "#F59E0B",
        "accent_light": "#FDE68A",
        "emblem": draw_statecraft_emblem,
    },
    {
        "project": "Csm.CivicPulse.Mod",
        "title": "CSM: CIVIC PULSE",
        "subtitle": "Telemetry \u00b7 Causal UI \u00b7 MCP Bridge",
        "hotkey": "Ctrl+Shift+2",
        "accent": "#06B6D4",
        "accent_light": "#A5F3FC",
        "emblem": draw_civicpulse_emblem,
    },
    {
        "project": "Csm.LivingBlocks.Mod",
        "title": "CSM: LIVING BLOCKS",
        "subtitle": "District Placemaker \u00b7 Maturity \u00b7 Platter",
        "hotkey": "Ctrl+Shift+3",
        "accent": "#10B981",
        "accent_light": "#A7F3D0",
        "emblem": draw_livingblocks_emblem,
    },
    {
        "project": "Csm.RealEconomy.Mod",
        "title": "CSM: REAL ECONOMY",
        "subtitle": "Supply Chains \u00b7 Customs \u00b7 Lifelines",
        "hotkey": "Ctrl+Shift+4",
        "accent": "#F97316",
        "accent_light": "#FED7AA",
        "emblem": draw_realeconomy_emblem,
    },
    {
        "project": "Csm.SignalControl.Mod",
        "title": "CSM: SIGNAL CONTROL",
        "subtitle": "Burst-Safe Signals \u00b7 Green Wave \u00b7 Tolls",
        "hotkey": "Ctrl+Shift+5",
        "accent": "#22C55E",
        "accent_light": "#BBF7D0",
        "emblem": draw_signalcontrol_emblem,
    },
    {
        "project": "Csm.DynamicWorld.Mod",
        "title": "CSM: DYNAMIC WORLD",
        "subtitle": "24h Rush \u00b7 Seasons \u00b7 Festivals",
        "hotkey": "Ctrl+Shift+6",
        "accent": "#8B5CF6",
        "accent_light": "#DDD6FE",
        "emblem": draw_dynamicworld_emblem,
    },
]


def render_mod_preview(spec: dict, out_path: Path) -> None:
    accent = spec["accent"]
    accent_light = spec["accent_light"]

    img = draw_background(accent, accent_light)
    draw = ImageDraw.Draw(img)

    # Fonts (scaled 2x)
    f_kicker = load_font(["segoeuib.ttf", "arialbd.ttf", "DejaVuSans-Bold.ttf"], 42)
    f_badge = load_font(["consolab.ttf", "DejaVuSansMono-Bold.ttf", "arialbd.ttf"], 54)
    f_title = load_font(["segoeuib.ttf", "arialbd.ttf", "DejaVuSans-Bold.ttf"], 114)
    f_sub = load_font(["segoeui.ttf", "arial.ttf", "DejaVuSans.ttf"], 56)

    # Top-left suite tag
    draw.text((104, 102), "CSM OPTIMALITY SUITE", font=f_kicker, fill=(148, 163, 184, 230))
    draw.rounded_rectangle((104, 162, 260, 172), radius=5, fill=hex_to_rgba(accent, 230))

    # Top-right hotkey badge pill
    hotkey_text = spec["hotkey"]
    bbox = draw.textbbox((0, 0), hotkey_text, font=f_badge)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    pill_pad_x, pill_pad_y = 44, 24
    pill_w = tw + pill_pad_x * 2
    pill_h = th + pill_pad_y * 2
    pill_x2 = W - 104
    pill_x1 = pill_x2 - pill_w
    pill_y1 = 92
    pill_y2 = pill_y1 + pill_h
    draw.rounded_rectangle(
        (pill_x1, pill_y1, pill_x2, pill_y2),
        radius=26,
        fill=hex_to_rgba(accent, 42),
        outline=hex_to_rgba(accent_light, 220),
        width=6,
    )
    draw.text(
        (pill_x1 + pill_pad_x - bbox[0], pill_y1 + pill_pad_y - bbox[1]),
        hotkey_text,
        font=f_badge,
        fill=hex_to_rgba(accent_light, 255),
    )

    # Central geometric vector emblem
    emblem_fn: Callable = spec["emblem"]
    emblem_fn(draw, W // 2, int(H * 0.43), accent, accent_light)

    # Bottom typography panel
    panel_y1 = int(H * 0.72)
    draw.rounded_rectangle(
        (96, panel_y1, W - 96, H - 104),
        radius=36,
        fill=(10, 15, 26, 215),
        outline=hex_to_rgba(accent, 90),
        width=4,
    )

    # Mod title (centered, auto-scale if needed)
    title_text = spec["title"]
    t_size = 114
    t_font = f_title
    while True:
        tb = draw.textbbox((0, 0), title_text, font=t_font)
        if (tb[2] - tb[0]) <= (W - 280) or t_size <= 72:
            break
        t_size -= 6
        t_font = load_font(["segoeuib.ttf", "arialbd.ttf", "DejaVuSans-Bold.ttf"], t_size)
    tb = draw.textbbox((0, 0), title_text, font=t_font)
    title_x = (W - (tb[2] - tb[0])) // 2 - tb[0]
    title_y = panel_y1 + 66 - tb[1]
    draw.text((title_x, title_y), title_text, font=t_font, fill=(248, 250, 252, 255))

    # Subtitle (centered, auto-scale if needed)
    sub_text = spec["subtitle"]
    s_size = 56
    s_font = f_sub
    while True:
        sb = draw.textbbox((0, 0), sub_text, font=s_font)
        if (sb[2] - sb[0]) <= (W - 280) or s_size <= 38:
            break
        s_size -= 4
        s_font = load_font(["segoeui.ttf", "arial.ttf", "DejaVuSans.ttf"], s_size)
    sb = draw.textbbox((0, 0), sub_text, font=s_font)
    sub_x = (W - (sb[2] - sb[0])) // 2 - sb[0]
    sub_y = panel_y1 + 216 - sb[1]
    draw.text((sub_x, sub_y), sub_text, font=s_font, fill=(203, 213, 225, 240))

    # Accent underline bar inside bottom panel
    bar_w = 240
    draw.rounded_rectangle(
        (W // 2 - bar_w // 2, H - 144, W // 2 + bar_w // 2, H - 130),
        radius=7,
        fill=hex_to_rgba(accent, 235),
    )

    # Downsample 2048 -> 1024 with LANCZOS and save optimized RGB PNG (< 1 MB)
    final_img = img.convert("RGB").resize((FINAL_SIZE, FINAL_SIZE), Image.Resampling.LANCZOS)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    final_img.save(out_path, format="PNG", optimize=True, compress_level=9)

    size_bytes = out_path.stat().st_size
    if size_bytes >= 1024 * 1024:
        raise RuntimeError(f"{out_path} exceeds 1 MB ({size_bytes} bytes)")
    print(f"Generated {out_path} ({FINAL_SIZE}x{FINAL_SIZE}, {size_bytes:,} bytes)")


def main() -> None:
    repo_root = Path(__file__).resolve().parent.parent
    for spec in MODS:
        out_path = repo_root / "src" / spec["project"] / "preview.png"
        render_mod_preview(spec, out_path)


if __name__ == "__main__":
    main()
