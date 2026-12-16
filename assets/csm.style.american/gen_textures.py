#!/usr/bin/env python3
"""
Clean-room CC0-1.0 Procedural PBR Texture Atlas Generator for Citystate Metropolis Building Styles.
Author: KooshaPari
License: CC0-1.0

Generates 4-quadrant building atlases matching CSM's exact shader & tint specification:
  - albedo.png (2048x2048, RGB)
  - normal.png (2048x2048, RGB, OpenGL +Y up)
  - mask.png   (2048x2048, RGBA: R=metallic, G=AO, B=0, A=smoothness)
  - tint.png   (1024x1024, RGB: R=accent, G=roof, B=wall, black=untinted)

Quadrant layout (Blender UV space: u in [0,1] L->R, v in [0,1] B->T):
  Q1 Wall       : u [0.00, 0.50], v [0.50, 1.00] -> PNG x [0..1024],    y [0..1024]
  Q2 Accent/Trim: u [0.50, 1.00], v [0.50, 1.00] -> PNG x [1024..2048], y [0..1024]
     2A Stone/Clad : u [0.50, 0.75] -> PNG x [1024..1536] (tint R)
     2B Paint/Trim : u [0.75, 0.875]-> PNG x [1536..1792] (tint R)
     2C Dark Metal : u [0.875,0.9375]->PNG x [1792..1920] (untinted)
     2D Wood/Soffit: u [0.9375,1.00]-> PNG x [1920..2048] (untinted)
  Q3 Roof/Floor : u [0.00, 0.50], v [0.00, 0.50] -> PNG x [0..1024],    y [1024..2048] (tint G)
  Q4 Win/Doors  : u [0.50, 1.00], v [0.00, 0.50] -> PNG x [1024..2048], y [1024..2048] (untinted)
     4A Upper Win  : u [0.50, 0.75], v [0.25, 0.50] -> PNG x [1024..1536], y [1024..1536]
     4B Tall Win   : u [0.75, 1.00], v [0.25, 0.50] -> PNG x [1536..2048], y [1024..1536]
     4C Storefront : u [0.50, 0.75], v [0.00, 0.25] -> PNG x [1024..1536], y [1536..2048]
     4D Entry Door : u [0.75, 1.00], v [0.00, 0.25] -> PNG x [1536..2048], y [1536..2048]
"""
import os
import sys
import numpy as np
from PIL import Image


def hash_noise(h, w, seed, scale=1):
    rng = np.random.default_rng(seed)
    gh = max(2, h // scale)
    gw = max(2, w // scale)
    grid = rng.uniform(0.0, 1.0, (gh, gw)).astype(np.float32)
    img = Image.fromarray((grid * 255).astype(np.uint8), mode="L").resize((w, h), Image.Resampling.BILINEAR)
    return np.asarray(img, dtype=np.float32) / 255.0


def fbm_noise(h, w, seed, octaves=(64, 32, 16, 8, 4)):
    acc = np.zeros((h, w), dtype=np.float32)
    weight = 0.0
    amp = 1.0
    for idx, sc in enumerate(octaves):
        acc += amp * hash_noise(h, w, seed + idx * 131, scale=sc)
        weight += amp
        amp *= 0.5
    return acc / weight


def height_to_normal(height, strength=3.0):
    """Convert 2D float heightfield [0,1] to OpenGL tangent-space normal map (uint8 RGB, +Y up)."""
    # Wrap-safe central differences
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    # In image coords, +y is DOWN; in OpenGL normal map, +G is UP -> negate dy
    nx = -dx
    ny = dy
    nz = np.ones_like(height, dtype=np.float32)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    nx *= inv_len
    ny *= inv_len
    nz *= inv_len
    out = np.empty((height.shape[0], height.shape[1], 3), dtype=np.uint8)
    out[..., 0] = np.clip((nx * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    out[..., 1] = np.clip((ny * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    out[..., 2] = np.clip((nz * 0.5 + 0.5) * 255.0, 0, 255).astype(np.uint8)
    return out


def make_window_tile(size, style, kind, seed):
    """
    Generate a single 512x512 architectural window/door tile.
    Returns: (albedo_rgb, height, metallic, ao, smoothness) all float32 [0,1].
    kind in ('upper', 'tall', 'storefront', 'door')
    """
    H = W = size
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    u = xx / W  # 0..1 L->R
    v = yy / H  # 0..1 T->B

    n_fine = fbm_noise(H, W, seed + 17, octaves=(32, 16, 8, 4))
    n_room = fbm_noise(H, W, seed + 53, octaves=(64, 32, 16))

    # Base glass interior color (dark reflective slate-blue/warm interior gradient)
    if style == "american":
        frame_col = np.array([0.16, 0.15, 0.14], dtype=np.float32)  # dark bronze
        glass_top = np.array([0.11, 0.14, 0.19], dtype=np.float32)
        glass_bot = np.array([0.24, 0.27, 0.32], dtype=np.float32)
        warm_tint = np.array([0.55, 0.44, 0.30], dtype=np.float32)
    elif style == "european":
        frame_col = np.array([0.22, 0.21, 0.20], dtype=np.float32)  # Parisian charcoal/off-white sash
        glass_top = np.array([0.10, 0.13, 0.17], dtype=np.float32)
        glass_bot = np.array([0.26, 0.29, 0.34], dtype=np.float32)
        warm_tint = np.array([0.62, 0.52, 0.36], dtype=np.float32)
    else:  # eastasian
        frame_col = np.array([0.18, 0.20, 0.22], dtype=np.float32)  # gunmetal aluminum
        glass_top = np.array([0.09, 0.14, 0.20], dtype=np.float32)
        glass_bot = np.array([0.22, 0.30, 0.38], dtype=np.float32)
        warm_tint = np.array([0.58, 0.50, 0.36], dtype=np.float32)

    albedo = np.zeros((H, W, 3), dtype=np.float32)
    # Vertical sky reflection + interior depth
    grad = np.clip((v - 0.1) * 1.1, 0.0, 1.0)[..., None]
    albedo = glass_top * (1.0 - grad) + glass_bot * grad

    # Subtle interior room furniture/blinds suggestion
    if kind in ("upper", "tall"):
        # Blinds in upper 30% of pane
        blinds = ((v < 0.34) & ((np.sin(v * H * 0.55) > 0.15))).astype(np.float32)
        albedo = albedo * (1.0 - 0.28 * blinds[..., None]) + np.array([0.42, 0.41, 0.39]) * (0.28 * blinds[..., None])
        # Subtle warm lit room glow in lower half
        glow = np.clip((n_room - 0.45) * 1.4, 0.0, 0.35) * np.clip((v - 0.35) * 1.5, 0.0, 1.0)
        albedo = albedo * (1.0 - glow[..., None]) + warm_tint * glow[..., None]
        # Diagonal sky reflection streak
        refl = np.exp(-((u * 0.8 + v * 0.6 - 0.65) ** 2) / 0.012) * 0.18
        albedo = np.clip(albedo + refl[..., None], 0.0, 1.0)
    elif kind == "storefront":
        # Warm lit commercial interior with shelving silhouettes
        glow = (0.38 + 0.22 * n_room) * np.clip(1.1 - v * 0.5, 0.3, 1.0)
        albedo = albedo * 0.45 + warm_tint * glow[..., None]
        refl = np.exp(-((u * 0.9 + v * 0.4 - 0.55) ** 2) / 0.015) * 0.22
        albedo = np.clip(albedo + refl[..., None], 0.0, 1.0)
    else:  # door
        # Warm lobby glass + solid lower door panels
        glow = 0.28 + 0.18 * n_room
        albedo = albedo * 0.55 + warm_tint * glow[..., None]

    height = np.full((H, W), 0.15, dtype=np.float32)  # recessed glass
    metallic = np.full((H, W), 0.12, dtype=np.float32)
    ao = np.full((H, W), 0.92, dtype=np.float32)
    smoothness = np.full((H, W), 0.90, dtype=np.float32)  # glossy glass

    # Build frame mask
    frame = np.zeros((H, W), dtype=bool)
    bw = 0.055  # outer perimeter frame lands cleanly on quad borders!
    frame |= (u < bw) | (u > 1.0 - bw) | (v < bw) | (v > 1.0 - bw)

    if kind == "upper":
        if style == "american":
            # Double-hung sash: thick center horizontal meeting rail + vertical center mullion
            frame |= (np.abs(v - 0.50) < 0.028)
            frame |= (np.abs(u - 0.50) < 0.022)
        elif style == "european":
            # Tall French casement: central vertical stile + 2 fine horizontal muntins + cream inner frame
            frame |= (np.abs(u - 0.50) < 0.028)
            frame |= (np.abs(v - 0.35) < 0.014) | (np.abs(v - 0.68) < 0.014)
        else:  # eastasian
            # Wide sliding aluminum window: 2 vertical tracks + slim transom
            frame |= (np.abs(u - 0.34) < 0.018) | (np.abs(u - 0.66) < 0.018)
            frame |= (np.abs(v - 0.24) < 0.016)
    elif kind == "tall":
        # Tall balcony door / feature window with transom + vertical divisions
        frame |= (np.abs(v - 0.22) < 0.024)
        frame |= (np.abs(u - 0.50) < 0.024)
        frame |= (v > 0.90)  # bottom threshold rail
    elif kind == "storefront":
        # Storefront glazing: transom bar at v=0.25, vertical mullions at 0.33/0.67, kickplate at bottom
        frame |= (np.abs(v - 0.25) < 0.026)
        frame |= (np.abs(u - 0.33) < 0.022) | (np.abs(u - 0.67) < 0.022)
        frame |= (v > 0.86)  # solid kickplate
    elif kind == "door":
        # Double entry door: transom at v=0.22, center stile, solid lower panels (v > 0.62)
        frame |= (np.abs(v - 0.22) < 0.032)
        frame |= (np.abs(u - 0.50) < 0.030)
        frame |= (v > 0.64)
        # Door handles (bright brass/steel vertical bars near center)
        handle = ((np.abs(u - 0.44) < 0.012) | (np.abs(u - 0.56) < 0.012)) & (v > 0.46) & (v < 0.62)
        albedo[handle] = np.array([0.75, 0.68, 0.52], dtype=np.float32) if style != "eastasian" else np.array([0.76, 0.78, 0.80], dtype=np.float32)
        metallic[handle] = 0.90
        smoothness[handle] = 0.78
        height[handle] = 0.92

    # Apply frame shading
    albedo[frame] = frame_col * (0.90 + 0.18 * n_fine[frame, None])
    height[frame] = 0.80
    metallic[frame] = 0.55 if style != "european" else 0.30
    ao[frame] = 0.88
    smoothness[frame] = 0.42

    # Soft AO shadow inside glass edges next to frame
    inner_edge = (~frame) & ((u < bw + 0.035) | (u > 1.0 - bw - 0.035) | (v < bw + 0.045) | (v > 1.0 - bw - 0.030))
    ao[inner_edge] = 0.62
    albedo[inner_edge] *= 0.78

    return albedo, height, metallic, ao, smoothness


def generate_style_textures(style, out_source_dir):
    os.makedirs(out_source_dir, exist_ok=True)
    S = 2048
    Q = 1024

    albedo = np.zeros((S, S, 3), dtype=np.float32)
    height = np.full((S, S), 0.5, dtype=np.float32)
    metallic = np.zeros((S, S), dtype=np.float32)
    ao = np.ones((S, S), dtype=np.float32)
    smoothness = np.full((S, S), 0.30, dtype=np.float32)
    tint = np.zeros((S, S, 3), dtype=np.uint8)

    seed_map = {"american": 101, "european": 202, "eastasian": 303}
    seed = seed_map[style]

    # ------------------------------------------------------------------
    # Q1: WALL MATERIAL (PNG y=0..1024, x=0..1024) — Tint = BLUE (wall)
    # ------------------------------------------------------------------
    n1 = fbm_noise(Q, Q, seed + 1, octaves=(64, 32, 16, 8, 4))
    n2 = fbm_noise(Q, Q, seed + 2, octaves=(16, 8, 4))
    yy, xx = np.mgrid[0:Q, 0:Q]

    if style == "american":
        # Running-bond brick (32 courses x 16 bricks per 6m tile)
        rows = 32
        cols = 16
        rh = Q // rows
        cw = Q // cols
        row_idx = yy // rh
        x_shift = (xx + (row_idx % 2) * (cw // 2)) % Q
        col_idx = x_shift // cw
        ly = yy % rh
        lx = x_shift % cw
        mortar = (ly < 3) | (lx < 3)

        # Deterministic per-brick luminance variation
        brick_hash = ((row_idx * 73856093) ^ (col_idx * 19349663) ^ (seed * 83492791)) & 0xFFFF
        brick_var = (brick_hash.astype(np.float32) / 65535.0) * 0.16 - 0.08
        base = np.clip(0.76 + brick_var + (n1 - 0.5) * 0.08 + (n2 - 0.5) * 0.05, 0.52, 0.94)
        w_rgb = np.stack([base, base * 0.98, base * 0.96], axis=-1)
        # Lighter mortar
        w_rgb[mortar] = np.array([0.84, 0.83, 0.81], dtype=np.float32)
        w_h = np.where(mortar, 0.22, 0.72 + (n2 - 0.5) * 0.12).astype(np.float32)
        w_ao = np.where(mortar, 0.68, 0.95).astype(np.float32)
        w_sm = np.where(mortar, 0.16, 0.26).astype(np.float32)
    elif style == "european":
        # Parisian Haussmann dressed limestone ashlar (12 courses x 6 blocks per 6m tile)
        rows = 12
        cols = 6
        rh = Q // rows
        cw = Q // cols
        row_idx = yy // rh
        x_shift = (xx + (row_idx % 2) * (cw // 2)) % Q
        col_idx = x_shift // cw
        ly = yy % rh
        lx = x_shift % cw
        joint = (ly < 4) | (lx < 3)
        bevel = (ly == 4) | (ly == rh - 1) | (lx == 3) | (lx == cw - 1)

        blk_hash = ((row_idx * 2654435761) ^ (col_idx * 2246822519)) & 0xFFFF
        blk_var = (blk_hash.astype(np.float32) / 65535.0) * 0.07 - 0.035
        base = np.clip(0.83 + blk_var + (n1 - 0.5) * 0.07 + (n2 - 0.5) * 0.04, 0.65, 0.95)
        w_rgb = np.stack([base, base * 0.99, base * 0.96], axis=-1)
        w_rgb[joint] *= 0.80
        w_h = np.where(joint, 0.25, np.where(bevel, 0.55, 0.78 + (n2 - 0.5) * 0.08)).astype(np.float32)
        w_ao = np.where(joint, 0.65, 0.96).astype(np.float32)
        w_sm = np.full((Q, Q), 0.28, dtype=np.float32)
    else:  # eastasian
        # Contemporary East Asian architectural ceramic rainscreen tiles (48x24 fine tiles + 4m expansion joints)
        rows = 48
        cols = 24
        rh = Q // rows
        cw = Q // cols
        row_idx = yy // rh
        col_idx = xx // cw
        ly = yy % rh
        lx = xx % cw
        grout = (ly < 2) | (lx < 2)
        exp_joint = (yy % (Q // 4) < 4) | (xx % (Q // 2) < 4)

        tile_hash = ((row_idx * 91815541) ^ (col_idx * 45192837)) & 0xFFFF
        tile_var = (tile_hash.astype(np.float32) / 65535.0) * 0.06 - 0.03
        base = np.clip(0.80 + tile_var + (n1 - 0.5) * 0.06, 0.64, 0.94)
        w_rgb = np.stack([base * 0.98, base * 0.99, base], axis=-1)
        w_rgb[grout] *= 0.88
        w_rgb[exp_joint] *= 0.74
        w_h = np.where(exp_joint, 0.18, np.where(grout, 0.42, 0.76 + (n2 - 0.5) * 0.05)).astype(np.float32)
        w_ao = np.where(exp_joint, 0.62, np.where(grout, 0.84, 0.97)).astype(np.float32)
        w_sm = np.where(grout | exp_joint, 0.20, 0.46).astype(np.float32)

    albedo[0:Q, 0:Q] = w_rgb
    height[0:Q, 0:Q] = w_h
    ao[0:Q, 0:Q] = w_ao
    smoothness[0:Q, 0:Q] = w_sm
    tint[0:Q, 0:Q] = [0, 0, 255]  # BLUE = wall tint

    # ------------------------------------------------------------------
    # Q2: ACCENT & TRIM (PNG y=0..1024, x=1024..2048)
    # ------------------------------------------------------------------
    n_acc = fbm_noise(Q, Q, seed + 11, octaves=(32, 16, 8, 4))
    # 2A: Stone / cladding / cornice band (x=1024..1536) -> Tint RED
    w2a = 512
    yy_a, xx_a = np.mgrid[0:Q, 0:w2a]
    band_joint = (yy_a % 128 < 4) | (xx_a % 256 < 3)
    a_base = np.clip(0.78 + (n_acc[:, :w2a] - 0.5) * 0.09, 0.60, 0.94)
    a_rgb = np.stack([a_base, a_base * 0.99, a_base * 0.97], axis=-1)
    a_rgb[band_joint] *= 0.82
    albedo[0:Q, 1024:1536] = a_rgb
    height[0:Q, 1024:1536] = np.where(band_joint, 0.30, 0.74 + (n_acc[:, :w2a] - 0.5) * 0.08)
    ao[0:Q, 1024:1536] = np.where(band_joint, 0.72, 0.96)
    smoothness[0:Q, 1024:1536] = 0.34
    tint[0:Q, 1024:1536] = [255, 0, 0]  # RED = accent tint

    # 2B: Smooth painted trim / fascia / spandrel (x=1536..1792) -> Tint RED
    p_base = np.clip(0.80 + (n_acc[:, 512:768] - 0.5) * 0.05, 0.68, 0.92)
    albedo[0:Q, 1536:1792] = np.stack([p_base, p_base, p_base], axis=-1)
    height[0:Q, 1536:1792] = 0.65
    ao[0:Q, 1536:1792] = 0.96
    smoothness[0:Q, 1536:1792] = 0.45
    tint[0:Q, 1536:1792] = [255, 0, 0]  # RED = accent tint

    # 2C: Dark architectural metal (mullions, railings, copings, fins) (x=1792..1920) -> UNTINTED
    m_base = np.clip(0.20 + (n_acc[:, 768:896] - 0.5) * 0.05, 0.14, 0.28)
    if style == "american":
        m_rgb = np.stack([m_base * 1.05, m_base * 0.98, m_base * 0.92], axis=-1)  # dark bronze
    elif style == "european":
        m_rgb = np.stack([m_base * 0.92, m_base * 0.94, m_base * 0.98], axis=-1)  # wrought iron
    else:
        m_rgb = np.stack([m_base * 0.95, m_base * 1.00, m_base * 1.08], axis=-1)  # gunmetal aluminum
    albedo[0:Q, 1792:1920] = m_rgb
    height[0:Q, 1792:1920] = 0.60
    metallic[0:Q, 1792:1920] = 0.78
    ao[0:Q, 1792:1920] = 0.94
    smoothness[0:Q, 1792:1920] = 0.64
    tint[0:Q, 1792:1920] = [0, 0, 0]

    # 2D: Warm architectural wood / soffit / door panel (x=1920..2048) -> UNTINTED
    yy_w, xx_w = np.mgrid[0:Q, 0:128]
    grain = np.sin(xx_w * 0.55 + n_acc[:, 896:1024] * 6.0) * 0.05
    plank = (xx_w % 32 < 2)
    wd = np.clip(0.46 + grain + (n_acc[:, 896:1024] - 0.5) * 0.08, 0.28, 0.65)
    wd_rgb = np.stack([wd * 1.12, wd * 0.82, wd * 0.56], axis=-1)
    wd_rgb[plank] *= 0.72
    albedo[0:Q, 1920:2048] = wd_rgb
    height[0:Q, 1920:2048] = np.where(plank, 0.35, 0.65)
    ao[0:Q, 1920:2048] = np.where(plank, 0.75, 0.95)
    smoothness[0:Q, 1920:2048] = 0.38
    tint[0:Q, 1920:2048] = [0, 0, 0]

    # ------------------------------------------------------------------
    # Q3: ROOF & FLOOR MATERIAL (PNG y=1024..2048, x=0..1024) — Tint = GREEN (roof)
    # ------------------------------------------------------------------
    n_rf = fbm_noise(Q, Q, seed + 23, octaves=(64, 32, 16, 8, 4))
    if style == "american":
        # Rolled bitumen membrane + lap seams + subtle aggregate
        seam = (xx % 128 < 3) | (yy % 256 < 2)
        r_base = np.clip(0.56 + (n_rf - 0.5) * 0.14, 0.36, 0.76)
        r_rgb = np.stack([r_base, r_base, r_base], axis=-1)
        r_rgb[seam] *= 0.85
        r_h = np.where(seam, 0.64, 0.48 + (n_rf - 0.5) * 0.16)
        r_met = np.zeros((Q, Q), dtype=np.float32)
        r_sm = np.full((Q, Q), 0.22, dtype=np.float32)
    elif style == "european":
        # Parisian standing-seam zinc roofing (vertical raised batten ribs every 64px)
        rib = (xx % 64 < 6)
        rib_hi = (xx % 64 >= 1) & (xx % 64 <= 4)
        r_base = np.clip(0.62 + (n_rf - 0.5) * 0.10, 0.45, 0.80)
        r_rgb = np.stack([r_base * 0.95, r_base * 0.98, r_base * 1.03], axis=-1)
        r_rgb[rib] *= 0.86
        r_rgb[rib_hi] *= 1.14
        r_h = np.where(rib_hi, 0.88, np.where(rib, 0.65, 0.42 + (n_rf - 0.5) * 0.05))
        r_met = np.full((Q, Q), 0.52, dtype=np.float32)
        r_sm = np.full((Q, Q), 0.48, dtype=np.float32)
    else:  # eastasian
        # Modular rooftop waterproof concrete paver tiles
        paver_joint = (xx % 64 < 3) | (yy % 64 < 3)
        r_base = np.clip(0.68 + (n_rf - 0.5) * 0.10, 0.50, 0.84)
        r_rgb = np.stack([r_base, r_base, r_base], axis=-1)
        r_rgb[paver_joint] *= 0.78
        r_h = np.where(paver_joint, 0.28, 0.68 + (n_rf - 0.5) * 0.08)
        r_met = np.zeros((Q, Q), dtype=np.float32)
        r_sm = np.full((Q, Q), 0.30, dtype=np.float32)

    albedo[Q:S, 0:Q] = r_rgb
    height[Q:S, 0:Q] = r_h
    metallic[Q:S, 0:Q] = r_met
    ao[Q:S, 0:Q] = np.clip(0.86 + (r_h - 0.5) * 0.25, 0.65, 1.0)
    smoothness[Q:S, 0:Q] = r_sm
    tint[Q:S, 0:Q] = [0, 255, 0]  # GREEN = roof tint

    # ------------------------------------------------------------------
    # Q4: WINDOW & DOOR SHEET (PNG y=1024..2048, x=1024..2048) — UNTINTED
    # ------------------------------------------------------------------
    tiles = [
        ("upper",      1024, 1024, seed + 41),
        ("tall",       1024, 1536, seed + 42),
        ("storefront", 1536, 1024, seed + 43),
        ("door",       1536, 1536, seed + 44),
    ]
    for kind, y0, x0, tseed in tiles:
        ta, th, tm, tao, tsm = make_window_tile(512, style, kind, tseed)
        albedo[y0:y0 + 512, x0:x0 + 512] = ta
        height[y0:y0 + 512, x0:x0 + 512] = th
        metallic[y0:y0 + 512, x0:x0 + 512] = tm
        ao[y0:y0 + 512, x0:x0 + 512] = tao
        smoothness[y0:y0 + 512, x0:x0 + 512] = tsm
    tint[Q:S, Q:S] = [0, 0, 0]

    # Save albedo.png (2048x2048 RGB)
    albedo_u8 = np.clip(albedo * 255.0, 0, 255).astype(np.uint8)
    Image.fromarray(albedo_u8, mode="RGB").save(os.path.join(out_source_dir, "albedo.png"), optimize=True)

    # Save normal.png (2048x2048 RGB, OpenGL +Y up)
    normal_u8 = height_to_normal(height, strength=3.2)
    Image.fromarray(normal_u8, mode="RGB").save(os.path.join(out_source_dir, "normal.png"), optimize=True)

    # Save mask.png (2048x2048 RGBA: R=metallic, G=AO, B=0, A=smoothness)
    mask_u8 = np.zeros((S, S, 4), dtype=np.uint8)
    mask_u8[..., 0] = np.clip(metallic * 255.0, 0, 255).astype(np.uint8)
    mask_u8[..., 1] = np.clip(ao * 255.0, 0, 255).astype(np.uint8)
    mask_u8[..., 2] = 0
    mask_u8[..., 3] = np.clip(smoothness * 255.0, 0, 255).astype(np.uint8)
    Image.fromarray(mask_u8, mode="RGBA").save(os.path.join(out_source_dir, "mask.png"), optimize=True)

    # Save tint.png (1024x1024 RGB, nearest-neighbor to keep crisp untinted borders)
    tint_img = Image.fromarray(tint, mode="RGB").resize((1024, 1024), Image.Resampling.NEAREST)
    tint_img.save(os.path.join(out_source_dir, "tint.png"), optimize=True)

    print(f"[OK] Generated PBR atlas for {style} -> {out_source_dir}")


if __name__ == "__main__":
    if len(sys.argv) == 3:
        generate_style_textures(sys.argv[1], sys.argv[2])
    else:
        base = r"C:\Users\koosh\CodeProjects\csm-styles-stage"
        for s in ("american", "european", "eastasian"):
            generate_style_textures(s, os.path.join(base, f"csm.style.{s}", "Source"))
