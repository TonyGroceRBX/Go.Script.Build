#!/usr/bin/env python3
"""
bake_clothing.py

Converts clothing authoring templates into GSB-ready output textures.

Two output modes:
  --mode panel-composite   1024x1024 GSB panel-composite for the current engine
                           (matches GoScriptBuildModel.cs panel rects +
                            limb.gdshader panel selection).
  --mode baked-uv          1024x1024 baked real-UV texture for the rigged avatar
                           (preferred final path from v13; requires the runtime
                           GLB with transferred TEXCOORD_0 UVs).

Input templates accepted:
  - GSB default authoring template (regions at engine panel rects; produced by
    generate_gsb_templates.py) — copied straight into panel-composite output.
  - classic-585x559 layout PNGs (auto-detected by 585x559 size) — best-effort
    import: classic regions mapped to GSB engine panels (internal mode name
    "classic-585x559", no platform branding).

Body-part coverage: Shirt = Torso + Arms; Pants = Legs. Head + Claws never clothed.
Mesh->body-part mapping matches GoScriptBuildModel.cs surface mapping:
  Surface_1=LeftLeg, Surface_2=RightLeg, Surface_3=Torso, Surface_4=Head,
  Surface_5=LeftArm, Surface_8=RightArm (others are claw/skin, never clothed).
"""

import argparse
import sys
import numpy as np
from PIL import Image
import pygltflib

CANVAS = 1024
BLEED_PX = 4

# Engine panel rects (pixels) on 1024x1024 — identical to GoScriptBuildModel.cs.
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
SHIRT_PARTS = {'torso', 'leftArm', 'rightArm'}
PANTS_PARTS = {'leftLeg', 'rightLeg'}

# classic-585x559 region map (best-effort import). Classic canvas divided into 6
# regions mapped to GSB engine panels. Approximate; use the GSB familiar template
# for accurate authoring.
CLASSIC_W, CLASSIC_H = 585, 559
CLASSIC_SHIRT = {
    'torso': {
        'Front':   (30, 30, 270, 270), 'Back': (315, 30, 555, 270),
        'Left':    (0, 270, 120, 500),  'Right':(465, 270, 585, 500),
        'Top':     (30, 0, 270, 30),    'Bottom':(30, 500, 270, 559),
    },
    'leftArm':  {'Front':(0, 270, 120, 500), 'Top':(0,270,120,270), 'Back':(0,270,120,500),
                 'Left':(0,270,120,500), 'Right':(0,270,120,500), 'Bottom':(0,270,120,500)},
    'rightArm': {'Front':(465,270,585,500),'Top':(465,270,585,270),'Back':(465,270,585,500),
                 'Left':(465,270,585,500),'Right':(465,270,585,500),'Bottom':(465,270,585,500)},
}
CLASSIC_PANTS = {
    'leftLeg':  {'Front':(30,30,270,270),'Top':(30,0,270,30),'Back':(315,30,555,270),
                 'Left':(0,270,120,500),'Right':(120,270,270,500),'Bottom':(30,500,270,559)},
    'rightLeg': {'Front':(315,30,555,270),'Top':(315,0,555,30),'Back':(30,30,270,270),
                 'Left':(120,270,270,500),'Right':(465,270,585,500),'Bottom':(315,500,555,559)},
}

# ---------------------------------------------------------------------------
# Panel-composite: build 1024x1024 with input content placed in engine panels.
# ---------------------------------------------------------------------------

def scale_rect(rect, src_w, src_h, dst_w, dst_h):
    """Scale a (x0,y0,x1,y1) rect from src canvas to dst canvas."""
    x0, y0, x1, y1 = rect
    return (int(x0 / src_w * dst_w), int(y0 / src_h * dst_h),
            int(x1 / src_w * dst_w), int(y1 / src_h * dst_h))

def paste_region(dst, src, src_rect, dst_rect):
    """Copy src_rect from src image into dst_rect of dst (RGBA), alpha-blended."""
    sx0, sy0, sx1, sy1 = src_rect
    dx0, dy0, dx1, dy1 = dst_rect
    # clamp
    sx0 = max(0, sx0); sy0 = max(0, sy0); sx1 = min(src.width, sx1); sy1 = min(src.height, sy1)
    dx0 = max(0, dx0); dy0 = max(0, dy0); dx1 = min(dst.width, dx1); dy1 = min(dst.height, dy1)
    if sx1 <= sx0 or sy1 <= sy0 or dx1 <= dx0 or dy1 <= dy0:
        return
    crop = src.crop((sx0, sy0, sx1, sy1)).resize((dx1 - dx0, dy1 - dy0), Image.LANCZOS)
    dst.paste(crop, (dx0, dy0), crop)

def panel_composite(template_path, part_group, output_path):
    src = Image.open(template_path).convert('RGBA')
    sw, sh = src.size
    classic = (sw == CLASSIC_W and sh == CLASSIC_H)
    output = Image.new('RGBA', (CANVAS, CANVAS), (0, 0, 0, 0))

    if part_group == 'shirt':
        panels = SHIRT_PANELS; valid = SHIRT_PARTS
        classic_map = CLASSIC_SHIRT
    else:
        panels = PANTS_PANELS; valid = PANTS_PARTS
        classic_map = CLASSIC_PANTS

    for part in valid:
        if part not in panels:
            continue
        for d in PANEL_DIRS:
            dst_rect = panels[part][d]
            if classic:
                src_rect = classic_map.get(part, {}).get(d)
                if src_rect:
                    src_rect = scale_rect(src_rect, sw, sh, CANVAS, CANVAS)
                    paste_region(output, src, src_rect, dst_rect)
            else:
                # GSB familiar layout: painted content already sits in engine panel rects.
                # Copy the destination rect directly from the source (source uses same rects).
                paste_region(output, src, dst_rect, dst_rect)

    output.save(output_path)
    print(f"Panel-composite ({'classic-585x559' if classic else 'GSB familiar'}) -> {output_path} ({CANVAS}x{CANVAS} RGBA)")


# ---------------------------------------------------------------------------
# Baked real-UV (v13 path): rasterize input panels through mesh UVs.
# ---------------------------------------------------------------------------

def select_panel(nx, ny, nz):
    ax, ay, az = abs(nx), abs(ny), abs(nz)
    if az > ax + 0.0005 and az > ay + 0.0005:
        return 'Front' if nz > 0 else 'Back'
    if ax > ay + 0.0005:
        return 'Right' if nx > 0 else 'Left'
    return 'Top' if ny > 0 else 'Bottom'

def read_accessor(gltf, ai):
    acc = gltf.accessors[ai]
    bv = gltf.bufferViews[acc.bufferView]
    blob = gltf.binary_blob()
    ct_map = {5126: np.float32, 5125: np.uint32, 5123: np.uint16,
              5122: np.int16, 5121: np.uint8, 5120: np.int8}
    dtype = ct_map[acc.componentType]
    itemsize = np.dtype(dtype).itemsize
    ncomp = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}[acc.type]
    offset = bv.byteOffset + (acc.byteOffset or 0)
    stride = bv.byteStride or itemsize * ncomp
    data = np.frombuffer(blob, dtype=dtype, count=acc.count * ncomp, offset=offset)
    if stride == itemsize * ncomp:
        return data.reshape(acc.count, ncomp)
    return data.reshape(acc.count, stride // itemsize)[:, :ncomp].copy()

def read_indices(gltf, prim):
    ai = prim.indices
    if ai is None:
        return None
    return read_accessor(gltf, ai).astype(np.int32).ravel()

def get_mesh_data(gltf, mesh_idx):
    prim = gltf.meshes[mesh_idx].primitives[0]
    pos = read_accessor(gltf, prim.attributes.POSITION)
    uv = read_accessor(gltf, prim.attributes.TEXCOORD_0)[:, :2]
    idx = read_indices(gltf, prim)
    return pos, uv, idx

MESH_PARTS = {
    0: 'leftLeg', 1: 'rightLeg', 2: 'torso', 3: 'head',
    4: 'leftArm', 5: 'claw', 6: 'claw', 7: 'rightArm',
    8: 'claw', 9: 'claw',
}

def rasterize_triangle(output, template, panel_uvs, tri_px):
    p0, p1, p2 = tri_px
    min_x = max(0, int(np.floor(min(p0[0], p1[0], p2[0]))))
    max_x = min(CANVAS - 1, int(np.ceil(max(p0[0], p1[0], p2[0]))))
    min_y = max(0, int(np.floor(min(p0[1], p1[1], p2[1]))))
    max_y = min(CANVAS - 1, int(np.ceil(max(p0[1], p1[1], p2[1]))))
    if max_x < min_x or max_y < min_y:
        return
    xs = np.arange(min_x, max_x + 1)
    ys = np.arange(min_y, max_y + 1)
    X, Y = np.meshgrid(xs, ys)
    pts = np.stack([X, Y], axis=-1)
    def edge(a, b, p):
        return (p[..., 0] - a[0]) * (b[1] - a[1]) - (p[..., 1] - a[1]) * (b[0] - a[0])
    e0 = edge(p0, p1, pts); e1 = edge(p1, p2, pts); e2 = edge(p2, p0, pts)
    area = edge(p0, p1, p2)
    if area == 0:
        return
    if area > 0:
        inside = (e0 >= 0) & (e1 >= 0) & (e2 >= 0)
    else:
        inside = (e0 <= 0) & (e1 <= 0) & (e2 <= 0)
        e0, e1, e2 = -e0, -e1, -e2
        area = -area
    if not np.any(inside):
        return
    w0 = e0 / area; w1 = e1 / area; w2 = e2 / area
    ii, jj = np.where(inside)
    ii = ii.astype(int); jj = jj.astype(int)
    if ii.size == 0:
        return
    w0i = w0[ii, jj]; w1i = w1[ii, jj]; w2i = w2[ii, jj]
    tu = w0i * panel_uvs[0, 0] + w1i * panel_uvs[1, 0] + w2i * panel_uvs[2, 0]
    tv = w0i * panel_uvs[0, 1] + w1i * panel_uvs[1, 1] + w2i * panel_uvs[2, 1]
    th, tw = template.shape[:2]
    tx = np.clip(np.round(tu * (tw - 1)).astype(int), 0, tw - 1)
    ty = np.clip(np.round(tv * (th - 1)).astype(int), 0, th - 1)
    sampled = template[ty, tx]
    out_y = ys[ii]; out_x = xs[jj]
    output[out_y, out_x] = sampled

def apply_edge_bleed(output, bleed_px=BLEED_PX):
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

def baked_uv(template_path, glb_path, part_group, output_path):
    template = np.array(Image.open(template_path).convert('RGBA'), dtype=np.uint8)
    gltf = pygltflib.GLTF2().load(glb_path)
    output = np.zeros((CANVAS, CANVAS, 4), dtype=np.uint8)
    if part_group == 'shirt':
        part_panels = SHIRT_PANELS; valid = SHIRT_PARTS
    else:
        part_panels = PANTS_PANELS; valid = PANTS_PARTS
    triangles_baked = 0
    for mesh_idx, part in MESH_PARTS.items():
        if part not in valid:
            continue
        pos, uv, idx = get_mesh_data(gltf, mesh_idx)
        panels = part_panels[part]
        n_tri = len(idx) // 3
        for t in range(n_tri):
            i0, i1, i2 = idx[t * 3], idx[t * 3 + 1], idx[t * 3 + 2]
            p0, p1, p2 = pos[i0], pos[i1], pos[i2]
            normal = np.cross(p1 - p0, p2 - p0)
            nlen = np.linalg.norm(normal)
            if nlen == 0:
                continue
            normal = normal / nlen
            panel_dir = select_panel(normal[0], normal[1], normal[2])
            px = panels[panel_dir]
            puvs = np.zeros((3, 2), dtype=np.float64)
            for k, vi in enumerate([i0, i1, i2]):
                uu, vv = uv[vi]
                puvs[k, 0] = (px[0] + uu * (px[2] - px[0])) / CANVAS
                puvs[k, 1] = (px[1] + vv * (px[3] - px[1])) / CANVAS
            tri_px = np.stack([uv[i0] * CANVAS, uv[i1] * CANVAS, uv[i2] * CANVAS])
            rasterize_triangle(output, template, puvs, tri_px)
            triangles_baked += 1
    apply_edge_bleed(output)
    Image.fromarray(output, 'RGBA').save(output_path)
    print(f"Baked-UV ({triangles_baked} triangles) -> {output_path} ({CANVAS}x{CANVAS} RGBA)")


def main():
    ap = argparse.ArgumentParser(description='Convert clothing templates to GSB-ready textures')
    ap.add_argument('--template', required=True, help='Source clothing template PNG')
    ap.add_argument('--output', required=True, help='Output PNG')
    ap.add_argument('--part-group', required=True, choices=['shirt', 'pants'])
    ap.add_argument('--mode', choices=['panel-composite', 'baked-uv'], default='panel-composite',
                    help='panel-composite = engine panel layout; baked-uv = real-UV texture')
    ap.add_argument('--glb', default='/home/tony/Dev/Go.Script.Build/GoScriptBuild/assets/goscriptbuild/avatar/gsb_rigged_avatar.glb',
                    help='Runtime GLB (only needed for baked-uv mode)')
    args = ap.parse_args()
    if args.mode == 'panel-composite':
        panel_composite(args.template, args.part_group, args.output)
    else:
        baked_uv(args.template, args.glb, args.part_group, args.output)

if __name__ == '__main__':
    main()
