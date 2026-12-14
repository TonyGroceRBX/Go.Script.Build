#!/usr/bin/env python3
"""Make the Go.Script.Build() shirt and pants clothing maps.

The game reads clothing by pixel position, using the panel rects in
scripts/datamodel/GoScriptBuildModel.cs (BuildClothingPanels). This script draws
the same rects so designers can paint them, and writes the JSON rect lists.

Run from the repository root:
    python3 tools/make_clothing_templates.py
"""

from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

W, H = 585, 559

BG = (22, 25, 30)          # site background
PANEL = (30, 34, 42)       # site card
EDGE = (44, 50, 61)        # site border
ACCENT = (43, 123, 186)    # site ring
TEXT = (243, 244, 246)
MUTED = (150, 160, 175)

# (name, side, face, x, y, w, h)
TORSO = [
    ("TORSO TOP", "top", 231, 8, 128, 64),
    ("TORSO RIGHT", "right", 165, 74, 64, 128),
    ("TORSO FRONT", "front", 231, 74, 128, 128),
    ("TORSO LEFT", "left", 361, 74, 64, 128),
    ("TORSO BACK", "back", 427, 74, 128, 128),
    ("TORSO BOTTOM", "bottom", 231, 204, 128, 64),
]
HIPS = [
    ("HIPS TOP", "top", 231, 8, 128, 64),
    ("HIPS RIGHT", "right", 165, 74, 64, 128),
    ("HIPS FRONT", "front", 231, 74, 128, 128),
    ("HIPS LEFT", "left", 361, 74, 64, 128),
    ("HIPS BACK", "back", 427, 74, 128, 128),
    ("HIPS BOTTOM", "bottom", 231, 204, 128, 64),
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
        "/usr/share/fonts/TTF/DejaVuSans.ttf",
    ):
        if Path(path).exists():
            return ImageFont.truetype(path, size)
    return ImageFont.load_default()


def draw_panel(draw, rect, label, fnt, filled):
    x, y, w, h = rect
    if filled:
        draw.rectangle([x, y, x + w - 1, y + h - 1], fill=PANEL, outline=ACCENT, width=2)
    else:
        draw.rectangle([x, y, x + w - 1, y + h - 1], outline=ACCENT, width=2)
    # A 64 px face only fits the short face name. Wide faces get the full label.
    words = label.split()
    text = label if len(label) * 7 <= w - 8 else words[-1]
    if len(text) * 7 > w - 8:
        text = text[: max(1, (w - 8) // 7)]
    draw.text((x + 4, y + 4), text, font=fnt, fill=MUTED)


def draw_sheet(kind, blocks, title, subtitle, out_dir):
    fnt = font(11)
    small = font(9)

    paint = Image.new("RGBA", (W, H))
    brush = ImageDraw.Draw(paint)
    for blockset in blocks:
        for _, _, x, y, w, h in blockset:
            brush.rectangle((x - 1, y - 1, x + w, y + h), fill="white")
    paint.save(out_dir / f"gsb_{kind}_paint.png", optimize=True)
    for filled in (True, False):
        img = Image.new("RGB", (W, H), BG) if filled else Image.new("RGBA", (W, H))
        d = ImageDraw.Draw(img)

        # Guide column on the left, clear of every panel.
        d.text((10, 10), title, font=font(16), fill=TEXT)
        y = 36
        for line in subtitle:
            d.text((10, y), line, font=small, fill=MUTED)
            y += 13
        d.text((10, y + 6), f"{W} x {H} PNG", font=small, fill=ACCENT)

        for blockset in blocks:
            for (label, _side, x, yy, w, h) in blockset:
                draw_panel(d, (x, yy, w, h), label, fnt, filled)

        suffix = "_outline_only" if not filled else "_template"
        path = out_dir / f"gsb_{kind}{suffix}.png"
        img.save(path, "PNG", optimize=True)
        print(f"wrote {path}")


def main():
    root = Path(__file__).resolve().parent.parent
    out_dir = root / "docs" / "templates"
    out_dir.mkdir(parents=True, exist_ok=True)

    draw_sheet(
        "shirt", [TORSO, limb("R ARM"), limb_left("L ARM")],
        "GSB SHIRT MAP",
        [
            "Paint only inside the blue boxes.",
            "Transparent pixels show skin.",
            "TORSO covers chest and back.",
            "L / R ARM covers each full arm.",
            "Export as PNG, no padding.",
        ],
        out_dir,
    )
    draw_sheet(
        "pants", [limb("R LEG"), limb_left("L LEG")],
        "GSB PANTS MAP",
        [
            "Paint only inside the blue boxes.",
            "Transparent pixels show skin.",
            "Upper block is unused.",
            "L / R LEG covers each full leg.",
            "Export as PNG, no padding.",
        ],
        out_dir,
    )


if __name__ == "__main__":
    main()
