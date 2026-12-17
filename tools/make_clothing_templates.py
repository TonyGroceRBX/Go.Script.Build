#!/usr/bin/env python3
"""Make the Go.Script.Build() shirt and pants clothing maps.

The game reads clothing by pixel position, using the panel rects in
scripts/datamodel/GoScriptBuildModel.cs. This script draws the same rects so
designers can paint them, and writes the JSON rect lists.

Two sizes are written:
  * 585 x 559   - the original map, kept and named by its size.
  * 1170 x 1118 - the high-resolution 2x map. The engine packs it into the same
                  fixed UV2 atlas, so it keeps finer art without changing the UVs.

Run from the repository root:
    python3 tools/make_clothing_templates.py
"""

import json
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

W, H = 585, 559

BG = (22, 25, 30)          # site background
PANEL = (30, 34, 42)       # site card
EDGE = (44, 50, 61)        # site border
ACCENT = (43, 123, 186)    # site ring
TEXT = (243, 244, 246)
MUTED = (150, 160, 175)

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


def draw_panel(draw, rect, label, fnt, filled, scale):
    x, y, w, h = [v * scale for v in rect]
    part, side = label.rsplit(' ', 1)
    ink = '#ed892d' if side == 'FRONT' else '#429ad6'
    cx, cy = x + w // 2, y + h // 2
    draw.rectangle((x, y, x + w - 1, y + h - 1), fill=PANEL if filled else None, outline=ink, width=2 * scale)
    draw.polygon([(cx, y + 3 * scale), (cx - 4 * scale, y + 9 * scale), (cx + 4 * scale, y + 9 * scale)], fill=ink)
    for a, b in [(x, x + 5 * scale), (x + w - 6 * scale, x + w - 1)]:
        draw.line((a, cy, b, cy), fill=ink, width=2 * scale)
    for text, offset in [(part, -7), (side, 7)]:
        draw.text((cx, cy + offset * scale), text, font=fnt, anchor='mm', fill=TEXT, stroke_width=scale, stroke_fill=BG)


def guest_panel(kind, part, side, w, h):
    # Draw at 4x, downsample before extruding. Keep edge colours identical on wraps.
    shirt = kind == 'shirt'
    base = '#192d47' if shirt else '#293b52'
    img = Image.new('RGB', (4 * w, 4 * h), base)
    d = ImageDraw.Draw(img)
    def box(x, y, r, b, color):
        d.rectangle((4 * x, 4 * y, 4 * r - 1, 4 * b - 1), fill=color)
    def text(s, y, size, color):
        d.text((2 * w, 4 * y), s, font=font(4 * size), anchor='mm', fill=color)
    if side not in ('top', 'bottom'):
        if part == 'Torso':
            if side == 'front':
                d.arc((144, -60, 368, 92), 0, 180, fill='#416790', width=12)
                cursor = (4 * w - font(40).getlength('Go.Script.Build()')) / 2
                for word, color in [('Go.', '#f4faff'), ('Script.', '#66c3ff'), ('Build()', '#ffa14e')]:
                    d.text((cursor, 226), word, font=font(40), fill=color, anchor='lm')
                    cursor += font(40).getlength(word)
                box(52, 69, 76, 71, '#ed892d')
            elif side == 'back':
                text('GUEST', 39, 17, '#f4faff')
                text('Create a free account', 64, 7, '#8bcaff')
                text('to flex your own style', 74, 7, '#8bcaff')
        elif shirt:
            box(0, 101, w, 107, '#387fb7')
            box(0, 109, w, 111, '#ffa14e')
            if side == 'right' and part == 'RightArm':
                text('GUEST', 56, 8, '#f4faff')
        else:
            box(0, 107, w, 113, '#1a2b40')
            box(0, 113, w, 114, '#536c87')
            if side == 'back':
                d.line([(56, 90), (56, 160), (128, 185), (200, 160), (200, 90), (56, 90)], fill='#526981', width=5)
            if side == 'front':
                x = 14 if part == 'RightLeg' else 50
                d.line([(x * 4, 122), (128, 70)], fill='#526981', width=6)
            if side == 'right' and part == 'RightLeg':
                text('GUEST', 64, 7, '#b5cde5')
    return img.resize((w, h), Image.Resampling.LANCZOS)


def draw_sheet(kind, blocks, title, subtitle, out_dir, scale=1):
    width, height = W * scale, H * scale
    fnt = font(10 * scale)
    small = font(9 * scale)

    paint = Image.new("RGBA", (width, height))
    brush = ImageDraw.Draw(paint)
    guest = Image.new('RGBA', (W, H)) if scale == 1 else None
    parts = ['Torso', 'RightArm', 'LeftArm'] if kind == 'shirt' else ['RightLeg', 'LeftLeg']
    panels = {}
    for part, blockset in zip(parts, blocks, strict=True):
        for _, side, x, y, w, h in blockset:
            if scale == 1:
                panels[f'{part}.{side.title()}'] = [x, y, w, h]
            else:
                panels[f'{part}.{side.title()}'] = [x * scale, y * scale, w * scale, h * scale]
            brush.rectangle((x * scale - scale, y * scale - scale, (x + w) * scale, (y + h) * scale), fill="white")
            if scale == 1 and guest is not None:
                tile = guest_panel(kind, part, side, w, h)
                guest.paste(tile, (x, y))
                for dx, sx in [(-1, 0), (w, w - 1)]:
                    guest.paste(tile.crop((sx, 0, sx + 1, h)), (x + dx, y))
                for dy, sy in [(-1, y), (h, y + h - 1)]:
                    guest.paste(guest.crop((x - 1, sy, x + w + 1, sy + 1)), (x - 1, y + dy))
    data = dict(
        template=f'gsb_{kind}_template_{width}x{height}',
        description=f'GoScriptBuild {kind} map. Paint the listed faces only.',
        image_size=[width, height],
        logical_size=[W, H],
        scale=scale,
        covers=parts,
        panels=panels,
    )
    (out_dir / f'gsb_{kind}_template_{width}x{height}.json').write_text(json.dumps(data, indent=2) + '\n')
    if scale == 1:
        guest.save(out_dir.parents[1] / f'GoScriptBuild/assets/textures/client/character/default_{kind}.png', optimize=True)
    paint.save(out_dir / f"gsb_{kind}_paint_{width}x{height}.png", optimize=True)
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

        for blockset in blocks:
            for (label, _side, x, yy, w, h) in blockset:
                draw_panel(d, (x, yy, w, h), label, fnt, filled, scale)

        suffix = "_outline_only" if not filled else "_template"
        path = out_dir / f"gsb_{kind}{suffix}_{width}x{height}.png"
        img.save(path, "PNG", optimize=True)
        print(f"wrote {path}")


def main():
    root = Path(__file__).resolve().parent.parent
    out_dir = root / "docs" / "templates"
    out_dir.mkdir(parents=True, exist_ok=True)

    shirt_blocks = [TORSO, limb("R ARM"), limb_left("L ARM")]
    pants_blocks = [limb("R LEG"), limb_left("L LEG")]
    shirt_title = "GSB SHIRT MAP"
    shirt_subtitle = [
        "Orange marks the front.",
        "Transparent pixels show skin.",
        "TORSO covers chest and back.",
        "Torso bends with the spine.",
        "L / R ARM covers each full arm.",
        "Export as PNG, no padding.",
    ]
    pants_title = "GSB PANTS MAP"
    pants_subtitle = [
        "Orange marks the front.",
        "Transparent pixels show skin.",
        "Upper block is unused.",
        "L / R LEG covers each full leg.",
        "Export as PNG, no padding.",
    ]

    for scale in (1, 2):
        draw_sheet("shirt", shirt_blocks, shirt_title, shirt_subtitle, out_dir, scale)
        draw_sheet("pants", pants_blocks, pants_title, pants_subtitle, out_dir, scale)


if __name__ == "__main__":
    main()
