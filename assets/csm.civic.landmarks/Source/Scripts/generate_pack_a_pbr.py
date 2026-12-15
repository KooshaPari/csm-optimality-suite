"""
Procedural CC0-1.0 Companion PBR Texture Generator for CSM Pack A
(CSM: World Styles & Civic Variety - Pack A: Civic, Statecraft & Defense Landmarks)
Author: KooshaPari
License: CC0-1.0 Universal (100% clean-room procedural generation)

Generates 1024x1024 seamless-tiled architectural reference PBR maps:
  - pack_a_civic_albedo.png (RGB)
  - pack_a_civic_normal.png (RGB, OpenGL tangent-space green-up)
  - pack_a_civic_mask.png   (RGBA: R=metallic, G=AO, B=detail, A=smoothness)
"""

import math
import os
import sys
from PIL import Image

SIZE = 1024
GRID = 4
TILE = SIZE // GRID  # 256 px per tile


def hash2(x: int, y: int, seed: int) -> float:
    n = (x * 374761393 + y * 668265263 + seed * 1442695041) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFFFF) / 16777215.0


def value_noise(fx: float, fy: float, period: int, seed: int) -> float:
    x0 = int(math.floor(fx)) % period
    y0 = int(math.floor(fy)) % period
    x1 = (x0 + 1) % period
    y1 = (y0 + 1) % period
    tx = fx - math.floor(fx)
    ty = fy - math.floor(fy)
    tx = tx * tx * (3.0 - 2.0 * tx)
    ty = ty * ty * (3.0 - 2.0 * ty)
    v00 = hash2(x0, y0, seed)
    v10 = hash2(x1, y0, seed)
    v01 = hash2(x0, y1, seed)
    v11 = hash2(x1, y1, seed)
    a = v00 + (v10 - v00) * tx
    b = v01 + (v11 - v01) * tx
    return a + (b - a) * ty


def fbm(u: float, v: float, base_freq: int, seed: int, octaves: int = 3) -> float:
    val = 0.0
    amp = 0.5
    freq = base_freq
    norm = 0.0
    for o in range(octaves):
        val += amp * value_noise(u * freq, v * freq, freq, seed + o * 97)
        norm += amp
        amp *= 0.5
        freq *= 2
    return val / norm


def clamp8(x: float) -> int:
    if x < 0.0:
        return 0
    if x > 255.0:
        return 255
    return int(x + 0.5)


def eval_tile(tc: int, tr: int, u: float, v: float):
    """Returns (r, g, b, height, metallic, ao, detail, smoothness) in 0..1."""
    idx = tr * GRID + tc
    n1 = fbm(u, v, 8, 100 + idx * 13, 3)
    n2 = fbm(u, v, 24, 500 + idx * 17, 2)

    if idx == 0:
        # Travertine limestone ashlar (City Hall / Courthouse)
        row = int(v * 8)
        off = 0.5 if (row % 2 == 1) else 0.0
        bu = (u * 4 + off) % 1.0
        bv = (v * 8) % 1.0
        seam = 1.0 if (bu < 0.025 or bu > 0.975 or bv < 0.04 or bv > 0.96) else 0.0
        h = (0.72 + 0.16 * n1 + 0.08 * n2) * (1.0 - 0.45 * seam)
        shade = 0.88 + 0.12 * hash2(int(u * 4 + off) % 4, row, 11)
        r = (0.86 * shade + 0.05 * n1) * (1.0 - 0.18 * seam)
        g = (0.82 * shade + 0.05 * n1) * (1.0 - 0.18 * seam)
        b = (0.74 * shade + 0.04 * n1) * (1.0 - 0.18 * seam)
        return r, g, b, h, 0.0, 1.0 - 0.35 * seam, 0.4, 0.25
    elif idx == 1:
        # Rusticated granite plinth (Central Bank / Courthouse base)
        row = int(v * 6)
        off = 0.5 if (row % 2 == 1) else 0.0
        bu = (u * 3 + off) % 1.0
        bv = (v * 6) % 1.0
        edge = min(bu, 1.0 - bu, bv, 1.0 - bv)
        bevel = min(1.0, edge / 0.07)
        h = 0.25 + 0.65 * bevel + 0.10 * n2
        base = 0.46 + 0.12 * n1 + 0.06 * n2
        return base * 0.98, base * 0.97, base * 0.95, h, 0.0, 0.65 + 0.35 * bevel, 0.6, 0.20
    elif idx == 2:
        # Architectural warm plaster / stucco
        h = 0.55 + 0.20 * n1 + 0.15 * n2
        r = 0.87 + 0.06 * (n1 - 0.5)
        g = 0.83 + 0.06 * (n1 - 0.5)
        b = 0.76 + 0.06 * (n1 - 0.5)
        return r, g, b, h, 0.0, 0.94, 0.3, 0.18
    elif idx == 3:
        # Patinated dome copper / civic bronze
        rib = 0.5 + 0.5 * math.sin(u * 2.0 * math.pi * 16.0)
        h = 0.50 + 0.25 * (rib ** 4) + 0.10 * n1
        patina = max(0.0, min(1.0, (n1 - 0.35) * 1.8))
        r = 0.26 * (1 - patina) + 0.36 * patina
        g = 0.42 * (1 - patina) + 0.58 * patina
        b = 0.38 * (1 - patina) + 0.50 * patina
        return r, g, b, h, 0.65 * (1 - 0.5 * patina), 0.88, 0.5, 0.55 - 0.2 * patina
    elif idx == 4:
        # Dark zinc standing-seam roofing
        seam_pos = (u * 12.0) % 1.0
        rib = 1.0 if (seam_pos < 0.08 or seam_pos > 0.92) else 0.0
        h = 0.40 + 0.45 * rib + 0.08 * n2
        base = 0.22 + 0.06 * n1 + 0.04 * rib
        return base * 0.95, base * 0.98, base * 1.04, h, 0.75, 0.92 - 0.15 * rib, 0.5, 0.52
    elif idx == 5:
        # Terracotta roof tiles (Market Hall / Courthouse)
        col = (u * 10.0) % 1.0
        row = (v * 12.0) % 1.0
        arch = math.sin(col * math.pi)
        step = 1.0 - row
        h = 0.25 + 0.45 * arch + 0.25 * step
        r = 0.66 + 0.08 * (n1 - 0.5) - 0.08 * (1.0 - step)
        g = 0.34 + 0.06 * (n1 - 0.5) - 0.05 * (1.0 - step)
        b = 0.22 + 0.04 * (n1 - 0.5)
        return r, g, b, h, 0.0, 0.78 + 0.22 * arch, 0.4, 0.24
    elif idx == 6:
        # Clean architectural precast concrete (Clinic / WtE / Radar base)
        bu = (u * 4.0) % 1.0
        bv = (v * 4.0) % 1.0
        joint = 1.0 if (bu < 0.02 or bu > 0.98 or bv < 0.02 or bv > 0.98) else 0.0
        h = 0.60 + 0.14 * n1 + 0.08 * n2 - 0.35 * joint
        c = 0.72 + 0.08 * (n1 - 0.5) - 0.12 * joint
        return c, c * 1.0, c * 0.98, h, 0.0, 0.95 - 0.3 * joint, 0.4, 0.28
    elif idx == 7:
        # Dark-framed architectural glass curtainwall
        bu = (u * 4.0) % 1.0
        bv = (v * 4.0) % 1.0
        mullion = 1.0 if (bu < 0.07 or bu > 0.93 or bv < 0.07 or bv > 0.93) else 0.0
        if mullion > 0.5:
            return 0.16, 0.18, 0.21, 0.85, 0.80, 0.90, 0.2, 0.45
        grad = 0.75 + 0.25 * (1.0 - bv) + 0.08 * (n1 - 0.5)
        return 0.14 * grad, 0.24 * grad, 0.34 * grad, 0.30, 0.15, 0.98, 0.1, 0.92
    elif idx == 8:
        # Photovoltaic solar cell array (Clinic / WtE)
        bu = (u * 6.0) % 1.0
        bv = (v * 8.0) % 1.0
        frame = 1.0 if (bu < 0.05 or bu > 0.95 or bv < 0.05 or bv > 0.95) else 0.0
        if frame > 0.5:
            return 0.72, 0.74, 0.77, 0.82, 0.85, 0.92, 0.3, 0.60
        grid_line = 1.0 if ((bu * 4) % 1.0 < 0.06) else 0.0
        r = 0.08 + 0.08 * grid_line
        g = 0.14 + 0.10 * grid_line
        b = 0.32 + 0.10 * grid_line + 0.05 * n1
        return r, g, b, 0.40, 0.35, 0.96, 0.2, 0.88
    elif idx == 9:
        # Civic red-brown masonry brick (Market Hall)
        row = int(v * 16)
        off = 0.5 if (row % 2 == 1) else 0.0
        bu = (u * 8 + off) % 1.0
        bv = (v * 16) % 1.0
        mortar = 1.0 if (bu < 0.06 or bu > 0.94 or bv < 0.10 or bv > 0.90) else 0.0
        if mortar > 0.5:
            return 0.68, 0.65, 0.60, 0.30, 0.0, 0.72, 0.5, 0.15
        vcol = hash2(int(u * 8 + off) % 8, row, 77)
        r = 0.56 + 0.12 * vcol + 0.04 * (n2 - 0.5)
        g = 0.27 + 0.07 * vcol
        b = 0.21 + 0.05 * vcol
        return r, g, b, 0.72 + 0.10 * n2, 0.0, 0.94, 0.6, 0.22
    elif idx == 10:
        # Safety hazard stripes (Logistics dock / Defense pad)
        diag = ((u + v) * 8.0) % 1.0
        yellow = 1.0 if diag < 0.5 else 0.0
        h = 0.50 + 0.08 * n2
        if yellow > 0.5:
            return 0.88 - 0.06 * n1, 0.68 - 0.05 * n1, 0.10, h, 0.05, 0.92, 0.4, 0.35
        return 0.14 + 0.04 * n1, 0.14 + 0.04 * n1, 0.15 + 0.04 * n1, h, 0.05, 0.92, 0.4, 0.30
    elif idx == 11:
        # Heavy asphalt tarmac (Logistics apron / Defense pad)
        h = 0.45 + 0.18 * n1 + 0.22 * n2
        c = 0.21 + 0.07 * (n1 - 0.5) + 0.06 * (n2 - 0.5)
        return c, c, c * 1.03, h, 0.0, 0.90, 0.8, 0.16
    elif idx == 12:
        # Corrugated white/light industrial cladding (Logistics / WtE)
        wave = 0.5 + 0.5 * math.sin(u * 2.0 * math.pi * 20.0)
        h = 0.30 + 0.55 * wave
        c = 0.82 + 0.06 * wave + 0.04 * (n1 - 0.5)
        return c, c * 1.01, c * 1.02, h, 0.55, 0.82 + 0.18 * wave, 0.3, 0.48
    elif idx == 13:
        # Anodized defense radome composite white-grey (Defense Radar)
        hex_u = (u * 6.0) % 1.0
        hex_v = (v * 6.0) % 1.0
        seam = 1.0 if (hex_u < 0.025 or hex_v < 0.025 or abs(hex_u - hex_v) < 0.025) else 0.0
        h = 0.65 - 0.28 * seam + 0.06 * n2
        c = 0.80 - 0.14 * seam + 0.04 * (n1 - 0.5)
        return c * 0.97, c * 0.99, c * 1.0, h, 0.20, 0.96 - 0.25 * seam, 0.2, 0.58
    elif idx == 14:
        # Civic plaza stone paving
        bu = (u * 6.0) % 1.0
        bv = (v * 6.0) % 1.0
        seam = 1.0 if (bu < 0.04 or bu > 0.96 or bv < 0.04 or bv > 0.96) else 0.0
        vcol = hash2(int(u * 6), int(v * 6), 31)
        h = 0.65 - 0.38 * seam + 0.10 * n2
        c = (0.58 + 0.10 * vcol) * (1.0 - 0.25 * seam)
        return c * 1.01, c * 0.99, c * 0.95, h, 0.0, 0.95 - 0.35 * seam, 0.5, 0.22
    else:
        # Civic olive-green hedge / military olive drab foliage
        h = 0.35 + 0.35 * n1 + 0.30 * n2
        r = 0.22 + 0.10 * n1 + 0.05 * n2
        g = 0.36 + 0.14 * n1 + 0.06 * n2
        b = 0.18 + 0.06 * n1
        return r, g, b, h, 0.0, 0.65 + 0.35 * n1, 0.7, 0.12


def generate_pbr(out_dir: str):
    os.makedirs(out_dir, exist_ok=True)
    albedo = Image.new("RGB", (SIZE, SIZE))
    mask = Image.new("RGBA", (SIZE, SIZE))
    normal = Image.new("RGB", (SIZE, SIZE))
    heights = [[0.0] * SIZE for _ in range(SIZE)]

    apx = albedo.load()
    mpx = mask.load()
    npx = normal.load()

    for y in range(SIZE):
        tr = y // TILE
        v = (y % TILE) / float(TILE)
        for x in range(SIZE):
            tc = x // TILE
            u = (x % TILE) / float(TILE)
            r, g, b, h, met, ao, det, sm = eval_tile(tc, tr, u, v)
            apx[x, y] = (clamp8(r * 255), clamp8(g * 255), clamp8(b * 255))
            mpx[x, y] = (clamp8(met * 255), clamp8(ao * 255), clamp8(det * 255), clamp8(sm * 255))
            heights[y][x] = h

    # Compute OpenGL tangent-space normal map (green up) via tile-clamped Sobel
    strength = 3.2
    for y in range(SIZE):
        tr = y // TILE
        y0 = tr * TILE
        y1 = y0 + TILE - 1
        ym = max(y0, y - 1)
        yp = min(y1, y + 1)
        for x in range(SIZE):
            tc = x // TILE
            x0 = tc * TILE
            x1 = x0 + TILE - 1
            xm = max(x0, x - 1)
            xp = min(x1, x + 1)
            dx = (heights[y][xp] - heights[y][xm]) * strength
            # OpenGL normal: +Y is UP in UV space, while image y increases DOWNWARD
            dy = (heights[ym][x] - heights[yp][x]) * strength
            nx, ny, nz = -dx, -dy, 1.0
            inv = 1.0 / math.sqrt(nx * nx + ny * ny + nz * nz)
            nx *= inv
            ny *= inv
            nz *= inv
            npx[x, y] = (
                clamp8((nx * 0.5 + 0.5) * 255.0),
                clamp8((ny * 0.5 + 0.5) * 255.0),
                clamp8((nz * 0.5 + 0.5) * 255.0),
            )

    albedo.save(os.path.join(out_dir, "pack_a_civic_albedo.png"), optimize=True)
    normal.save(os.path.join(out_dir, "pack_a_civic_normal.png"), optimize=True)
    mask.save(os.path.join(out_dir, "pack_a_civic_mask.png"), optimize=True)
    print("PBR_GENERATED_OK", out_dir)


if __name__ == "__main__":
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "."
    generate_pbr(out_dir)
