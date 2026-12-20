#!/usr/bin/env python3
"""
Clean-room CC0-1.0 Procedural PBR Texture Atlas Generator for CSM Era Building Styles.
Author: KooshaPari
License: CC0-1.0
"""
import os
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
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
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
    H = W = size
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    u = xx / W
    v = yy / H
    n_fine = fbm_noise(H, W, seed + 17, octaves=(32, 16, 8, 4))
    n_room = fbm_noise(H, W, seed + 53, octaves=(64, 32, 16))

    if style == "medieval":
        frame_col = np.array([0.18, 0.12, 0.08], dtype=np.float32)  # dark oak
        glass_top = np.array([0.14, 0.16, 0.14], dtype=np.float32)
        glass_bot = np.array([0.32, 0.30, 0.22], dtype=np.float32)
        warm_tint = np.array([0.72, 0.55, 0.28], dtype=np.float32)
    elif style == "industrial":
        frame_col = np.array([0.14, 0.14, 0.15], dtype=np.float32)  # cast iron
        glass_top = np.array([0.12, 0.14, 0.17], dtype=np.float32)
        glass_bot = np.array([0.28, 0.30, 0.33], dtype=np.float32)
        warm_tint = np.array([0.55, 0.48, 0.36], dtype=np.float32)
    else:  # midcentury
        frame_col = np.array([0.78, 0.79, 0.80], dtype=np.float32)  # painted steel/aluminum
        glass_top = np.array([0.10, 0.15, 0.20], dtype=np.float32)
        glass_bot = np.array([0.24, 0.32, 0.38], dtype=np.float32)
        warm_tint = np.array([0.62, 0.54, 0.40], dtype=np.float32)

    grad = np.clip((v - 0.1) * 1.1, 0.0, 1.0)[..., None]
    albedo = glass_top * (1.0 - grad) + glass_bot * grad

    if kind in ("upper", "tall"):
        glow = np.clip((n_room - 0.45) * 1.4, 0.0, 0.35) * np.clip((v - 0.35) * 1.5, 0.0, 1.0)
        albedo = albedo * (1.0 - glow[..., None]) + warm_tint * glow[..., None]
        refl = np.exp(-((u * 0.8 + v * 0.6 - 0.65) ** 2) / 0.012) * 0.18
        albedo = np.clip(albedo + refl[..., None], 0.0, 1.0)
    elif kind == "storefront":
        glow = (0.38 + 0.22 * n_room) * np.clip(1.1 - v * 0.5, 0.3, 1.0)
        albedo = albedo * 0.45 + warm_tint * glow[..., None]
        refl = np.exp(-((u * 0.9 + v * 0.4 - 0.55) ** 2) / 0.015) * 0.22
        albedo = np.clip(albedo + refl[..., None], 0.0, 1.0)
    else:
        glow = 0.28 + 0.18 * n_room
        albedo = albedo * 0.55 + warm_tint * glow[..., None]

    height = np.full((H, W), 0.15, dtype=np.float32)
    metallic = np.full((H, W), 0.08, dtype=np.float32)
    ao = np.full((H, W), 0.92, dtype=np.float32)
    smoothness = np.full((H, W), 0.86, dtype=np.float32)

    frame = np.zeros((H, W), dtype=bool)
    bw = 0.055
    frame |= (u < bw) | (u > 1.0 - bw) | (v < bw) | (v > 1.0 - bw)

    if kind == "upper":
        if style == "medieval":
            frame |= (np.abs(u - 0.50) < 0.030)
            frame |= (np.abs(v - 0.50) < 0.030)
            lead = ((np.abs(np.sin((u - v) * 16.0)) < 0.05) | (np.abs(np.sin((u + v) * 16.0)) < 0.05))
            lead = lead & (~frame)
            albedo[lead] = frame_col * 0.8
            height[lead] = 0.55
            smoothness[lead] = 0.35
        elif style == "industrial":
            frame |= (np.abs(u - 0.33) < 0.020) | (np.abs(u - 0.66) < 0.020)
            frame |= (np.abs(v - 0.35) < 0.020) | (np.abs(v - 0.65) < 0.020)
        else:
            frame |= (np.abs(u - 0.50) < 0.022)
            frame |= (np.abs(v - 0.72) < 0.018)
    elif kind == "tall":
        frame |= (np.abs(v - 0.22) < 0.024)
        frame |= (np.abs(u - 0.50) < 0.024)
        frame |= (v > 0.90)
        if style == "medieval":
            frame |= (np.abs(v - 0.55) < 0.018)
    elif kind == "storefront":
        frame |= (np.abs(v - 0.25) < 0.026)
        frame |= (np.abs(u - 0.33) < 0.022) | (np.abs(u - 0.67) < 0.022)
        frame |= (v > 0.86)
    elif kind == "door":
        frame |= (np.abs(v - 0.22) < 0.032)
        frame |= (np.abs(u - 0.50) < 0.030)
        frame |= (v > 0.64)
        handle = ((np.abs(u - 0.44) < 0.012) | (np.abs(u - 0.56) < 0.012)) & (v > 0.46) & (v < 0.62)
        albedo[handle] = np.array([0.65, 0.58, 0.35], dtype=np.float32)
        metallic[handle] = 0.85
        smoothness[handle] = 0.72
        height[handle] = 0.92

    albedo[frame] = frame_col * (0.90 + 0.18 * n_fine[frame, None])
    height[frame] = 0.82
    metallic[frame] = 0.15 if style == "medieval" else (0.65 if style == "industrial" else 0.55)
    ao[frame] = 0.86
    smoothness[frame] = 0.28 if style == "medieval" else 0.45

    inner_edge = (~frame) & ((u < bw + 0.035) | (u > 1.0 - bw - 0.035) | (v < bw + 0.045) | (v > 1.0 - bw - 0.030))
    ao[inner_edge] = 0.62
    albedo[inner_edge] *= 0.78
    return albedo, height, metallic, ao, smoothness


def generate_style_textures(style, out_source_dir):
    """Original seeded era synthesis. Layout and packed channels follow supplied CC0 reference."""
    os.makedirs(out_source_dir, exist_ok=True)
    S, Q = 2048, 1024
    seed = {'medieval': 401, 'industrial': 502, 'midcentury': 603}[style]
    yy, xx = np.mgrid[:S, :S]
    noise = fbm_noise(S, S, seed)
    fine = hash_noise(S, S, seed + 7)
    a = np.zeros((S, S, 3), np.float32)
    h = np.full((S, S), .5, np.float32)
    m = np.zeros((S, S), np.float32)
    ao = np.ones((S, S), np.float32)
    sm = np.full((S, S), .25, np.float32)
    tint = np.zeros((S, S, 3), np.uint8)
    wall = np.s_[:Q, :Q]
    n = noise[wall]
    if style == 'medieval':
        col = np.array([.83, .77, .62])
        a[wall] = col * (.86 + .25*n[...,None])
        h[wall] = .5 + .15*n
    elif style == 'industrial':
        y, x = np.mgrid[:Q,:Q]
        joint = (y % 32 < 3) | ((x + ((y//32)%2)*32) % 64 < 3)
        a[wall] = np.array([.55,.24,.13]) * (.72 + .45*n[...,None])
        a[wall][joint] = [.36,.33,.28]
        h[wall] = np.where(joint,.15,.7+.12*n)
        ao[wall] = np.where(joint,.6,.95)
    else:
        y, x = np.mgrid[:Q,:Q]
        joint = (y % 256 < 5) | (x % 256 < 5)
        a[wall] = np.array([.71,.70,.65]) * (.85+.24*n[...,None])
        a[wall][joint] *= .5
        h[wall] = np.where(joint,.1,.65)
        ao[wall] = np.where(joint,.55,.95)
    tint[wall] = [0,0,255]
    # Accent: mossy masonry, plaster/pastel strip, iron, oak.
    for x0,x1,col in [(1024,1536,[.48,.49,.39]),(1536,1792,[.64,.52,.32]),(1792,1920,[.12,.13,.14]),(1920,2048,[.20,.12,.065])]:
        sl = np.s_[:Q,x0:x1]
        a[sl] = np.array(col) * (.75+.45*noise[sl][...,None])
        h[sl] = .4+.25*noise[sl]
    tint[:Q,Q:1792,0] = 255
    m[:Q,1792:1920] = .85
    sm[:Q,1792:1920] = .5
    # Stone joints and longitudinal timber grain.
    stonejoint = (yy[:Q,Q:1536]%85<4) | ((xx[:Q,Q:1536]+(yy[:Q,Q:1536]//85%2)*85)%170<4)
    a[:Q,Q:1536][stonejoint] *= .6
    h[:Q,Q:1536][stonejoint] = .12
    grain = .78+.22*np.sin(xx[:Q,1920:]*.7 + noise[:Q,1920:]*7)**2
    a[:Q,1920:] *= grain[...,None]
    roof = np.s_[Q:,:Q]
    y,x=np.mgrid[:Q,:Q]
    seams=(y%48<3)|((x+(y//48%2)*32)%64<2)
    a[roof]=np.array([.20,.23,.25])*(.8+.4*noise[roof][...,None])
    a[roof][seams]*=.55
    h[roof]=np.where(seams,.2,.65)
    tint[roof]=[0,255,0]
    for i,kind in enumerate(('upper','tall','storefront','door')):
        x0=1024+(i%2)*512
        y0=1024+(i//2)*512
        sl=np.s_[y0:y0+512,x0:x0+512]
        a[sl],h[sl],m[sl],ao[sl],sm[sl]=make_window_tile(512,style,kind,seed+i*23)
    # Fine pores and weathering are deterministic, no image inputs.
    a *= (.97+.06*fine[...,None])
    Image.fromarray(np.uint8(np.clip(a,0,1)*255)).save(os.path.join(out_source_dir,'albedo.png'),optimize=True)
    Image.fromarray(height_to_normal(h)).save(os.path.join(out_source_dir,'normal.png'),optimize=True)
    mask=np.stack([m,ao,np.zeros_like(m),sm],axis=-1)
    Image.fromarray(np.uint8(np.clip(mask,0,1)*255),'RGBA').save(os.path.join(out_source_dir,'mask.png'),optimize=True)
    Image.fromarray(tint).resize((1024,1024),Image.Resampling.NEAREST).save(os.path.join(out_source_dir,'tint.png'),optimize=True)
    print('TEXTURES OK',style,flush=True)


if __name__ == '__main__':
    from pathlib import Path
    for style in ('medieval','industrial','midcentury'):
        generate_style_textures(style, str(Path(__file__).parent / ('csm.style.era_'+style) / 'Source'))
