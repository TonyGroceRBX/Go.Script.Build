#!/usr/bin/env python3
"""Make the Go.Script.Build() shirt and pants clothing maps and the default clothes.

The game reads clothing by pixel position, using the panel rects in
scripts/datamodel/GoScriptBuildModel.cs. This script draws the same rects so
designers can paint them, and writes the JSON rect lists.

Two sizes are written:
  * 585 x 559   - the original map, kept and named by its size.
  * 1170 x 1118 - the high-resolution 2x map. The engine packs it into the same
                  fixed UV2 atlas, so it keeps finer art without changing the UVs.

The character is one smooth body, so only part of each panel shows on it. The files
docs/templates/gsb_shirt_body_1170x1118.png and gsb_pants_body_1170x1118.png mark that
part, gsb_shirt_neck_1170x1118.png gives the distance from the neck opening, and
gsb_body_guides.json lists the heights of the belt, knees, elbows and so on (all made
from the avatar file by tools/avatar/v7/cloth_guide.py). When they are there, the
templates show the body area and the guide lines, and the default clothes follow them.

The borders between the panels are not straight on the body: each triangle of the body
wears the panel it faces. So the default clothes keep every colour the same on both
sides of a border (bands run at one height all the way round).

Run from the repository root:
    python3 tools/make_clothing_templates.py
"""

import json
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

W, H = 585, 559

BG = (22, 25, 30)          # site background
PANEL = (30, 34, 42)       # site card
BODY = (58, 70, 90)        # the part of a panel that shows on the body
EDGE = (44, 50, 61)        # site border
ACCENT = (43, 123, 186)    # site ring
TEXT = (243, 244, 246)
MUTED = (150, 160, 175)
GUIDE = (255, 206, 120)

# (name, side, x, y, w, h)
TORSO = [
    ("TORSO TOP", "top", 231, 8, 128, 64),
    ("TORSO RIGHT", "right", 165, 74, 64, 128),
    ("TORSO FRONT", "front", 231, 74, 128, 128),
    ("TORSO LEFT", "left", 361, 74, 64, 128),
    ("TORSO BACK", "back", 427, 74, 128, 128),
    ("TORSO BOTTOM", "bottom", 231, 204, 128, 64),
]
def limb(prefix):
    return [
        (f"{prefix} TOP", "top", 217, 289, 64, 64),
        (f"{prefix} LEFT", "left", 19, 355, 64, 128),
        (f"{prefix} BACK", "back", 85, 355, 64, 128),
        (f"{prefix} RIGHT", "right", 151, 355, 64, 128),
        (f"{prefix} FRONT", "front", 217, 355, 64, 128),
        (f"{prefix} BOTTOM", "bottom", 217, 485, 64, 64),
    ]


def limb_left(prefix):
    return [
        (f"{prefix} TOP", "top", 308, 289, 64, 64),
        (f"{prefix} FRONT", "front", 308, 355, 64, 128),
        (f"{prefix} LEFT", "left", 374, 355, 64, 128),
        (f"{prefix} BACK", "back", 440, 355, 64, 128),
        (f"{prefix} RIGHT", "right", 506, 355, 64, 128),
        (f"{prefix} BOTTOM", "bottom", 308, 485, 64, 64),
    ]


def font(size):
    for path in (
        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/TTF/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/TTF/DejaVuSans.ttf",
    ):
        if Path(path).exists():
            return ImageFont.truetype(path, size)
    return ImageFont.load_default()


# ---- the body on the panels -------------------------------------------------------------------
def load_body(out_dir):
    """Body masks at 2x (white = worn by the body) and the guide lines, or (None, None)."""
    masks = {}
    for kind in ("shirt", "pants"):
        path = out_dir / f"gsb_{kind}_body_{W * 2}x{H * 2}.png"
        if not path.exists():
            return None, None
        masks[kind] = Image.open(path).convert("RGBA").getchannel("A")
    neck = out_dir / f"gsb_shirt_neck_{W * 2}x{H * 2}.png"
    if neck.exists():
        masks["neck"] = Image.open(neck).convert("LA").getchannel("L")
    guides = out_dir / "gsb_body_guides.json"
    return masks, json.loads(guides.read_text()) if guides.exists() else None


def guide_lines(guides, part, side):
    """[(name, fraction down the panel)] for one panel."""
    if not guides or side in ("top", "bottom"):
        return []
    group = "Torso" if part == "Torso" else "Arm" if part.endswith("Arm") else "Leg"
    return [(line["name"], line["down"]) for line in guides[group]["lines"]]


def label_height(lines):
    """Where the name of a panel goes, as a fraction down it: the middle of the widest gap between the guide lines."""
    marks = sorted({0.06, 1.0} | {down for _, down in lines if 0.06 < down < 1.0})
    if len(marks) == 2:
        return 0.5
    gap, top = max((b - a, a) for a, b in zip(marks, marks[1:]))
    return top + gap / 2


def draw_panel(draw, rect, label, fnt, filled, scale, lines=(), small=None):
    x, y, w, h = [v * scale for v in rect]
    part, side = label.rsplit(' ', 1)
    ink = '#ed892d' if side == 'FRONT' else '#429ad6'
    cx, cy = x + w // 2, y + h // 2
    draw.rectangle((x, y, x + w - 1, y + h - 1), outline=ink, width=2 * scale)
    draw.polygon([(cx, y + 3 * scale), (cx - 4 * scale, y + 9 * scale), (cx + 4 * scale, y + 9 * scale)], fill=ink)
    for a, b in [(x, x + 5 * scale), (x + w - 6 * scale, x + w - 1)]:
        draw.line((a, cy, b, cy), fill=ink, width=2 * scale)
    for name, down in lines:
        if 0.0 < down < 1.0:
            ly = y + round(down * h)
            for sx in range(x + 2 * scale, x + w - 2 * scale, 6 * scale):       # a dashed line
                draw.line((sx, ly, min(sx + 3 * scale, x + w - 2 * scale), ly), fill=GUIDE, width=scale)
            if small is not None and scale > 1:
                draw.text((x + 4 * scale, ly - scale), name, font=small, anchor='lb', fill=GUIDE, stroke_width=scale, stroke_fill=BG)
    ly = y + round(label_height(lines) * h)
    for text, offset in [(part, -7), (side, 7)]:
        draw.text((cx, ly + offset * scale), text, font=fnt, anchor='mm', fill=TEXT, stroke_width=scale, stroke_fill=BG)


# ---- the default clothes ----------------------------------------------------------------------
SS = 4                      # each panel is drawn 4x larger than the 2x sheet and scaled down
SHIRT = dict(base='#2f74b3', deep='#2a68a2', trim='#16314d', ink='#f4faff', blue='#a5dbff', orange='#ffa14e', mark='#5fb0ea')
PANTS = dict(base='#38455c', deep='#313d52', seam='#4b5a73', belt='#1d1915', buckle='#b9a37a',
             shoe='#1c2029', sole='#e9ebef', lace='#cfd6df', stripe='#ffa14e')
COLLAR = 0.020              # how far the collar reaches from the neck opening, in model units
SLEEVE = 0.33               # the short sleeve ends this far down the arm panels (the elbow is at 0.56)
NECK_RANGE = 0.08           # the neck picture spans this distance from black to white (tools/avatar/v7/cloth_guide.py)


def lines_of(guides, group):
    return {line["name"]: line["down"] for line in guides[group]["lines"]} if guides else {}


def rgb(color):
    return tuple(int(color[i:i + 2], 16) for i in (1, 3, 5))


def fall(size, top, bottom):
    """A picture that goes smoothly from one colour at the top to another at the bottom."""
    ramp = Image.linear_gradient('L').resize(size, Image.Resampling.BILINEAR)
    return Image.composite(Image.new('RGB', size, bottom), Image.new('RGB', size, top), ramp)


def default_panel(kind, part, side, w, h, neck, guides):
    """One panel of the default shirt or pants, at 2x, as RGBA (clear pixels show skin).

    neck: the neck-distance picture of this panel at 2x, or None."""
    cw, ch = w * 2 * SS, h * 2 * SS
    shirt = kind == 'shirt'
    c = SHIRT if shirt else PANTS
    upright = side not in ('top', 'bottom')
    img = fall((cw, ch), c['base'], c['deep']) if upright else Image.new('RGB', (cw, ch), c['base'])
    alpha = Image.new('L', (cw, ch), 255)
    d = ImageDraw.Draw(img)
    da = ImageDraw.Draw(alpha)

    def band(v0, v1, color, u0=0.0, u1=1.0, on=d):
        on.rectangle((round(u0 * cw), round(v0 * ch), round(u1 * cw) - 1, round(v1 * ch) - 1), fill=color)

    def text(s, u, v, size, color):
        d.text((u * cw, v * ch), s, font=font(round(size * SS * 2)), anchor='mm', fill=color)

    if shirt:
        if part == 'Torso':
            if upright:
                band(0.962, 0.970, c['deep'])                                 # the stitch line of the hem
            if side == 'bottom':
                band(0, 1, c['deep'])
            if neck is not None:
                # the collar: every point of the shirt closer than COLLAR to the neck opening, on any panel
                near = neck.resize((cw, ch), Image.Resampling.BICUBIC).point(lambda v: 255 if v < 255 * COLLAR / NECK_RANGE else 0)
                img.paste(c['trim'], (0, 0), near)
            if side == 'front':
                words = [('Go.', c['ink']), ('Script.', c['blue']), ('Build()', c['orange'])]
                fnt = font(round(7.4 * SS * 2))
                total = sum(fnt.getlength(word) for word, _ in words)
                cursor = (cw - total) / 2
                for word, color in words:
                    d.text((cursor, 0.36 * ch), word, font=fnt, fill=color, anchor='lm')
                    cursor += fnt.getlength(word)
            elif side == 'back':
                text('GSB', 0.5, 0.30, 13, c['mark'])
                band(0.375, 0.383, c['orange'], 0.43, 0.57)
        elif upright:
            band(SLEEVE - 0.035, SLEEVE, c['trim'])                           # the sleeve's hem
            band(SLEEVE, 1.0, c['trim'])                                      # (colour under the clear part, so its edge stays clean)
            band(SLEEVE, 1.0, 0, on=da)                                       # the forearm shows skin
        elif side == 'bottom':
            band(0, 1, 0, on=da)
    else:
        leg = lines_of(guides, 'Leg')
        ankle, crotch = leg.get('ankle', 0.898), leg.get('crotch', 0.145)
        left_leg = part == 'LeftLeg'
        outer = 'right' if left_leg else 'left'                 # the side that faces away from the other leg
        if upright:
            if side == outer:
                band(0.035, ankle, c['seam'], 0.488, 0.512)                    # side seam
            if side in ('front', 'back'):
                # the seam down the middle of the body, on the edge the two legs share
                if (side == 'front') == left_leg:
                    band(0.035, crotch, c['seam'], 0.0, 0.022)
                else:
                    band(0.035, crotch, c['seam'], 0.978, 1.0)
                if side == 'back':                                              # a back pocket
                    u0, u1 = (0.30, 0.74) if left_leg else (0.26, 0.70)
                    pts = [(u0, 0.075), (u1, 0.075), (u1, 0.150), ((u0 + u1) / 2, 0.175), (u0, 0.150), (u0, 0.075)]
                    d.line([(u * cw, v * ch) for u, v in pts], fill=c['seam'], width=SS * 2, joint='curve')
                else:                                                           # the opening of a front pocket
                    a, b = ((0.50, 0.040), (0.86, 0.120)) if left_leg else ((0.50, 0.040), (0.14, 0.120))
                    d.line([(a[0] * cw, a[1] * ch), (b[0] * cw, b[1] * ch)], fill=c['seam'], width=SS * 2)
            band(0.0, 0.034, c['belt'])                                        # belt
            band(0.034, 0.039, c['deep'])
            if side == 'front':                                                 # half the buckle on each leg
                if left_leg:
                    band(0.004, 0.030, c['buckle'], 0.0, 0.085)
                    band(0.010, 0.024, c['belt'], 0.0, 0.055)
                else:
                    band(0.004, 0.030, c['buckle'], 0.915, 1.0)
                    band(0.010, 0.024, c['belt'], 0.945, 1.0)
            # shoes: everything under the ankle
            band(ankle - 0.014, ankle, c['deep'])                               # the trouser hem
            band(ankle, 1.0, c['shoe'])
            band(0.968, 1.0, c['sole'])
            if side == 'front':
                for k in range(3):                                              # laces
                    v = ankle + 0.016 + k * 0.014
                    band(v, v + 0.006, c['lace'], 0.36, 0.64)
            if side == outer:
                band(ankle + 0.022, ankle + 0.034, c['stripe'], 0.30, 0.70)   # a brand stripe on the outside of the shoe
        elif side == 'bottom':
            band(0, 1, '#2a2e36')
            for k in range(7):
                band(0.08 + k * 0.125, 0.12 + k * 0.125, '#1b1f27', 0.12, 0.88)
    img.putalpha(alpha)
    return img.resize((w * 2, h * 2), Image.Resampling.LANCZOS)


def default_sheet(kind, parts, blocks, masks, guides, out_dir):
    """The default shirt or pants at 1170 x 1118, written into the game's assets."""
    scale = 2
    sheet = Image.new('RGBA', (W * scale, H * scale))
    for part, blockset in zip(parts, blocks, strict=True):
        for _, side, x, y, w, h in blockset:
            box = (x * scale, y * scale, (x + w) * scale, (y + h) * scale)
            neck = masks["neck"].crop(box) if masks and kind == 'shirt' and part == 'Torso' and "neck" in masks else None
            tile = default_panel(kind, part, side, w, h, neck, guides)
            sheet.paste(tile, box[:2])
            # Repeat the edge pixels two pixels outward, so a resized sheet never bleeds the gap into a panel.
            for k in (1, 2):
                sheet.paste(tile.crop((0, 0, 1, h * scale)), (box[0] - k, box[1]))
                sheet.paste(tile.crop((w * scale - 1, 0, w * scale, h * scale)), (box[2] + k - 1, box[1]))
            for k in (1, 2):
                sheet.paste(sheet.crop((box[0] - 2, box[1], box[2] + 2, box[1] + 1)), (box[0] - 2, box[1] - k))
                sheet.paste(sheet.crop((box[0] - 2, box[3] - 1, box[2] + 2, box[3])), (box[0] - 2, box[3] + k - 1))
    path = out_dir.parents[1] / f'GoScriptBuild/assets/textures/client/character/default_{kind}.png'
    sheet.save(path, optimize=True)
    print(f"wrote {path}")


def draw_sheet(kind, blocks, title, subtitle, out_dir, scale=1, masks=None, guides=None):
    width, height = W * scale, H * scale
    fnt = font(10 * scale)
    small = font(9 * scale)
    tiny = font(6 * scale)

    paint = Image.new("RGBA", (width, height))
    brush = ImageDraw.Draw(paint)
    parts = ['Torso', 'RightArm', 'LeftArm'] if kind == 'shirt' else ['RightLeg', 'LeftLeg']
    panels = {}
    for part, blockset in zip(parts, blocks, strict=True):
        for _, side, x, y, w, h in blockset:
            panels[f'{part}.{side.title()}'] = [x * scale, y * scale, w * scale, h * scale]
            brush.rectangle((x * scale - scale, y * scale - scale, (x + w) * scale, (y + h) * scale), fill="white")
    data = dict(
        template=f'gsb_{kind}_template_{width}x{height}',
        description=f'GoScriptBuild {kind} map. Paint the listed faces only.',
        image_size=[width, height],
        logical_size=[W, H],
        scale=scale,
        covers=parts,
        panels=panels,
    )
    if guides:
        data['body'] = f'gsb_{kind}_body_{W * 2}x{H * 2}.png'
        data['guides'] = {part: [dict(name=name, down=down) for name, down in guide_lines(guides, part, 'front')] for part in parts}
    (out_dir / f'gsb_{kind}_template_{width}x{height}.json').write_text(json.dumps(data, indent=2) + '\n')
    paint.save(out_dir / f"gsb_{kind}_paint_{width}x{height}.png", optimize=True)
    body = masks[kind].resize((width, height), Image.Resampling.LANCZOS) if masks else None
    for filled in (True, False):
        img = Image.new("RGB", (width, height), BG) if filled else Image.new("RGBA", (width, height))
        d = ImageDraw.Draw(img)

        # Guide column on the left, clear of every panel.
        d.text((10 * scale, 10 * scale), title, font=font(16 * scale), fill=TEXT)
        y = 36 * scale
        for line in subtitle:
            d.text((10 * scale, y), line, font=small, fill=MUTED)
            y += 13 * scale
        d.text((10 * scale, y + 6 * scale), f"{width} x {height} PNG", font=small, fill=ACCENT)

        if filled:
            for blockset in blocks:
                for (_label, _side, x, yy, w, h) in blockset:
                    d.rectangle((x * scale, yy * scale, (x + w) * scale - 1, (yy + h) * scale - 1), fill=PANEL)
            if body is not None:
                img.paste(BODY, (0, 0), body)
        elif body is not None:
            # the outline-only file marks the body with a faint tint, so art under it stays visible
            img.paste((120, 170, 230, 46), (0, 0), body)
        for part, blockset in zip(parts, blocks, strict=True):
            for (label, side, x, yy, w, h) in blockset:
                draw_panel(d, (x, yy, w, h), label, fnt, filled, scale, guide_lines(guides, part, side), tiny)

        suffix = "_outline_only" if not filled else "_template"
        path = out_dir / f"gsb_{kind}{suffix}_{width}x{height}.png"
        img.save(path, "PNG", optimize=True)
        print(f"wrote {path}")


def main():
    root = Path(__file__).resolve().parent.parent
    out_dir = root / "docs" / "templates"
    out_dir.mkdir(parents=True, exist_ok=True)
    masks, guides = load_body(out_dir)

    shirt_blocks = [TORSO, limb("R ARM"), limb_left("L ARM")]
    pants_blocks = [limb("R LEG"), limb_left("L LEG")]
    shirt_title = "GSB SHIRT MAP"
    shirt_subtitle = [
        "Orange marks the front.",
        "Transparent pixels show skin.",
        "The lighter area is the body.",
        "TORSO: neck to belt.",
        "L / R ARM: shoulder to wrist.",
        "Export as PNG, no padding.",
    ]
    pants_title = "GSB PANTS MAP"
    pants_subtitle = [
        "Orange marks the front.",
        "Transparent pixels show skin.",
        "The lighter area is the body.",
        "L / R LEG: belt to sole,",
        "with half the hips each.",
        "Under the ankle line: shoes.",
        "Export as PNG, no padding.",
    ]

    for scale in (1, 2):
        draw_sheet("shirt", shirt_blocks, shirt_title, shirt_subtitle, out_dir, scale, masks, guides)
        draw_sheet("pants", pants_blocks, pants_title, pants_subtitle, out_dir, scale, masks, guides)
    default_sheet("shirt", ['Torso', 'RightArm', 'LeftArm'], shirt_blocks, masks, guides, out_dir)
    default_sheet("pants", ['RightLeg', 'LeftLeg'], pants_blocks, masks, guides, out_dir)


if __name__ == "__main__":
    main()
