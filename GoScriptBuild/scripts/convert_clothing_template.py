#!/usr/bin/env python3
"""
convert_clothing_template.py

Accurate converter: GSB clothing authoring template (SVG geometry + PNG pixels)
-> GSB-ready output texture.

SOURCE OF TRUTH (accurate, no eyeballing):
  - SVG geometry (rasterized via inkscape) defines exact region shapes/masks.
  - PNG pixels define the paint content within those regions.
  - GSB engine panel rects (GoScriptBuildModel.cs _shirtPanels/_pantsPanels,
    sampled by limb.gdshader per surface-normal) define the target layout.

Workflow:
  1. Render SVG to 1024x1024 via inkscape -> exact region geometry (fill colors).
  2. Classify rendered pixels into color regions by zone fraction (left/center/right).
  3. Assign each region to a GSB body part (torso/arms/legs) by zone dominance.
  4. For each body part: build a part texture from source PNG pixels clipped to the
     part's region masks (cropped to the part's bounding box). Resize to fit each of
     the part's 6 panels (Front/Back/Left/Right/Top/Bottom) and paste.
  5. Gray/background regions -> transparent (body color shows through).
  6. Edge bleed (2-4px) to prevent seams.
  7. Write 1024x1024 RGBA PNG.

Output targets:
  --target gsb-panel-composite  (current engine: panel remap by surface normal)
  --target gsb-uv-bake          (preferred final: real UV texture on rigged avatar)

Usage:
  ~/.venvs/gltf/bin/python convert_clothing_template.py \
      --mode shirt --target gsb-panel-composite \
      --svg /home/tony/Pictures/correctsizeshirtspants/shirt.svg \
      --png /home/tony/Pictures/correctsizeshirtspants/shirt.png \
      --output shirt_template.png

Body-part coverage:
  Shirt = Torso + LeftArm + RightArm.  Pants = LeftLeg + RightLeg.
  Head + Claws are never clothed.

No platform-branding references anywhere — GSB names only.
"""

import argparse
import os
import subprocess
import sys
import tempfile
import numpy as np
from PIL import Image

CANVAS = 1024
BLEED_PX = 4

# Engine panel rects (pixels) on 1024x1024 canvas — authoritative GSB target.
# Matches GoScriptBuildModel.cs _shirtPanels / _pantsPanels + limb.gdshader panel selection.
SHIRT_PANELS = {
    'torso':   {'Front': (24, 24, 164, 254), 'Top': (164, 24, 304, 254), 'Back': (304, 24, 444, 254),
                'Left': (24, 254, 164, 484), 'Right': (164, 254, 304, 484), 'Bottom': (304, 254, 444, 484)},
    'leftArm': {'Front': (456, 24, 516, 254), 'Top': (516, 24, 576, 254), 'Back': (576, 24, 636, 254),
                'Left': (456, 254, 516, 484), 'Right': (516, 254, 576, 484), 'Bottom': (576, 254, 636, 484)},
    'rightArm':{'Front': (648, 24, 721, 254), 'Top': (721, 24, 794, 254), 'Back': (794, 24, 868, 254),
                'Left': (648, 254, 721, 484), 'Right': (721, 254, 794, 484), 'Bottom': (794, 254, 868, 484)},
}
PANTS_PANELS = {
    'leftLeg':  {'Front': (24, 24, 124, 254), 'Top': (124, 24, 224, 254), 'Back': (224, 24, 324, 254),
                 'Left': (24, 254, 124, 484), 'Right': (124, 254, 224, 484), 'Bottom': (224, 254, 324, 484)},
    'rightLeg': {'Front': (336, 24, 436, 254), 'Top': (436, 24, 536, 254), 'Back': (536, 24, 636, 254),
                 'Left': (336, 254, 436, 484), 'Right': (436, 254, 536, 484), 'Bottom': (536, 254, 636, 484)},
}
PANEL_DIRS = ['Front', 'Top', 'Back', 'Left', 'Right', 'Bottom']

# Rendered SVG fill colors -> meaning (region-coded authoring template).
# Gray background (~228) = transparent (no clothing). Colored regions = paint.
REGION_COLORS = {
    'red':    (233, 32, 26),
    'blue':   (0, 117, 192),
    'green':  (2, 182, 83),
    'orange': (248, 184, 0),
    'gray_bg':(228, 228, 228),
}
COLOR_TOL = 18  # per-channel tolerance when classifying rendered pixels

# Zone bounds (x) on 1024 canvas for body-part assignment.
ZONE_LEFT = (0, 400)
ZONE_CENTER = (400, 600)
ZONE_RIGHT = (600, 1024)


def render_svg_to_png(svg_path, out_png):
    """Render SVG to exact 1024x1024 PNG via inkscape (accurate geometry)."""
    cmd = [
        'inkscape', svg_path,
        '--export-type=png',
        '--export-filename=' + out_png,
        '--export-width=' + str(CANVAS),
        '--export-height=' + str(CANVAS),
    ]
    r = subprocess.run(cmd, capture_output=True, text=True)
    if r.returncode != 0:
        raise RuntimeError(f'inkscape failed: {r.stderr}')


def classify_regions(render_arr):
    """Classify rendered SVG pixels into color regions (bool masks)."""
    rgb = render_arr[..., :3].astype(int)
    masks = {}
    for name, (tr, tg, tb) in REGION_COLORS.items():
        mask = (np.abs(rgb[..., 0] - tr) < COLOR_TOL) & \
               (np.abs(rgb[..., 1] - tg) < COLOR_TOL) & \
               (np.abs(rgb[..., 2] - tb) < COLOR_TOL)
        masks[name] = mask
    return masks


def zone_fractions(mask):
    """Fraction of mask pixels in left/center/right zones."""
    ys, xs = np.where(mask)
    if len(xs) == 0:
        return (0.0, 0.0, 0.0)
    total = len(xs)
    lf = float(np.sum((xs >= ZONE_LEFT[0]) & (xs < ZONE_LEFT[1]))) / total
    cf = float(np.sum((xs >= ZONE_CENTER[0]) & (xs <= ZONE_CENTER[1]))) / total
    rf = float(np.sum((xs > ZONE_RIGHT[0]) & (xs <= ZONE_RIGHT[1]))) / total
    return (lf, cf, rf)


def assign_body_parts(masks, mode):
    """
    Assign each colored SVG region to a GSB body part by zone dominance.
    Returns dict body_part -> list of (region_name, mask).
    """
    parts = {}
    for name, mask in masks.items():
        if name == 'gray_bg':
            continue  # background -> transparent
        lf, cf, rf = zone_fractions(mask)
        dom = int(np.argmax([lf, cf, rf]))
        if mode == 'shirt':
            zone = ['leftArm', 'torso', 'rightArm'][dom]
        else:  # pants
            if dom == 1:  # center -> waistband, shared by both legs
                zone = 'bothLegs'
            else:
                zone = ['leftLeg', 'waist', 'rightLeg'][dom]
                if zone == 'waist':
                    zone = 'bothLegs'
        parts.setdefault(zone, []).append((name, mask))
    return parts


def bbox_of_mask(mask):
    ys, xs = np.where(mask)
    if len(xs) == 0:
        return None
    return (int(xs.min()), int(ys.min()), int(xs.max() + 1), int(ys.max() + 1))


def build_part_texture(src_png, part_masks):
    """
    Build a part texture (RGBA) from source PNG clipped to the union of part masks,
    cropped to the part's bounding box. Returns (texture_rgba, bbox).
    """
    union = np.zeros_like(part_masks[0][1], dtype=bool)
    for _, m in part_masks:
        union = union | m
    bbox = bbox_of_mask(union)
    if bbox is None:
        return None, None
    x0, y0, x1, y1 = bbox
    region_paint = src_png[y0:y1, x0:x1]
    region_mask = union[y0:y1, x0:x1]
    texture = np.zeros((y1 - y0, x1 - x0, 4), dtype=np.uint8)
    texture[..., :3] = region_paint[..., :3]
    texture[..., 3] = (region_mask * 255).astype(np.uint8)
    return texture, bbox


def paste_texture_into_panel(dst, texture, texture_bbox, panel_rect):
    """Resize texture to panel rect and paste into dst (where texture alpha>0)."""
    x0, y0, x1, y1 = panel_rect
    pw, ph = x1 - x0, y1 - y0
    tex_img = Image.fromarray(texture).resize((pw, ph), Image.LANCZOS)
    tex_arr = np.array(tex_img)
    region = dst[y0:y1, x0:x1]
    mask = tex_arr[..., 3] > 0
    region[mask] = tex_arr[mask]


def apply_edge_bleed(output, bleed_px=BLEED_PX):
    """Dilate non-transparent pixels outward to prevent seams."""
    alpha = output[..., 3]
    if not np.any(alpha > 0):
        return
    h, w = alpha.shape
    dilated = np.zeros_like(alpha)
    for dy in range(-bleed_px, bleed_px + 1):
        for dx in range(-bleed_px, bleed_px + 1):
            if dy == 0 and dx == 0:
                continue
            shifted = np.roll(np.roll(alpha, dy, axis=0), dx, axis=1)
            if dy > 0: shifted[:dy, :] = 0
            elif dy < 0: shifted[dy:, :] = 0
            if dx > 0: shifted[:, :dx] = 0
            elif dx < 0: shifted[:, dx:] = 0
            dilated = np.maximum(dilated, shifted)
    mask = (dilated > 0) & (alpha == 0)
    if np.any(mask):
        for c in range(3):
            channel = output[..., c]
            dilated_ch = np.zeros_like(channel)
            for dy in range(-bleed_px, bleed_px + 1):
                for dx in range(-bleed_px, bleed_px + 1):
                    if dy == 0 and dx == 0:
                        continue
                    shifted = np.roll(np.roll(channel, dy, axis=0), dx, axis=1)
                    if dy > 0: shifted[:dy, :] = 0
                    elif dy < 0: shifted[dy:, :] = 0
                    if dx > 0: shifted[:, :dx] = 0
                    elif dx < 0: shifted[:, dx:] = 0
                    dilated_ch = np.maximum(dilated_ch, shifted)
            output[..., c][mask] = dilated_ch[mask]
        output[..., 3][mask] = 255


def convert(svg_path, png_path, mode, target, output_path):
    # 1. Render SVG -> exact geometry (1024x1024)
    with tempfile.TemporaryDirectory() as td:
        render_png = os.path.join(td, 'render.png')
        render_svg_to_png(svg_path, render_png)
        render_arr = np.array(Image.open(render_png).convert('RGBA'))

    # 2. Load source PNG paint
    src_png = np.array(Image.open(png_path).convert('RGBA'))
    if src_png.shape[0] != CANVAS or src_png.shape[1] != CANVAS:
        src_png = np.array(Image.open(png_path).convert('RGBA').resize((CANVAS, CANVAS), Image.LANCZOS))

    # 3. Classify SVG regions + assign to body parts
    masks = classify_regions(render_arr)
    parts = assign_body_parts(masks, mode)

    # 4. Select panel map + valid parts
    if mode == 'shirt':
        panel_map = SHIRT_PANELS
        valid_parts = {'torso', 'leftArm', 'rightArm'}
    else:
        panel_map = PANTS_PANELS
        valid_parts = {'leftLeg', 'rightLeg'}

    # 5. Build output (transparent)
    output = np.zeros((CANVAS, CANVAS, 4), dtype=np.uint8)

    # 6. For each body part: build part texture, paste into all 6 panels
    panels_written = 0
    for part, part_masks in parts.items():
        if part not in valid_parts:
            continue
        if part not in panel_map:
            continue
        texture, tbbox = build_part_texture(src_png, part_masks)
        if texture is None:
            continue
        panels = panel_map[part]
        for d in PANEL_DIRS:
            if d not in panels:
                continue
            paste_texture_into_panel(output, texture, tbbox, panels[d])
            panels_written += 1
        print(f'   body part "{part}" from SVG regions {[n for n, _ in part_masks]} -> {len(panels)} panels')

    # 7. Edge bleed
    apply_edge_bleed(output)

    Image.fromarray(output, 'RGBA').save(output_path)
    print(f'Converted {mode} ({target}): {panels_written} panel writes from {len(parts)} body parts -> {output_path} ({CANVAS}x{CANVAS} RGBA)')


def main():
    ap = argparse.ArgumentParser(description='Convert GSB clothing template (SVG+PNG) to GSB-ready output')
    ap.add_argument('--mode', required=True, choices=['shirt', 'pants'])
    ap.add_argument('--target', required=True, choices=['gsb-panel-composite', 'gsb-uv-bake'])
    ap.add_argument('--svg', required=True, help='Authoritative SVG geometry')
    ap.add_argument('--png', required=True, help='Pixel/paint source PNG')
    ap.add_argument('--output', required=True, help='Output 1024x1024 PNG')
    args = ap.parse_args()
    convert(args.svg, args.png, args.mode, args.target, args.output)


if __name__ == '__main__':
    main()
