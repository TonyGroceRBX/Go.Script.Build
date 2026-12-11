#!/usr/bin/env python3
"""
generate_gsb_templates.py

Generates GSB-branded familiar-layout authoring templates for Shirt and Pants.
These are the DEFAULT source templates clothing designers paint on.

Design (authoring template):
  - 1024x1024 canvas, GSB-branded.
  - Each body part region is placed at the EXACT engine panel rects
    (GoScriptBuildModel.cs _shirtPanels/_pantsPanels) so the engine shader
    (limb.gdshader) samples directly with no conversion for the panel-composite
    target.
  - Regions show front/back/left/right/top/bottom per body part (familiar
    wrap layout: torso/arms/legs, each side independent).
  - Transparent areas preserve base body color (engine mixes albedo with
    template alpha).
  - No platform-branding references anywhere — GSB names only.

Outputs:
  new-branding/templates/shirt_template.png   (1024x1024 RGBA)
  new-branding/templates/pants_template.png   (1024x1024 RGBA)
  docs/templates/gsb_shirt_template.png
  docs/templates/gsb_pants_template.png
  (outline-only variants derived from alpha)

Usage:
    ~/.venvs/gltf/bin/python generate_gsb_templates.py
"""

import os
from PIL import Image, ImageDraw, ImageFont

CANVAS = 1024
BG = (22, 25, 30, 255)            # GSB dark card
PANEL_FILL = (42, 48, 60, 255)    # body-part region fill
PANEL_LINE = (90, 100, 115, 255)  # region border
SAFE_LINE = (110, 160, 255, 255)  # dashed safe-margin (blue)
TEXT = (235, 240, 245, 255)
TEXT_MUTED = (160, 170, 180, 255)
GSB_BLUE = (60, 130, 255, 255)
GSB_ORANGE = (255, 140, 60, 255)

DIRS = ["Front", "Top", "Back", "Left", "Right", "Bottom"]
DIR_COLORS = {
    "Front": (40, 200, 120, 255),   # green-ish
    "Back":  (220, 60, 60, 255),    # red-ish
    "Left":  (60, 120, 220, 255),   # blue-ish
    "Right": (220, 200, 60, 255),   # yellow-ish
    "Top":   (200, 60, 200, 255),   # magenta-ish
    "Bottom":(60, 200, 200, 255),   # cyan-ish
}

# Body part overall regions (pixels) on 1024x1024 canvas — match engine rects.
SHIRT_REGIONS = {
    "Torso":   (24, 24, 444, 484),
    "LeftArm": (456, 24, 636, 484),
    "RightArm":(648, 24, 868, 484),
}
PANTS_REGIONS = {
    "LeftLeg":  (24, 24, 324, 484),
    "RightLeg": (336, 24, 636, 484),
}

# Per-direction sub-panels within each region (matches CharacterPreview.tsx / engine).
def sub_panels(x0, y0, x1, y1):
    w = x1 - x0; h = y1 - y0
    cw = w / 3.0; ch = h / 2.0
    panels = {}
    for i, d in enumerate(DIRS):
        col = i % 3; row = i // 3
        dx = x0 + col * cw; dy = y0 + row * ch
        panels[d] = (int(dx), int(dy), int(dx + cw), int(dy + ch))
    return panels

SHIRT_PANELS = {p: sub_panels(*r) for p, r in SHIRT_REGIONS.items()}
PANTS_PANELS = {p: sub_panels(*r) for p, r in PANTS_REGIONS.items()}

def load_font(size, bold=True):
    candidates = [
        "/usr/share/fonts/truetype/dejavu/DejaVuSans%s.ttf" % ("-Bold" if bold else ""),
        "/usr/share/fonts/truetype/liberation/Liberation%sSans%s.ttf" % ("", "-Bold" if bold else ""),
    ]
    for c in candidates:
        if os.path.exists(c):
            try: return ImageFont.truetype(c, size)
            except Exception: pass
    return ImageFont.load_default()

def text_size(draw, txt, font):
    bbox = draw.textbbox((0, 0), txt, font=font)
    return bbox[2] - bbox[0], bbox[3] - bbox[1]

def draw_centered_text(draw, x, y, txt, font, fill=TEXT):
    tw, th = text_size(draw, txt, font)
    draw.text((x - tw / 2, y - th / 2), txt, font=font, fill=fill)

def draw_region(draw, x0, y0, x1, y1, part_name, font_title, font_dir, font_small):
    # Fill whole region
    draw.rectangle([x0, y0, x1, y1], fill=PANEL_FILL)
    draw.rectangle([x0, y0, x1, y1], outline=PANEL_LINE, width=2)
    # Body part label at top of region
    draw_centered_text(draw, (x0 + x1) / 2, y0 + 18, part_name, font_title, fill=GSB_BLUE)
    # 6 direction sub-panels
    panels = sub_panels(x0, y0, x1, y1)
    for d in DIRS:
        dx0, dy0, dx1, dy1 = panels[d]
        fill = DIR_COLORS[d]
        draw.rectangle([dx0, dy0, dx1, dy1], fill=(*fill[:3], 60))
        draw.rectangle([dx0, dy0, dx1, dy1], outline=fill, width=1)
        cx = (dx0 + dx1) / 2; cy = (dy0 + dy1) / 2
        draw_centered_text(draw, cx, cy, d, font_dir, fill=TEXT)
    # Safe-margin inset (dashed rect ~10% inside region)
    m = 0.10
    sx0 = x0 + (x1 - x0) * m; sy0 = y0 + (y1 - y0) * m
    sx1 = x1 - (x1 - x0) * m; sy1 = y1 - (y1 - y0) * m
    # dashed rectangle
    for sx in range(int(sx0), int(sx1), 8):
        draw.line([sx, int(sy0), min(sx + 4, int(sx1)), int(sy0)], fill=SAFE_LINE, width=1)
        draw.line([sx, int(sy1), min(sx + 4, int(sx1)), int(sy1)], fill=SAFE_LINE, width=1)
    for sy in range(int(sy0), int(sy1), 8):
        draw.line([int(sx0), sy, int(sx0), min(sy + 4, int(sy1))], fill=SAFE_LINE, width=1)
        draw.line([int(sx1), sy, int(sx1), min(sy + 4, int(sy1))], fill=SAFE_LINE, width=1)
    draw_centered_text(draw, (x0+x1)/2, y1 - 16, "safe margin (dashed)", font_small, fill=TEXT_MUTED)

def render_template(regions, panels, title, subtitle):
    img = Image.new("RGBA", (CANVAS, CANVAS), BG)
    draw = ImageDraw.Draw(img)
    font_title = load_font(20, bold=True)
    font_dir = load_font(13, bold=True)
    font_small = load_font(11, bold=False)
    font_big = load_font(30, bold=True)
    font_sub = load_font(15, bold=False)

    # Title block
    draw_centered_text(draw, CANVAS / 2, 40, title, font_big, fill=TEXT)
    draw_centered_text(draw, CANVAS / 2, 74, subtitle, font_sub, fill=TEXT_MUTED)
    draw.line([CANVAS * 0.08, 96, CANVAS * 0.92, 96], fill=PANEL_LINE, width=1)

    # Legend
    ly = 112
    draw.text((CANVAS * 0.08, ly), "Regions (paint each side independently):", font=font_small, fill=TEXT_MUTED)
    ly += 16
    for d, c in DIR_COLORS.items():
        draw.rectangle([CANVAS * 0.08, ly, CANVAS * 0.08 + 14, ly + 14], fill=c)
        draw.text((CANVAS * 0.08 + 20, ly - 1), d, font=font_small, fill=TEXT)
        ly += 16

    # Body part regions
    for part_name, (x0, y0, x1, y1) in regions.items():
        draw_region(draw, x0, y0, x1, y1, part_name, font_title, font_dir, font_small)

    # Footer: engine panel map note
    fy = CANVAS - 60
    draw.text((CANVAS * 0.08, fy), "Engine panel map: regions match GoScriptBuildModel.cs panel rects;", font=font_small, fill=TEXT_MUTED)
    draw.text((CANVAS * 0.08, fy + 14), "limb.gdshader selects front/back/left/right/top/bottom by surface normal.", font=font_small, fill=TEXT_MUTED)
    draw.text((CANVAS * 0.08, fy + 28), "Transparent areas preserve base body color. Export 1024x1024 PNG.", font=font_small, fill=TEXT_MUTED)
    return img

def outline_only(img):
    """Alpha-only outline: white regions on transparent."""
    alpha = img.getchannel('A')
    out = Image.new("RGBA", img.size, (0, 0, 0, 0))
    out.putalpha(alpha)
    return out

def main():
    os.makedirs("/home/tony/Dev/Go.Script.Build/new-branding/templates", exist_ok=True)
    os.makedirs("/home/tony/Dev/Go.Script.Build/docs/templates", exist_ok=True)
    os.makedirs("/home/tony/gsb-web/public/templates", exist_ok=True)

    targets = [
        "/home/tony/Dev/Go.Script.Build/new-branding/templates/shirt_template.png",
        "/home/tony/Dev/Go.Script.Build/docs/templates/gsb_shirt_template.png",
        "/home/tony/gsb-web/public/templates/gsb_shirt_template.png",
    ]
    shirt = render_template(SHIRT_REGIONS, SHIRT_PANELS,
        "GSB Shirt Template — Authoring",
        "Torso + LeftArm + RightArm  ·  1024x1024  ·  paint front/back/left/right/top/bottom per part")
    for t in targets:
        shirt.save(t)
    # outline only
    so = outline_only(shirt)
    for t in [t.replace("_template.png", "_outline_only.png") for t in targets]:
        so.save(t)
    print("Saved shirt templates:", len(targets) + 1, "files")

    pants_targets = [
        "/home/tony/Dev/Go.Script.Build/new-branding/templates/pants_template.png",
        "/home/tony/Dev/Go.Script.Build/docs/templates/gsb_pants_template.png",
        "/home/tony/gsb-web/public/templates/gsb_pants_template.png",
    ]
    pants = render_template(PANTS_REGIONS, PANTS_PANELS,
        "GSB Pants Template — Authoring",
        "LeftLeg + RightLeg  ·  1024x1024  ·  paint front/back/left/right/top/bottom per leg")
    for t in pants_targets:
        pants.save(t)
    po = outline_only(pants)
    for t in [t.replace("_template.png", "_outline_only.png") for t in pants_targets]:
        po.save(t)
    print("Saved pants templates:", len(pants_targets) + 1, "files")

if __name__ == "__main__":
    main()
